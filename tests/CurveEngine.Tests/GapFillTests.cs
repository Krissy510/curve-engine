namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class GapFillTests
{
    // The expected factors were calculated by a separate script and rounded to 6 decimals.
    private const double TableTolerance = 0.000001;
    private const double PriceTolerance = 1e-12;

    private static readonly SwapQuote[] TwoQuotes = [new(1, 0.04), new(5, 0.039)];
    private static readonly SwapQuote[] ThreeQuotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385)];
    private static readonly SwapQuote[] FourQuotes = [.. ThreeQuotes, new(5, 0.039)];
    private static readonly SwapQuote[] EightQuotes =
        [.. ThreeQuotes, new(4, 0.0387), new(5, 0.039), new(7, 0.0395), new(8, 0.0398), new(10, 0.0405)];

    private static readonly TestCaseData[] ExpectedFactors =
    [
        new TestCaseData(TwoQuotes, GapFill.LogLinear, new[] { 0.961538, 0.925691, 0.891180, 0.857955, 0.825969 }).SetArgDisplayNames("2 quotes", "LogLinear"),
        new TestCaseData(TwoQuotes, GapFill.Linear, new[] { 0.961538, 0.927589, 0.893639, 0.859690, 0.825740 }).SetArgDisplayNames("2 quotes", "Linear"),
        new TestCaseData(FourQuotes, GapFill.LogLinear, new[] { 0.961538, 0.926372, 0.892937, 0.858738, 0.825848 }).SetArgDisplayNames("4 quotes", "LogLinear"),
        new TestCaseData(FourQuotes, GapFill.Linear, new[] { 0.961538, 0.926372, 0.892937, 0.859381, 0.825824 }).SetArgDisplayNames("4 quotes", "Linear"),
        new TestCaseData(EightQuotes, GapFill.LogLinear, new[]
        {
            0.961538, 0.926372, 0.892937, 0.859133, 0.825833, 0.793357, 0.762158, 0.731248, 0.700464, 0.670977
        }).SetArgDisplayNames("8 quotes", "LogLinear"),
        new TestCaseData(EightQuotes, GapFill.Linear, new[]
        {
            0.961538, 0.926372, 0.892937, 0.859133, 0.825833, 0.793984, 0.762134, 0.731224, 0.701078, 0.670931
        }).SetArgDisplayNames("8 quotes", "Linear"),
    ];

    private static readonly TestCaseData[] ExpectedFilledYears =
    [
        new TestCaseData(TwoQuotes, new[] { 2, 3, 4 }).SetArgDisplayNames("2 quotes"),
        new TestCaseData(ThreeQuotes, Array.Empty<int>()).SetArgDisplayNames("3 quotes"),
        new TestCaseData(FourQuotes, new[] { 4 }).SetArgDisplayNames("4 quotes"),
        new TestCaseData(EightQuotes, new[] { 6, 9 }).SetArgDisplayNames("8 quotes"),
    ];

    [TestCaseSource(nameof(ExpectedFactors))]
    public void Factors_match_the_separate_calculation(SwapQuote[] quotes, GapFill gapFill, double[] expected)
    {
        var curve = BuildCurve(quotes, gapFill);

        var factors = Enumerable.Range(1, expected.Length).Select(curve.FactorAt);

        Assert.That(factors, Is.EqualTo(expected).Within(TableTolerance));
    }

    [Test]
    public void Every_quote_prices_back_to_1(
        [Values(2, 3, 4, 8)] int quoteCount,
        [Values] GapFill gapFill)
    {
        SwapQuote[][] quoteSets = [TwoQuotes, ThreeQuotes, FourQuotes, EightQuotes];
        var quotes = quoteSets.Single(set => set.Length == quoteCount);
        var curve = BuildCurve(quotes, gapFill);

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

    [TestCase(0.04)]
    [TestCase(-0.05)]
    [TestCase(-0.5)] // the year 5 factor is 32, so the solver has to look well above 1
    public void Log_linear_keeps_a_flat_rate_flat(double rate)
    {
        var curve = BuildCurve([new(1, rate), new(5, rate)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            for (var year = 1; year <= 5; year++)
                Assert.That(curve.FactorAt(year), Is.EqualTo(Math.Pow(1 + rate, -year)).Within(1e-9), $"year {year}");
        });
    }

    [Test]
    public void The_longest_gap_can_be_filled()
    {
        var curve = BuildCurve([new(1, 0.04), new(51, 0.04)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(curve.FactorAt(2), Is.EqualTo(Math.Pow(1.04, -2)).Within(1e-9));
            Assert.That(curve.FactorAt(51), Is.EqualTo(Math.Pow(1.04, -51)).Within(1e-9));
            Assert.That(curve.FilledYears, Is.EqualTo(Enumerable.Range(2, 49)));
        });
    }

    [TestCaseSource(nameof(ExpectedFilledYears))]
    public void Curve_lists_the_filled_years(SwapQuote[] quotes, int[] expected) =>
        Assert.That(BuildCurve(quotes, GapFill.LogLinear).FilledYears, Is.EqualTo(expected));

    [Test]
    public void Filled_years_cannot_be_changed()
    {
        var filledYears = BuildCurve(FourQuotes, GapFill.LogLinear).FilledYears;

        Assert.Multiple(() =>
        {
            Assert.That(filledYears, Is.Not.InstanceOf<int[]>());
            Assert.That(() => ((IList<int>)filledYears)[0] = 99, Throws.TypeOf<NotSupportedException>());
        });
    }

    [Test]
    public void Quotes_with_a_gap_can_arrive_in_any_order()
    {
        var curve = BuildCurve([new(5, 0.039), new(3, 0.0385), new(1, 0.04), new(2, 0.039)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(curve.FactorAt(4), Is.EqualTo(0.858738).Within(TableTolerance));
            Assert.That(curve.FactorAt(5), Is.EqualTo(0.825848).Within(TableTolerance));
            Assert.That(curve.FilledYears, Is.EqualTo(new[] { 4 }));
        });
    }

    [Test]
    public void Log_linear_is_the_default()
    {
        var curve = Curve.Build(FourQuotes).Curve!;

        Assert.Multiple(() =>
        {
            Assert.That(curve.GapFill, Is.EqualTo(GapFill.LogLinear));
            Assert.That(curve.FactorAt(4), Is.EqualTo(0.858738).Within(TableTolerance));
        });
    }

    [Test]
    public void Curve_remembers_the_method_even_without_a_gap() =>
        Assert.That(BuildCurve(ThreeQuotes, GapFill.Linear).GapFill, Is.EqualTo(GapFill.Linear));

    [Test]
    public void Curve_stops_at_the_last_quote()
    {
        var curve = BuildCurve(FourQuotes, GapFill.LogLinear);

        Assert.That(() => curve.FactorAt(6), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    private static Curve BuildCurve(SwapQuote[] quotes, GapFill gapFill)
    {
        var result = Curve.Build(quotes, gapFill);

        Assert.That(result.Error, Is.Null);
        return result.Curve!;
    }
}
