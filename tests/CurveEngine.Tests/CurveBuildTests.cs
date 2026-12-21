namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class CurveBuildTests
{
    // The hand calculations in docs/curve-maths.md are rounded to 6 decimals.
    private const double TableTolerance = 0.000001;
    private const double PriceTolerance = 1e-12;

    [TestCase(0.03, 0.035, 0.04, 0.970874, 0.933352, 0.888299)]
    [TestCase(0.04, 0.039, 0.0385, 0.961538, 0.926372, 0.892937)]
    [TestCase(0.05, 0.045, 0.04, 0.952381, 0.915926, 0.889680)]
    public void Factors_match_the_hand_calculations(
        double rate1, double rate2, double rate3,
        double factor1, double factor2, double factor3)
    {
        var curve = BuildCurve(new(1, rate1), new(2, rate2), new(3, rate3));

        Assert.Multiple(() =>
        {
            Assert.That(curve.FactorAt(1), Is.EqualTo(factor1).Within(TableTolerance));
            Assert.That(curve.FactorAt(2), Is.EqualTo(factor2).Within(TableTolerance));
            Assert.That(curve.FactorAt(3), Is.EqualTo(factor3).Within(TableTolerance));
        });
    }

    [TestCase(GapFill.LogLinear)]
    [TestCase(GapFill.Linear)]
    public void The_same_quotes_in_any_order_give_bit_for_bit_identical_factors(GapFill gapFill)
    {
        // Years 2, 4 to 6 and 8 to 9 are filled, which uses the search for the factor.
        SwapQuote[] quotes = [new(1, 0.03), new(3, 0.035), new(7, 0.04), new(10, 0.0425)];

        var first = Curve.Build(quotes, gapFill).Curve!;
        var second = Curve.Build([.. quotes.Reverse()], gapFill).Curve!;

        Assert.That(second.LastYear, Is.EqualTo(first.LastYear));
        for (var year = 1; year <= first.LastYear; year++)
            Assert.That(
                BitConverter.DoubleToInt64Bits(second.FactorAt(year)),
                Is.EqualTo(BitConverter.DoubleToInt64Bits(first.FactorAt(year))),
                $"year {year}");
    }

    [TestCase(0.03, 0.035, 0.04)]
    [TestCase(0.04, 0.039, 0.0385)]
    [TestCase(0.05, 0.045, 0.04)]
    [TestCase(-0.01, 0.0, 0.01)]
    public void Every_quote_prices_back_to_1(double rate1, double rate2, double rate3)
    {
        SwapQuote[] quotes = [new(1, rate1), new(2, rate2), new(3, rate3)];
        var curve = BuildCurve(quotes);

        Assert.Multiple(() =>
        {
            foreach (var quote in quotes)
            {
                var sumOfFactors = Enumerable.Range(1, quote.Years).Sum(curve.FactorAt);
                var price = quote.Rate * sumOfFactors + curve.FactorAt(quote.Years);
                Assert.That(price, Is.EqualTo(1).Within(PriceTolerance), $"{quote.Years}-year quote");
            }
        });
    }

    [Test]
    public void One_quote_is_enough()
    {
        var curve = BuildCurve(new SwapQuote(1, 0.03));

        Assert.That(curve.FactorAt(1), Is.EqualTo(1 / 1.03).Within(PriceTolerance));
    }

    [Test]
    public void A_negative_rate_gives_a_factor_above_1()
    {
        var curve = BuildCurve(new SwapQuote(1, -0.01));

        Assert.That(curve.FactorAt(1), Is.EqualTo(1 / 0.99).Within(PriceTolerance));
    }

    [Test]
    public void Quotes_can_arrive_in_any_order()
    {
        var curve = BuildCurve(new(3, 0.04), new(1, 0.03), new(2, 0.035));

        Assert.Multiple(() =>
        {
            Assert.That(curve.FactorAt(1), Is.EqualTo(0.970874).Within(TableTolerance));
            Assert.That(curve.FactorAt(2), Is.EqualTo(0.933352).Within(TableTolerance));
            Assert.That(curve.FactorAt(3), Is.EqualTo(0.888299).Within(TableTolerance));
        });
    }

    [Test]
    public void Building_leaves_the_callers_list_alone()
    {
        List<SwapQuote> quotes = [new(2, 0.035), new(1, 0.03)];

        Curve.Build(quotes);

        Assert.That(quotes, Is.EqualTo(new SwapQuote[] { new(2, 0.035), new(1, 0.03) }));
    }

    [Test]
    public void Changing_the_list_later_does_not_change_the_curve()
    {
        List<SwapQuote> quotes = [new(1, 0.03)];
        var curve = Curve.Build(quotes).Curve!;
        var before = curve.FactorAt(1);

        quotes[0] = new(1, 0.05);

        Assert.That(curve.FactorAt(1), Is.EqualTo(before));
    }

    [TestCase(int.MinValue)]
    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(4)]
    [TestCase(int.MaxValue)]
    public void Asking_for_a_year_not_on_the_curve_throws(int years)
    {
        var curve = BuildCurve(new(1, 0.03), new(2, 0.035), new(3, 0.04));

        Assert.That(() => curve.FactorAt(years), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    private static Curve BuildCurve(params SwapQuote[] quotes)
    {
        var result = Curve.Build(quotes);

        Assert.That(result.Error, Is.Null);
        Assert.That(result.Curve, Is.Not.Null);
        return result.Curve!;
    }

    [TestCase(GapFill.LogLinear)]
    [TestCase(GapFill.Linear)]
    public void Round_trip_quotes_to_factors_and_back_gives_the_same_quotes(GapFill gapFill)
    {
        // Years 4 and 6 to 9 are filled. The par rate of year n is (1 - factor n) / (sum of factors 1 to n).
        SwapQuote[] quotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039), new(10, 0.041)];
        var curve = Curve.Build(quotes, gapFill).Curve!;

        Assert.Multiple(() =>
        {
            foreach (var quote in quotes)
            {
                var sumOfFactors = Enumerable.Range(1, quote.Years).Sum(curve.FactorAt);
                var rate = (1 - curve.FactorAt(quote.Years)) / sumOfFactors;
                Assert.That(rate, Is.EqualTo(quote.Rate).Within(PriceTolerance), $"{quote.Years}-year quote");
            }
        });
    }
}
