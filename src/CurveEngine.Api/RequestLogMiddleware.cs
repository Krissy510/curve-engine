using System.Diagnostics;

namespace CurveEngine.Api;

/// <summary>
/// Writes one log line per request: request id, status, latency and the rule name. Never the request body.
/// Also turns any unexpected exception into a plain 500 ProblemDetails with no stack trace and no exception text,
/// and logs it, so a failure is never silent and never leaks details (even in the Development environment).
/// </summary>
public sealed class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> logger)
{
    public const string ErrorKindItem = "errorKind";

    // Not an official status. Common practice (nginx) for "the client closed the request".
    private const int ClientClosedRequestStatus = 499;

    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();
        // The summary line is written in finally, so an abort or a failure after the response started still gets one.
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            // The server refused the request itself (for example a body over its own maximum). Keep its status.
            context.Items[ErrorKindItem] = "BadRequest";
            context.Response.Clear();
            context.Response.StatusCode = ex.StatusCode;
            await Results.Problem("The request was refused.", statusCode: ex.StatusCode).ExecuteAsync(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away. Nothing can be sent, so keep the exception moving and log what we know.
            context.Items[ErrorKindItem] = "ClientAborted";
            if (!context.Response.HasStarted)
                context.Response.StatusCode = ClientClosedRequestStatus;
            throw;
        }
        catch (Exception) when (context.Response.HasStarted)
        {
            context.Items[ErrorKindItem] = "ErrorAfterResponseStarted";
            throw;
        }
        catch (OperationCanceledException)
        {
            // Cancelled, but not by the client and not by the timeout (for example a library's own timeout).
            context.Items[ErrorKindItem] = "Cancelled";
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "request {RequestId} failed with an unexpected error", context.TraceIdentifier);
            context.Items[ErrorKindItem] = "UnexpectedError";
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await Results.Problem("Something went wrong.", statusCode: StatusCodes.Status500InternalServerError)
                .ExecuteAsync(context);
        }
        finally
        {
            logger.LogInformation(
                "request {RequestId} {Method} {Path} {Status} {LatencyMs} {ErrorKind}",
                context.TraceIdentifier, context.Request.Method, context.Request.Path, context.Response.StatusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, context.Items[ErrorKindItem] ?? "");
        }
    }
}
