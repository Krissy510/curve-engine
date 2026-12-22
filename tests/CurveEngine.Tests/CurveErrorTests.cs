namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class CurveErrorTests
{
    [Test]
    public void No_quotes() => AssertError(CurveErrorKind.NoQuotes);

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    [TestCase(1.0)]
    [TestCase(-1.0)]
    [TestCase(3.0)] // 3% typed as 3
    public void Rate_is_not_strictly_between_minus_1_and_1(double rate) =>
        AssertError(CurveErrorKind.InvalidRate, new(1, 0.03), new(2, rate));

    [Test]
    public void Same_year_twice() =>
        AssertError(CurveErrorKind.DuplicateYear, new(1, 0.03), new(2, 0.035), new(2, 0.036));

    [TestCase(int.MinValue)]
    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(52)]
    [TestCase(int.MaxValue)]
    public void Year_is_not_from_1_to_51(int year) =>
        AssertError(CurveErrorKind.InvalidYear, new(1, 0.03), new(year, 0.035));

    [Test]
    public void No_year_1_quote() =>
        AssertError(CurveErrorKind.MissingYearOne, new(2, 0.03), new(3, 0.035));

    [Test]
    public void Factor_below_zero_in_the_middle() =>
        // The factors are 2, -0.125 and 0.916, so checking only the last one would miss it.
        AssertError(CurveErrorKind.InvalidFactor, new(1, -0.5), new(2, 0.6), new(3, 0.03));

    [Test]
    public void Factor_of_exactly_zero() =>
        // Year 1 is 1 / 0.5 = 2, so year 2 is (1 - 0.5 x 2) / 1.5 = 0.
        AssertError(CurveErrorKind.InvalidFactor, new(1, -0.5), new(2, 0.5));

    [Test]
    public void Factor_too_big_for_a_double()
    {
        var quotes = Enumerable.Range(1, 40).Select(year => new SwapQuote(year, -0.9999999999));

        AssertError(CurveErrorKind.InvalidFactor, [.. quotes]);
    }

    [TestCase(0.9999999)]
    [TestCase(-0.9999999)]
    [TestCase(-0.005)] // a small negative rate is a normal market quote
    [TestCase(0.0)]
    public void Rates_just_inside_the_bounds_are_accepted(double rate) =>
        Assert.That(Curve.Build([new(1, rate)]).Error, Is.Null);

    [Test]
    public void Rates_are_fractions_so_a_percent_typed_as_a_whole_number_is_named_in_the_message()
    {
        var result = Curve.Build([new(1, 0.03), new(2, 37.0)]);

        // 37 is not in the fixed guidance text ("so 3% is 0.03"), so it can only come from the offending rate.
        Assert.That(result.Error?.Message, Does.Contain("2-year").And.Contain("37"));
    }

    [Test]
    public void Invalid_year_message_names_the_year()
    {
        var result = Curve.Build([new(1, 0.03), new(-7, 0.03)]);

        Assert.That(result.Error?.Message, Does.Contain("-7"));
    }

    [Test]
    public void Duplicate_year_message_names_the_year()
    {
        var result = Curve.Build([new(1, 0.03), new(4, 0.03), new(4, 0.03)]);

        Assert.That(result.Error?.Message, Does.Contain("4"));
    }

    [Test]
    public void Quotes_in_any_order_build_the_same_as_sorted()
    {
        var sorted = Curve.Build([new(1, 0.04), new(2, 0.039), new(3, 0.0385)]).Curve!;
        var shuffled = Curve.Build([new(3, 0.0385), new(1, 0.04), new(2, 0.039)]).Curve!;

        Assert.That(shuffled.FactorAt(3), Is.EqualTo(sorted.FactorAt(3)));
    }

    [Test]
    public void Invalid_factor_names_the_quote_years_involved()
    {
        var result = Curve.Build([new(1, -0.5), new(2, 0.5)]);

        Assert.That(result.Error?.Message, Does.Contain("2-year quote").And.Contain("(years 1)"));
    }

    [Test]
    public void Invalid_factor_names_every_earlier_year_and_ignores_later_ones()
    {
        // Year 5 fails. The quotes before it are years 1 and 3. Year 9 comes after.
        var result = Curve.Build([new(1, 0.04), new(3, 0.039), new(5, 0.39), new(9, 0.03)], GapFill.Linear);

        Assert.That(result.Error?.Message, Does.Contain("5-year quote").And.Contain("(years 1, 3)").And.Not.Contain("9"));
    }

    [Test]
    public void Invalid_rate_comes_before_duplicate_year() =>
        AssertError(CurveErrorKind.InvalidRate, new(1, 0.03), new(1, double.NaN));

    [Test]
    public void Invalid_rate_comes_before_invalid_year() =>
        AssertError(CurveErrorKind.InvalidRate, new(0, 0.03), new(1, double.NaN));

    [Test]
    public void Invalid_year_comes_before_duplicate_year() =>
        AssertError(CurveErrorKind.InvalidYear, new(1, 0.03), new(1, 0.03), new(52, 0.03));

    [Test]
    public void Invalid_year_comes_before_missing_year_1() =>
        AssertError(CurveErrorKind.InvalidYear, new(2, 0.03), new(52, 0.03));

    [Test]
    public void Duplicate_year_comes_before_missing_year_1() =>
        AssertError(CurveErrorKind.DuplicateYear, new(2, 0.03), new(2, 0.03));

    [TestCase(GapFill.LogLinear)]
    [TestCase(GapFill.Linear)]
    public void Bad_factor_before_a_gap(GapFill gapFill) =>
        AssertErrorWith(CurveErrorKind.InvalidFactor, gapFill, new(1, -0.5), new(2, 0.6), new(4, 0.03));

    [TestCase(GapFill.LogLinear)]
    [TestCase(GapFill.Linear)]
    public void No_factor_fits_the_quote_after_a_gap(GapFill gapFill) =>
        // 39% instead of 3.9%: the first three payments alone are worth more than the whole swap.
        AssertErrorWith(CurveErrorKind.InvalidFactor, gapFill, new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.39));

    [Test]
    public void Answer_is_too_small_for_a_double() =>
        AssertError(CurveErrorKind.InvalidFactor, new(1, -0.5), new(51, 0.49999999));

    [Test]
    public void Sum_of_factors_is_too_big_for_a_double()
    {
        // Each factor still fits, but by year 42 their sum doesn't.
        double[] rates =
        [
            .. Enumerable.Repeat(-0.9999999999, 30),
            .. Enumerable.Repeat(-0.9, 7),
            .. Enumerable.Repeat(-0.5, 5),
        ];
        var quotes = rates.Select((rate, index) => new SwapQuote(index + 1, rate)).ToArray();

        Assert.That(Curve.Build(quotes).Error, Is.Null);
        AssertError(CurveErrorKind.InvalidFactor, [.. quotes, new(44, 0)]);
    }

    [Test]
    public void Linear_can_fail_where_log_linear_works()
    {
        SwapQuote[] quotes = [new(1, -0.4), new(5, -0.4)];

        AssertErrorWith(CurveErrorKind.InvalidFactor, GapFill.Linear, quotes);
        Assert.That(Curve.Build(quotes, GapFill.LogLinear).Error, Is.Null);
    }

    [TestCase(1, 2)]
    [TestCase(1, 5)]
    public void An_unknown_gap_fill_throws_even_without_a_gap(int firstYear, int secondYear) =>
        Assert.That(
            () => Curve.Build([new(firstYear, 0.03), new(secondYear, 0.03)], (GapFill)99),
            Throws.TypeOf<ArgumentOutOfRangeException>());

    [Test]
    public void A_null_list_throws() =>
        Assert.That(() => Curve.Build(null!), Throws.InstanceOf<ArgumentException>());

    [Test]
    public void A_null_quote_throws() =>
        Assert.That(() => Curve.Build([new(1, 0.03), null!]), Throws.InstanceOf<ArgumentException>());

    private static void AssertError(CurveErrorKind expected, params SwapQuote[] quotes) =>
        AssertErrorWith(expected, GapFill.LogLinear, quotes);

    private static void AssertErrorWith(CurveErrorKind expected, GapFill gapFill, params SwapQuote[] quotes)
    {
        var result = Curve.Build(quotes, gapFill);

        Assert.Multiple(() =>
        {
            Assert.That(result.Curve, Is.Null);
            Assert.That(result.Error?.Kind, Is.EqualTo(expected));
            Assert.That(result.Error?.Message, Is.Not.Null.And.Not.Empty);
        });
    }
}
