namespace CurveEngine.Api.Tests;

public class ZeroRateTests
{
    // Hand-worked in docs/curve-maths.md ("Zero rate").
    [TestCase(0.96, 1, 0.0416666667)]
    [TestCase(0.90, 2, 0.0540925534)]
    [TestCase(1.0, 7, 0.0)]
    public void Annual_zero_rate_matches_the_hand_numbers(double factor, int years, double expected) =>
        Assert.That(ValuationMapper.ZeroRate(factor, years), Is.EqualTo(expected).Within(1e-9));

    [Test]
    public void A_factor_above_one_gives_a_negative_rate() =>
        Assert.That(ValuationMapper.ZeroRate(1 / (0.99 * 0.99), 2), Is.EqualTo(-0.01).Within(1e-12));

    [Test]
    public void The_rate_turns_back_into_the_factor_at_year_51()
    {
        var rate = ValuationMapper.ZeroRate(0.2, 51);

        Assert.That(1 / Math.Pow(1 + rate, 51), Is.EqualTo(0.2).Within(1e-12));
    }

    [Test]
    public void Years_below_one_are_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ValuationMapper.ZeroRate(0.9, 0));
}
