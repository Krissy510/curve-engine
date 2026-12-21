using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CurveEngine.Api.Tests;

public class RequestLogMiddlewareTests
{
    // DefaultHttpContext never reports a started response, so the test says it did.
    private sealed class StartedResponse : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class CapturingLogger : ILogger<RequestLogMiddleware>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    private static async Task<(DefaultHttpContext Context, string Body)> Run(RequestDelegate next, CapturingLogger? logger = null)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();
        await new RequestLogMiddleware(next, logger ?? new CapturingLogger()).InvokeAsync(context);
        context.Response.Body.Position = 0;
        return (context, Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray()));
    }

    [Test]
    public async Task An_unexpected_exception_becomes_a_plain_500_with_no_details()
    {
        var (context, body) = await Run(_ => throw new InvalidOperationException("secret-detail"));

        Assert.That(context.Response.StatusCode, Is.EqualTo(500));
        Assert.That(body, Does.Contain("Something went wrong."));
        Assert.That(body, Does.Not.Contain("secret-detail"));
        Assert.That(body, Does.Not.Contain("InvalidOperationException"));
        Assert.That(context.Items["errorKind"], Is.EqualTo("UnexpectedError"));
    }

    [TestCase(400)]
    [TestCase(413)]
    public async Task A_server_refusal_keeps_its_status_and_hides_its_text(int status)
    {
        var (context, body) = await Run(_ => throw new BadHttpRequestException("secret-detail", status));

        Assert.That(context.Response.StatusCode, Is.EqualTo(status));
        Assert.That(body, Does.Not.Contain("secret-detail"));
        Assert.That(context.Items["errorKind"], Is.EqualTo("BadRequest"));
    }

    [Test]
    public void A_client_abort_is_logged_with_a_kind_and_the_exception_still_propagates()
    {
        var logger = new CapturingLogger();
        using var cts = new CancellationTokenSource();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.RequestAborted = cts.Token;
        context.Response.Body = new MemoryStream();
        var middleware = new RequestLogMiddleware(
            _ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            },
            logger);

        Assert.ThrowsAsync<OperationCanceledException>(() => middleware.InvokeAsync(context));

        Assert.That(logger.Lines, Has.Count.EqualTo(1));
        Assert.That(logger.Lines[0], Does.Contain("ClientAborted").And.Contain("499"));
    }

    [Test]
    public void A_failure_after_the_response_started_is_still_logged_and_propagates()
    {
        var logger = new CapturingLogger();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Features.Set<IHttpResponseFeature>(new StartedResponse());
        context.Response.Body = new MemoryStream();
        var middleware = new RequestLogMiddleware(
            async c =>
            {
                await c.Response.WriteAsync("partial");
                throw new InvalidOperationException("late");
            },
            logger);

        Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        Assert.That(logger.Lines, Has.Count.EqualTo(1));
        Assert.That(logger.Lines[0], Does.Contain("ErrorAfterResponseStarted"));
    }

    [Test]
    public async Task Every_handled_request_writes_one_summary_line()
    {
        var logger = new CapturingLogger();
        await Run(_ => Task.CompletedTask, logger);

        Assert.That(logger.Lines, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_cancellation_that_is_not_the_client_is_logged_as_cancelled_and_propagates()
    {
        var logger = new CapturingLogger();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();
        var middleware = new RequestLogMiddleware(_ => throw new TaskCanceledException("library timeout"), logger);

        Assert.ThrowsAsync<TaskCanceledException>(() => middleware.InvokeAsync(context));

        Assert.That(logger.Lines, Has.Count.EqualTo(1));
        Assert.That(logger.Lines[0], Does.Contain("Cancelled"));
    }

    [Test]
    public async Task A_normal_response_passes_through()
    {
        var (context, _) = await Run(c =>
        {
            c.Response.StatusCode = 204;
            return Task.CompletedTask;
        });

        Assert.That(context.Response.StatusCode, Is.EqualTo(204));
    }
}
