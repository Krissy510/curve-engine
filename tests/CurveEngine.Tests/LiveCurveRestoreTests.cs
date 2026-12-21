using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>Saving every adopted snapshot and restoring it after a restart. All quotes are synthetic.</summary>
public class LiveCurveRestoreTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] Starting = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private string _folder = null!;
    private string SnapshotPath => Path.Combine(_folder, "snapshot.json");

    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "curve-engine-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    private static Task Stop(LiveCurve live) => live.StopAsync().WaitAsync(Token);

    [Test]
    [CancelAfter(30_000)]
    public async Task A_restored_curve_has_the_same_quotes_version_and_factors()
    {
        var live = LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath).Live!;
        await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token);
        await live.PublishAndWait(new SwapQuote(2, 0.0391)).WaitAsync(Token);
        await Stop(live);
        var before = live.GetSnapshot();

        var restored = LiveCurve.Restore(SnapshotPath);
        var after = restored.Live!.GetSnapshot();
        await Stop(restored.Live);

        Assert.Multiple(() =>
        {
            Assert.That(restored.Error, Is.Null);
            Assert.That(after.Version, Is.EqualTo(before.Version));
            Assert.That(after.Quotes, Is.EqualTo(before.Quotes));
            Assert.That(after.Curve.FilledYears, Is.EqualTo(before.Curve.FilledYears));
            foreach (var year in Enumerable.Range(1, before.Curve.LastYear))
                Assert.That(after.Curve.FactorAt(year), Is.EqualTo(before.Curve.FactorAt(year)), $"year {year}");
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task The_gap_fill_method_is_restored_too()
    {
        var live = LiveCurve.Start(Starting, GapFill.Linear, SnapshotPath).Live!;
        await Stop(live);

        var restored = LiveCurve.Restore(SnapshotPath).Live!;
        await Stop(restored);

        Assert.That(restored.GetSnapshot().Curve.GapFill, Is.EqualTo(GapFill.Linear));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_restored_curve_keeps_going_and_the_version_does_not_go_back()
    {
        var first = LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath).Live!;
        await first.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token);
        await Stop(first);
        var savedVersion = first.GetSnapshot().Version;

        var second = LiveCurve.Restore(SnapshotPath).Live!;
        var result = await second.PublishAndWait(new SwapQuote(5, 0.045)).WaitAsync(Token);
        await Stop(second);

        // A third start, from the file the second one kept saving to.
        var third = LiveCurve.Restore(SnapshotPath).Live!;
        await Stop(third);

        Assert.Multiple(() =>
        {
            Assert.That(result.Snapshot!.Version, Is.EqualTo(savedVersion + 1));
            Assert.That(third.GetSnapshot().Version, Is.EqualTo(savedVersion + 1));
            Assert.That(third.GetSnapshot().Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.045));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Only_adopted_snapshots_are_saved_and_a_rejected_batch_saves_nothing()
    {
        var saved = new List<int>();
        var live = LiveCurve.Start(Starting, GapFill.LogLinear, BatchUpdate.Apply, snapshot => saved.Add(snapshot.Version)).Live!;

        var bad = await live.PublishAndWait(new SwapQuote(5, 1.5)).WaitAsync(Token);
        var good = await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token);
        await Stop(live);

        Assert.Multiple(() =>
        {
            Assert.That(bad.Rejection, Is.Not.Null);
            Assert.That(good.Snapshot, Is.Not.Null);
            Assert.That(saved, Is.EqualTo(new[] { 1, 2 }));
        });
    }

    [Test]
    public void Start_with_an_empty_path_throws_and_starts_nothing()
    {
        Assert.Throws<ArgumentException>(() => LiveCurve.Start(Starting, GapFill.LogLinear, ""));
    }

    [Test]
    public void Bad_starting_quotes_do_not_write_a_file()
    {
        var result = LiveCurve.Start([new SwapQuote(2, 0.04)], GapFill.LogLinear, SnapshotPath);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.Not.Null);
            Assert.That(File.Exists(SnapshotPath), Is.False);
        });
    }

    [Test]
    public void Restore_of_a_missing_file_returns_FileMissing()
    {
        var result = LiveCurve.Restore(SnapshotPath);

        Assert.Multiple(() =>
        {
            Assert.That(result.Live, Is.Null);
            Assert.That(result.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileMissing));
        });
    }

    [Test]
    public void Restore_of_a_damaged_file_returns_FileCorrupt_and_leaves_the_file_alone()
    {
        File.WriteAllText(SnapshotPath, "{ not json");

        var result = LiveCurve.Restore(SnapshotPath);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error!.Kind, Is.EqualTo(RestoreErrorKind.FileCorrupt));
            Assert.That(File.ReadAllText(SnapshotPath), Is.EqualTo("{ not json"));
        });
    }

    [TestCase("""[{"years":2,"rate":0.04}]""", CurveErrorKind.MissingYearOne)]
    [TestCase("""[{"years":1,"rate":0.04},{"years":1,"rate":0.05}]""", CurveErrorKind.DuplicateYear)]
    [TestCase("""[{"years":1,"rate":1.5}]""", CurveErrorKind.InvalidRate)]
    [TestCase("""[]""", CurveErrorKind.NoQuotes)]
    public void Quotes_in_the_file_that_do_not_build_return_CurveFailed(string quotes, CurveErrorKind expected)
    {
        File.WriteAllText(SnapshotPath, $$"""{"format":1,"version":3,"currency":"USD","gapFill":"LogLinear","quotes":{{quotes}}}""");

        var result = LiveCurve.Restore(SnapshotPath);

        Assert.Multiple(() =>
        {
            Assert.That(result.Live, Is.Null);
            Assert.That(result.Error!.Kind, Is.EqualTo(RestoreErrorKind.CurveFailed));
            Assert.That(result.Error.CurveError!.Kind, Is.EqualTo(expected));
        });
    }

    [Test]
    public void Restore_with_a_null_or_empty_path_throws()
    {
        Assert.Throws<ArgumentNullException>(() => LiveCurve.Restore(null!));
        Assert.Throws<ArgumentException>(() => LiveCurve.Restore(""));
    }

    [Test]
    [CancelAfter(30_000)]
    public void A_failing_save_stops_the_worker_and_the_curve_stays_at_the_last_saved_snapshot()
    {
        var saves = 0;
        var live = LiveCurve.Start(Starting, GapFill.LogLinear, BatchUpdate.Apply, _ =>
        {
            if (++saves > 1)   // the first save is the starting snapshot
                throw new IOException("disk full");
        }).Live!;

        Assert.ThrowsAsync<IOException>(async () => await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token));
        Assert.ThrowsAsync<IOException>(async () => await Stop(live));
        Assert.Multiple(() =>
        {
            Assert.That(live.GetSnapshot().Version, Is.EqualTo(1));
            Assert.That(live.GetSnapshot().Quotes.Single(quote => quote.Years == 5).Rate, Is.EqualTo(0.039));
        });
    }

    [Test]
    public void A_failing_save_of_the_starting_snapshot_throws_from_Start()
    {
        Assert.Throws<IOException>(() =>
            LiveCurve.Start(Starting, GapFill.LogLinear, BatchUpdate.Apply, _ => throw new IOException("disk full")));
    }

    [Test]
    [CancelAfter(30_000)]
    public void A_restored_version_at_the_limit_stops_the_worker_on_the_next_quote()
    {
        var curve = Curve.Build(Starting, GapFill.LogLinear).Curve!;
        SnapshotFile.Save(SnapshotPath, new CurveSnapshot(curve, Starting, int.MaxValue), "USD");
        var live = LiveCurve.Restore(SnapshotPath).Live!;

        Assert.ThrowsAsync<OverflowException>(async () => await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token));
        Assert.ThrowsAsync<OverflowException>(async () => await Stop(live));
        Assert.That(live.GetSnapshot().Version, Is.EqualTo(int.MaxValue));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_failing_save_after_a_restore_stops_the_worker_too()
    {
        await Stop(LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath).Live!);

        var live = LiveCurve.Restore(SnapshotPath, "USD", _ => throw new IOException("disk full")).Live!;

        Assert.ThrowsAsync<IOException>(async () => await live.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token));
        Assert.ThrowsAsync<IOException>(async () => await Stop(live));
        Assert.That(live.GetSnapshot().Version, Is.EqualTo(1));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_file_saved_for_another_currency_is_not_restored_and_is_left_alone()
    {
        var live = LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath, "EUR").Live!;
        await Stop(live);
        var before = File.ReadAllText(SnapshotPath);

        var result = LiveCurve.Restore(SnapshotPath, "USD");

        Assert.Multiple(() =>
        {
            Assert.That(result.Live, Is.Null);
            Assert.That(result.Error!.Kind, Is.EqualTo(RestoreErrorKind.WrongCurrency));
            Assert.That(result.Error.Message, Does.Contain("EUR").And.Contain("USD"));
            Assert.That(File.ReadAllText(SnapshotPath), Is.EqualTo(before));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task The_currency_is_saved_and_restored_and_kept_on_later_saves()
    {
        var first = LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath, "EUR").Live!;
        await Stop(first);

        var second = LiveCurve.Restore(SnapshotPath, "EUR").Live!;
        await second.PublishAndWait(new SwapQuote(5, 0.044)).WaitAsync(Token);
        await Stop(second);

        var again = LiveCurve.Restore(SnapshotPath, "EUR");
        Assert.That(again.Error, Is.Null);
        await Stop(again.Live!);
    }

    [Test]
    public void An_empty_currency_throws()
    {
        Assert.Throws<ArgumentException>(() => LiveCurve.Start(Starting, GapFill.LogLinear, SnapshotPath, ""));
        Assert.Throws<ArgumentException>(() => LiveCurve.Restore(SnapshotPath, " "));
    }
}
