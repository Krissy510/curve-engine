import { describe, expect, it } from "vitest";
import { currencySymbol, deleteNextToComma, money, percent, withCommas } from "../src/format";

describe("withCommas", () => {
  it.each([
    ["10000000", "10,000,000"],
    ["999", "999"],
    ["1000", "1,000"],
    ["-1234567.891", "-1,234,567.891"],
    ["1234.", "1,234."],
    [".5", ".5"],
    ["", ""],
    ["-", "-"],
    ["12abc", "12abc"],
  ])("shows %s as %s", (text, expected) => {
    expect(withCommas(text)).toBe(expected);
  });
});

describe("percent", () => {
  it.each([
    [4, 4, "4%"],
    [4.0, 4, "4%"],
    [3.8807, 4, "3.8807%"],
    [3.88070001, 4, "3.8807%"],
    [3.9, 4, "3.9%"],
    [3.8, 2, "3.8%"],
    [3.876, 2, "3.88%"],
    [-0.00001, 4, "0%"],
    [-1.25, 4, "-1.25%"],
    [0, 4, "0%"],
    [3.88075, 4, "3.8808%"],
    [1.005, 2, "1.01%"],
    [-3.88075, 4, "-3.8808%"],
    [-1.005, 2, "-1.01%"],
  ])("shows %s (max %s digits) as %s", (value, digits, text) => {
    expect(percent(value, digits)).toBe(text);
  });
});

describe("money", () => {
  it.each([
    [0, "$0"],
    [-2.8e-10, "$0"],
    [-0.004, "$0"],
    [0.004, "$0"],
    [0.005, "$0.01"],
    [0.21, "$0.21"],
    [-0.5, "-$0.50"],
    [1.5, "$2"],
    [-1.5, "-$2"],
    [0.145, "$0.15"],
    [0.575, "$0.58"],
    [-0.145, "-$0.15"],
    [0.996, "$1"],
    [1, "$1"],
    [-1234.4, "-$1,234"],
    [133963.3, "$133,963"],
    [-10000000, "-$10,000,000"],
    [1e9, "$1,000,000,000"],
  ])("shows %s as %s", (value, text) => {
    expect(money(value)).toBe(text);
  });
});

describe("deleteNextToComma", () => {
  it("Delete just before a comma removes the digit after it", () => {
    // "10|,000,000": the browser removed the comma, leaving "10000,000" with the caret at 2.
    expect(deleteNextToComma("10000,000", 2, true)).toEqual({ plain: "1000000", digitsBefore: 2 });
  });

  it("Backspace just after a comma removes the digit before it", () => {
    // "10,|000,000": the browser removed the comma, leaving "10000,000" with the caret at 2.
    expect(deleteNextToComma("10000,000", 2, false)).toEqual({ plain: "1000000", digitsBefore: 1 });
  });

  it("does nothing at the ends of the text", () => {
    expect(deleteNextToComma("1000", 0, false)).toBeNull();
    expect(deleteNextToComma("1000", 4, true)).toBeNull();
  });
});

describe("money in other currencies", () => {
  it.each([
    [133963.3, "EUR", "€133,963"],
    [-1234.4, "GBP", "-£1,234"],
    [0.21, "EUR", "€0.21"],
    [10000000, "JPY", "¥10,000,000"],
    [-1234.4, "JPY", "-¥1,234"],
    [0.21, "JPY", "¥0"],
    [-0.004, "JPY", "¥0"],
    [5, "XYZ", "XYZ5"],
  ])("shows %s in %s as %s", (value, currency, text) => {
    expect(money(value, currency)).toBe(text);
  });
});

describe("currencySymbol", () => {
  it("gives the symbol for each currency, and the code for an unknown one", () => {
    expect(["USD", "EUR", "GBP", "JPY", "XYZ"].map(currencySymbol)).toEqual(["$", "€", "£", "¥", "XYZ"]);
  });
});
