namespace CurveEngine.Api;

/// <summary>Cache-Control values for the static page.</summary>
public static class StaticSite
{
    public const string ImmutableCache = "public, max-age=31536000, immutable";
    public const string NoCache = "no-cache";
}

/// <summary>
/// Adds three security headers to every response. <c>default-src 'self'</c> lets the page load scripts, styles and
/// connections only from its own origin, which is all it needs (one container serves the page and the API).
/// The headers are added when the response starts, so they survive a response that was cleared and rewritten after an error.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public const string ContentSecurityPolicy = "default-src 'self'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers["Referrer-Policy"] = "no-referrer";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
