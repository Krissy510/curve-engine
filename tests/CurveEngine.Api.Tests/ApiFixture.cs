using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CurveEngine.Api.Tests;

[SetUpFixture]
public class ApiFixture
{
    private static WebApplicationFactory<Program>? _factory;

    public static HttpClient Client => _factory!.CreateClient();

    [OneTimeSetUp]
    public void Start() => _factory = new WebApplicationFactory<Program>();

    [OneTimeTearDown]
    public void Stop() => _factory?.Dispose();

    public static Task<HttpResponseMessage> PostJson(string json) =>
        Client.PostAsync("/api/valuations", new StringContent(json, Encoding.UTF8, "application/json"));

    public static async Task<JsonElement> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>());

    /// <summary>Quotes 4%, 3.9%, 3.85%, 3.9% at years 1, 2, 3, 5 and a $10m 5-year swap paying 3.9% (docs/curve-maths.md).</summary>
    public static string WorkedRequest(double fiveYearRate = 0.039, bool? includeRisk = true, string gapFill = "logLinear") =>
        $$"""
        { "quotes": [ {"years":1,"rate":0.04}, {"years":2,"rate":0.039}, {"years":3,"rate":0.0385}, {"years":5,"rate":{{fiveYearRate.ToString(System.Globalization.CultureInfo.InvariantCulture)}}} ],
          "swap": {"years":5,"fixedRate":0.039,"amount":10000000},
          "gapFill": "{{gapFill}}"{{(includeRisk is null ? "" : $", \"includeRisk\": {includeRisk.ToString()!.ToLowerInvariant()}")}} }
        """;
}
