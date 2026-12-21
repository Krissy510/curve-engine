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
        yield return new TestCaseData(new[] { new SwapQuote(2, 0.0391), new(5, double.NaN) }, CurveErrorKind.InvalidRate).SetName("Good quote beside a bad one");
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
        await live.StopAsync().WaitAsync(Token);
    }

    [Test]
    public void A_batch_that_gives_a_non_positive_factor_is_rejected()
    {
        // Year 1 at -50% gives a factor of 2. A 50% year-2 quote then needs a factor of exactly 0.
        var start = LiveCurve.Start([new(1, 0.03)]).Live!.GetSnapshot();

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

    private static CurveSnapshot Build() => LiveCurve.Start(Start).Live!.GetSnapshot();
}
