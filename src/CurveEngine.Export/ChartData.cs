namespace CurveEngine.Export;

// The shape of the JSON file. Property names become camelCase in the file.
public sealed record ChartData(
    int SchemaVersion,
    bool Synthetic,
    string Note,
    string GapFill,
    SwapTerms Swap,
    IReadOnlyList<SwapQuote> Quotes,
    IReadOnlyList<CurvePoint> Curve,
    IReadOnlyList<QuoteRisk> RiskByQuote,
    Sweep Sweep);

public sealed record SwapTerms(int Years, double FixedRate, double Amount);

public sealed record CurvePoint(int Year, double Factor, bool Filled);

/// <summary>The swap value when the quote for <see cref="QuoteYears"/> years is moved, other quotes unchanged.</summary>
public sealed record Sweep(int QuoteYears, IReadOnlyList<SweepPoint> Points);

public sealed record SweepPoint(double Rate, double Value);
