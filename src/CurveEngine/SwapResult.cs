namespace CurveEngine;

/// <summary>Value always sets exactly one of these.</summary>
public record SwapResult(double? Value, SwapError? Error);
