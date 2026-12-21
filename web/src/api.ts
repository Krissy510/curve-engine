// Wire types for POST /api/valuations. They are written by hand to match the C# DTOs
// (src/CurveEngine.Api/Dtos.cs) and the golden files in tests/CurveEngine.Api.Tests/golden.
// Rates are fractions on the wire (0.03 is 3%). The page shows percent. Only this file converts.

export type GapFill = "logLinear" | "linear";

export interface ValuationRequest {
  quotes: { years: number; rate: number }[];
  swap: { years: number; fixedRate: number; amount: number };
  gapFill: GapFill;
  includeRisk: boolean;
}

export interface Risk {
  years: number;
  valueChange: number;
}

export interface CurvePoint {
  year: number;
  discountFactor: number;
  zeroRate: number;
  quoted: boolean;
}

export interface Valuation {
  value: number;
  risks?: Risk[];
  curve: CurvePoint[];
}

export interface RuleError {
  source: "curve" | "swap";
  kind: string;
  message: string;
  index?: number;
}

export type Outcome =
  | { type: "success"; valuation: Valuation }
  | { type: "ruleError"; message: string; errors: RuleError[] }
  | { type: "failure"; message: string };

// Runtime checks. TypeScript types disappear at runtime, so a body from the network is checked here.

const isObject = (x: unknown): x is Record<string, unknown> => typeof x === "object" && x !== null;
const isNumber = (x: unknown): x is number => typeof x === "number" && Number.isFinite(x);

function isCurvePoint(x: unknown): x is CurvePoint {
  return (
    isObject(x) &&
    isNumber(x.year) &&
    isNumber(x.discountFactor) &&
    isNumber(x.zeroRate) &&
    typeof x.quoted === "boolean"
  );
}

function isRisk(x: unknown): x is Risk {
  return isObject(x) && isNumber(x.years) && isNumber(x.valueChange);
}

function isValuation(x: unknown): x is Valuation {
  return (
    isObject(x) &&
    isNumber(x.value) &&
    Array.isArray(x.curve) &&
    x.curve.every(isCurvePoint) &&
    (x.risks === undefined || (Array.isArray(x.risks) && x.risks.every(isRisk)))
  );
}

function isRuleError(x: unknown): x is RuleError {
  return (
    isObject(x) &&
    (x.source === "curve" || x.source === "swap") &&
    typeof x.kind === "string" &&
    typeof x.message === "string" &&
    (x.index === undefined || isNumber(x.index))
  );
}

function isRuleErrorBody(x: unknown): x is { message: string; errors: RuleError[] } {
  return (
    isObject(x) &&
    typeof x.message === "string" &&
    Array.isArray(x.errors) &&
    x.errors.length > 0 &&
    x.errors.every(isRuleError)
  );
}

const PLAIN_MESSAGES: Record<number, string> = {
  400: "The request was not accepted. Check the numbers and try again.",
  413: "The request is too large.",
  504: "The request took too long.",
};

/** Turns an HTTP status and a parsed body (or undefined if it was not JSON) into one of three outcomes. */
export function classify(status: number, body: unknown): Outcome {
  if (status === 200) {
    return isValuation(body)
      ? { type: "success", valuation: body }
      : { type: "failure", message: "The server sent an unexpected answer. Try again." };
  }
  if (status === 422) {
    return isRuleErrorBody(body)
      ? { type: "ruleError", message: body.message, errors: body.errors }
      : { type: "failure", message: "The server sent an unexpected answer. Try again." };
  }
  return { type: "failure", message: PLAIN_MESSAGES[status] ?? "Something went wrong. Try again." };
}

// Percent and fractions.

const NUMBER_TEXT = /^[-+]?(\d+\.?\d*|\.\d+)$/;

/** Reads a typed number. Returns null for empty text or anything that is not a plain decimal. */
export function parseNumber(text: string): number | null {
  const trimmed = text.trim();
  // A very long run of digits reads as Infinity, which would be sent as null.
  return NUMBER_TEXT.test(trimmed) && Number.isFinite(Number(trimmed)) ? Number(trimmed) : null;
}

/** 3.1 (percent) to 0.031. Rounded, because 3.1 / 100 is 0.031000000000000003 in floating point. */
export function toFraction(percent: number): number {
  return Math.round((percent / 100) * 1e12) / 1e12;
}

/** 0.031 to 3.1, for display. */
export function toPercent(fraction: number): number {
  return Number((fraction * 100).toFixed(10));
}

// The form. Every field is kept as the text the visitor typed, so "3." is not rewritten while typing.

export interface FormState {
  swapYears: string;
  fixedRate: string;
  amount: string;
  gapFill: GapFill;
  rates: Record<number, string>;
}

export const MAX_YEARS = 51;

export type BuildResult =
  | { ok: true; request: ValuationRequest; sentYears: number[] }
  | { ok: false; errors: Record<string, string> };

/**
 * Builds the request from the form. A blank quote rate means "no quote for that year": it is left out
 * and the library fills the year. Year 1 and the swap's last year must be given, because they have no
 * neighbour on one side to fill from. Anything typed that is not a number is reported and nothing is sent.
 * sentYears[i] is the year of quotes[i], so a rule error's index can be shown on the right row.
 */
