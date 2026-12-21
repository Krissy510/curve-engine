using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>
/// Many readers while one writer keeps publishing. A passing run is evidence, not proof.
/// All quotes are synthetic.
/// </summary>
public class LiveCurveReadersTests
{
    private const int Generations = 10_000;
    private const int Readers = 4;
    private static readonly int[] Years = [1, 2, 3, 5];

    // Every generation sets all years to one rate that no other generation uses.
    private static SwapQuote[] Generation(int generation) =>
        [.. Years.Select(year => new SwapQuote(year, 0.01 + generation * 1e-6))];

    [Test]
    [CancelAfter(60_000)]
    public async Task Every_snapshot_a_reader_sees_is_whole_and_versions_never_go_backwards()
    {
        var token = TestContext.CurrentContext.CancellationToken;
        var live = LiveCurve.Start(Generation(0)).Live!;
        var writerDone = false;
        var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
        var snapshotsSeen = 0;

        var readers = Enumerable.Range(0, Readers).Select(_ => Task.Factory.StartNew(() =>
        {
            var lastVersion = 0;
            while (!Volatile.Read(ref writerDone))
            {
                var snapshot = live.GetSnapshot();
                Interlocked.Increment(ref snapshotsSeen);

                if (snapshot.Version < lastVersion)
                    problems.Add($"Version went from {lastVersion} to {snapshot.Version}.");
                lastVersion = snapshot.Version;

                var problem = FindMismatch(snapshot);
                if (problem is not null)
                    problems.Add($"Version {snapshot.Version}: {problem}");
            }
        }, TaskCreationOptions.LongRunning)).ToArray();

        try
        {
            // The writer waits for each generation to appear before sending the next, so the readers
            // see about one new snapshot per generation instead of a few big batches.
            for (var generation = 1; generation <= Generations; generation++)
            {
                var quotes = Generation(generation);
                foreach (var quote in quotes)
                    await live.Publish(quote).AsTask().WaitAsync(token);

                var wait = new SpinWait();
                while (!live.GetSnapshot().Quotes.SequenceEqual(quotes))
                {
                    token.ThrowIfCancellationRequested();
                    wait.SpinOnce();
                }
            }

            await live.StopAsync().WaitAsync(token);
        }
        finally
        {
            Volatile.Write(ref writerDone, true);
        }

        await Task.WhenAll(readers).WaitAsync(token);

        Assert.Multiple(() =>
        {
            Assert.That(problems, Is.Empty);
            Assert.That(snapshotsSeen, Is.GreaterThan(0));
            Assert.That(live.GetSnapshot().Quotes.Select(quote => quote.Rate), Is.All.EqualTo(0.01 + Generations * 1e-6));
        });
    }

    // The curve, the quotes and the version in one snapshot must belong together.
    private static string? FindMismatch(CurveSnapshot snapshot)
    {
        var rebuilt = Curve.Build(snapshot.Quotes, snapshot.Curve.GapFill).Curve!;

        if (rebuilt.LastYear != snapshot.Curve.LastYear)
            return "The curve covers different years from its quotes.";

        for (var year = 1; year <= rebuilt.LastYear; year++)
            if (rebuilt.FactorAt(year) != snapshot.Curve.FactorAt(year))
                return $"The year {year} factor does not match the quotes.";

        var oneYearRate = snapshot.Quotes.Single(quote => quote.Years == 1).Rate;
        return snapshot.Curve.FactorAt(1) == 1 / (1 + oneYearRate)
            ? null
            : "The 1-year factor is not 1 / (1 + the 1-year rate).";
    }
}
