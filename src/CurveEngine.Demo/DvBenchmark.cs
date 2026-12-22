using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CurveEngine.Demo;

/// <summary>
/// Times the bump-and-reprice sweep on one thread and with <c>Parallel.For</c>, on a 5-quote and a 51-quote curve.
/// It reports what it measured on this machine. Two sizes cannot find a crossover, only say which side wins at each.
/// All quotes are synthetic.
/// </summary>
public static class DvBenchmark
{
    public const int DefaultWarmUps = 300;

    /// <summary>
    /// The JIT first compiles quickly, then recompiles hot code later, and that can take seconds, not milliseconds.
    /// A warm-up that is only a count of runs can end before that, so it also lasts at least this long.
    /// On one Windows machine, 0.5 s left the 5-quote sweep at about twice its settled time and 3 s did not.
    /// </summary>
    public static readonly TimeSpan MinimumWarmUp = TimeSpan.FromSeconds(5);
    public const int DefaultRepeats = 1000;

    /// <summary>One round. <c>Samples</c> are every timed run, sorted, so rounds can be pooled.</summary>
    public sealed record Timing(
        double MedianMicroseconds, double P5Microseconds, double P95Microseconds, double AllocatedBytesPerRun, IReadOnlyList<double> Samples);

    /// <summary>Nearest-rank percentile of already sorted values. The percent is from 0 to 100.</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double percent)
    {
        ArgumentOutOfRangeException.ThrowIfZero(sorted.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(percent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);
        var rank = (int)Math.Ceiling(percent / 100 * sorted.Count);
        return sorted[Math.Max(rank, 1) - 1];
    }

    /// <summary>Runs the work to warm up the JIT (at least <paramref name="warmUps"/> runs and <paramref name="minimumWarmUp"/>), then times each run on its own.</summary>
    public static Timing Measure(Func<double[]> work, int warmUps, int repeats, TimeSpan? minimumWarmUp = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentOutOfRangeException.ThrowIfNegative(warmUps);
        ArgumentOutOfRangeException.ThrowIfLessThan(repeats, 1);

        var warmUpStart = Stopwatch.GetTimestamp();
        var warmUpTime = minimumWarmUp ?? MinimumWarmUp;
        for (var i = 0; i < warmUps || Stopwatch.GetElapsedTime(warmUpStart) < warmUpTime; i++)
            work();

        // The timing buffer is allocated before the baseline, so only the work is counted.
        // The whole-process counter, because the per-thread one misses the worker threads.
        var micros = new double[repeats];
        GC.Collect();
        var allocatedBefore = GC.GetTotalAllocatedBytes(true);
        for (var i = 0; i < repeats; i++)
        {
            var start = Stopwatch.GetTimestamp();
            work();
            micros[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }
        var allocated = GC.GetTotalAllocatedBytes(true) - allocatedBefore;

        Array.Sort(micros);
        return new Timing(Percentile(micros, 50), Percentile(micros, 5), Percentile(micros, 95), (double)allocated / repeats, micros);
    }

    public const int DefaultRounds = 5;

    public static void Run(TextWriter output, int warmUps = DefaultWarmUps, int repeats = DefaultRepeats, int? degree = null,
        TimeSpan? minimumWarmUp = null, int rounds = DefaultRounds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        var cores = degree ?? Environment.ProcessorCount;
        var culture = CultureInfo.InvariantCulture;

        output.WriteLine("Bump-and-reprice (DV01): one thread against Parallel.For. All quotes are synthetic.");
        output.WriteLine(string.Create(culture,
            $"Machine: {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} cores"));
        output.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}. Parallel degree: {cores}.");
        output.WriteLine(string.Create(culture,
            $"Warm-up first: at least {warmUps} runs and {(minimumWarmUp ?? MinimumWarmUp).TotalMilliseconds:0} ms. Then {rounds} rounds of {repeats} timed runs. Times are per sweep (one bump per quote)."));
        output.WriteLine("The thread pool is already busy from the warm-up. A first call with idle threads would cost more.");
#if DEBUG
        output.WriteLine("WARNING: this is a Debug build. Run with -c Release for numbers you can quote.");
#endif
        output.WriteLine();
        output.WriteLine("Quotes  Mode          Middle round median us  Round medians us (min-max)  5th pct us  95th pct us (all rounds pooled)  Allocated bytes/run");

        foreach (var (name, quotes) in new[] { ("5", DvSweep.SmallQuotes), ("51", DvSweep.LargeQuotes) })
        {
            var single = MeasureRounds(() => DvSweep.Single(quotes, DvSweep.BenchSwap), warmUps, repeats, minimumWarmUp, rounds);
            var parallel = MeasureRounds(() => DvSweep.Parallel(quotes, DvSweep.BenchSwap, cores), warmUps, repeats, minimumWarmUp, rounds);
            PrintRow(output, culture, name, "single", single);
            PrintRow(output, culture, name, "parallel", parallel);
            var ratio = Middle(single.Select(t => t.MedianMicroseconds)) / Middle(parallel.Select(t => t.MedianMicroseconds));
            output.WriteLine(string.Create(culture,
                $"        Result: {Winner(single, parallel)} (middle round: {ratio:0.00}x single/parallel)"));
        }

        output.WriteLine();
        output.WriteLine("One machine, one run of this program. Not a speed claim for other machines or more cores.");
        WiderBenchmark.Run(output, warmUps, repeats, rounds, minimumWarmUp);
    }

    /// <summary>Warms up once, then times several rounds so the run-to-run spread can be seen.</summary>
    public static IReadOnlyList<Timing> MeasureRounds(Func<double[]> work, int warmUps, int repeats, TimeSpan? minimumWarmUp, int rounds)
    {
        var timings = new List<Timing>();
        for (var round = 0; round < rounds; round++)
            timings.Add(round == 0
                ? Measure(work, warmUps, repeats, minimumWarmUp)
                : Measure(work, 0, repeats, TimeSpan.Zero));
        return timings;
    }

    /// <summary>
    /// One side wins only if its slowest round median beats the other side's fastest round median.
    /// If the ranges overlap, the two cannot be told apart from these rounds.
    /// </summary>
    public static string Winner(IReadOnlyList<Timing> single, IReadOnlyList<Timing> parallel)
    {
        var singleMedians = single.Select(t => t.MedianMicroseconds).ToArray();
        var parallelMedians = parallel.Select(t => t.MedianMicroseconds).ToArray();
        if (parallelMedians.Max() < singleMedians.Min())
            return "parallel";
        if (singleMedians.Max() < parallelMedians.Min())
            return "single";
        return "not separable (the round ranges overlap)";
    }

    /// <summary>A percentile over every timed run of every round, so one slow round shows.</summary>
    public static double PooledPercentile(IReadOnlyList<Timing> rounds, double percent) =>
        Percentile(rounds.SelectMany(t => t.Samples).Order().ToArray(), percent);

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static void PrintRow(TextWriter output, CultureInfo culture, string size, string mode, IReadOnlyList<Timing> rounds)
    {
        var medians = rounds.Select(t => t.MedianMicroseconds).ToArray();
        output.WriteLine(string.Create(culture,
            $"{size,-7} {mode,-12} {Middle(medians),22:0.0} {medians.Min(),14:0.0} - {medians.Max(),-12:0.0} {PooledPercentile(rounds, 5),10:0.0} {PooledPercentile(rounds, 95),12:0.0} {Middle(rounds.Select(t => t.AllocatedBytesPerRun)),20:0}"));
    }
}