export function buildRequest(form: FormState): BuildResult {
  const errors: Record<string, string> = {};

  const swapYears = parseNumber(form.swapYears);
  if (swapYears === null || !Number.isInteger(swapYears) || swapYears < 1 || swapYears > MAX_YEARS) {
    errors.swapYears = `Enter a whole number from 1 to ${MAX_YEARS}.`;
  }
  const fixedRate = parseNumber(form.fixedRate);
  // A huge rate passes parseNumber but overflows when turned into a fraction, and would be sent as null.
  if (fixedRate === null || !Number.isFinite(toFraction(fixedRate)))
    errors.fixedRate = "Enter a rate, for example 3.9.";
  // The box shows thousands commas, so the example "10,000,000" has to be accepted here too.
  // Only proper grouping loses its commas. "1,5" stays as typed, so it fails to parse instead of becoming 15.
  const typed = form.amount.trim();
  const grouped = /^[-+]?\d{1,3}(,\d{3})+(\.\d*)?$/.test(typed);
  const amount = parseNumber(grouped ? typed.replace(/,/g, "") : typed);
  if (amount === null) errors.amount = "Enter an amount, for example 10,000,000.";
  else if (amount < 0) errors.amount = "The amount cannot be negative.";

  const quotes: { years: number; rate: number }[] = [];
  const sentYears: number[] = [];
  if (swapYears !== null && errors.swapYears === undefined) {
    for (let year = 1; year <= swapYears; year++) {
      const text = form.rates[year] ?? "";
      if (text.trim() === "") {
        // Year 1 has no left neighbour and the last year has no right neighbour, so neither can be filled.
        if (year === 1 || year === swapYears)
          errors[`rate${year}`] = "Required. The first and last years cannot be filled.";
        continue;
      }
      const rate = parseNumber(text);
      if (rate === null || !Number.isFinite(toFraction(rate))) {
        errors[`rate${year}`] = "Enter a rate, or leave it blank.";
        continue;
      }
      quotes.push({ years: year, rate: toFraction(rate) });
      sentYears.push(year);
    }
  }

  if (Object.keys(errors).length > 0 || swapYears === null || fixedRate === null || amount === null) {
    return { ok: false, errors };
  }
  return {
    ok: true,
    sentYears,
    request: {
      quotes,
      swap: { years: swapYears, fixedRate: toFraction(fixedRate), amount },
      gapFill: form.gapFill,
      includeRisk: true,
    },
  };
}

/** Sends the request. Never throws: a network error or a body that is not JSON becomes a failure. */
export async function postValuation(request: ValuationRequest): Promise<Outcome> {
  try {
    const response = await fetch("/api/valuations", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(request),
    });
    let body: unknown;
    try {
      body = await response.json();
    } catch {
      body = undefined;
    }
    return classify(response.status, body);
  } catch {
    return { type: "failure", message: "Could not reach the server. Try again in a moment." };
  }
}

// The currency picker. The codes and the order match BookSeed.Order in the API.

export const CURRENCIES = ["USD", "EUR", "GBP", "JPY"] as const;
export type CurrencyCode = (typeof CURRENCIES)[number];

export interface BookCurrency {
  currency: CurrencyCode;
  quotes: { years: number; rate: number }[];
}

/**
 * Reads GET /api/book. Returns the quotes per currency, or null if the request or the body is not usable.
 * A currency the page does not know, or one with no quotes, is left out because there is nothing to switch to.
 * If nothing is left (an empty list, say), the answer is null, so the page shows that it cannot switch.
 */
export async function getBook(): Promise<BookCurrency[] | null> {
  try {
    const response = await fetch("/api/book");
    if (response.status !== 200) return null;
    const body: unknown = await response.json();
    if (!isObject(body) || !Array.isArray(body.currencies)) return null;
    const book: BookCurrency[] = [];
    for (const entry of body.currencies) {
      if (!isObject(entry) || typeof entry.currency !== "string" || !Array.isArray(entry.quotes)) return null;
      if (!entry.quotes.every((q) => isObject(q) && isNumber(q.years) && isNumber(q.rate))) return null;
      const code = CURRENCIES.find((known) => known === entry.currency);
      if (code === undefined || entry.quotes.length === 0) continue;
      book.push({
        currency: code,
        quotes: (entry.quotes as { years: number; rate: number }[]).map((q) => ({
          years: q.years,
          rate: q.rate,
        })),
      });
    }
    return book.length === 0 ? null : book;
  } catch {
    return null;
  }
}

/**
 * The form's rate boxes for one currency: a quote fills its year's box as a percent text, and every other box
 * is blank so the library fills it. Years past the swap's length are dropped.
 */
export function ratesFromQuotes(quotes: BookCurrency["quotes"], rows: number): Record<number, string> {
  const rates: Record<number, string> = {};
  for (let year = 1; year <= rows; year++) rates[year] = "";
  for (const quote of quotes) {
    if (quote.years >= 1 && quote.years <= rows) rates[quote.years] = String(toPercent(quote.rate));
  }
  return rates;
}
