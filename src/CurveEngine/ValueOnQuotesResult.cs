namespace CurveEngine;

/// <summary>
/// ValueOnQuotes sets exactly one of: CurveError, SwapError, or Curve and Value together.
/// Risks is set only when risk was asked for.
/// </summary>
public record ValueOnQuotesResult(
    Curve? Curve,
    double? Value,
    IReadOnlyList<QuoteRisk>? Risks,
    CurveError? CurveError,
    SwapError? SwapError);
