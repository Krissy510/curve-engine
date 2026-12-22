using System.Net;
using System.Text.Json;

namespace CurveEngine.Api.Tests;

public class ValuationEndpointTests
{
    private static readonly SwapQuote[] WorkedQuotes =
        [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private static readonly Swap WorkedSwap = new(5, 0.039, 10_000_000);

    [Test]
    public async Task Success_with_risk_matches_the_library_and_the_worked_numbers()
    {
        var response = await ApiFixture.PostJson(ApiFixture.WorkedRequest());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var body = await ApiFixture.Json(response);
        var direct = WorkedSwap.ValueOnQuotes(WorkedQuotes);

        Assert.That(body.TryGetProperty("ok", out _), Is.False, "no ok field");
        Assert.That(body.GetProperty("value").GetDouble(), Is.EqualTo(direct.Value!.Value).Within(0));
        Assert.That(body.GetProperty("value").GetDouble(), Is.EqualTo(0).Within(1e-6), "par swap is worth $0");

        var risks = body.GetProperty("risks").EnumerateArray().ToList();
        Assert.That(risks.Select(r => r.GetProperty("years").GetInt32()), Is.EqualTo(new[] { 1, 2, 3, 5 }));
        Assert.That(risks[3].GetProperty("valueChange").GetDouble(), Is.EqualTo(4465).Within(1), "docs: +$4,465");
    }

    [Test]
    public async Task Success_without_risk_leaves_risks_out()
    {
        var response = await ApiFixture.PostJson(ApiFixture.WorkedRequest(includeRisk: false));
        var body = await ApiFixture.Json(response);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body.TryGetProperty("risks", out _), Is.False);
    }

    [Test]
    public async Task Curve_has_one_row_per_year_and_marks_filled_years()
    {
        var body = await ApiFixture.Json(await ApiFixture.PostJson(ApiFixture.WorkedRequest()));
        var rows = body.GetProperty("curve").EnumerateArray().ToList();

        Assert.That(rows.Select(r => r.GetProperty("year").GetInt32()), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(rows.Select(r => r.GetProperty("quoted").GetBoolean()), Is.EqualTo(new[] { true, true, true, false, true }));
        Assert.That(rows[0].GetProperty("discountFactor").GetDouble(), Is.EqualTo(1 / 1.04).Within(1e-12));
        Assert.That(rows[3].GetProperty("discountFactor").GetDouble(), Is.EqualTo(0.858738).Within(1e-6), "docs: year 4 filled");
    }

    [Test]
    public async Task One_year_zero_rate_equals_the_one_year_quote()
    {
        const string json = """{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1000000} }""";
        var body = await ApiFixture.Json(await ApiFixture.PostJson(json));

        Assert.That(body.GetProperty("curve")[0].GetProperty("zeroRate").GetDouble(), Is.EqualTo(0.04).Within(1e-12));
        Assert.That(body.GetProperty("risks").GetArrayLength(), Is.EqualTo(1), "includeRisk defaults to true");
    }

    [Test]
    public async Task Linear_gap_fill_gives_a_different_year_four_factor()
    {
        var log = await ApiFixture.Json(await ApiFixture.PostJson(ApiFixture.WorkedRequest(gapFill: "logLinear")));
        var linear = await ApiFixture.Json(await ApiFixture.PostJson(ApiFixture.WorkedRequest(gapFill: "linear")));

        Assert.That(
            linear.GetProperty("curve")[3].GetProperty("discountFactor").GetDouble(),
            Is.Not.EqualTo(log.GetProperty("curve")[3].GetProperty("discountFactor").GetDouble()));
    }

    [Test]
    public async Task Curve_error_is_422_with_the_rule_name_and_the_later_duplicate_row()
    {
        const string json = """
            { "quotes": [ {"years":1,"rate":0.04}, {"years":2,"rate":0.039}, {"years":2,"rate":0.038} ],
              "swap": {"years":2,"fixedRate":0.039,"amount":1000000} }
            """;
        var response = await ApiFixture.PostJson(json);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("source").GetString(), Is.EqualTo("curve"));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("DuplicateYear"));
        Assert.That(error.GetProperty("message").GetString(), Is.Not.Empty);
        Assert.That(error.GetProperty("index").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task Curve_error_without_a_findable_row_has_no_index()
    {
        const string json = """{ "quotes": [ {"years":2,"rate":0.04} ], "swap": {"years":2,"fixedRate":0.04,"amount":1000000} }""";
        var response = await ApiFixture.PostJson(json);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("MissingYearOne"));
        Assert.That(error.TryGetProperty("index", out _), Is.False);
    }

