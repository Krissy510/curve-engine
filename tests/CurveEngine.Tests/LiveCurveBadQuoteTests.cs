using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>A bad live batch must leave the last good snapshot alone. All quotes are synthetic.</summary>
public class LiveCurveBadQuoteTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private static IEnumerable<TestCaseData> BadBatches()
    {
        yield return new TestCaseData(new[] { new SwapQuote(5, double.NaN) }, CurveErrorKind.InvalidRate).SetName("NaN rate");
        yield return new TestCaseData(new[] { new SwapQuote(5, double.PositiveInfinity) }, CurveErrorKind.InvalidRate).SetName("Infinite rate");
        yield return new TestCaseData(new[] { new SwapQuote(5, double.NegativeInfinity) }, CurveErrorKind.InvalidRate).SetName("Negative infinite rate");
        yield return new TestCaseData(new[] { new SwapQuote(5, 3.0) }, CurveErrorKind.InvalidRate).SetName("Percent typed as a whole number");
        yield return new TestCaseData(new[] { new SwapQuote(5, -1.0) }, CurveErrorKind.InvalidRate).SetName("Rate of minus 100 percent");
        yield return new TestCaseData(new[] { new SwapQuote(0, 0.04) }, CurveErrorKind.InvalidYear).SetName("Zero years");
        yield return new TestCaseData(new[] { new SwapQuote(-3, 0.04) }, CurveErrorKind.InvalidYear).SetName("Negative years");
        yield return new TestCaseData(new[] { new SwapQuote(52, 0.04) }, CurveErrorKind.InvalidYear).SetName("Year past 51");
        // Valid rate, but the year-5 factor would be negative, so the bootstrap fails.
        yield return new TestCaseData(new[] { new SwapQuote(5, 0.39) }, CurveErrorKind.InvalidFactor).SetName("Rate that gives a non-positive factor");
    }

    [TestCaseSource(nameof(BadBatches))]
    public void A_bad_batch_is_rejected_with_a_message_and_the_start_snapshot_is_unchanged(SwapQuote[] batch, CurveErrorKind kind)
    {
        var start = Build();

        var result = BatchUpdate.Apply(start, batch, GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Snapshot, Is.Null);
            Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(kind));
            Assert.That(result.Rejection.Error.Message, Is.Not.Empty);
            Assert.That(start.Quotes, Is.EqualTo(Start));
            Assert.That(start.Version, Is.EqualTo(1));
        });
    }

    [TestCaseSource(nameof(BadBatches))]
    [CancelAfter(30_000)]
    public async Task A_bad_live_quote_leaves_the_last_good_snapshot_and_the_curve_keeps_working(SwapQuote[] batch, CurveErrorKind kind)
    {
        var live = LiveCurve.Start(Start).Live!;
        try
        {
            var first = live.GetSnapshot();

            var result = await live.PublishAndWait(batch[^1]).WaitAsync(Token);

            Assert.Multiple(() =>
            {
                Assert.That(result.Snapshot, Is.Null);
                Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(kind));
                Assert.That(live.GetSnapshot(), Is.SameAs(first));
            });

            var good = await live.PublishAndWait(new SwapQuote(5, 0.041)).WaitAsync(Token);
            Assert.That(good.Snapshot!.Version, Is.EqualTo(2));
        }
        finally
        {
            await StopQuietly(live);
        }
    }

    [Test]
    public void A_good_quote_beside_a_bad_one_rejects_the_whole_batch()
    {
        var start = Build();

        var result = BatchUpdate.Apply(start, [new SwapQuote(2, 0.0391), new SwapQuote(5, double.NaN)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Snapshot, Is.Null);
            Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
            Assert.That(start.Quotes, Is.EqualTo(Start));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_good_and_a_bad_quote_in_one_live_batch_are_both_rejected_and_the_good_one_is_not_applied()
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
            var bad = live.PublishAndWait(new SwapQuote(5, double.NaN));
            gate.Set();

            var results = await Task.WhenAll(first, good, bad).WaitAsync(Token);

            Assert.Multiple(() =>
            {
                Assert.That(results[0].Snapshot, Is.Not.Null);
                Assert.That(results[1].Rejection, Is.Not.Null);
                Assert.That(results[2].Rejection, Is.SameAs(results[1].Rejection));
            });

            // The year-2 quote from the rejected batch was not applied, and the curve still takes a good quote.
            var after = await live.PublishAndWait(new SwapQuote(5, 0.041)).WaitAsync(Token);
            Assert.That(after.Snapshot!.Quotes.Single(quote => quote.Years == 2).Rate, Is.EqualTo(0.039));
        }
        finally
        {
            gate.Set();
            await StopQuietly(live);
        }
    }

    [Test]
    public void A_batch_that_gives_a_non_positive_factor_is_rejected()
    {
        // Year 1 at -50% gives a factor of 2. A 50% year-2 quote then needs a factor of exactly 0.
        var start = Snapshot([new(1, 0.03)]);

        var result = BatchUpdate.Apply(start, [new SwapQuote(1, -0.5), new SwapQuote(2, 0.5)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(CurveErrorKind.InvalidFactor));
            Assert.That(start.Version, Is.EqualTo(1));
        });
    }

    [Test]
    public void The_same_year_twice_in_one_batch_is_not_an_error_the_later_quote_wins()
    {
        var result = BatchUpdate.Apply(
            Build(), [new SwapQuote(5, 0.05), new SwapQuote(5, 0.041)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection, Is.Null);
            Assert.That(result.Snapshot!.Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.041));
        });
    }

    // Runs in a finally, so a failed assertion or a cancelled test does not leave the worker running.
    // It does not use the test's token, which may already be cancelled, and it never waits for more than a few seconds.
    private static async Task StopQuietly(LiveCurve live)
    {
        try
        {
            await live.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
        }
    }

    // Built directly, so no live worker is started that these synchronous tests could not stop.
    private static CurveSnapshot Build() => Snapshot(Start);

    private static CurveSnapshot Snapshot(SwapQuote[] quotes) => new(Curve.Build(quotes).Curve!, quotes, 1);
}
