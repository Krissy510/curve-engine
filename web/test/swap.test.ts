import { describe, expect, it } from "vitest";
import type { CurvePoint } from "../src/api";
import { money } from "../src/format";
import { annuity, parRate, verdict } from "../src/swap";

// The worked example in docs/curve-maths.md: quotes 4%, 3.9%, 3.85%, (blank), 3.9% give a 5Y par rate of 3.9%.
const curve: CurvePoint[] = [
  [1, 0.961538],
  [2, 0.926372],
  [3, 0.892937],
  [4, 0.858738],
  [5, 0.825848],
].map(([year, discountFactor]) => ({
  year: year!,
  discountFactor: discountFactor!,
  zeroRate: 0,
  quoted: true,
}));

describe("parRate", () => {
  it("matches the worked example, so it equals the quoted 5Y rate", () => {
    expect(parRate(curve, 5)).toBeCloseTo(0.039, 5);
  });

  it("uses only the years up to the swap, even if the curve is longer", () => {
    expect(parRate(curve, 2)).toBeCloseTo((1 - 0.926372) / (0.961538 + 0.926372), 10);
  });

  it("is null when the curve is shorter than the swap or has a gap", () => {
    expect(parRate(curve.slice(0, 3), 5)).toBeNull();
    expect(
      parRate(
        curve.filter((p) => p.year !== 2),
        5,
      ),
    ).toBeNull();
  });
});

describe("annuity", () => {
  it("adds the discount factors for years 1 to n", () => {
    expect(annuity(curve, 3)).toBeCloseTo(0.961538 + 0.926372 + 0.892937, 10);
  });

  it("is null when the curve is shorter than the swap or has a gap", () => {
    expect(annuity(curve.slice(0, 3), 5)).toBeNull();
    expect(
      annuity(
        curve.filter((p) => p.year !== 2),
        5,
      ),
    ).toBeNull();
  });

  it("is null when a year is repeated and another is missing", () => {
    const repeated = [curve[0]!, curve[0]!, curve[2]!];
    expect(annuity(repeated, 3)).toBeNull();
    expect(parRate(repeated, 3)).toBeNull();
  });

  it("is null when a year is not a whole number", () => {
    const fractional = [curve[0]!, { ...curve[1]!, year: 1.5 }, curve[2]!];
    expect(annuity(fractional, 3)).toBeNull();
    expect(parRate(fractional, 3)).toBeNull();
  });

  it("explains the value: notional x (par - fixed) x annuity equals notional x (1 - DF_n - fixed x annuity)", () => {
    const notional = 12000;
    const fixed = 0.036;
    const sum = annuity(curve, 5)!;
    const direct = notional * (1 - 0.825848 - fixed * sum);
    expect(notional * (parRate(curve, 5)! - fixed) * sum).toBeCloseTo(direct, 8);
  });
});

describe("verdict", () => {
  it.each([
    [133963, "gain"],
    [-0.5, "lose"],
    [0.004, "even"],
    [-0.004, "even"],
    [0, "even"],
    [0.01, "gain"],
    [0.005, "gain"],
    [-0.005, "lose"],
  ])("%s is %s", (value, expected) => {
    expect(verdict(value)).toBe(expected);
  });

  // JPY shows whole yen, so under half a yen is even. A value of 0.3 shows as ¥0 and must not read as a gain.
  it.each([
    [0.3, "even"],
    [-0.3, "even"],
    [0.4, "even"],
    [0.5, "gain"],
    [-0.5, "lose"],
    [133963, "gain"],
    [0, "even"],
  ])("%s yen is %s", (value, expected) => {
    expect(verdict(value, "JPY")).toBe(expected);
  });

  it("agrees with what money() shows, for JPY and USD", () => {
    for (const value of [0.004, 0.3, 0.4, 0.5, 0.99, 1.2]) {
      for (const currency of ["USD", "JPY"]) {
        const shownAsZero = /^-?.0(\.00)?$/.test(money(value, currency));
        expect(verdict(value, currency) === "even").toBe(shownAsZero);
      }
    }
  });
});
