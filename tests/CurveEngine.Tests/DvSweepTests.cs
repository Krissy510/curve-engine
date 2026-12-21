using CurveEngine.Demo;

namespace CurveEngine.Tests;

/// <summary>The bump-and-reprice sweep and its benchmark. All quotes are synthetic.</summary>
public class DvSweepTests
{
    private static readonly object[] Sizes =
    [
        new object[] { DvSweep.SmallQuotes },
        new object[] { DvSweep.LargeQuotes },
    ];

    // Compares the raw bits, because 0.0 and -0.0 are equal as numbers but not as bits.
    private static long[] Bits(IEnumerable<double> values) => values.Select(BitConverter.DoubleToInt64Bits).ToArray();

    [TestCaseSource(nameof(Sizes))]
    public void Single_gives_the_same_numbers_as_RiskByQuote(SwapQuote[] quotes)
    {
        var expected = DvSweep.BenchSwap.RiskByQuote(quotes).Risks!.Select(risk => risk.ValueChange).ToArray();

        Assert.That(Bits(DvSweep.Single(quotes, DvSweep.BenchSwap)), Is.EqualTo(Bits(expected)));
    }

    [TestCaseSource(nameof(Sizes))]
    public void Parallel_gives_exactly_the_same_numbers_as_single(SwapQuote[] quotes)
    {
        var single = Bits(DvSweep.Single(quotes, DvSweep.BenchSwap));

        foreach (var degree in new[] { 1, 2, 4, 16 })
            for (var run = 0; run < 20; run++)
                Assert.That(Bits(DvSweep.Parallel(quotes, DvSweep.BenchSwap, degree)), Is.EqualTo(single), $"degree {degree}, run {run}");
    }

    [Test]
    public void Bits_tell_zero_from_negative_zero()
    {
        Assert.That(Bits([0.0]), Is.Not.EqualTo(Bits([-0.0])));
    }

    [Test]
    public void Input_order_does_not_matter()
    {
        var reversed = DvSweep.SmallQuotes.Reverse().ToArray();

        Assert.That(Bits(DvSweep.Parallel(reversed, DvSweep.BenchSwap, 2)), Is.EqualTo(Bits(DvSweep.Single(DvSweep.SmallQuotes, DvSweep.BenchSwap))));
    }

    [Test]
    public void The_two_curves_have_5_and_51_quotes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DvSweep.SmallQuotes, Has.Length.EqualTo(5));
            Assert.That(DvSweep.LargeQuotes, Has.Length.EqualTo(51));
            Assert.That(Curve.Build(DvSweep.LargeQuotes).Error, Is.Null);
        });
    }

    [Test]
    public void Parallel_with_a_degree_below_one_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DvSweep.Parallel(DvSweep.SmallQuotes, DvSweep.BenchSwap, 0));
    }

    [TestCase(50, 3)]
    [TestCase(5, 1)]
    [TestCase(95, 5)]
    [TestCase(100, 5)]
    [TestCase(0, 1)]
    public void Percentile_is_the_nearest_rank(double percent, double expected)
    {
        double[] sorted = [1, 2, 3, 4, 5];

        Assert.That(DvBenchmark.Percentile(sorted, percent), Is.EqualTo(expected));
    }

    [Test]
    public void Percentile_rejects_an_empty_list_and_a_bad_percent()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DvBenchmark.Percentile([], 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => DvBenchmark.Percentile([1.0], 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => DvBenchmark.Percentile([1.0], -1));
    }

    private static DvBenchmark.Timing[] Rounds(params double[] medians) =>
        medians.Select(m => new DvBenchmark.Timing(m, m, m, 0, [m])).ToArray();

    [Test]
    public void Winner_needs_the_round_ranges_not_to_overlap()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DvBenchmark.Winner(Rounds(90, 95), Rounds(35, 50)), Is.EqualTo("parallel"));
            Assert.That(DvBenchmark.Winner(Rounds(35, 50), Rounds(90, 95)), Is.EqualTo("single"));
            Assert.That(DvBenchmark.Winner(Rounds(48, 49), Rounds(27, 53)), Does.StartWith("not separable"));
            Assert.That(DvBenchmark.Winner(Rounds(50), Rounds(50)), Does.StartWith("not separable"));
        });
    }

    [Test]
    public void Pooled_percentiles_show_one_slow_round()
    {
        var fast = new DvBenchmark.Timing(1, 1, 1, 0, Enumerable.Repeat(1.0, 100).ToArray());
        var slow = new DvBenchmark.Timing(1000, 1000, 1000, 0, Enumerable.Repeat(1000.0, 100).ToArray());
        DvBenchmark.Timing[] rounds = [fast, fast, fast, fast, slow];

        Assert.Multiple(() =>
        {
            Assert.That(DvBenchmark.PooledPercentile(rounds, 50), Is.EqualTo(1));
            Assert.That(DvBenchmark.PooledPercentile(rounds, 95), Is.EqualTo(1000), "20% of the runs were slow");
        });
    }

    [Test]
    public void Measure_does_not_count_its_own_timing_buffer_as_allocation()
    {
        // The counter covers the whole process, so another test's background thread can add noise.
        // Noise only adds bytes, so the lowest of a few tries is the honest one.
        var lowest = Enumerable.Range(0, 5)
            .Min(_ => DvBenchmark.Measure(() => [], warmUps: 5, repeats: 10_000, minimumWarmUp: TimeSpan.Zero).AllocatedBytesPerRun);

        Assert.That(lowest, Is.LessThan(8), "an empty array is shared, so the work allocates nothing");
    }

    [Test]
    public void Measure_times_the_work_and_counts_allocations()
    {
        var calls = 0;

        var timing = DvBenchmark.Measure(() => { calls++; return new double[1000]; }, warmUps: 2, repeats: 10, minimumWarmUp: TimeSpan.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(12));
            Assert.That(timing.P5Microseconds, Is.LessThanOrEqualTo(timing.MedianMicroseconds));
            Assert.That(timing.MedianMicroseconds, Is.LessThanOrEqualTo(timing.P95Microseconds));
            Assert.That(timing.AllocatedBytesPerRun, Is.GreaterThanOrEqualTo(8000));
        });
    }

    [Test]
    public void MeasureRounds_warms_up_once_and_times_every_round()
    {
        var calls = 0;

        var rounds = DvBenchmark.MeasureRounds(() => { calls++; return []; }, warmUps: 3, repeats: 4, TimeSpan.Zero, rounds: 5);

        Assert.Multiple(() =>
        {
            Assert.That(rounds, Has.Count.EqualTo(5));
            Assert.That(calls, Is.EqualTo(3 + 5 * 4));
        });
    }

    [Test]
    public void Run_prints_both_sizes_the_machine_and_that_the_quotes_are_synthetic()
    {
        var output = new StringWriter();

        DvBenchmark.Run(output, warmUps: 1, repeats: 3, degree: 2, minimumWarmUp: TimeSpan.Zero, rounds: 2);

        var text = output.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("synthetic"));
            Assert.That(text, Does.Contain("cores"));
            Assert.That(text, Does.Contain(".NET"));
            Assert.That(text.Split("Result:"), Has.Length.EqualTo(3), "one result line per curve size");
        });
    }
}
