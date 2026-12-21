/** Adds thousands commas to typed number text, "10000000" to "10,000,000". Text that is not a number is returned as is. */
export function withCommas(text: string): string {
  const match = /^([-+]?)(\d*)(\.\d*)?$/.exec(text);
  if (match === null) return text;
  const whole = (match[2] ?? "").replace(/\B(?=(\d{3})+(?!\d))/g, ",");
  return `${match[1] ?? ""}${whole}${match[3] ?? ""}`;
}

/**
 * The user deleted a thousands comma (Backspace just after it, or Delete just before it). Putting the comma back
 * would leave the text and the caret where they were, so the key would seem stuck. Delete the digit on the other
 * side of the comma instead. `raw` is the box text after the browser's deletion and `caret` is where the caret is
 * now. Returns the new text without commas and the number of digits before the caret, or null if nothing is there.
 */
export function deleteNextToComma(
  raw: string,
  caret: number,
  forward: boolean,
): { plain: string; digitsBefore: number } | null {
  const index = forward ? caret : caret - 1;
  const digit = raw[index];
  if (digit === undefined || !/\d/.test(digit)) return null;
  const without = raw.slice(0, index) + raw.slice(index + 1);
  return {
    plain: without.replace(/,/g, ""),
    digitsBefore: without.slice(0, index).replace(/,/g, "").length,
  };
}

/** A percent for display without trailing zeros: 4 gives "4%", 3.8807 gives "3.8807%". Rounds to maxDigits. */
export function percent(value: number, maxDigits = 4): string {
  // Intl rounds the original value, so 1.005 at 2 digits is 1.01 (toFixed would give 1). A tiny negative shows as 0, not -0.
  const text = new Intl.NumberFormat("en-US", { maximumFractionDigits: maxDigits }).format(value);
  return `${/[1-9]/.test(text) ? text : "0"}%`;
}

const SYMBOLS: Record<string, string> = { USD: "$", EUR: "€", GBP: "£", JPY: "¥" };

/** The symbol shown before an amount, such as "$" for USD. Unknown codes show the code, so nothing is hidden. */
export function currencySymbol(currency: string): string {
  return SYMBOLS[currency] ?? currency;
}

/** Whether the currency has a smaller unit that is shown (cents). JPY does not. */
export function hasCents(currency: string): boolean {
  return currency !== "JPY";
}

/**
 * Money for display. Whole units, except that a USD or EUR or GBP amount under one unit shows cents, so a real
 * $0.21 is not shown as $0. JPY never shows decimals. Rounds first, so a tiny negative such as -2.8e-10 shows as
 * $0, not -$0.
 */
export function money(value: number, currency = "USD"): string {
  // Work on the size and put the sign back, so 1.5 and -1.5 round the same way. Intl does the rounding itself,
  // because multiplying by 100 misses half-cent cases such as 0.145.
  const size = Math.abs(value);
  const cents = Math.round(size * 100);
  const digits = hasCents(currency) && cents > 0 && cents < 100 ? 2 : 0;
  const text = size.toLocaleString("en-US", { minimumFractionDigits: digits, maximumFractionDigits: digits });
  return `${value < 0 && /[1-9]/.test(text) ? "-" : ""}${currencySymbol(currency)}${text}`;
}
