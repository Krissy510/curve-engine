using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class LiveCurveTests
{
    // CancelAfter only signals this token, so every wait here uses it. A stuck worker then fails the test.
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static Task Send(LiveCurve live, SwapQuote quote) => live.Publish(quote).AsTask().WaitAsync(Token);

    private static Task Stop(LiveCurve live) => live.StopAsync().WaitAsync(Token);

    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    [Test]
    public void Start_gives_version_1_with_the_starting_quotes()
    {
        var live = LiveCurve.Start(Start).Live!;

        Assert.Multiple(() =>
        {
            Assert.That(live.GetSnapshot().Version, Is.EqualTo(1));
            Assert.That(live.GetSnapshot().Quotes, Is.EqualTo(Start));
            Assert.That(live.LastRejection, Is.Null);
        });
    }

    [Test]
    public void Bad_starting_quotes_return_an_error_and_no_live_curve()
    {
        var result = LiveCurve.Start([new SwapQuote(2, 0.04)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Live, Is.Null);
            Assert.That(result.Error!.Kind, Is.EqualTo(CurveErrorKind.MissingYearOne));
        });
    }

    [Test]
    public void A_null_list_of_starting_quotes_throws()
    {
        Assert.Throws<ArgumentNullException>(() => LiveCurve.Start(null!));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_published_quote_shows_up_in_the_current_snapshot_after_stop()
    {
        var live = LiveCurve.Start(Start).Live!;

        await Send(live, new SwapQuote(5, 0.044));
        await Stop(live);

        Assert.Multiple(() =>
        {
            Assert.That(live.GetSnapshot().Version, Is.GreaterThan(1));
            Assert.That(live.GetSnapshot().Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.044));
            Assert.That(live.GetSnapshot().Quotes, Has.Count.EqualTo(4));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_bad_quote_is_rejected_and_the_last_good_snapshot_stays()
    {
        var live = LiveCurve.Start(Start).Live!;
        var first = live.GetSnapshot();

        await Send(live, new SwapQuote(5, 1.5));
        await Stop(live);

        Assert.Multiple(() =>
        {
            Assert.That(live.GetSnapshot(), Is.SameAs(first));
            Assert.That(live.LastRejection!.Error.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
            Assert.That(live.LastRejection.Batch, Is.EqualTo(new[] { new SwapQuote(5, 1.5) }));
        });
    }

    [Test]
    public void A_null_quote_throws()
    {
        var live = LiveCurve.Start(Start).Live!;

        Assert.Throws<ArgumentNullException>(() => live.Publish(null!));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task More_quotes_than_the_queue_holds_all_get_through_and_the_last_one_wins()
    {
        var live = LiveCurve.Start(Start).Live!;
        var total = LiveCurve.QueueSize * 5;

        for (var i = 1; i <= total; i++)
            await Send(live, new SwapQuote(5, 0.03 + i * 1e-7));
        await Stop(live);

        Assert.That(live.GetSnapshot().Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.03 + total * 1e-7));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_batch_never_holds_more_than_the_cap()
    {
        var sizes = new List<int>();
        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (snapshot, batch, gapFill) =>
        {
            sizes.Add(batch.Count);
            entered.Set();
            gate.Wait(Token);
            return BatchUpdate.Apply(snapshot, batch, gapFill);
        }).Live!;

        try
        {
            // The worker takes the first quote and waits at the gate, so the queue can fill behind it.
            await Send(live, new SwapQuote(5, 0.04));
            entered.Wait(Token);
            for (var i = 0; i < LiveCurve.QueueSize; i++)
                await Send(live, new SwapQuote(5, 0.04));
        }
        finally
        {
            gate.Set();
        }
        await Stop(live);

        Assert.That(sizes, Is.EqualTo(new[] { 1, LiveCurve.MaxBatchSize }));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Publish_after_a_normal_stop_throws()
    {
        var live = LiveCurve.Start(Start).Live!;
        await Stop(live);

        Assert.That(async () => await Send(live, new SwapQuote(5, 0.04)),
            Throws.TypeOf<System.Threading.Channels.ChannelClosedException>());
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task An_unexpected_failure_in_the_worker_comes_out_of_StopAsync_and_later_publishes_fail()
    {
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) => throw new InvalidOperationException("boom")).Live!;

        await Send(live, new SwapQuote(5, 0.04));

        Assert.That(async () => await Stop(live), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("boom"));
        Assert.That(async () => await Send(live, new SwapQuote(5, 0.04)), Throws.InstanceOf<Exception>());
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_worker_failure_releases_a_sender_that_is_waiting_on_a_full_queue()
    {
        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) =>
        {
            entered.Set();
            gate.Wait(Token);
            throw new InvalidOperationException("boom");
        }).Live!;

        try
        {
            // The worker takes the first quote and waits at the gate. Fill the queue behind it,
            // then start one more send, which has to wait for room.
            await Send(live, new SwapQuote(5, 0.04));
            entered.Wait(Token);
            for (var i = 0; i < LiveCurve.QueueSize; i++)
                await Send(live, new SwapQuote(5, 0.04));
            var waitingSend = Send(live, new SwapQuote(5, 0.04));
            Assert.That(waitingSend.IsCompleted, Is.False, "the queue should be full");

            gate.Set();

            // Nobody has called StopAsync, so only the worker's own failure can release it.
            Assert.That(async () => await waitingSend, Throws.TypeOf<System.Threading.Channels.ChannelClosedException>());
            Assert.That(async () => await Stop(live), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("boom"));
        }
        finally
        {
            gate.Set();
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task PublishAndWait_returns_the_snapshot_that_holds_the_quote()
    {
        var live = LiveCurve.Start(Start).Live!;

        var result = await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token);
        await Stop(live);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection, Is.Null);
            Assert.That(result.Snapshot!.Quotes, Does.Contain(new SwapQuote(5, 0.044)));
            Assert.That(result.Snapshot.Version, Is.GreaterThan(1));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task PublishAndWait_returns_the_rejection_for_a_bad_quote()
    {
        var live = LiveCurve.Start(Start).Live!;
        var first = live.GetSnapshot();

        var result = await live.PublishAndWait(new SwapQuote(5, 1.5)).WaitAsync(Token);
        await Stop(live);

        Assert.Multiple(() =>
        {
            Assert.That(result.Snapshot, Is.Null);
            Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
            Assert.That(live.GetSnapshot(), Is.SameAs(first));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_good_quote_in_the_same_batch_as_a_bad_one_gets_the_rejection()
    {
        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var calls = 0;
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (snapshot, batch, gapFill) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.Set();
                gate.Wait(Token);
            }
            return BatchUpdate.Apply(snapshot, batch, gapFill);
        }).Live!;

        try
        {
            // The worker holds the first quote at the gate, so the next two wait in the queue and share a batch.
            var first = live.PublishAndWait(new SwapQuote(5, 0.04));
            entered.Wait(Token);
            var good = live.PublishAndWait(new SwapQuote(2, 0.0391));
            var bad = live.PublishAndWait(new SwapQuote(5, 1.5));
            gate.Set();

            var results = await Task.WhenAll(first, good, bad).WaitAsync(Token);

            Assert.Multiple(() =>
            {
                Assert.That(results[0].Snapshot, Is.Not.Null);
                Assert.That(results[1].Rejection, Is.Not.Null);
                Assert.That(results[2].Rejection, Is.SameAs(results[1].Rejection));
            });
        }
        finally
        {
            gate.Set();
        }
        await Stop(live);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_null_quote_in_PublishAndWait_throws()
    {
        var live = LiveCurve.Start(Start).Live!;

        Assert.Throws<ArgumentNullException>(() => live.PublishAndWait(null!));
        await Stop(live);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_worker_failure_fails_every_sender_waiting_for_an_answer()
    {
        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) =>
        {
            entered.Set();
            gate.Wait(Token);
            throw new InvalidOperationException("boom");
        }).Live!;

        try
        {
            // One answer is in the batch the worker holds, and one is still in the queue.
            var inBatch = live.PublishAndWait(new SwapQuote(5, 0.04));
            entered.Wait(Token);
            var inQueue = live.PublishAndWait(new SwapQuote(5, 0.041));
            gate.Set();

            Assert.That(async () => await inBatch.WaitAsync(Token), Throws.TypeOf<InvalidOperationException>());
            Assert.That(async () => await inQueue.WaitAsync(Token), Throws.TypeOf<InvalidOperationException>());
        }
        finally
        {
            gate.Set();
        }
        Assert.That(async () => await Stop(live), Throws.TypeOf<InvalidOperationException>());
    }
}
