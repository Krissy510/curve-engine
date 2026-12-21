namespace CurveEngine.Live;

/// <summary>Restore always sets exactly one of these.</summary>
public sealed record RestoreResult(LiveCurve? Live, RestoreError? Error);
