using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class LiveCurveIdentityTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    [Test]
    public void Currency_is_USD_by_default_and_the_given_name_otherwise()
    {
        Assert.That(LiveCurve.Start(Start).Live!.Currency, Is.EqualTo("USD"));
        Assert.That(LiveCurve.Start(Start, currency: "EUR").Live!.Currency, Is.EqualTo("EUR"));
    }

    [Test]
    public void A_restored_curve_has_the_currency_it_was_restored_for()
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"identity-{Guid.NewGuid():N}.json");
        try
        {
            LiveCurve.Start(Start, GapFill.LogLinear, path, "JPY").Live!.StopAsync().Wait(Token);

            Assert.That(LiveCurve.Restore(path, "JPY").Live!.Currency, Is.EqualTo("JPY"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void A_file_saved_with_a_lower_case_currency_restores_for_the_upper_case_name()
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"identity-{Guid.NewGuid():N}.json");
        try
        {
            var live = LiveCurve.Start(Start).Live!;
            SnapshotFile.Save(path, live.GetSnapshot(), "eur");

            Assert.That(LiveCurve.Restore(path, "EUR").Live!.Currency, Is.EqualTo("EUR"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void The_currency_name_is_upper_cased_and_an_unsupported_one_throws()
    {
        Assert.That(LiveCurve.Start(Start, currency: "eur").Live!.Currency, Is.EqualTo("EUR"));
        Assert.That(() => LiveCurve.Start(Start, currency: "CHF"), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task IsStopped_is_false_while_running_and_true_after_a_normal_stop()
    {
        var live = LiveCurve.Start(Start).Live!;
        Assert.That(live.IsStopped, Is.False);

        await live.StopAsync().WaitAsync(Token);

        Assert.That(live.IsStopped, Is.True);
    }

    [Test]
    [CancelAfter(30_000)]
    public void IsStopped_is_true_after_a_fault()
    {
        var live = LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) => throw new InvalidOperationException("boom")).Live!;

        Assert.That(async () => await live.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token),
            Throws.TypeOf<InvalidOperationException>());
        Assert.That(SpinWait.SpinUntil(() => live.IsStopped, TimeSpan.FromSeconds(10)), Is.True);
    }
}
