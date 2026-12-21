namespace CurveEngine;

/// <summary>RiskByQuote always sets exactly one of these.</summary>
public record RiskResult(IReadOnlyList<QuoteRisk>? Risks, SwapError? Error);
