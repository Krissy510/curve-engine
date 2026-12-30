using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CurveEngine.Demo;

/// <summary>
/// Times value and risk by quote for a whole portfolio: building the curves again for every swap,
/// against building them once. All quotes and swaps are synthetic.
/// </summary>
public static class PortfolioLoad
{
    public const int Seed = 42;

    /// <summary>A target I chose for a full portfolio run. It is not a real requirement.</summary>
    public const double LimitSeconds = 1;

    // Totals are added up per chunk and then in chunk order, so any thread count gives the same bits.
    private const int ChunkSize = 32;

    private static readonly int[] Sizes = [1_000, 10_000, 100_000];

    /// <summary>A smaller portfolio is the start of a bigger one with the same seed.</summary>
    public static Swap[] Generate(int count, int maxYears, int seed = Seed)
    {
        var random = new Random(seed);
        var swaps = new Swap[count];
        for (var i = 0; i < count; i++)
        {
            var years = random.Next(1, maxYears + 1);
            var fixedRate = 0.03 + 0.02 * random.NextDouble();
            var size = Math.Round(1_000_000 * Math.Pow(100, random.NextDouble()));
            swaps[i] = new Swap(years, fixedRate, random.Next(2) == 0 ? size : -size);
        }
        return swaps;
    }

    /// <summary>The total value, then the total change for each quote in year order.</summary>
    public static double[] Rebuild(IReadOnlyList<SwapQuote> quotes, Swap[] swaps, int degree) =>
        Total(swaps.Length, quotes.Count + 1, degree, (i, total) =>
        {
            var result = swaps[i].ValueOnQuotes(quotes);
            if (result.Value is null || result.Risks is null)
                throw new InvalidOperationException("The load test swap failed.");

            total[0] += result.Value.Value;
            for (var q = 0; q < result.Risks.Count; q++)
                total[q + 1] += result.Risks[q].ValueChange;
        });

    /// <summary>The curve from the quotes, then one curve for each quote moved up 1 basis point.</summary>
    public static Curve[] BuildCurves(IReadOnlyList<SwapQuote> quotes)
    {
        var sorted = quotes.OrderBy(quote => quote.Years).ToArray();
        var curves = new Curve[sorted.Length + 1];
        curves[0] = Build(sorted);
        for (var i = 0; i < sorted.Length; i++)
        {
            var bumped = sorted.ToArray();
            bumped[i] = sorted[i] with { Rate = sorted[i].Rate + Swap.BasisPoint };
            curves[i + 1] = Build(bumped);
        }
        return curves;
    }

    /// <summary>The same totals as <see cref="Rebuild"/>, on curves that are already built.</summary>
    public static double[] Reuse(Curve[] curves, Swap[] swaps, int degree) =>
        Total(swaps.Length, curves.Length, degree, (i, total) =>
        {
            var value = ValueOn(swaps[i], curves[0]);
            total[0] += value;
            for (var c = 1; c < curves.Length; c++)
                total[c] += ValueOn(swaps[i], curves[c]) - value;
        });

    public static void Run(TextWriter output, int? degree = null, TimeSpan? minimumWarmUp = null,
        IReadOnlyList<int>? sizes = null, int? repeats = null)
    {
        var culture = CultureInfo.InvariantCulture;
        var threads = degree ?? Environment.ProcessorCount;
        var warmUp = minimumWarmUp ?? DvBenchmark.MinimumWarmUp;

        output.WriteLine("Portfolio load test: value and risk by quote. All quotes and swaps are synthetic.");
        output.WriteLine(string.Create(culture,
            $"Machine: {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} cores"));
        output.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}. Parallel degree: {threads}. Seed: {Seed}.");
        output.WriteLine("Each figure is the middle of the timed runs, with the range in brackets.");
#if DEBUG
        output.WriteLine("WARNING: this is a Debug build. Run with -c Release for numbers you can quote.");
#endif

        var books = new[]
        {
            ("5 quotes, swaps of 1 to 10 years", DvSweep.SmallQuotes, 10),
            ("51 quotes, swaps of 1 to 10 years", DvSweep.LargeQuotes, 10),
            ("51 quotes, swaps of 1 to 51 years", DvSweep.LargeQuotes, 51),
        };

        foreach (var (name, quotes, maxYears) in books)
        {
            output.WriteLine();
            output.WriteLine(name);

            Curve[] curves = [];
            var build = DvBenchmark.Measure(() => { curves = BuildCurves(quotes); return []; }, 1, 101, warmUp);
            output.WriteLine(string.Create(culture,
                $"  Build the {curves.Length} curves once: {build.MedianMicroseconds / 1000:0.000} ms"));

            foreach (var size in sizes ?? Sizes)
            {
                var swaps = Generate(size, maxYears);
                var runs = repeats ?? (size >= 100_000 ? 5 : 11);
                var expected = Rebuild(quotes, swaps, 1);

                foreach (var (mode, work) in new (string, Func<double[]>)[]
                {
                    ("rebuild, 1 thread", () => Rebuild(quotes, swaps, 1)),
                    ("rebuild, parallel", () => Rebuild(quotes, swaps, threads)),
                    ("reuse,   1 thread", () => Reuse(curves, swaps, 1)),
                    ("reuse,   parallel", () => Reuse(curves, swaps, threads)),
                })
                {
                    double[] last = [];
                    var timing = DvBenchmark.Measure(() => last = work(), 1, runs, warmUp);
                    if (!last.SequenceEqual(expected))
                        throw new InvalidOperationException($"{mode} gave different totals for {size} swaps.");

                    var ms = timing.MedianMicroseconds / 1000;
                    var note = mode.StartsWith("reuse", StringComparison.Ordinal)
                        ? "valuing only, curves already built"
                        : string.Create(culture, $"about {size * LimitSeconds * 1000 / ms:#,0} swaps in {LimitSeconds:0} s");
                    output.WriteLine(string.Create(culture,
                        $"  {size,7:#,0} swaps  {mode}  {ms,10:#,0.00} ms ({timing.Samples[0] / 1000:#,0.00} to {timing.Samples[^1] / 1000:#,0.00})  {timing.AllocatedBytesPerRun / 1_000_000,9:#,0.0} MB allocated  {note}"));
                }
            }
        }

        output.WriteLine();
        output.WriteLine("All four modes gave the same totals. The swaps in 1 s are scaled in a straight line from each rebuild row, not measured.");
        output.WriteLine("Swaps are whole years, so they could be grouped by year. This test values them one by one.");
    }

    private static double[] Total(int count, int width, int degree, Action<int, double[]> add)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(degree, 1);
        var chunks = new double[(count + ChunkSize - 1) / ChunkSize][];
        void Chunk(int c)
        {
            var total = new double[width];
            var end = Math.Min(count, (c + 1) * ChunkSize);
            for (var i = c * ChunkSize; i < end; i++)
                add(i, total);
            chunks[c] = total;
        }

        if (degree == 1)
            for (var c = 0; c < chunks.Length; c++)
                Chunk(c);
        else
            Parallel.For(0, chunks.Length, new ParallelOptions { MaxDegreeOfParallelism = degree }, Chunk);

        var sum = new double[width];
        foreach (var chunk in chunks)
            for (var i = 0; i < width; i++)
                sum[i] += chunk[i];
        return sum;
    }

    private static Curve Build(IReadOnlyList<SwapQuote> quotes) =>
        Curve.Build(quotes).Curve ?? throw new InvalidOperationException("The load test curve failed to build.");

    private static double ValueOn(Swap swap, Curve curve) =>
        swap.Value(curve).Value ?? throw new InvalidOperationException("The load test swap failed.");
}
