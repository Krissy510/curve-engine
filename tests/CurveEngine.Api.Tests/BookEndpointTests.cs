using System.Net;
using System.Text.Json;

namespace CurveEngine.Api.Tests;

/// <summary>GET /api/book: four synthetic currencies, seeded once, EUR faulted on purpose.</summary>
public class BookEndpointTests
{
    private static async Task<JsonElement> Book()
    {
        var response = await ApiFixture.Client.GetAsync("/api/book");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await ApiFixture.Json(response)).GetProperty("currencies");
    }

    private static JsonElement Entry(JsonElement book, string currency) =>
        book.EnumerateArray().Single(e => e.GetProperty("currency").GetString() == currency);

    [Test]
    public async Task All_four_currencies_appear_in_a_fixed_order()
    {
        var book = await Book();

        Assert.That(book.EnumerateArray().Select(e => e.GetProperty("currency").GetString()),
            Is.EqualTo(new[] { "USD", "EUR", "GBP", "JPY" }));
    }

    [TestCase("USD", new[] { 1, 2, 3, 5 }, new[] { 0.04, 0.039, 0.0385, 0.039 })]
    [TestCase("EUR", new[] { 1, 2, 3, 5, 7, 10 }, new[] { 0.02, 0.0205, 0.0215, 0.0235, 0.025, 0.0265 })]
    [TestCase("GBP", new[] { 1, 2, 3, 5, 7, 10 }, new[] { 0.0375, 0.037, 0.037, 0.0375, 0.0385, 0.04 })]
    [TestCase("JPY", new[] { 1, 2, 3, 5, 7, 10 }, new[] { 0.006, 0.007, 0.008, 0.01, 0.0115, 0.0135 })]
    public async Task Each_currency_has_its_own_quotes(string currency, int[] years, double[] rates)
    {
        var quotes = Entry(await Book(), currency).GetProperty("quotes").EnumerateArray().ToList();

        Assert.That(quotes.Select(q => q.GetProperty("years").GetInt32()), Is.EqualTo(years));
        Assert.That(quotes.Select(q => q.GetProperty("rate").GetDouble()), Is.EqualTo(rates).Within(1e-12));
    }

    [Test]
    public async Task The_curve_has_one_row_per_year_and_marks_the_filled_ones()
    {
        var curve = Entry(await Book(), "USD").GetProperty("curve").EnumerateArray().ToList();

        Assert.That(curve.Select(p => p.GetProperty("year").GetInt32()), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(curve.Select(p => p.GetProperty("quoted").GetBoolean()), Is.EqualTo(new[] { true, true, true, false, true }));
        // 1 / 1.04 (docs/curve-maths.md), and the zero rate of the first year is the quote itself.
        Assert.That(curve[0].GetProperty("discountFactor").GetDouble(), Is.EqualTo(1 / 1.04).Within(1e-12));
        Assert.That(curve[0].GetProperty("zeroRate").GetDouble(), Is.EqualTo(0.04).Within(1e-12));
    }

    [Test]
    public async Task EUR_is_faulted_and_still_returns_its_last_good_curve()
    {
        var eur = Entry(await Book(), "EUR");

        Assert.Multiple(() =>
        {
            Assert.That(eur.GetProperty("faulted").GetBoolean(), Is.True);
            Assert.That(eur.GetProperty("fault").GetString(), Is.EqualTo("InvalidOperationException: Staged fault for the demo."));
            Assert.That(eur.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(eur.GetProperty("curve").GetArrayLength(), Is.EqualTo(10));
        });
    }

    [TestCase("USD")]
    [TestCase("GBP")]
    [TestCase("JPY")]
    public async Task The_other_three_are_healthy(string currency)
    {
        var entry = Entry(await Book(), currency);

        Assert.Multiple(() =>
        {
            Assert.That(entry.GetProperty("faulted").GetBoolean(), Is.False);
            Assert.That(entry.GetProperty("fault").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(entry.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(entry.GetProperty("curve").GetArrayLength(), Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task The_fault_text_has_no_stack_trace()
    {
        var text = await (await ApiFixture.Client.GetAsync("/api/book")).Content.ReadAsStringAsync();

        Assert.That(text, Does.Not.Contain(" at ").And.Not.Contain("StackTrace").And.Not.Contain(".cs:"));
    }

    [TestCase("POST")]
    [TestCase("PUT")]
    [TestCase("DELETE")]
    public async Task The_book_is_read_only(string method)
    {
        var response = await ApiFixture.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/book"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task Two_reads_give_the_same_bytes()
    {
        var first = await (await ApiFixture.Client.GetAsync("/api/book")).Content.ReadAsStringAsync();
        var second = await (await ApiFixture.Client.GetAsync("/api/book")).Content.ReadAsStringAsync();

        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public async Task Response_matches_the_golden_file()
    {
        var actual = await (await ApiFixture.Client.GetAsync("/api/book")).Content.ReadAsStringAsync();
        var golden = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "response-book.json"));

        Assert.That(
            JsonSerializer.Serialize(JsonDocument.Parse(actual).RootElement),
            Is.EqualTo(JsonSerializer.Serialize(JsonDocument.Parse(golden).RootElement)));
    }
}
