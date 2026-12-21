import { useEffect, useLayoutEffect, useRef, useState } from "react";
import {
  buildRequest,
  CURRENCIES,
  getBook,
  postValuation,
  ratesFromQuotes,
  MAX_YEARS,
  type BookCurrency,
  type CurrencyCode,
  type FormState,
  type GapFill,
  type Outcome,
  type ValuationRequest,
} from "./api";
import { currencySymbol, deleteNextToComma, withCommas } from "./format";
import { Results } from "./Results";

const START: FormState = {
  swapYears: "5",
  fixedRate: "3.6",
  amount: "10000000",
  gapFill: "logLinear",
  // Year 4 is left blank on purpose, so the first answer shows a filled year.
  rates: { 1: "4.0", 2: "3.9", 3: "3.85", 4: "", 5: "3.9" },
};

/**
 * Where the fixed rate and notional start after a currency switch. The fixed rate is about the 5Y par rate of
 * that currency's seed quotes, so the first answer is near zero instead of a huge one-sided number. The notional
 * is a similar size in each currency (JPY is about 100 times larger in units). Update these if the seed quotes change.
 */
const CURRENCY_DEFAULTS: Record<CurrencyCode, { fixedRate: string; amount: string }> = {
  USD: { fixedRate: "3.9", amount: "10000000" },
  EUR: { fixedRate: "2.35", amount: "10000000" },
  GBP: { fixedRate: "3.75", amount: "10000000" },
  JPY: { fixedRate: "1.0", amount: "1000000000" },
};

