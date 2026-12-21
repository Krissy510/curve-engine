using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class CurveSnapshotTests
{
    [Test]
    public void Quotes_are_a_copy_that_later_changes_to_the_source_do_not_reach()
    {
        var source = new List<SwapQuote> { new(1, 0.04) };
        var curve = Curve.Build(source).Curve!;

        var snapshot = new CurveSnapshot(curve, source, 1);
        source.Add(new SwapQuote(2, 0.05));

        Assert.That(snapshot.Quotes, Has.Count.EqualTo(1));
    }

    [Test]
    public void Quotes_cannot_be_changed_through_the_list()
    {
        var curve = Curve.Build([new SwapQuote(1, 0.04)]).Curve!;
        var snapshot = new CurveSnapshot(curve, [new SwapQuote(1, 0.04)], 1);

        Assert.That(snapshot.Quotes, Is.InstanceOf<System.Collections.ObjectModel.ReadOnlyCollection<SwapQuote>>());
    }

    [Test]
    public void A_null_curve_or_quote_list_throws()
    {
        var curve = Curve.Build([new SwapQuote(1, 0.04)]).Curve!;

        Assert.Throws<ArgumentNullException>(() => new CurveSnapshot(null!, [], 1));
        Assert.Throws<ArgumentNullException>(() => new CurveSnapshot(curve, null!, 1));
    }
}