    // The standing weak point: a swap longer than the curve is a normal answer, not a throw and not a 400.
    [Test]
    public async Task Swap_longer_than_the_curve_is_422_BeyondCurve_from_the_swap()
    {
        const string json = """
            { "quotes": [ {"years":1,"rate":0.04}, {"years":2,"rate":0.039} ],
              "swap": {"years":5,"fixedRate":0.039,"amount":1000000} }
            """;
        var response = await ApiFixture.PostJson(json);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("source").GetString(), Is.EqualTo("swap"));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("BeyondCurve"));
    }

    [Test]
    public async Task Risk_step_failure_on_a_99_995_percent_quote_returns_the_rule_name()
    {
        const string json = """{ "quotes": [ {"years":1,"rate":0.99995} ], "swap": {"years":1,"fixedRate":0.04,"amount":1000000} }""";
        var response = await ApiFixture.PostJson(json);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("source").GetString(), Is.EqualTo("swap"));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("CurveFailed"));

        var withoutRisk = await ApiFixture.PostJson(json.Replace("\"swap\"", "\"includeRisk\": false, \"swap\""));
        Assert.That(withoutRisk.StatusCode, Is.EqualTo(HttpStatusCode.OK), "without risk the base curve is fine");
    }

    private static async Task<JsonElement> AssertRuleError(string json, string source, string kind)
    {
        var response = await ApiFixture.PostJson(json);
        var body = await ApiFixture.Json(response);
        var error = body.GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity), await response.Content.ReadAsStringAsync());
        Assert.That(error.GetProperty("source").GetString(), Is.EqualTo(source));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo(kind));
        Assert.That(error.GetProperty("message").GetString(), Is.Not.Empty);
        Assert.That(error.TryGetProperty("index", out _), Is.False);
        return error;
    }

    [Test]
    public async Task Empty_quotes_is_422_NoQuotes() =>
        await AssertRuleError(
            """{ "quotes": [], "swap": {"years":1,"fixedRate":0.04,"amount":1000000} }""", "curve", "NoQuotes");

    [Test]
    public async Task A_quote_set_that_gives_a_bad_factor_is_422_InvalidFactor() =>
        await AssertRuleError(
            """{ "quotes": [ {"years":1,"rate":-0.5}, {"years":2,"rate":0.5} ], "swap": {"years":2,"fixedRate":0.04,"amount":1000000} }""",
            "curve", "InvalidFactor");

    // The limit check only stops absurd numbers. A rate that is a fraction in the wrong place is the library's call, so 422.
    [TestCase("3.0")]
    [TestCase("1.0")]
    [TestCase("-1.0")]
    [TestCase("1000")]
    public async Task A_quote_rate_outside_minus_1_to_1_is_422_curve_InvalidRate_with_a_message(string rate)
    {
        var json = $$"""{ "quotes": [ {"years":1,"rate":0.04}, {"years":2,"rate":{{rate}}} ], "swap": {"years":2,"fixedRate":0.04,"amount":1000000} }""";
        var response = await ApiFixture.PostJson(json);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("source").GetString(), Is.EqualTo("curve"));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("InvalidRate"));
        Assert.That(error.GetProperty("message").GetString(), Is.Not.Empty);
    }

    [Test]
    public async Task Negative_rates_that_are_valid_are_accepted()
    {
        var response = await ApiFixture.PostJson(
            """{ "quotes": [ {"years":1,"rate":-0.005}, {"years":2,"rate":-0.004} ], "swap": {"years":2,"fixedRate":-0.004,"amount":1000000} }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_bad_request_does_not_change_the_answer_to_the_next_good_one()
    {
        var first = await ApiFixture.PostJson(ApiFixture.WorkedRequest());
        var bad = await ApiFixture.PostJson("""{ "quotes": [ {"years":1,"rate":3} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""");
        var second = await ApiFixture.PostJson(ApiFixture.WorkedRequest());

        // Check the statuses first, so two matching error bodies cannot pass as a successful recovery.
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
        Assert.That(await second.Content.ReadAsStringAsync(), Is.EqualTo(await first.Content.ReadAsStringAsync()));
    }

    [Test]
    public async Task A_fixed_rate_in_percent_is_422_swap_InvalidRate() =>
        await AssertRuleError(
            """{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":3.9,"amount":1000000} }""",
            "swap", "InvalidRate");

    [Test]
    public async Task An_amount_that_overflows_the_value_is_422_swap_InvalidAmount()
    {
        var quotes = string.Join(",", Enumerable.Range(1, 20).Select(y => $$"""{"years":{{y}},"rate":-0.9999999999999991}"""));
        await AssertRuleError(
            $$"""{ "quotes": [ {{quotes}} ], "swap": {"years":20,"fixedRate":0.04,"amount":1e15}, "includeRisk": false }""",
            "swap", "InvalidAmount");
    }

    // A gap-filled factor can underflow to zero: the library accepts it, but JSON cannot carry an infinite zero rate.
    [Test]
    public async Task A_curve_with_an_unrepresentable_number_is_a_controlled_422_not_a_500()
    {
        var low = string.Join(",", Enumerable.Range(1, 20).Select(y => $$"""{"years":{{y}},"rate":-0.9999999999999991}"""));
        var mid = string.Join(",", Enumerable.Range(21, 7).Select(y => $$"""{"years":{{y}},"rate":-0.9}"""));
        var json = $$"""
            { "quotes": [ {{low}}, {{mid}}, {"years":29,"rate":9.332636185032164e-309} ],
              "swap": {"years":1,"fixedRate":0.04,"amount":1000000}, "includeRisk": false }
            """;

        var response = await ApiFixture.PostJson(json);
        var text = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity), text);
        Assert.That(text, Does.Contain("UnrepresentableCurve"));
    }

    [Test]
    public async Task Rates_are_fractions_not_percent()
    {
        // 3.9 would be 390%, which the library refuses as InvalidRate. 0.039 is 3.9%.
        const string percent = """{ "quotes": [ {"years":1,"rate":3.9} ], "swap": {"years":1,"fixedRate":0.039,"amount":1000000} }""";
        var response = await ApiFixture.PostJson(percent);
        var error = (await ApiFixture.Json(response)).GetProperty("errors")[0];

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(error.GetProperty("kind").GetString(), Is.EqualTo("InvalidRate"));
    }

    [Test]
    public async Task The_same_input_twice_gives_the_same_bytes()
    {
        var first = await (await ApiFixture.PostJson(ApiFixture.WorkedRequest())).Content.ReadAsStringAsync();
        var second = await (await ApiFixture.PostJson(ApiFixture.WorkedRequest())).Content.ReadAsStringAsync();

        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public async Task Health_says_ready()
    {
        var response = await ApiFixture.Client.GetAsync("/api/health");
        var body = await ApiFixture.Json(response);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body.GetProperty("status").GetString(), Is.EqualTo("ready"));
    }
}
