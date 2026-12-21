namespace CurveEngine.Demo;

/// <summary>
/// The bump-and-reprice work behind <c>Swap.RiskByQuote</c>, once on one thread and once with bounded parallelism.
/// Each bump builds its own curve and writes only its own slot, so nothing is shared and the results match exactly.
/// All quotes are synthetic.
/// </summary>
public static class DvSweep
{
    public static readonly Swap BenchSwap = new(5, 0.039, 10_000_000);

    /// <summary>5 quotes. A rebuild takes microseconds, so thread cost may be bigger than the work.</summary>
    public static readonly SwapQuote[] SmallQuotes =
        [new(1, 0.040), new(2, 0.039), new(3, 0.0385), new(5, 0.039), new(10, 0.041)];

    /// <summary>51 quotes, the most the curve allows (Curve.MaxYear is private): one for every year from 1 to 51.</summary>
    public static readonly SwapQuote[] LargeQuotes =
        Enumerable.Range(1, 51)
            .Select(year => new SwapQuote(year, 0.035 + 0.01 * (1 - Math.Exp(-year / 10.0))))
            .ToArray();

    /// <summary>One bump per quote, in year order, on the calling thread.</summary>
    public static double[] Single(IReadOnlyList<SwapQuote> quotes, Swap swap)
    {
        var (sorted, baseline) = Prepare(quotes, swap);
        var changes = new double[sorted.Length];
        for (var i = 0; i < sorted.Length; i++)
            changes[i] = ChangeFor(sorted, i, swap, baseline);
        return changes;
    }

    /// <summary>The same work with at most <paramref name="degree"/> threads. Slot i holds the change for quote i.</summary>
    public static double[] Parallel(IReadOnlyList<SwapQuote> quotes, Swap swap, int degree)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(degree, 1);
        var (sorted, baseline) = Prepare(quotes, swap);
        var changes = new double[sorted.Length];
        System.Threading.Tasks.Parallel.For(
            0, sorted.Length,
            new ParallelOptions { MaxDegreeOfParallelism = degree },
            i => changes[i] = ChangeFor(sorted, i, swap, baseline));
        return changes;
    }

    // The inputs are fixed and valid, so a failed build is a bug in this file, not bad data.
    private static (SwapQuote[] Sorted, double Baseline) Prepare(IReadOnlyList<SwapQuote> quotes, Swap swap)
    {
        var sorted = quotes.OrderBy(quote => quote.Years).ToArray();
        return (sorted, ValueOn(sorted, swap));
    }

    private static double ChangeFor(SwapQuote[] sorted, int index, Swap swap, double baseline)
    {
        var bumped = sorted.ToArray();
        bumped[index] = sorted[index] with { Rate = sorted[index].Rate + Swap.BasisPoint };
        return ValueOn(bumped, swap) - baseline;
    }

    private static double ValueOn(IReadOnlyList<SwapQuote> quotes, Swap swap)
    {
        var built = Curve.Build(quotes);
        if (built.Curve is null)
            throw new InvalidOperationException($"The benchmark curve failed to build: {built.Error!.Message}");
        var value = swap.Value(built.Curve);
        return value.Value ?? throw new InvalidOperationException($"The benchmark swap failed: {value.Error!.Message}");
    }
}
