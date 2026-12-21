namespace CurveEngine.Live;

/// <summary>
/// What happened to a quote. The snapshot is set if its batch was adopted, and the rejection if it was not.
/// Every quote in a batch gets the same result.
/// </summary>
public sealed record PublishResult(CurveSnapshot? Snapshot, Rejection? Rejection);