export default function WhatIf() {
  const [form, setForm] = useState<FormState>(START);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const [sent, setSent] = useState<{
    request: ValuationRequest;
    years: number[];
    currency: CurrencyCode;
  } | null>(null);
  const [loading, setLoading] = useState(false);
  const [currency, setCurrency] = useState<CurrencyCode>("USD");
  // undefined while loading, null if the quotes could not be loaded.
  const [book, setBook] = useState<BookCurrency[] | null | undefined>(undefined);

  useEffect(() => {
    let live = true;
    void getBook().then((loaded) => {
      if (live) setBook(loaded);
    });
    return () => {
      live = false;
    };
  }, []);
  // The locked form drops keyboard focus, so remember where it was and put it back when the answer arrives.
  const returnFocusTo = useRef<HTMLElement | null>(null);
  useEffect(() => {
    // Only when focus was dropped by the lock. If the user moved to another control meanwhile, leave it there.
    const dropped = document.activeElement === null || document.activeElement === document.body;
    if (!loading && dropped && returnFocusTo.current?.isConnected) returnFocusTo.current.focus();
    if (!loading) returnFocusTo.current = null;
  }, [loading]);

  const swapYears = Number(form.swapYears);
  const rows = Number.isInteger(swapYears) && swapYears >= 1 && swapYears <= MAX_YEARS ? swapYears : 0;

  // The year of the quote a rule error points at, so its cell can be marked.
  const badYear =
    outcome?.type === "ruleError" && outcome.errors[0]?.index !== undefined
      ? sent?.years[outcome.errors[0].index]
      : undefined;

  async function calculate() {
    // Clear the old answer first, so it is never shown beside rejected inputs or while a new one is pending.
    setOutcome(null);
    setSent(null);
    const built = buildRequest(form);
    setFieldErrors(built.ok ? {} : built.errors);
    if (!built.ok) {
      // Take the keyboard to the first box that needs fixing. The messages are alerts, so they are read out.
      const names = Object.keys(built.errors);
      const first = ["swapYears", "fixedRate", "amount"].find((name) => names.includes(name));
      const rate = names
        .filter((name) => name.startsWith("rate"))
        .sort((a, b) => Number(a.slice(4)) - Number(b.slice(4)))[0];
      document.getElementById(first ?? rate ?? "")?.focus();
      return;
    }
    returnFocusTo.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    setLoading(true);
    const result = await postValuation(built.request);
    // Keep the request with its answer, so the old value is never shown next to new inputs.
    setSent({ request: built.request, years: built.sentYears, currency });
    setOutcome(result);
    setLoading(false);
  }

  const setField = (name: "swapYears" | "fixedRate" | "amount") => (value: string) =>
    setForm({ ...form, [name]: value });

  // Only currencies the book gave quotes for can be picked, plus the one already shown. With nothing else to pick
  // (still loading, failed, or an empty book) the dropdown is off, so it never looks usable when it is not.
  const currencyOptions = CURRENCIES.filter(
    (code) => code === currency || book?.some((entry) => entry.currency === code),
  );
  const canSwitch = currencyOptions.length > 1;

  // Switching currency loads that currency's synthetic quotes, fixed rate and notional. Quotes are loaded for every
  // possible year, so making the swap longer later brings the other quotes back. The boxes that were replaced lose
  // their errors, and so does a rule error that pointed at the old quotes. The swap years box is kept, so is its
  // error, and so is a successful answer (it remembers its own currency).
  function changeCurrency(next: CurrencyCode) {
    const quotes = book?.find((entry) => entry.currency === next)?.quotes;
    if (!quotes) return;
    setCurrency(next);
    setForm({ ...form, ...CURRENCY_DEFAULTS[next], rates: ratesFromQuotes(quotes, MAX_YEARS) });
    setFieldErrors((errors): Record<string, string> => {
      const years = errors.swapYears;
      return years === undefined ? {} : { swapYears: years };
    });
    if (outcome?.type === "ruleError") {
      setOutcome(null);
      setSent(null);
    }
  }

  // Only years that still have a box. After the swap gets shorter, an old error for a removed year would linger.
  const rateErrors = Object.entries(fieldErrors).filter(
    ([name]) => name.startsWith("rate") && Number(name.slice(4)) <= rows,
  );

  return (
    <>
      <div className="page-head">
        <h1>What-if swap valuation</h1>
        <p className="note">Simplified: whole years, annual payments, no day counts.</p>
      </div>

      <div className="top">
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            void calculate();
          }}
        >
          {/* Locked while a request is pending, so the answer always matches the inputs on screen. */}
          <fieldset className="stack bare" disabled={loading}>
            <section className="panel">
              <h2>Swap</h2>
              <div className="grid">
                <label>
                  Currency
                  <select
                    value={currency}
                    disabled={!canSwitch}
                    onChange={(e) => changeCurrency(e.target.value as CurrencyCode)}
                  >
                    {currencyOptions.map((code) => (
                      <option key={code} value={code}>
                        {currencySymbol(code)} {code}
                      </option>
                    ))}
                  </select>
                  <span className="note">
                    Switching loads that currency's synthetic quotes, fixed rate and notional.
                  </span>
                </label>
                <Field
                  id="swapYears"
                  label={`Years (1 to ${MAX_YEARS})`}
                  value={form.swapYears}
                  error={fieldErrors.swapYears}
                  onChange={setField("swapYears")}
                  numeric
                />
                <Field
                  id="fixedRate"
                  label="Fixed rate (%)"
                  value={form.fixedRate}
                  error={fieldErrors.fixedRate}
                  onChange={setField("fixedRate")}
                />
                <Field
                  id="amount"
                  label={`Notional (${currencySymbol(currency)})`}
                  value={form.amount}
                  error={fieldErrors.amount}
                  onChange={setField("amount")}
                  commas
                />
                <label>
                  Fill blank years
                  <select
                    value={form.gapFill}
                    onChange={(e) => setForm({ ...form, gapFill: e.target.value as GapFill })}
                  >
                    <option value="logLinear">Log-linear in discount factor</option>
                    <option value="linear">Linear in discount factor</option>
                  </select>
                </label>
              </div>
              {book !== undefined && !canSwitch && (
                <p className="error-text">
                  Could not load the quotes for the other currencies. {currency} only for now.
                </p>
              )}
              <button type="submit">{loading ? "Calculating…" : "Calculate"}</button>
            </section>

            <section className="panel">
              <h2>Swap rates (%), synthetic</h2>
              {rows === 0 ? (
                <p className="error-text">Enter swap years first.</p>
              ) : (
                <div className="quotes">
                  {Array.from({ length: rows }, (_, i) => i + 1).map((year) => (
                    <label
                      key={year}
                      htmlFor={`rate${year}`}
                      className={year === badYear ? "bad" : undefined}
                    >
                      <span>
                        {year}Y
                        {(year === 1 || year === rows) && (
                          <b className="req" aria-hidden="true">
                            {" "}
                            *
                          </b>
                        )}
                      </span>
                      <input
                        id={`rate${year}`}
                        aria-label={`${year} year swap rate`}
                        aria-required={year === 1 || year === rows}
                        aria-describedby={fieldErrors[`rate${year}`] ? `rate${year}-error` : undefined}
                        value={form.rates[year] ?? ""}
                        placeholder={
                          year === 1 || year === rows ? "required" : "Will be automatically filled"
                        }
                        aria-invalid={year === badYear || fieldErrors[`rate${year}`] !== undefined}
                        onChange={(e) =>
                          setForm({ ...form, rates: { ...form.rates, [year]: e.target.value } })
                        }
                      />
                    </label>
                  ))}
                </div>
              )}
              {rateErrors.map(([name, message]) => (
                <p key={name} id={`${name}-error`} className="error-text" role="alert">
                  {name.slice(4)}Y: {message}
                </p>
              ))}
            </section>
          </fieldset>
        </form>

        <div aria-live="polite" className="results">
          {outcome && sent ? (
            <Results outcome={outcome} swap={sent.request.swap} currency={sent.currency} />
          ) : (
            <div className="empty">
              {loading ? "Calculating…" : "Press Calculate to see who gains and the curve."}
            </div>
          )}
        </div>
      </div>
    </>
  );
}

