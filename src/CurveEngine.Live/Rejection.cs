namespace CurveEngine.Live;

/// <summary>Why a batch of quotes was not adopted, and the quotes in it.</summary>
public sealed record Rejection(CurveError Error, IReadOnlyList<SwapQuote> Batch);
