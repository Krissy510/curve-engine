namespace CurveEngine.Live;

/// <summary>
/// What a reader sees of one currency. The snapshot and the fault are two reads, not one atomic read,
/// so a fault can appear just after the snapshot was taken. A null Fault with IsStopped true means a normal stop.
/// </summary>
public sealed record CurveStatus(CurveSnapshot Snapshot, Exception? Fault, bool IsStopped);