function Field(props: {
  id: string;
  label: string;
  value: string;
  error: string | undefined;
  onChange: (value: string) => void;
  numeric?: boolean;
  /** Show thousands commas while typing. The form keeps the text without commas. */
  commas?: boolean;
}) {
  const input = useRef<HTMLInputElement>(null);
  const digitsBeforeCaret = useRef<number | null>(null);
  // Whether the text just pasted has odd commas. Only the clipboard counts, not commas the box added itself.
  const badPaste = useRef(false);

  // Adding commas moves the caret, so put it back after the same number of characters that are not commas.
  useLayoutEffect(() => {
    const el = input.current;
    if (digitsBeforeCaret.current === null || el === null) return;
    let left = digitsBeforeCaret.current;
    let i = 0;
    while (i < el.value.length && left > 0) {
      if (el.value[i] !== ",") left--;
      i++;
    }
    el.setSelectionRange(i, i);
    digitsBeforeCaret.current = null;
  });

  function change(el: HTMLInputElement, inputType: string) {
    if (!props.commas) {
      props.onChange(el.value);
      return;
    }
    const caret = el.selectionStart ?? el.value.length;
    const forward = inputType === "deleteContentForward";
    if ((forward || inputType === "deleteContentBackward") && el.value.replace(/,/g, "") === props.value) {
      // Only a comma went away. It would be put back, so the key would do nothing: delete the next digit instead.
      const next = deleteNextToComma(el.value, caret, forward);
      if (next !== null) {
        digitsBeforeCaret.current = next.digitsBefore;
        props.onChange(next.plain);
        return;
      }
    }
    const plain = el.value.replace(/,/g, "");
    // Pasted text with odd commas, such as "1,5", is kept as typed so the amount check can refuse it.
    // Typing still works, because the box adds the commas itself.
    if (inputType === "insertFromPaste" && badPaste.current) {
      props.onChange(el.value);
      return;
    }
    // Text kept with odd commas stays as typed until it is fixed, so a later edit cannot turn "1,5" + "0" into 150.
    if (props.value.includes(",") && el.value.includes(",") && withCommas(plain) !== el.value) {
      props.onChange(el.value);
      return;
    }
    digitsBeforeCaret.current = el.value.slice(0, caret).replace(/,/g, "").length;
    props.onChange(plain);
  }

  return (
    <label htmlFor={props.id}>
      {props.label}
      <input
        id={props.id}
        ref={input}
        value={props.commas ? withCommas(props.value) : props.value}
        inputMode={props.numeric ? "numeric" : "decimal"}
        aria-invalid={props.error !== undefined}
        onPaste={(e) => {
          const text = e.clipboardData.getData("text").trim();
          badPaste.current = text.includes(",") && !/^[-+]?\d{1,3}(,\d{3})+(\.\d*)?$/.test(text);
        }}
        onChange={(e) => change(e.target, (e.nativeEvent as InputEvent).inputType)}
      />
      {props.error && (
        <span className="error-text" role="alert">
          {props.error}
        </span>
      )}
    </label>
  );
}
