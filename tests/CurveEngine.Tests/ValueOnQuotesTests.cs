namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic. Expected values are the same worked numbers as SwapValueTests and SwapRiskTests.</summary>
public class ValueOnQuotesTests
{
    private const double Dollar = 0.01;

    private static SwapQuote[] FourQuotesWith5YearRate(double rate) =>
        [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, rate)];

    private static readonly Swap FiveYears = new(5, 0.039, 10_000_000);

    [TestCase(0.036, -134541.43)]
    [TestCase(0.039, 0.0)]
    [TestCase(0.044, 221677.99)]
    public void Value_matches_valuing_on_a_curve_built_by_hand(double fiveYearRate, double expected)
    {
        var result = FiveYears.ValueOnQuotes(FourQuotesWith5YearRate(fiveYearRate));

        Assert.That(result.Value, Is.EqualTo(expected).Within(Dollar));
        Assert.That(result.CurveError, Is.Null);
        Assert.That(result.SwapError, Is.Null);
        Assert.That(result.Curve!.LastYear, Is.EqualTo(5));
    }

    [Test]
    public void Risk_is_the_per_quote_list_from_RiskByQuote()
    {
        var result = FiveYears.ValueOnQuotes(FourQuotesWith5YearRate(0.039));

        Assert.That(result.Risks!.Select(r => r.Years), Is.EqualTo(new[] { 1, 2, 3, 5 }));
        Assert.That(result.Risks![3].ValueChange, Is.EqualTo(4464.79).Within(Dollar));
        Assert.That(result.Risks, Is.EqualTo(FiveYears.RiskByQuote(FourQuotesWith5YearRate(0.039)).Risks));
    }

    [Test]
    public void The_gap_fill_choice_reaches_the_risk_step()
    {
        var swap = new Swap(4, 0.039, 10_000_000);
        var quotes = FourQuotesWith5YearRate(0.039);

        var logLinear = swap.ValueOnQuotes(quotes, GapFill.LogLinear).Risks!;
        var linear = swap.ValueOnQuotes(quotes, GapFill.Linear).Risks!;

        Assert.That(logLinear[2].ValueChange, Is.EqualTo(1363.36).Within(Dollar));
        Assert.That(linear, Is.EqualTo(swap.RiskByQuote(quotes, GapFill.Linear).Risks));
        Assert.That(linear[2].ValueChange, Is.Not.EqualTo(logLinear[2].ValueChange).Within(Dollar));
    }

    [Test]
    public void A_quote_next_to_the_rate_limit_fails_only_when_risk_is_asked_for()
    {
        // The 1 basis point bump pushes 0.99995 past 1, so the bumped curve cannot be built.
        var swap = new Swap(1, 0.5, 100);
        SwapQuote[] quotes = [new(1, 0.99995)];

        Assert.That(swap.ValueOnQuotes(quotes, includeRisk: false).Value, Is.Not.Null);

        var withRisk = swap.ValueOnQuotes(quotes);
        Assert.That(withRisk.SwapError!.Kind, Is.EqualTo(SwapErrorKind.CurveFailed));
        Assert.That(withRisk.Value, Is.Null);
        Assert.That(withRisk.Curve, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Every_result_has_exactly_one_of_curve_error_swap_error_or_value(bool includeRisk)
    {
        var good = FourQuotesWith5YearRate(0.039);
        ValueOnQuotesResult[] results =
        [
            FiveYears.ValueOnQuotes(good, includeRisk: includeRisk),
            FiveYears.ValueOnQuotes([new(1, 1.5)], includeRisk: includeRisk),
            new Swap(6, 0.039, 1).ValueOnQuotes(good, includeRisk: includeRisk),
            new Swap(1, 0.5, 100).ValueOnQuotes([new(1, 0.99995)], includeRisk: includeRisk)
        ];

        foreach (var r in results)
        {
            var sets = (r.CurveError is not null ? 1 : 0) + (r.SwapError is not null ? 1 : 0) + (r.Value is not null ? 1 : 0);
            Assert.That(sets, Is.EqualTo(1));
            Assert.That(r.Curve is not null, Is.EqualTo(r.Value is not null));
            if (r.Value is null) Assert.That(r.Risks, Is.Null);
        }
    }

    [Test]
    public void Risk_can_be_left_out_and_the_value_is_the_same()
    {
        var with = FiveYears.ValueOnQuotes(FourQuotesWith5YearRate(0.036));
        var without = FiveYears.ValueOnQuotes(FourQuotesWith5YearRate(0.036), includeRisk: false);

        Assert.That(without.Risks, Is.Null);
        Assert.That(without.Value, Is.EqualTo(with.Value));
    }

    [Test]
    public void A_bad_quote_gives_the_curve_error_with_its_own_rule_name()
    {
        var result = FiveYears.ValueOnQuotes([new(1, 0.04), new(2, 1.5)]);

        Assert.That(result.CurveError!.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
        Assert.That(result.SwapError, Is.Null);
        Assert.That(result.Value, Is.Null);
        Assert.That(result.Curve, Is.Null);
        Assert.That(result.Risks, Is.Null);
    }

    [Test]
    public void A_bad_quote_list_is_reported_before_a_bad_swap()
    {
        var result = new Swap(0, 0.039, 1).ValueOnQuotes([new(1, 1.5)]);

        Assert.That(result.CurveError!.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
    }

    [Test]
    public void A_swap_longer_than_the_curve_gives_a_swap_error_not_an_exception()
    {
        var result = new Swap(6, 0.039, 10_000_000).ValueOnQuotes(FourQuotesWith5YearRate(0.039));

        Assert.That(result.SwapError!.Kind, Is.EqualTo(SwapErrorKind.BeyondCurve));
        Assert.That(result.CurveError, Is.Null);
        Assert.That(result.Value, Is.Null);
    }

    [Test]
    public void Quotes_in_any_order_give_the_same_value()
    {
        var quotes = FourQuotesWith5YearRate(0.036);
        var shuffled = new[] { quotes[3], quotes[1], quotes[0], quotes[2] };

        Assert.That(FiveYears.ValueOnQuotes(shuffled).Value, Is.EqualTo(FiveYears.ValueOnQuotes(quotes).Value));
    }

    [Test]
    public void The_gap_fill_choice_changes_the_value_of_a_swap_ending_in_a_filled_year()
    {
        var swap = new Swap(4, 0.039, 10_000_000);
        var quotes = FourQuotesWith5YearRate(0.039);

        var logLinear = swap.ValueOnQuotes(quotes, GapFill.LogLinear, includeRisk: false).Value;
        var linear = swap.ValueOnQuotes(quotes, GapFill.Linear, includeRisk: false).Value;

        Assert.That(linear, Is.EqualTo(-13495.68).Within(Dollar));
        Assert.That(logLinear, Is.EqualTo(-6816.39).Within(Dollar));
    }

    [Test]
    public void It_does_not_change_the_quotes_it_is_given()
    {
        var quotes = FourQuotesWith5YearRate(0.036);
        var copy = quotes.ToArray();

        FiveYears.ValueOnQuotes(quotes);

        Assert.That(quotes, Is.EqualTo(copy));
    }

    [Test]
    public void Null_quotes_throw_because_that_is_a_bug_in_the_caller()
    {
        Assert.Throws<ArgumentNullException>(() => FiveYears.ValueOnQuotes(null!));
    }
}
