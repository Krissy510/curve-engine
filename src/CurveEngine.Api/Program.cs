global using CurveEngine;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Timeouts;
using CurveEngine.Api;

var builder = WebApplication.CreateBuilder(args);

// Cloud Run tells the container which port to listen on with PORT. ASP.NET Core does not read it by itself.
var port = builder.Configuration["PORT"];
if (!string.IsNullOrEmpty(port))
    builder.WebHost.UseUrls($"http://+:{port}");

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
// Five seconds. The setting exists so a test can use a short one. The library cannot be cancelled,
// so this only ends a slow upload; the input limits are the real protection against slow maths.
builder.Services.AddRequestTimeouts();
// Read when the options are first used, so a test host's setting is seen (top-level code runs too early for that).
builder.Services.AddOptions<RequestTimeoutOptions>().Configure<IConfiguration>((options, configuration) =>
    options.DefaultPolicy = new RequestTimeoutPolicy
    {
        Timeout = TimeSpan.FromSeconds(configuration.GetValue("RequestTimeoutSeconds", 5.0)),
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
        WriteTimeoutResponse = context =>
        {
            context.Items[RequestLogMiddleware.ErrorKindItem] = "Timeout";
            return Results.Problem("The request took too long.", statusCode: StatusCodes.Status504GatewayTimeout)
                .ExecuteAsync(context);
        }
    });

builder.Services.AddResponseCompression();

var book = await BookSeed.CreateAsync();

var app = builder.Build();

// The staged fault comes back from StopAsync as an AggregateException. It is expected, so it is swallowed.
app.Lifetime.ApplicationStopped.Register(() =>
{
    try
    {
        book.StopAsync().GetAwaiter().GetResult();
    }
    catch (AggregateException)
    {
    }
});

var TooLargeText = $"The body is over {ValuationLimits.MaxBodyBytes / 1024} KB.";

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseResponseCompression();
app.UseMiddleware<RequestLogMiddleware>();
app.UseRequestTimeouts();
// The built page (web/dist is copied to wwwroot in the Docker image). Vite puts a content hash in the names under
// /assets, so those never change and can be cached for a year. Every other file (index.html, theme.js) must be re-checked.
// Runs when no endpoint matched and nothing was written (the status is still 404). Static files run inside this, so a real
// file is already served. A known API path with the wrong method has an endpoint (the router's 405), so it is left alone.
// - An unknown /api path, with any method, is a JSON 404 and never the page.
// - A GET or HEAD for a path without a file extension is a page route the browser handles, so it gets index.html.
// - Anything else (a missing file such as /missing.js) stays a plain 404.
app.Use(async (context, next) =>
{
    await next(context);
    if (context.GetEndpoint() is not null
        || context.Response.StatusCode != StatusCodes.Status404NotFound
        || context.Response.HasStarted)
        return;

    var path = context.Request.Path;
    if (path.StartsWithSegments("/api"))
    {
        context.Items[RequestLogMiddleware.ErrorKindItem] = "NotFound";
        await Results.Problem("No such API path.", statusCode: StatusCodes.Status404NotFound).ExecuteAsync(context);
        return;
    }

    var index = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
    if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && !Path.HasExtension(path.Value) && index.Exists)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = StaticSite.NoCache;
        await context.Response.SendFileAsync(index);
    }
});
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
        context.Context.Request.Path.StartsWithSegments("/assets") ? StaticSite.ImmutableCache : StaticSite.NoCache
});

app.MapGet("/api/health", () => Results.Ok(new { status = "ready" }));

// Read-only: a request never changes the book, so other methods get 405 from the router.
app.MapGet("/api/book", () => Results.Json(BookMapper.ToResponse(book), JsonOptions.Web));

app.MapPost("/api/valuations", async (HttpContext context) =>
{
    // A declared length over the limit is refused before reading. The read below still stops a chunked body.
    if (context.Request.ContentLength > ValuationLimits.MaxBodyBytes)
        return Problem(context, "BodyTooLarge", StatusCodes.Status413PayloadTooLarge, TooLargeText);

    // Read at most the limit plus one byte, so a chunked body with no Content-Length is stopped too.
    var buffer = new byte[ValuationLimits.MaxBodyBytes + 1];
    var length = 0;
    int read;
    while (length < buffer.Length
        && (read = await context.Request.Body.ReadAsync(buffer.AsMemory(length), context.RequestAborted)) > 0)
        length += read;
    if (length > ValuationLimits.MaxBodyBytes)
        return Problem(context, "BodyTooLarge", StatusCodes.Status413PayloadTooLarge, TooLargeText);

    ValuationRequest? request;
    try
    {
        request = JsonSerializer.Deserialize<ValuationRequest>(buffer.AsSpan(0, length), JsonOptions.Web);
    }
    catch (JsonException)
    {
        return Problem(context, "MalformedJson", StatusCodes.Status400BadRequest, "The request is not valid JSON.");
    }

    if (request is null)
        return Problem(context, "EmptyBody", StatusCodes.Status400BadRequest, "The request body is empty.");

    var breach = ValuationLimits.Check(request);
    if (breach is not null)
        return Problem(context, "OverLimit", StatusCodes.Status400BadRequest, breach);

    var result = ValuationMapper.ToSwap(request).ValueOnQuotes(
        ValuationMapper.ToQuotes(request), ValuationMapper.ToGapFill(request), request.IncludeRisk ?? true);

    if (result.Curve is null)
    {
        context.Items[RequestLogMiddleware.ErrorKindItem] = ValuationMapper.ErrorKind(result);
        return Results.Json(
            ValuationMapper.ToErrorResponse(result, request), JsonOptions.Web,
            statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    var response = ValuationMapper.ToResponse(result);
    if (response is null)
    {
        context.Items[RequestLogMiddleware.ErrorKindItem] = ValuationMapper.UnrepresentableKind;
        return Results.Json(
            ValuationMapper.UnrepresentableError(), JsonOptions.Web, statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    return Results.Json(response, JsonOptions.Web);
});

app.Run();

static IResult Problem(HttpContext context, string kind, int status, string detail)
{
    context.Items[RequestLogMiddleware.ErrorKindItem] = kind;
    return Results.Problem(detail, statusCode: status);
}

/// <summary>Lets the tests start the app.</summary>
public partial class Program;

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}
