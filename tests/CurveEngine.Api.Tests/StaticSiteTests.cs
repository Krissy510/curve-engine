using Microsoft.AspNetCore.Hosting;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CurveEngine.Api.Tests;

/// <summary>The page is served from wwwroot with a fallback to index.html. These tests use their own small wwwroot.</summary>
public class StaticSiteTests
{
    private const string IndexMarker = "<title>test page</title>";
    private string _webRoot = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void Start()
    {
        _webRoot = Path.Combine(Path.GetTempPath(), "curve-engine-wwwroot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), $"<!doctype html><html><head>{IndexMarker}</head></html>");
        File.WriteAllText(Path.Combine(_webRoot, "theme.js"), "var theme = 1;");
        File.WriteAllText(Path.Combine(_webRoot, "assets", "index-abc123.js"), "console.log('hello');");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseWebRoot(_webRoot));
        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public void Stop()
    {
        _client.Dispose();
        _factory.Dispose();
        Directory.Delete(_webRoot, recursive: true);
    }

    [Test]
    public async Task Root_ServesIndexHtml_WithNoCache()
    {
        var response = await _client.GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(IndexMarker));
        Assert.That(response.Headers.CacheControl?.NoCache, Is.True);
    }

    [Test]
    public async Task UnknownPagePath_FallsBackToIndexHtml()
    {
        var response = await _client.GetAsync("/what-if/usd");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(IndexMarker));
    }

    [Test]
    public async Task HashedAsset_GetsLongCache()
    {
        var response = await _client.GetAsync("/assets/index-abc123.js");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.ToString(), Is.EqualTo("public, max-age=31536000, immutable"));
    }

    [Test]
    public async Task OtherStaticFile_GetsNoCache()
    {
        var response = await _client.GetAsync("/theme.js");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoCache, Is.True);
    }

    [Test]
    public async Task MissingFile_Is404_NotIndexHtml()
    {
        var response = await _client.GetAsync("/assets/missing-abc123.js");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain(IndexMarker));
    }

    [TestCase("/api/nope")]
    [TestCase("/api/nope.json")]
    [TestCase("/api")]
    public async Task UnknownApiPath_Is404Json_NotIndexHtml(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain(IndexMarker));
    }

    [Test]
    public async Task PostOnGetOnlyBook_Is405()
    {
        var response = await _client.PostAsync("/api/book", new StringContent("{}"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [TestCase("POST")]
    [TestCase("PUT")]
    [TestCase("DELETE")]
    public async Task UnknownApiPath_IsJson404_ForAnyMethod(string method)
    {
        var response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/nope"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
    }

    [Test]
    public async Task GetOnPostOnlyValuations_Is405()
    {
        var response = await _client.GetAsync("/api/valuations");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task ApiStillWorks_NextToThePage()
    {
        var response = await _client.GetAsync("/api/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("/")]
    [TestCase("/assets/index-abc123.js")]
    [TestCase("/api/health")]
    [TestCase("/api/nope")]
    [TestCase("/missing.js")]
    public async Task EveryResponse_HasSecurityHeaders(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
        Assert.That(response.Headers.GetValues("Referrer-Policy"), Is.EqualTo(new[] { "no-referrer" }));
        Assert.That(response.Headers.GetValues("Content-Security-Policy"), Is.EqualTo(new[] { "default-src 'self'" }));
    }

    [Test]
    public async Task ErrorResponse_KeepsSecurityHeaders()
    {
        // A body over the limit is refused with a 413 that the request log middleware rewrites.
        var response = await _client.PostAsync("/api/valuations", new StringContent(new string('x', 20 * 1024)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(response.Headers.Contains("X-Content-Type-Options"), Is.True);
    }

    [Test]
    public async Task IndexHtml_IsCompressed_WhenTheClientAsks()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptEncoding.ParseAdd("gzip");

        var response = await _client.SendAsync(request);

        Assert.That(response.Content.Headers.ContentEncoding, Does.Contain("gzip"));
    }
}
