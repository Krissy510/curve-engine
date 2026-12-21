namespace CurveEngine.Tests;

/// <summary>
/// Made-up quote sets for years 1, 2, 3, 5, 7 and 10. All quotes are synthetic, not market data.
/// </summary>
public static class SampleQuotes
{
    private static readonly int[] QuotedYears = [1, 2, 3, 5, 7, 10];

    public static IReadOnlyList<SwapQuote> Eur { get; } = Make(2.00, 2.05, 2.15, 2.35, 2.50, 2.65);

    // A small dip on purpose: the rate falls 5 basis points at 2 and 3 years, then rises.
    public static IReadOnlyList<SwapQuote> Gbp { get; } = Make(3.75, 3.70, 3.70, 3.75, 3.85, 4.00);

    public static IReadOnlyList<SwapQuote> Jpy { get; } = Make(0.60, 0.70, 0.80, 1.00, 1.15, 1.35);

    public static IReadOnlyList<SwapQuote> Negative { get; } = Make(-0.50, -0.45, -0.40, -0.30, -0.20, -0.10);

    private static IReadOnlyList<SwapQuote> Make(params double[] percents) =>
        Array.AsReadOnly(QuotedYears.Zip(percents, (years, percent) => new SwapQuote(years, percent / 100)).ToArray());
}
