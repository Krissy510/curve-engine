using System.Text.Json;
using CurveEngine.Export;

namespace CurveEngine.Tests;

public class ChartExporterTests
{
    private static readonly ChartData Data = ChartExporter.Build();

    [Test]
    public void The_sweep_runs_from_3_40_to_4_40_percent_in_steps_of_0_05()
    {
        var rates = Data.Sweep.Points.Select(p => p.Rate).ToList();

        Assert.That(rates, Has.Count.EqualTo(21));
        Assert.That(rates[0], Is.EqualTo(0.034));
        Assert.That(rates[^1], Is.EqualTo(0.044));
        Assert.That(rates[1] - rates[0], Is.EqualTo(0.0005).Within(1e-12));
    }

    [Test]
    public void The_swap_is_worth_nothing_when_the_5_year_quote_equals_its_fixed_rate()
    {
        var atMarket = Data.Sweep.Points.Single(p => Math.Abs(p.Rate - Data.Swap.FixedRate) < 1e-12);

        Assert.That(atMarket.Value, Is.EqualTo(0).Within(1e-6));
    }

    [Test]
    public void Paying_fixed_gains_when_the_5_year_rate_rises()
    {
        var values = Data.Sweep.Points.Select(p => p.Value).ToList();

        Assert.That(values, Is.Ordered.Ascending);
    }

    [Test]
    public void The_sweep_matches_a_direct_valuation()
    {
        var point = Data.Sweep.Points[0];
        var quotes = ChartExporter.DemoQuotes.Select(q => q.Years == 5 ? q with { Rate = point.Rate } : q).ToList();

        var direct = ChartExporter.DemoSwap.ValueOnQuotes(quotes, GapFill.LogLinear, includeRisk: false);

        Assert.That(point.Value, Is.EqualTo(direct.Value));
    }

    [Test]
    public void The_curve_has_one_point_per_year_and_marks_the_filled_year()
    {
        Assert.That(Data.Curve.Select(c => c.Year), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(Data.Curve.Where(c => c.Filled).Select(c => c.Year), Is.EqualTo(new[] { 4 }));
    }

    [Test]
    public void The_risk_has_one_entry_per_quote()
    {
        Assert.That(Data.RiskByQuote.Select(r => r.Years), Is.EqualTo(new[] { 1, 2, 3, 5 }));
    }

    [Test]
    public void The_risk_is_rounded_to_six_decimals_so_float_noise_shows_as_zero()
    {
        var direct = ChartExporter.DemoSwap.ValueOnQuotes(ChartExporter.DemoQuotes, GapFill.LogLinear, includeRisk: true).Risks!;

        // The 5-year swap's fixed rate equals the 5-year quote, so it stays at par whatever the 1, 2 and 3 year quotes do. Their true risk is 0, but without rounding float noise gives about 1e-10.
        foreach (var year in new[] { 1, 2, 3 })
            Assert.That(Data.RiskByQuote.Single(r => r.Years == year).ValueChange, Is.Zero, $"{year}Y");

        Assert.That(Data.RiskByQuote.Single(r => r.Years == 5).ValueChange,
            Is.EqualTo(Math.Round(direct.Single(r => r.Years == 5).ValueChange, 6)));
    }

    [Test]
    public void The_json_says_the_quotes_are_synthetic_and_uses_camel_case_names()
    {
        using var json = JsonDocument.Parse(ChartExporter.ToJson(Data));
        var root = json.RootElement;

        Assert.That(root.GetProperty("schemaVersion").GetInt32(), Is.EqualTo(1));
        Assert.That(root.GetProperty("synthetic").GetBoolean(), Is.True);
        Assert.That(root.GetProperty("note").GetString(), Does.Contain("synthetic"));
        Assert.That(root.GetProperty("sweep").GetProperty("points").GetArrayLength(), Is.EqualTo(21));
        Assert.That(root.GetProperty("swap").GetProperty("fixedRate").GetDouble(), Is.EqualTo(0.039));
        Assert.That(root.GetProperty("riskByQuote")[0].GetProperty("valueChange").ValueKind, Is.EqualTo(JsonValueKind.Number));
    }
}
