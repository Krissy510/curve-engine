import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  buildRequest,
  classify,
  getBook,
  parseNumber,
  postValuation,
  ratesFromQuotes,
  toFraction,
  toPercent,
  type FormState,
  type ValuationRequest,
} from "../src/api";

// The golden files are written for the C# tests. They are the contract between the two sides.
const golden = (name: string): unknown =>
  JSON.parse(readFileSync(resolve(__dirname, "../../tests/CurveEngine.Api.Tests/golden", name), "utf-8"));

describe("classify with the golden files", () => {
  it("reads the success response", () => {
    const outcome = classify(200, golden("response-success.json"));
    expect(outcome.type).toBe("success");
    if (outcome.type !== "success") return;
    expect(outcome.valuation.curve).toHaveLength(5);
    expect(outcome.valuation.curve.map((p) => p.quoted)).toEqual([true, true, true, false, true]);
    expect(outcome.valuation.risks).toHaveLength(4);
  });

  it("reads the rule error response, with the row index", () => {
    const outcome = classify(422, golden("response-error.json"));
    expect(outcome.type).toBe("ruleError");
    if (outcome.type !== "ruleError") return;
    expect(outcome.errors[0]).toMatchObject({ source: "curve", kind: "DuplicateYear", index: 2 });
  });

  it("calls a success body with a missing field a failure", () => {
    const body = golden("response-success.json") as { curve: Record<string, unknown>[] };
    delete body.curve[0]!.zeroRate;
    expect(classify(200, body).type).toBe("failure");
  });

  it("calls a rule error body with an unknown source a failure", () => {
    const body = golden("response-error.json") as { errors: Record<string, unknown>[] };
    body.errors[0]!.source = "other";
    expect(classify(422, body).type).toBe("failure");
  });
});

describe("classify other answers", () => {
  it.each([400, 413, 504, 500, 502])("gives a plain message for %i", (status) => {
    const outcome = classify(status, undefined);
    expect(outcome.type).toBe("failure");
  });

  it("survives a body that is not an object", () => {
    expect(classify(200, "<html>")).toMatchObject({ type: "failure" });
    expect(classify(422, null)).toMatchObject({ type: "failure" });
  });
});

describe("percent and fractions", () => {
  it("rounds away floating point noise", () => {
    expect(3.7 / 100).not.toBe(0.037);
    expect(toFraction(3.7)).toBe(0.037);
    expect(toFraction(2.9)).toBe(0.029);
    expect(toFraction(3.85)).toBe(0.0385);
    expect(toFraction(-0.5)).toBe(-0.005);
  });

  it("turns a fraction back into percent", () => {
    expect(toPercent(0.0385)).toBe(3.85);
  });

  it.each(["3.", ".5", "-1", "3.9", " 4 ", "+2"])("reads %j as a number", (text) => {
    expect(parseNumber(text)).not.toBeNull();
  });

  it.each(["", " ", "abc", "3.9%", "1e3", "0x10", "1,5", "--1"])("rejects %j", (text) => {
    expect(parseNumber(text)).toBeNull();
  });
});

