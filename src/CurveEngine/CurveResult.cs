namespace CurveEngine;

/// <summary>Build always sets exactly one of these.</summary>
public record CurveResult(Curve? Curve, CurveError? Error);
