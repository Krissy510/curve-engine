using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class BatchUpdateTests
{
    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private static CurveSnapshot StartSnapshot() =>
        new(Curve.Build(Start).Curve!, Start, 1);

    [Test]
    public void Merge_keeps_the_latest_quote_for_a_year_and_leaves_other_years()
    {
        var merged = BatchUpdate.Merge(Start, [new SwapQuote(5, 0.041)]);

        Assert.That(merged, Is.EqualTo(new SwapQuote[] { new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.041) }));
    }

    [Test]
    public void Merge_takes_the_later_of_two_quotes_for_the_same_year_in_one_batch()
    {
        var merged = BatchUpdate.Merge(Start, [new SwapQuote(5, 0.041), new SwapQuote(5, 0.042)]);

        Assert.That(merged.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.042));
    }

    [Test]
    public void Merge_adds_a_new_year_and_returns_year_order()
    {
        var merged = BatchUpdate.Merge(Start, [new SwapQuote(10, 0.04)]);

        Assert.That(merged.Select(quote => quote.Years), Is.EqualTo(new[] { 1, 2, 3, 5, 10 }));
    }

    [Test]
    public void Merge_throws_on_a_null_quote()
    {
        Assert.Throws<ArgumentNullException>(() => BatchUpdate.Merge(Start, [null!]));
    }

    [Test]
    public void A_lone_quote_updates_the_curve_without_resending_the_other_years()
    {
        var result = BatchUpdate.Apply(StartSnapshot(), [new SwapQuote(5, 0.044)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection, Is.Null);
            Assert.That(result.Snapshot!.Version, Is.EqualTo(2));
            Assert.That(result.Snapshot.Quotes, Has.Count.EqualTo(4));
            Assert.That(result.Snapshot.Curve.FactorAt(1), Is.EqualTo(1 / 1.04).Within(1e-12));
            Assert.That(result.Snapshot.Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.044));

            // The new 5-year quote prices back to 1 on the published curve: rate x sum of factors + last factor = 1.
            var curve = result.Snapshot.Curve;
            var sumOfFactors = Enumerable.Range(1, 5).Sum(curve.FactorAt);
            Assert.That(0.044 * sumOfFactors + curve.FactorAt(5), Is.EqualTo(1).Within(1e-12));
        });
    }

    [Test]
    public void A_quote_with_an_unchanged_rate_still_publishes_a_new_version()
    {
        var result = BatchUpdate.Apply(StartSnapshot(), [new SwapQuote(5, 0.039)], GapFill.LogLinear);

        Assert.That(result.Snapshot!.Version, Is.EqualTo(2));
    }

    [Test]
    public void A_bad_batch_is_rejected_with_the_reason_and_the_batch()
    {
        var bad = new SwapQuote(5, 1.5);

        var result = BatchUpdate.Apply(StartSnapshot(), [new SwapQuote(2, 0.0391), bad], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(result.Snapshot, Is.Null);
            Assert.That(result.Rejection!.Error.Kind, Is.EqualTo(CurveErrorKind.InvalidRate));
            Assert.That(result.Rejection.Batch, Does.Contain(bad));
        });
    }

    [Test]
    public void After_a_rejection_the_next_good_batch_starts_from_the_last_good_snapshot()
    {
        var start = StartSnapshot();
        var rejected = BatchUpdate.Apply(start, [new SwapQuote(2, 0.0391), new SwapQuote(5, 1.5)], GapFill.LogLinear);
        Assert.That(rejected.Snapshot, Is.Null);

        var next = BatchUpdate.Apply(start, [new SwapQuote(5, 0.041)], GapFill.LogLinear).Snapshot!;

        Assert.Multiple(() =>
        {
            Assert.That(next.Version, Is.EqualTo(2));
            Assert.That(next.Quotes.Single(quote => quote.Years == 2).Rate, Is.EqualTo(0.039), "the bad batch's 2-year quote is not kept");
        });
    }

    [Test]
    public void The_snapshot_it_started_from_does_not_change()
    {
        var start = StartSnapshot();

        BatchUpdate.Apply(start, [new SwapQuote(5, 0.044)], GapFill.LogLinear);

        Assert.Multiple(() =>
        {
            Assert.That(start.Version, Is.EqualTo(1));
            Assert.That(start.Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.039));
        });
    }

    [Test]
    public void The_gap_fill_method_is_used()
    {
        var logLinear = BatchUpdate.Apply(StartSnapshot(), [new SwapQuote(5, 0.04)], GapFill.LogLinear).Snapshot!;
        var linear = BatchUpdate.Apply(StartSnapshot(), [new SwapQuote(5, 0.04)], GapFill.Linear).Snapshot!;

        Assert.Multiple(() =>
        {
            Assert.That(logLinear.Curve.GapFill, Is.EqualTo(GapFill.LogLinear));
            Assert.That(linear.Curve.GapFill, Is.EqualTo(GapFill.Linear));
        });
    }

    [Test]
    public void A_version_at_the_maximum_throws_and_does_not_wrap_negative()
    {
        var curve = Curve.Build([new SwapQuote(1, 0.04)]).Curve!;
        var last = new CurveSnapshot(curve, [new SwapQuote(1, 0.04)], int.MaxValue);

        Assert.Throws<OverflowException>(() => BatchUpdate.Apply(last, [new SwapQuote(1, 0.05)], GapFill.LogLinear));
    }
}
