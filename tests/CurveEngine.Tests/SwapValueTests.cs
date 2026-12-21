namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic. Expected values were worked out with a separate script, not with this code.</summary>
public class SwapValueTests
{
    private const double Dollar = 0.01;

    private static readonly SwapQuote[] FourQuotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private static SwapQuote[] FourQuotesWith5YearRate(double rate) =>
        [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, rate)];

    private static Curve BuildCurve(IReadOnlyList<SwapQuote> quotes, GapFill gapFill = GapFill.LogLinear) =>
        Curve.Build(quotes, gapFill).Curve!;

    [TestCase(0.036, -134541.43)]
    [TestCase(0.039, 0.0)]
    [TestCase(0.0391, 4464.79)]
    [TestCase(0.044, 221677.99)]
    public void Pay_fixed_3_9_percent_for_5_years_on_10_million(double fiveYearRate, double expected)
    {
        var value = new Swap(5, 0.039, 10_000_000).Value(BuildCurve(FourQuotesWith5YearRate(fiveYearRate)));

        Assert.That(value.Value, Is.EqualTo(expected).Within(Dollar));
    }

    [Test]
    public void One_year_swap_by_hand()
    {
        // (1 - 1.039 / 1.04) x 10 million
        var value = new Swap(1, 0.039, 10_000_000).Value(BuildCurve(FourQuotes));

        Assert.That(value.Value, Is.EqualTo(9615.38).Within(Dollar));
    }

    [TestCase(1, 0.04)]
    [TestCase(2, 0.039)]
    [TestCase(3, 0.0385)]
    [TestCase(5, 0.039)]
    public void A_swap_at_the_quote_rate_is_worth_nothing(int years, double rate)
    {
        var value = new Swap(years, rate, 10_000_000).Value(BuildCurve(FourQuotes));

        Assert.That(value.Value, Is.EqualTo(0).Within(Dollar));
    }

    [Test]
    public void A_swap_ending_in_a_filled_year_depends_on_the_fill_method()
    {
        var swap = new Swap(4, 0.039, 10_000_000);

        var logLinear = swap.Value(BuildCurve(FourQuotes, GapFill.LogLinear));
        var linear = swap.Value(BuildCurve(FourQuotes, GapFill.Linear));

        Assert.That(logLinear.Value, Is.EqualTo(-6816.39).Within(Dollar));
        Assert.That(linear.Value, Is.EqualTo(-13495.68).Within(Dollar));
    }

    [Test]
    public void A_negative_amount_flips_the_sign()
    {
        var curve = BuildCurve(FourQuotesWith5YearRate(0.044));

        var value = new Swap(5, 0.039, -10_000_000).Value(curve);

        Assert.That(value.Value, Is.EqualTo(-221677.99).Within(Dollar));
    }

    [Test]
    public void Negative_rates_give_factors_above_1_and_a_swap_at_the_market_rate_is_worth_nothing()
    {
        var curve = BuildCurve([new(1, -0.01), new(2, -0.012), new(3, -0.005)]);

        Assert.That(curve.FactorAt(3), Is.EqualTo(1.015249).Within(1e-6));
        Assert.That(new Swap(3, -0.005, 10_000_000).Value(curve).Value, Is.EqualTo(0).Within(Dollar));
        Assert.That(new Swap(3, -0.006, 10_000_000).Value(curve).Value, Is.EqualTo(30497.64).Within(Dollar));
    }

    [TestCase(int.MinValue)]
    [TestCase(-1)]
    [TestCase(0)]
    public void Years_below_1(int years) => AssertError(SwapErrorKind.InvalidYears, new Swap(years, 0.039, 1));

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(1.0)]
    [TestCase(-1.0)]
    [TestCase(3.9)] // 3.9% typed as 3.9
    public void Fixed_rate_not_between_minus_1_and_1(double rate) =>
        AssertError(SwapErrorKind.InvalidRate, new Swap(5, rate, 1));

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void Amount_is_not_a_number(double amount) =>
        AssertError(SwapErrorKind.InvalidAmount, new Swap(5, 0.039, amount));

    [Test]
    public void Amount_so_big_the_value_overflows() =>
        AssertError(SwapErrorKind.InvalidAmount, new Swap(5, 0.99, double.MaxValue)); // value is about -3 x the amount

    [Test]
    public void More_years_than_the_curve_has() =>
        AssertError(SwapErrorKind.BeyondCurve, new Swap(6, 0.039, 1));

    [Test]
    public void Years_are_checked_before_the_rate_before_the_amount_before_the_curve()
    {
        AssertError(SwapErrorKind.InvalidYears, new Swap(0, double.NaN, double.NaN));
        AssertError(SwapErrorKind.InvalidRate, new Swap(99, double.NaN, double.NaN));
        AssertError(SwapErrorKind.InvalidAmount, new Swap(99, 0.039, double.NaN));
    }

    [Test]
    public void No_curve_throws() =>
        Assert.Throws<ArgumentNullException>(() => new Swap(5, 0.039, 1).Value(null!));

    [Test]
    public void The_curve_knows_its_last_year()
    {
        Assert.That(BuildCurve(FourQuotes).LastYear, Is.EqualTo(5));
        Assert.That(BuildCurve([new(1, 0.03)]).LastYear, Is.EqualTo(1));
    }

    private static void AssertError(SwapErrorKind kind, Swap swap)
    {
        var result = swap.Value(BuildCurve(FourQuotes));

        Assert.That(result.Value, Is.Null);
        Assert.That(result.Error!.Kind, Is.EqualTo(kind));
        Assert.That(result.Error.Message, Is.Not.Empty);
    }
}
