namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class SampleQuotesTests
{
    private const double PriceTolerance = 1e-9;

    private static readonly int[] FilledYearsExpected = [4, 6, 8, 9];

    private static readonly TestCaseData[] AllSets =
    [
        new TestCaseData(SampleQuotes.Eur).SetArgDisplayNames("EUR"),
        new TestCaseData(SampleQuotes.Gbp).SetArgDisplayNames("GBP"),
        new TestCaseData(SampleQuotes.Jpy).SetArgDisplayNames("JPY"),
        new TestCaseData(SampleQuotes.Negative).SetArgDisplayNames("Negative")
    ];

    private static readonly TestCaseData[] PositiveRateSets =
    [
        new TestCaseData(SampleQuotes.Eur).SetArgDisplayNames("EUR"),
        new TestCaseData(SampleQuotes.Gbp).SetArgDisplayNames("GBP"),
        new TestCaseData(SampleQuotes.Jpy).SetArgDisplayNames("JPY")
    ];

    [TestCaseSource(nameof(PositiveRateSets))]
    public void Factors_are_positive_and_strictly_falling(IReadOnlyList<SwapQuote> quotes)
    {
        var curve = Build(quotes);

        Assert.Multiple(() =>
        {
            foreach (var year in Enumerable.Range(1, curve.LastYear))
                Assert.That(curve.FactorAt(year), Is.GreaterThan(0), $"year {year}");
            foreach (var year in Enumerable.Range(2, curve.LastYear - 1))
                Assert.That(curve.FactorAt(year), Is.LessThan(curve.FactorAt(year - 1)), $"year {year}");
        });
    }

    [Test]
    public void Negative_rates_give_positive_finite_factors_that_rise_at_first()
    {
        var curve = Build(SampleQuotes.Negative);

        Assert.Multiple(() =>
        {
            foreach (var year in Enumerable.Range(1, curve.LastYear))
            {
                var factor = curve.FactorAt(year);
                Assert.That(factor, Is.GreaterThan(0), $"year {year}");
                Assert.That(double.IsFinite(factor), Is.True, $"year {year}, factor {factor}");
            }

            Assert.That(curve.FactorAt(1), Is.GreaterThan(1));
            // A factor above 1 means $1 paid later is worth more than $1 today. That is correct for negative rates.
            Assert.That(curve.FactorAt(2), Is.GreaterThan(curve.FactorAt(1)));
        });
    }

    [TestCaseSource(nameof(AllSets))]
    public void Every_quote_prices_back_to_par(IReadOnlyList<SwapQuote> quotes)
    {
        var curve = Build(quotes);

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
    public void The_sets_hold_the_quotes_from_the_design()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SampleQuotes.Eur.Select(q => q.Rate), Is.EqualTo(new[] { 0.02, 0.0205, 0.0215, 0.0235, 0.025, 0.0265 }).Within(1e-12));
            Assert.That(SampleQuotes.Gbp.Select(q => q.Rate), Is.EqualTo(new[] { 0.0375, 0.037, 0.037, 0.0375, 0.0385, 0.04 }).Within(1e-12));
            Assert.That(SampleQuotes.Jpy.Select(q => q.Rate), Is.EqualTo(new[] { 0.006, 0.007, 0.008, 0.01, 0.0115, 0.0135 }).Within(1e-12));
            Assert.That(SampleQuotes.Negative.Select(q => q.Rate), Is.EqualTo(new[] { -0.005, -0.0045, -0.004, -0.003, -0.002, -0.001 }).Within(1e-12));
        });
    }

    [TestCaseSource(nameof(AllSets))]
    public void Years_4_6_8_and_9_are_filled(IReadOnlyList<SwapQuote> quotes)
    {
        Assert.That(Build(quotes).FilledYears, Is.EqualTo(FilledYearsExpected));
    }

    private static Curve Build(IReadOnlyList<SwapQuote> quotes)
    {
        var result = Curve.Build(quotes);
        Assert.That(result.Error, Is.Null);
        return result.Curve!;
    }
}
