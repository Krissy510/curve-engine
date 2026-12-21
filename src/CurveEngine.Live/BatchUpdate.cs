namespace CurveEngine.Live;

/// <summary>Apply always sets exactly one of these.</summary>
internal sealed record BatchResult(CurveSnapshot? Snapshot, Rejection? Rejection);

/// <summary>The rules for turning a batch of new quotes into the next snapshot. No threads.</summary>
internal static class BatchUpdate
{
    /// <summary>Puts the batch over the current quotes. The latest quote for a year wins. Result is in year order.</summary>
    public static IReadOnlyList<SwapQuote> Merge(IReadOnlyList<SwapQuote> current, IReadOnlyList<SwapQuote> batch)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(batch);

        var latestByYear = new Dictionary<int, SwapQuote>();
        foreach (var quote in current.Concat(batch))
        {
            ArgumentNullException.ThrowIfNull(quote);
            latestByYear[quote.Years] = quote;
        }

        return [.. latestByYear.Values.OrderBy(quote => quote.Years)];
    }

    /// <summary>
    /// Merges the batch and builds the curve once. If the build works, the result is the next snapshot.
    /// If not, the whole batch is rejected and nothing is kept from it.
    /// </summary>
    public static BatchResult Apply(CurveSnapshot current, IReadOnlyList<SwapQuote> batch, GapFill gapFill)
    {
        ArgumentNullException.ThrowIfNull(current);

        var merged = Merge(current.Quotes, batch);
        var result = Curve.Build(merged, gapFill);

        return result.Curve is null
            ? new BatchResult(null, new Rejection(result.Error!, Array.AsReadOnly([.. batch])))
            : new BatchResult(new CurveSnapshot(result.Curve, merged, checked(current.Version + 1)), null);
    }
}