describe("buildRequest", () => {
  const form: FormState = {
    swapYears: "5",
    fixedRate: "3.9",
    amount: "10000000",
    gapFill: "logLinear",
    rates: { 1: "4.0", 2: "3.9", 3: "3.85", 4: "", 5: "3.9", 6: "9" },
  };

  it("sends fractions, leaves out blank years and ignores rows beyond the swap years", () => {
    const built = buildRequest(form);
    expect(built.ok).toBe(true);
    if (!built.ok) return;
    expect(built.request.quotes).toEqual([
      { years: 1, rate: 0.04 },
      { years: 2, rate: 0.039 },
      { years: 3, rate: 0.0385 },
      { years: 5, rate: 0.039 },
    ]);
    expect(built.sentYears).toEqual([1, 2, 3, 5]);
    expect(built.request.swap).toEqual({ years: 5, fixedRate: 0.039, amount: 10000000 });
  });

  it("matches the request the C# golden file uses", () => {
    const built = buildRequest(form);
    expect(built.ok && built.request).toMatchObject(golden("request-success.json") as object);
  });

  it("reports every bad field and sends nothing", () => {
    const built = buildRequest({ ...form, swapYears: "0", fixedRate: "x", amount: "" });
    expect(built.ok).toBe(false);
    if (built.ok) return;
    expect(Object.keys(built.errors).sort()).toEqual(["amount", "fixedRate", "swapYears"]);
  });

  it("refuses a negative amount, because the page describes the fixed payer", () => {
    const built = buildRequest({ ...form, amount: "-10,000,000" });
    expect(built.ok).toBe(false);
    if (built.ok) return;
    expect(built.errors.amount).toBe("The amount cannot be negative.");
  });

  it("refuses a number too long to send, instead of sending null", () => {
    const built = buildRequest({ ...form, amount: "9".repeat(400) });
    expect(built.ok).toBe(false);
    if (built.ok) return;
    expect(built.errors.amount).toBeDefined();
  });

  it("refuses a rate that is finite but overflows when turned into a fraction", () => {
    const huge = "9".repeat(300);
    const bad = buildRequest({ ...form, fixedRate: huge, rates: { ...form.rates, 2: huge } });
    expect(bad.ok).toBe(false);
    if (bad.ok) return;
    expect(bad.errors.fixedRate).toBeDefined();
    expect(bad.errors.rate2).toBeDefined();
  });

  it.each(["1,5", "1.2,3", "1,00", "12,34,567", ",100", "100,"])(
    "refuses the badly grouped amount %s",
    (amount) => {
      const built = buildRequest({ ...form, amount });
      expect(built.ok).toBe(false);
      if (built.ok) return;
      expect(Object.keys(built.errors)).toEqual(["amount"]);
    },
  );

  it("accepts an amount with thousands commas, as the example in the error says", () => {
    const built = buildRequest({ ...form, amount: "10,000,000" });
    expect(built.ok && built.request.swap.amount).toBe(10000000);
  });

  it("reports a bad quote rate on its year", () => {
    const built = buildRequest({ ...form, rates: { ...form.rates, 2: "3.9%" } });
    expect(built.ok).toBe(false);
    if (built.ok) return;
    expect(built.errors.rate2).toBeDefined();
  });

  it("keeps half-typed text valid enough to read", () => {
    const built = buildRequest({ ...form, fixedRate: "3." });
    expect(built.ok).toBe(true);
  });

  it("allows 51 years and refuses 52", () => {
    expect(buildRequest({ ...form, swapYears: "51", rates: { ...form.rates, 51: "4" } }).ok).toBe(true);
    expect(buildRequest({ ...form, swapYears: "52" }).ok).toBe(false);
  });

  it("requires year 1 and the swap's last year, which cannot be filled", () => {
    const noLast = buildRequest({ ...form, rates: { ...form.rates, 5: "" } });
    expect(noLast.ok).toBe(false);
    if (noLast.ok) return;
    expect(Object.keys(noLast.errors)).toEqual(["rate5"]);

    const noFirst = buildRequest({ ...form, rates: { ...form.rates, 1: "" } });
    expect(noFirst.ok).toBe(false);
    if (noFirst.ok) return;
    expect(Object.keys(noFirst.errors)).toEqual(["rate1"]);
  });

  it("does not require the last year of a longer row set", () => {
    const built = buildRequest({ ...form, swapYears: "3", rates: { 1: "4", 2: "", 3: "3.9", 5: "" } });
    expect(built.ok).toBe(true);
  });
});

describe("postValuation", () => {
  afterEach(() => vi.unstubAllGlobals());

  const request = golden("request-success.json") as ValuationRequest;
  const reply = (status: number, body: unknown) =>
    vi.fn().mockResolvedValue({ status, json: () => Promise.resolve(body) });

  it("posts the request as JSON and reads a 200", async () => {
    const fetchMock = reply(200, golden("response-success.json"));
    vi.stubGlobal("fetch", fetchMock);
    expect((await postValuation(request)).type).toBe("success");
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("/api/valuations");
    expect(init.method).toBe("POST");
    expect(JSON.parse(init.body as string)).toEqual(request);
  });

  it("reads a 422 as a rule error", async () => {
    vi.stubGlobal("fetch", reply(422, golden("response-error.json")));
    expect((await postValuation(request)).type).toBe("ruleError");
  });

  it("turns a rejected request into a failure", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("network down")));
    expect((await postValuation(request)).type).toBe("failure");
  });

  it("turns a body that is not JSON into a failure", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue({ status: 200, json: () => Promise.reject(new SyntaxError("bad")) }),
    );
    expect((await postValuation(request)).type).toBe("failure");
  });
});

