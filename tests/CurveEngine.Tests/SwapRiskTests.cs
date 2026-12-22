namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic. Expected values were worked out with a separate script, not with this code.</summary>
public class SwapRiskTests
{
    private const double Dollar = 0.01;

    private static readonly SwapQuote[] FourQuotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    [Test]
    public void Five_year_swap_at_the_market_rate_only_cares_about_the_5_year_quote()
    {
        var risk = new Swap(5, 0.039, 10_000_000).RiskByQuote(FourQuotes);

        Assert.That(risk.Risks!.Select(r => r.Years), Is.EqualTo(new[] { 1, 2, 3, 5 }));
        Assert.That(risk.Risks![0].ValueChange, Is.EqualTo(0).Within(Dollar));
        Assert.That(risk.Risks![1].ValueChange, Is.EqualTo(0).Within(Dollar));
        Assert.That(risk.Risks![2].ValueChange, Is.EqualTo(0).Within(Dollar));
        Assert.That(risk.Risks![3].ValueChange, Is.EqualTo(4464.79).Within(Dollar));
    }

    [Test]
    public void Swap_ending_in_a_filled_year_depends_on_the_quotes_around_it()
    {
        var risk = new Swap(4, 0.039, 10_000_000).RiskByQuote(FourQuotes);

        Assert.That(risk.Risks![0].ValueChange, Is.EqualTo(0.21).Within(Dollar));
        Assert.That(risk.Risks![1].ValueChange, Is.EqualTo(0.43).Within(Dollar));
        Assert.That(risk.Risks![2].ValueChange, Is.EqualTo(1363.36).Within(Dollar));
        Assert.That(risk.Risks![3].ValueChange, Is.EqualTo(2277.15).Within(Dollar));
    }

    [Test]
    public void Quotes_in_any_order_give_results_in_year_order()
    {
        var risk = new Swap(5, 0.039, 10_000_000).RiskByQuote([FourQuotes[3], FourQuotes[1], FourQuotes[0], FourQuotes[2]]);

        Assert.That(risk.Risks!.Select(r => r.Years), Is.EqualTo(new[] { 1, 2, 3, 5 }));
        Assert.That(risk.Risks![3].ValueChange, Is.EqualTo(4464.79).Within(Dollar));
    }

    [Test]
    public void A_bigger_bump_gives_a_bigger_change()
    {
        var swap = new Swap(5, 0.039, 10_000_000);

        var oneBasisPoint = swap.RiskByQuote(FourQuotes).Risks![3].ValueChange;
        var tenBasisPoints = swap.RiskByQuote(FourQuotes, bump: 10 * Swap.BasisPoint).Risks![3].ValueChange;

        // Not exactly 10, because the value is slightly curved in the rate.
        Assert.That(tenBasisPoints / oneBasisPoint, Is.EqualTo(10).Within(0.05));
    }

    [Test]
    public void A_bump_down_gives_the_opposite_sign()
    {
        var swap = new Swap(5, 0.039, 10_000_000);

        var up = swap.RiskByQuote(FourQuotes, bump: Swap.BasisPoint).Risks![3].ValueChange;
        var down = swap.RiskByQuote(FourQuotes, bump: -Swap.BasisPoint).Risks![3].ValueChange;

        // Not exactly equal, because the value is slightly curved in the rate.
        Assert.That(down, Is.EqualTo(-up).Within(5));
    }

    [Test]
    public void The_fill_method_is_used_for_every_build()
    {
        var swap = new Swap(4, 0.039, 10_000_000);

        var logLinear = swap.RiskByQuote(FourQuotes, GapFill.LogLinear).Risks!;
        var linear = swap.RiskByQuote(FourQuotes, GapFill.Linear).Risks!;

        Assert.That(logLinear[2].ValueChange, Is.EqualTo(1363.36).Within(Dollar));
        Assert.That(logLinear[3].ValueChange, Is.EqualTo(2277.15).Within(Dollar));
        Assert.That(linear[2].ValueChange, Is.EqualTo(1418.51).Within(Dollar));
        Assert.That(linear[3].ValueChange, Is.EqualTo(2191.58).Within(Dollar));
    }

    [Test]
    public void The_quotes_are_not_changed()
    {
        var quotes = FourQuotes.ToArray();

        new Swap(5, 0.039, 10_000_000).RiskByQuote(quotes);

        Assert.That(quotes, Is.EqualTo(FourQuotes));
    }

