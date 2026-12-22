using CurveEngine.Demo;

namespace CurveEngine.Tests;

/// <summary>The throughput and headroom maths of the live path bench. All quotes are synthetic.</summary>
public class WiderBenchmarkTests
{
    private static DvBenchmark.Timing Round(params double[] microseconds)
    {
        var sorted = microseconds.Order().ToArray();
        return new DvBenchmark.Timing(DvBenchmark.Percentile(sorted, 50), sorted[0], sorted[^1], 0, sorted);
    }

    [Test]
    public void Quotes_per_second_is_one_over_the_mean_latency_so_a_slow_quote_counts()
    {
        // Nine quotes at 10 us and one at 110 us: the median is 10 us, the mean is 20 us.
        var round = Round(10, 10, 10, 10, 10, 10, 10, 10, 10, 110);

        var perSecond = WiderBenchmark.QuotesPerSecond([round]);

        Assert.Multiple(() =>
        {
            Assert.That(round.MedianMicroseconds, Is.EqualTo(10));
            Assert.That(perSecond, Has.Length.EqualTo(1));
            Assert.That(perSecond[0], Is.EqualTo(50_000).Within(1e-6), "10 quotes in 200 us is 50,000 per second");
            Assert.That(perSecond[0], Is.Not.EqualTo(100_000), "one over the median would say 100,000");
        });
    }

    [Test]
    public void Quotes_per_second_has_one_figure_per_round()
    {
        var perSecond = WiderBenchmark.QuotesPerSecond([Round(10, 10), Round(20, 20), Round(25, 25)]);

        Assert.That(perSecond, Is.EqualTo(new[] { 100_000.0, 50_000.0, 40_000.0 }).Within(1e-6));
    }

    [Test]
    public void Worst_round_headroom_is_rounded_down_so_an_at_least_figure_is_never_too_high()
    {
        // 58,900 quotes per second against a load of 1,000 is 58.9x. Rounding to the nearest would say 59.
        var headroom = WiderBenchmark.WorstRoundHeadroom([62_000, 58_900, 65_000]);

        Assert.That(headroom, Is.EqualTo(58));
    }

    [Test]
    public void Worst_round_headroom_uses_the_slowest_round()
    {
        Assert.That(WiderBenchmark.WorstRoundHeadroom([77_000, 54_944.5, 73_900]), Is.EqualTo(54));
    }
}