describe("ratesFromQuotes", () => {
  const eur = [
    { years: 1, rate: 0.02 },
    { years: 2, rate: 0.0205 },
    { years: 3, rate: 0.0215 },
    { years: 5, rate: 0.0235 },
    { years: 7, rate: 0.025 },
  ];

  it("fills the quoted years as percent text and leaves the other boxes blank", () => {
    expect(ratesFromQuotes(eur, 5)).toEqual({ 1: "2", 2: "2.05", 3: "2.15", 4: "", 5: "2.35" });
  });

  it("drops quotes past the end of the swap", () => {
    expect(Object.keys(ratesFromQuotes(eur, 3))).toEqual(["1", "2", "3"]);
  });

  it("gives no boxes when the swap has no valid length", () => {
    expect(ratesFromQuotes(eur, 0)).toEqual({});
  });
});

describe("getBook", () => {
  afterEach(() => vi.unstubAllGlobals());

  const stubFetch = (status: number, body: unknown) =>
    vi.stubGlobal("fetch", async () => ({ status, json: async () => body }));

  const good = {
    currencies: [
      { currency: "USD", version: 1, faulted: false, quotes: [{ years: 1, rate: 0.04 }], curve: [] },
      { currency: "JPY", version: 1, faulted: false, quotes: [{ years: 1, rate: 0.006 }], curve: [] },
    ],
  };

  it("reads the quotes of every currency", async () => {
    stubFetch(200, good);
    expect(await getBook()).toEqual([
      { currency: "USD", quotes: [{ years: 1, rate: 0.04 }] },
      { currency: "JPY", quotes: [{ years: 1, rate: 0.006 }] },
    ]);
  });

  it("returns null for a server error", async () => {
    stubFetch(500, good);
    expect(await getBook()).toBeNull();
  });

  it.each([
    ["no currencies list", {}],
    ["a currency without quotes", { currencies: [{ currency: "USD" }] }],
    [
      "a quote that is not a number",
      { currencies: [{ currency: "USD", quotes: [{ years: 1, rate: "4%" }] }] },
    ],
    ["a body that is not an object", "oops"],
  ])("returns null for %s", async (_name, body) => {
    stubFetch(200, body);
    expect(await getBook()).toBeNull();
  });

  it.each([
    ["an empty list of currencies", { currencies: [] }],
    [
      "only currencies the page does not know",
      { currencies: [{ currency: "CHF", quotes: [{ years: 1, rate: 0.01 }] }] },
    ],
    ["only currencies with no quotes", { currencies: [{ currency: "USD", quotes: [] }] }],
  ])("returns null for %s, so there is nothing to switch to", async (_name, body) => {
    stubFetch(200, body);
    expect(await getBook()).toBeNull();
  });

  it("leaves out an unknown currency and one with no quotes, and keeps the rest", async () => {
    stubFetch(200, {
      currencies: [
        { currency: "CHF", quotes: [{ years: 1, rate: 0.01 }] },
        { currency: "EUR", quotes: [] },
        { currency: "GBP", quotes: [{ years: 1, rate: 0.0375 }] },
      ],
    });
    expect(await getBook()).toEqual([{ currency: "GBP", quotes: [{ years: 1, rate: 0.0375 }] }]);
  });

  it("returns null when the network fails", async () => {
    vi.stubGlobal("fetch", async () => {
      throw new Error("offline");
    });
    expect(await getBook()).toBeNull();
  });

  it("returns null when the body is not JSON", async () => {
    vi.stubGlobal("fetch", async () => ({
      status: 200,
      json: async () => {
        throw new SyntaxError("bad json");
      },
    }));
    expect(await getBook()).toBeNull();
  });
});
