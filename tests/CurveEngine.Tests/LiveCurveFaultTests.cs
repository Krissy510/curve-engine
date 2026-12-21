using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class LiveCurveFaultTests
{
    // CancelAfter only signals this token, so every wait here uses it. A stuck worker then fails the test.
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    [Test]
    [CancelAfter(30_000)]
    public async Task A_healthy_curve_has_no_fault_even_after_a_rejected_batch_and_a_normal_stop()
    {
        var live = LiveCurve.Start(Start).Live!;

        Assert.That(live.Fault, Is.Null);

        // 100% is not a valid rate, so this batch is rejected. A rejection is not a fault.
        var rejected = await live.PublishAndWait(new SwapQuote(5, 1.0)).WaitAsync(Token);
        Assert.That(rejected.Rejection, Is.Not.Null);
        Assert.That(live.Fault, Is.Null);

        await live.StopAsync().WaitAsync(Token);
        Assert.That(live.Fault, Is.Null);
    }

    [Test]
    [CancelAfter(30_000)]
    public void A_failed_save_sets_Fault_and_keeps_the_last_saved_snapshot()
    {
        var saves = 0;
        var boom = new IOException("disk full");
        var live = LiveCurve.Start(Start, GapFill.LogLinear, BatchUpdate.Apply, _ =>
        {
            if (++saves == 2)
                throw boom;
        }).Live!;

        Assert.That(async () => await live.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token),
            Throws.TypeOf<IOException>());

        Assert.Multiple(() =>
        {
            Assert.That(live.Fault, Is.SameAs(boom));
            Assert.That(live.GetSnapshot().Version, Is.EqualTo(1));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public void Fault_is_the_same_exception_StopAsync_throws()
    {
        var boom = new InvalidOperationException("boom");
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) => throw boom).Live!;

        Assert.That(async () => await live.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token),
            Throws.TypeOf<InvalidOperationException>());

        Assert.That(live.Fault, Is.SameAs(boom));
        var later = Assert.ThrowsAsync<System.Threading.Channels.ChannelClosedException>(
            async () => await live.Publish(new SwapQuote(5, 0.04)).AsTask().WaitAsync(Token));
        Assert.That(later!.InnerException, Is.SameAs(boom));
        var thrown = Assert.ThrowsAsync<InvalidOperationException>(async () => await live.StopAsync().WaitAsync(Token));
        Assert.That(thrown, Is.SameAs(boom));
    }
}
