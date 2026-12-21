namespace CurveEngine.Live;

/// <summary>
/// One curve, the quotes it was built from and a version number. Never changes once made,
/// so a reader that holds one always sees a whole, matching set.
/// </summary>
public sealed record CurveSnapshot
{
    public CurveSnapshot(Curve curve, IReadOnlyList<SwapQuote> quotes, int version)
    {
        ArgumentNullException.ThrowIfNull(curve);
        ArgumentNullException.ThrowIfNull(quotes);

        Curve = curve;
        Quotes = Array.AsReadOnly([.. quotes]);
        Version = version;
    }

    public Curve Curve { get; }

    /// <summary>A read-only copy, in year order if it came from a build.</summary>
    public IReadOnlyList<SwapQuote> Quotes { get; }

    /// <summary>Starts at 1 and goes up by 1 for each published build. A restored curve starts at its saved version.</summary>
    public int Version { get; }
}
