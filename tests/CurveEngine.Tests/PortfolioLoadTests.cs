using CurveEngine.Demo;

namespace CurveEngine.Tests;

/// <summary>The portfolio load test. All quotes and swaps are synthetic.</summary>
public class PortfolioLoadTests
{
    private static readonly object[] Books =
    [
        new object[] { DvSweep.SmallQuotes, 10 },
        new object[] { DvSweep.LargeQuotes, 51 },
    ];

    private static long[] Bits(IEnumerable<double> values) => values.Select(BitConverter.DoubleToInt64Bits).ToArray();

    [Test]
    public void The_same_seed_gives_the_same_swaps_and_a_bigger_portfolio_starts_the_same()
    {
        var small = PortfolioLoad.Generate(100, 10);

        Assert.Multiple(() =>
        {
            Assert.That(PortfolioLoad.Generate(100, 10), Is.EqualTo(small));
            Assert.That(PortfolioLoad.Generate(1_000, 10).Take(100), Is.EqualTo(small));
            Assert.That(PortfolioLoad.Generate(100, 10, seed: 7), Is.Not.EqualTo(small));
        });
    }

    [Test]
    public void Swaps_stay_in_range_and_go_both_ways()
    {
        var swaps = PortfolioLoad.Generate(1_000, 10);

        Assert.Multiple(() =>
        {
            Assert.That(swaps.Select(swap => swap.Years), Is.All.InRange(1, 10));
            Assert.That(swaps.Select(swap => Math.Abs(swap.Amount)), Is.All.InRange(1_000_000, 100_000_000));
            Assert.That(swaps.Any(swap => swap.Amount > 0) && swaps.Any(swap => swap.Amount < 0), Is.True);
        });
    }

    [TestCaseSource(nameof(Books))]
    public void Every_mode_gives_the_same_bits(SwapQuote[] quotes, int maxYears)
    {
        // More than one chunk, with a part chunk at the end.
        var swaps = PortfolioLoad.Generate(700, maxYears);
        var expected = Bits(PortfolioLoad.Rebuild(quotes, swaps, 1));
        var curves = PortfolioLoad.BuildCurves(quotes);

        Assert.Multiple(() =>
        {
            Assert.That(Bits(PortfolioLoad.Rebuild(quotes, swaps, 4)), Is.EqualTo(expected));
            Assert.That(Bits(PortfolioLoad.Reuse(curves, swaps, 1)), Is.EqualTo(expected));
            Assert.That(Bits(PortfolioLoad.Reuse(curves, swaps, 4)), Is.EqualTo(expected));
        });
    }

    [Test]
    public void The_total_is_the_sum_over_the_swaps()
    {
        var swaps = PortfolioLoad.Generate(3, 10);
        var total = PortfolioLoad.Rebuild(DvSweep.SmallQuotes, swaps, 1);
        var each = swaps.Select(swap => swap.ValueOnQuotes(DvSweep.SmallQuotes)).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(total[0], Is.EqualTo(each.Sum(result => result.Value!.Value)).Within(1e-6));
            for (var q = 0; q < DvSweep.SmallQuotes.Length; q++)
                Assert.That(total[q + 1], Is.EqualTo(each.Sum(result => result.Risks![q].ValueChange)).Within(1e-6));
        });
    }

    [Test]
    public void A_tiny_run_prints_every_mode()
    {
        var output = new StringWriter();

        PortfolioLoad.Run(output, degree: 2, minimumWarmUp: TimeSpan.Zero, sizes: [10], repeats: 1);

        var text = output.ToString();
        Assert.Multiple(() =>
        {
            foreach (var mode in new[] { "rebuild, 1 thread", "rebuild, parallel", "reuse,   1 thread", "reuse,   parallel" })
                Assert.That(text, Does.Contain(mode));
        });
    }
}
