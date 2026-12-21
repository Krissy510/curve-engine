using System.Text.Json;

namespace CurveEngine.Export;

/// <summary>
/// Builds the data for the Python chart: the curve, the risk by quote, and the swap value
/// as one quote moves. It reads no files and starts no threads. Program.cs writes the file.
/// </summary>
public static class ChartExporter
{
    // The same synthetic quotes and swap as the console demo.
    public static readonly IReadOnlyList<SwapQuote> DemoQuotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];
    public static readonly Swap DemoSwap = new(5, 0.039, 10_000_000);

    public const int SweepQuoteYears = 5;

    // In basis points (0.01%), so the rates are exact: 340 is 3.40%.
    public const int SweepFromBasisPoints = 340;
    public const int SweepToBasisPoints = 440;
    public const int SweepStepBasisPoints = 5;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static ChartData Build()
    {
        var gapFill = GapFill.LogLinear;
        var baseResult = DemoSwap.ValueOnQuotes(DemoQuotes, gapFill);
        var curve = baseResult.Curve ?? throw Failed("base quotes", baseResult);

        var curvePoints = Enumerable.Range(1, curve.LastYear)
            .Select(year => new CurvePoint(year, curve.FactorAt(year), curve.FilledYears.Contains(year)))
            .ToList();

        var points = new List<SweepPoint>();
        for (var basisPoints = SweepFromBasisPoints; basisPoints <= SweepToBasisPoints; basisPoints += SweepStepBasisPoints)
        {
            var rate = basisPoints / 10_000.0;
            var moved = DemoQuotes.Select(q => q.Years == SweepQuoteYears ? q with { Rate = rate } : q).ToList();
            var result = DemoSwap.ValueOnQuotes(moved, gapFill, includeRisk: false);
            points.Add(new SweepPoint(rate, result.Value ?? throw Failed($"a {SweepQuoteYears}-year rate of {rate}", result)));
        }

        return new ChartData(
            SchemaVersion: 1,
            Synthetic: true,
            Note: "All quotes are synthetic (made up). This is not market data.",
            GapFill: gapFill.ToString(),
            Swap: new SwapTerms(DemoSwap.Years, DemoSwap.FixedRate, DemoSwap.Amount),
            Quotes: DemoQuotes,
            Curve: curvePoints,
            // Rounded to a millionth of a dollar, so float noise such as -2.8e-10 shows as 0.
            RiskByQuote: (baseResult.Risks ?? throw Failed("base quotes", baseResult))
                .Select(r => r with { ValueChange = Math.Round(r.ValueChange, 6) + 0.0 }).ToList(),
            Sweep: new Sweep(SweepQuoteYears, points));
    }

    public static string ToJson(ChartData data) => JsonSerializer.Serialize(data, Options);

    private static InvalidOperationException Failed(string what, ValueOnQuotesResult result) =>
        new($"Could not value the swap on {what}: {result.CurveError?.Message ?? result.SwapError?.Message}");
}
