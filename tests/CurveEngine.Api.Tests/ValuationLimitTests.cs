using System.Net;
using System.Text;

namespace CurveEngine.Api.Tests;

public class ValuationLimitTests
{
    private const string Swap = "\"swap\": {\"years\":1,\"fixedRate\":0.04,\"amount\":1000000}";

    private static string Quotes(int count, int firstYear = 1) =>
        string.Join(",", Enumerable.Range(firstYear, count).Select(y => $$"""{"years":{{y}},"rate":0.04}"""));

    [TestCase("not json")]
    [TestCase("")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("""{ "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [] }""")]
    [TestCase("""{ "quotes": [ null ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":"abc"} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":1e999} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":5000} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":0,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":52,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":0,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":52,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1e16} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1}, "gapFill": "cubic" }""")]
    // Negative or fractional years, and rates just past the wire bound.
    [TestCase("""{ "quotes": [ {"years":-1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1.5,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":-1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1.5,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":1000.5} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":-1000.5} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":1e999,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":-1e16} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":"NaN"} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":"Infinity","amount":1} }""")]
    // A missing number must be a 400, never a silent 0.
    [TestCase("""{ "quotes": [ {"years":1} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"fixedRate":0.04,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"amount":1} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04} }""")]
    [TestCase("""{ "quotes": [ {"years":1,"rate":null} ], "swap": {"years":1,"fixedRate":0.04,"amount":1} }""")]
    public async Task Bad_or_over_limit_input_is_400_problem_details(string json)
    {
        var response = await ApiFixture.PostJson(json);
        var body = await ApiFixture.Json(response);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo(400));
        Assert.That(body.GetProperty("detail").GetString(), Is.Not.Empty);
    }

    [Test]
    public async Task More_than_51_quotes_is_400()
    {
        var response = await ApiFixture.PostJson($$"""{ "quotes": [ {{Quotes(52)}} ], {{Swap}} }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Exactly_51_quotes_is_accepted()
    {
        var response = await ApiFixture.PostJson($$"""{ "quotes": [ {{Quotes(51)}} ], "swap": {"years":51,"fixedRate":0.04,"amount":1000000} }""");
        var body = await ApiFixture.Json(response);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body.GetProperty("curve").GetArrayLength(), Is.EqualTo(51));
    }

    [Test]
    public async Task A_body_over_16_KB_is_413()
    {
        var padding = new string(' ', 17 * 1024);
        var response = await ApiFixture.PostJson($$"""{ "quotes": [ {{Quotes(1)}} ], {{Swap}}, "pad": "{{padding}}" }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
    }

    // No Content-Length, several reads: this is the path that stops an oversized chunked body.
    private sealed class ChunkedContent(byte[] bytes) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            for (var offset = 0; offset < bytes.Length; offset += 1000)
            {
                await stream.WriteAsync(bytes.AsMemory(offset, Math.Min(1000, bytes.Length - offset)));
                await stream.FlushAsync();
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static byte[] BodyOfExactly(int size)
    {
        const string start = """{ "quotes": [ {"years":1,"rate":0.04} ], "swap": {"years":1,"fixedRate":0.04,"amount":1000000} """;
        return Encoding.UTF8.GetBytes(start.PadRight(size - 1) + "}");
    }

    private static async Task<HttpStatusCode> PostChunked(byte[] body)
    {
        var content = new ChunkedContent(body);
        content.Headers.ContentType = new("application/json");
        var response = await ApiFixture.Client.PostAsync("/api/valuations", content);
        return response.StatusCode;
    }

    [Test]
    public async Task A_chunked_body_of_exactly_16_KB_is_accepted() =>
        Assert.That(await PostChunked(BodyOfExactly(ValuationLimits.MaxBodyBytes)), Is.EqualTo(HttpStatusCode.OK));

    [Test]
    public async Task A_chunked_body_of_16_KB_plus_one_byte_is_413() =>
        Assert.That(await PostChunked(BodyOfExactly(ValuationLimits.MaxBodyBytes + 1)), Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));

    [Test]
    public async Task Errors_never_return_a_stack_trace_or_the_request_body()
    {
        var response = await ApiFixture.PostJson("""{ "secret-marker": 1, """);
        var text = await response.Content.ReadAsStringAsync();

        Assert.That(text, Does.Not.Contain("secret-marker"));
        Assert.That(text, Does.Not.Contain(" at "));
        Assert.That(text, Does.Not.Contain("Exception"));
    }
}
