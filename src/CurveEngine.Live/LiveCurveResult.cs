namespace CurveEngine.Live;

/// <summary>Start always sets exactly one of these.</summary>
public sealed record LiveCurveResult(LiveCurve? Live, CurveError? Error);
