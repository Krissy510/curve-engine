import type { CurvePoint } from "./api";
import { hasCents } from "./format";

/**
 * The annuity: the discount factors for years 1 to `years` added up.
 * Null if the curve is missing one of those years or repeats one. Counting rows is not enough: [1, 1, 3] has three.
 */
export function annuity(curve: CurvePoint[], years: number): number | null {
  const used = curve.filter(
    (point) => Number.isInteger(point.year) && point.year >= 1 && point.year <= years,
  );
  const distinct = new Set(used.map((point) => point.year));
  if (!Number.isInteger(years) || years < 1 || used.length !== years || distinct.size !== years) return null;
  return used.reduce((sum, point) => sum + point.discountFactor, 0);
}

/**
 * The par swap rate for a swap of `years` years, as a fraction: (1 - DF_n) / annuity.
 * It is the fixed rate at which the swap is worth nothing today. Returns null if the curve does not reach `years`.
 */
export function parRate(curve: CurvePoint[], years: number): number | null {
  const sum = annuity(curve, years);
  const last = curve.find((point) => point.year === years);
  return sum === null || sum === 0 || last === undefined ? null : (1 - last.discountFactor) / sum;
}

export type Verdict = "gain" | "lose" | "even";

/**
 * Who gains today. The value is for the fixed payer. Under half a cent either way counts as even, or under half a
 * yen for JPY, so the verdict agrees with the amount shown (money() shows ¥0 below half a yen).
 */
export function verdict(value: number, currency = "USD"): Verdict {
  // Round the size, so -0.005 and 0.005 agree with the amount shown (-$0.01 and $0.01).
  const smallest = Math.round(Math.abs(value) * (hasCents(currency) ? 100 : 1));
  return smallest === 0 ? "even" : value > 0 ? "gain" : "lose";
}
