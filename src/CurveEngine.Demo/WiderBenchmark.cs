using System.Diagnostics;
using System.Globalization;
using CurveEngine.Live;

namespace CurveEngine.Demo;

/// <summary>
/// Times the live path: quote to new snapshot, reads per second while a writer is busy, building a what-if curve,
/// and the quotes per second one worker sustains. Then states the headroom against a synthetic load.
/// All quotes are synthetic.
/// </summary>
public static class WiderBenchmark
{
    /// <summary>
    /// The synthetic load. It is a round number I chose to compare against, for all four currencies together.
    /// It is not measured from any feed. One worker per currency means one currency sees at most this, and
    /// the headroom is worked out as if one worker took all of it, which is the harder case.
    /// </summary>
    public const double SyntheticLoadQuotesPerSecond = 1_000;

    private const int Readers = 4;
    private static readonly TimeSpan ReadWindow = TimeSpan.FromSeconds(1);

    public static void Run(TextWriter output, int warmUps, int repeats, int rounds, TimeSpan? minimumWarmUp = null)
    {
        var culture = CultureInfo.InvariantCulture;
        output.WriteLine();
        output.WriteLine("Live path: one currency, one worker. All quotes are synthetic. Each figure is the middle of the rounds, with the range in brackets.");

        var live = Start();
        try
        {
            // Quote to new snapshot: one quote at a time, waiting for the snapshot it produces.
            var tick = 0;
            double[] OneQuote()
            {
                live.PublishAndWait(NextQuote(ref tick)).GetAwaiter().GetResult();
                return [];
            }
            var latency = DvBenchmark.MeasureRounds(OneQuote, warmUps, repeats, minimumWarmUp, rounds);
            var medians = latency.Select(t => t.MedianMicroseconds).ToArray();
            Line(output, culture, "Quote to new snapshot, publish and wait for the ack (median per quote)", medians, "us");

            // The tail, from every timed quote in every round pooled. One quote is in flight at a time, so no queue builds here.
            var pooled = latency.SelectMany(t => t.Samples).Order().ToArray();
            output.WriteLine(string.Create(culture,
                $"Quote to new snapshot, all rounds pooled ({pooled.Length:#,0} quotes): 99th percentile {DvBenchmark.Percentile(pooled, 99):0.0} us, max {pooled[^1]:0.0} us"));

            // Reads per second while a writer keeps the worker busy.
            var reads = Enumerable.Range(0, rounds).Select(_ => ReadsPerSecond(live)).ToArray();
            Line(output, culture, $"Snapshot pointer reads per second ({Readers} readers, writer busy, no work done with the snapshot)", reads, "reads/s");

            // Building a what-if curve (no risk), 5 and 51 quotes.
            foreach (var (name, quotes) in new[] { ("5", DvSweep.SmallQuotes), ("51", DvSweep.LargeQuotes) })
            {
                var swap = DvSweep.BenchSwap;
                var built = DvBenchmark.MeasureRounds(() => WhatIf(swap, quotes), warmUps, repeats, minimumWarmUp, rounds);
                Line(output, culture, $"What-if curve and value, {name} quotes (median)", built.Select(t => t.MedianMicroseconds).ToArray(), "us");
            }

            // One worker takes one quote at a time here. Quotes per second is the quotes completed in a round divided by
            // the time the round took, so slow quotes count. That is one over the mean latency, not one over the median.
            // Quotes queued in a burst are applied in batches (one curve build per batch), which is faster but depends on the quotes, so it is not measured.
            var perSecond = QuotesPerSecond(latency);
            Line(output, culture, "Quotes completed per second, one at a time (quotes divided by round time, no batching)", perSecond, "quotes/s");
            output.WriteLine(string.Create(culture,
                $"Headroom: {Middle(perSecond) / SyntheticLoadQuotesPerSecond:0}x in the middle round, at least {WorstRoundHeadroom(perSecond):0}x in the worst round (rounded down), against a synthetic load of {SyntheticLoadQuotesPerSecond:0} quotes/s (best round {perSecond.Max() / SyntheticLoadQuotesPerSecond:0}x)."));
            output.WriteLine("The load is a round number I chose to compare against. It is not measured from a feed.");
        }
        finally
        {
            live.StopAsync().GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// Quotes completed per second in each round: the quotes in the round divided by the time the round took.
    /// That is one over the mean latency, so a slow quote counts. It is not one over the median.
    /// </summary>
    public static double[] QuotesPerSecond(IReadOnlyList<DvBenchmark.Timing> rounds) =>
        rounds.Select(round => 1_000_000 / round.Samples.Average()).ToArray();

    /// <summary>
    /// The headroom of the slowest round against the synthetic load, rounded down. It is printed as "at least",
    /// so it must never be higher than what was measured.
    /// </summary>
    public static double WorstRoundHeadroom(IReadOnlyList<double> quotesPerSecond) =>
        Math.Floor(quotesPerSecond.Min() / SyntheticLoadQuotesPerSecond);

    private static LiveCurve Start()
    {
        var result = LiveCurve.Start(DvSweep.SmallQuotes);
        return result.Live ?? throw new InvalidOperationException($"The benchmark curve failed to start: {result.Error!.Message}");
    }

    // Alternates the 5-year rate so every quote changes the curve.
    private static SwapQuote NextQuote(ref int tick) => new(5, (++tick & 1) == 0 ? 0.0390 : 0.0391);

    private static double[] WhatIf(Swap swap, IReadOnlyList<SwapQuote> quotes)
    {
        var result = swap.ValueOnQuotes(quotes, includeRisk: false);
        return result.Curve is null ? throw new InvalidOperationException("The what-if benchmark failed.") : [];
    }

    private static double ReadsPerSecond(LiveCurve live)
    {
        using var stop = new CancellationTokenSource();
        var writerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = Task.Run(async () =>
        {
            var tick = 0;
            while (!stop.IsCancellationRequested)
            {
                await live.Publish(NextQuote(ref tick));
                writerStarted.TrySetResult();
            }
        });

        // The clock starts only after the writer has published a quote, so the window is not spent waiting for it to begin.
        writerStarted.Task.GetAwaiter().GetResult();

        var counts = new long[Readers];
        var start = Stopwatch.GetTimestamp();
        var tasks = Enumerable.Range(0, Readers).Select(r => Task.Factory.StartNew(() =>
        {
            long n = 0, sink = 0;
            while (Stopwatch.GetElapsedTime(start) < ReadWindow)
            {
                for (var i = 0; i < 1_000; i++)
                    sink += live.GetSnapshot().Version;
                n += 1_000;
            }
            counts[r] = n;
            GC.KeepAlive(sink);
        }, TaskCreationOptions.LongRunning)).ToArray();
        Task.WaitAll(tasks);
        var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        stop.Cancel();
        writer.GetAwaiter().GetResult();
        return counts.Sum() / seconds;
    }

    private static double Middle(double[] values) => values.Order().ToArray()[values.Length / 2];

    private static void Line(TextWriter output, CultureInfo culture, string label, double[] values, string unit) =>
        output.WriteLine(string.Create(culture, $"{label}: {Middle(values):#,0.0} {unit} ({values.Min():#,0.0} to {values.Max():#,0.0})"));
}