    [Test]
    public void A_swap_longer_than_the_curve_returns_the_swap_error()
    {
        var risk = new Swap(6, 0.039, 1).RiskByQuote(FourQuotes);

        Assert.That(risk.Risks, Is.Null);
        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.BeyondCurve));
    }

    [Test]
    public void A_bad_quote_set_returns_curve_failed()
    {
        var risk = new Swap(1, 0.039, 1).RiskByQuote([new(2, 0.039)]);

        Assert.That(risk.Risks, Is.Null);
        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
        Assert.That(risk.Error.Message, Does.Contain("no 1-year quote"));
    }

    [Test]
    public void A_bump_that_breaks_a_quote_says_which_quote()
    {
        // 0.99999 + 0.0001 is above 1, so the bumped 1-year quote is invalid
        var risk = new Swap(1, 0.039, 1).RiskByQuote([new(1, 0.99999)]);

        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
        Assert.That(risk.Error.Message, Does.Contain("1-year quote moved"));
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void A_bump_that_is_not_a_number_throws(double bump) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Swap(5, 0.039, 1).RiskByQuote(FourQuotes, bump: bump));

    [Test]
    public void No_quotes_list_throws() =>
        Assert.Throws<ArgumentNullException>(() => new Swap(5, 0.039, 1).RiskByQuote(null!));

    [Test]
    public void A_bump_of_zero_changes_nothing()
    {
        var risk = new Swap(5, 0.039, 10_000_000).RiskByQuote(FourQuotes, bump: 0);

        Assert.That(risk.Risks!.Select(r => r.ValueChange), Has.All.InRange(-Dollar, Dollar));
    }

    [Test]
    public void No_quotes_returns_curve_failed()
    {
        var risk = new Swap(5, 0.039, 1).RiskByQuote([]);

        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
    }

    [Test]
    public void The_same_year_twice_returns_curve_failed()
    {
        var risk = new Swap(1, 0.039, 1).RiskByQuote([new(1, 0.04), new(1, 0.041)]);

        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
    }

    [Test]
    public void A_null_quote_throws() =>
        Assert.Throws<ArgumentException>(() => new Swap(1, 0.039, 1).RiskByQuote([new(1, 0.04), null!]));

    [Test]
    public void A_change_too_big_for_a_double_returns_an_error_not_infinity()
    {
        // The two values are about -1.5e308 and +5e307, so their difference overflows.
        var risk = new Swap(1, -0.9999, 1.5e308).RiskByQuote([new(1, -0.99995)]);

        Assert.That(risk.Risks, Is.Null);
        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.InvalidAmount));
        Assert.That(risk.Error.Message, Does.Contain("1-year quote"));
    }

    [Test]
    public void A_bad_swap_returns_the_swap_error()
    {
        var risk = new Swap(0, 0.039, 1).RiskByQuote(FourQuotes);

        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.InvalidYears));
    }

    [Test]
    public void A_bad_quote_list_is_reported_before_a_bad_swap()
    {
        var risk = new Swap(0, 0.039, 1).RiskByQuote([new(2, 0.039)]);

        Assert.That(risk.Error!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
    }

    private static double ParallelChange(Swap swap, SwapQuote[] quotes, GapFill gapFill)
    {
        var bumped = quotes.Select(q => new SwapQuote(q.Years, q.Rate + Swap.BasisPoint)).ToArray();
        var before = swap.Value(Curve.Build(quotes, gapFill).Curve!).Value!.Value;
        return swap.Value(Curve.Build(bumped, gapFill).Curve!).Value!.Value - before;
    }

    // The bucketed bumps and the parallel bump differ only by cross terms (curvature). On 10 million
    // for a 1 basis point bump that gap reaches about 3 dollars, so the tolerance is 5. That is too loose
    // to notice a missing early bucket on its own (the 1 and 2 year buckets are worth about 1 to 2 dollars),
    // so the number of buckets is checked too, and the worked example below checks each bucket by value.
    [TestCase(GapFill.LogLinear)]
    [TestCase(GapFill.Linear)]
    public void Bucketed_DV01_sums_to_the_parallel_DV01(GapFill gapFill)
    {
        foreach (var years in new[] { 1, 2, 3, 4, 5 })
        {
            var swap = new Swap(years, 0.0392, 10_000_000);
            var risks = swap.RiskByQuote(FourQuotes, gapFill).Risks!;
            var bucketed = risks.Sum(r => r.ValueChange);
            var parallel = ParallelChange(swap, FourQuotes, gapFill);

            Assert.That(risks, Has.Count.EqualTo(FourQuotes.Length), $"{years}-year swap has one bucket per quote");
            Assert.That(bucketed, Is.EqualTo(parallel).Within(5), $"{years}-year swap");
            Assert.That(parallel, Is.Not.EqualTo(0).Within(1), $"{years}-year swap should have real risk");
        }
    }

    [Test]
    public void Bucketed_DV01_sums_to_the_parallel_DV01_on_a_six_quote_curve()
    {
        SwapQuote[] quotes = [.. SampleQuotes.Gbp];
        var swap = new Swap(8, 0.04, 10_000_000);

        var risks = swap.RiskByQuote(quotes).Risks!;

        Assert.That(risks, Has.Count.EqualTo(quotes.Length));
        Assert.That(risks.Sum(r => r.ValueChange), Is.EqualTo(ParallelChange(swap, quotes, GapFill.LogLinear)).Within(5));
    }

    // Worked by hand in docs/curve-maths/swap-value-and-dv01.md ("Worked example, checked by a test").
    [Test]
    public void Worked_example_3_year_swap_on_the_bootstrapping_curve()
    {
        SwapQuote[] quotes = [new(1, 0.03), new(2, 0.035), new(3, 0.04)];
        var swap = new Swap(3, 0.039, 10_000_000);

        var value = swap.Value(Curve.Build(quotes).Curve!).Value!.Value;
        var risk = swap.RiskByQuote(quotes).Risks!;

        Assert.That(value, Is.EqualTo(27925.25).Within(Dollar));
        Assert.That(risk[0].ValueChange, Is.EqualTo(-0.88).Within(Dollar));
        Assert.That(risk[1].ValueChange, Is.EqualTo(-1.77).Within(Dollar));
        Assert.That(risk[2].ValueChange, Is.EqualTo(2789.57).Within(Dollar));
    }
}
