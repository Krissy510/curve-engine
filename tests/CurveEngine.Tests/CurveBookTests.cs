using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>All quotes are synthetic.</summary>
public class CurveBookTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] Start = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private static LiveCurve Healthy(Currency currency) => LiveCurve.Start(Start, currency: currency.Code).Live!;

    // A curve whose first batch makes the worker fail, with the exception it will report.
    private static LiveCurve Failing(Currency currency, Exception boom) =>
        LiveCurve.Start(Start, GapFill.LogLinear, (_, _, _) => throw boom, currency: currency.Code).Live!;

    private static async Task Fail(LiveCurve live)
    {
        try
        {
            await live.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token);
        }
        catch (InvalidOperationException)
        {
        }
        Assert.That(SpinWait.SpinUntil(() => live.IsStopped, TimeSpan.FromSeconds(10)), Is.True);
    }

    private static CurveBook Book(params LiveCurve[] curves) =>
        new(curves.ToDictionary(live => Currency.Parse(live.Currency)));

    [Test]
    public void The_book_holds_the_currencies_it_was_given()
    {
        var book = Book(Healthy(Currency.USD), Healthy(Currency.EUR));

        Assert.That(book.Currencies, Is.EquivalentTo(new[] { Currency.USD, Currency.EUR }));
    }

    [Test]
    public void A_null_or_empty_map_throws()
    {
        Assert.Throws<ArgumentNullException>(() => new CurveBook(null!));
        Assert.Throws<ArgumentException>(() => new CurveBook(new Dictionary<Currency, LiveCurve>()));
    }

    [Test]
    public void A_curve_under_the_wrong_currency_throws()
    {
        var map = new Dictionary<Currency, LiveCurve> { [Currency.USD] = Healthy(Currency.EUR) };

        Assert.Throws<ArgumentException>(() => new CurveBook(map));
    }

    [Test]
    public void The_default_currency_and_a_null_curve_throw()
    {
        Assert.Throws<ArgumentException>(() => new CurveBook(
            new Dictionary<Currency, LiveCurve> { [default] = Healthy(Currency.USD) }));
        Assert.Throws<ArgumentNullException>(() => new CurveBook(
            new Dictionary<Currency, LiveCurve> { [Currency.USD] = null! }));
    }

    [Test]
    public void The_book_does_not_follow_later_changes_to_the_map_it_was_given()
    {
        var map = new Dictionary<Currency, LiveCurve> { [Currency.USD] = Healthy(Currency.USD) };
        var book = new CurveBook(map);

        map[Currency.EUR] = Healthy(Currency.EUR);

        Assert.That(book.Currencies, Is.EqualTo(new[] { Currency.USD }));
    }

    [Test]
    public void TryGet_gives_the_snapshot_and_no_fault_for_a_healthy_curve()
    {
        var book = Book(Healthy(Currency.USD));

        Assert.That(book.TryGet(Currency.USD, out var status), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(status.Snapshot.Version, Is.EqualTo(1));
            Assert.That(status.Fault, Is.Null);
        });
    }

    [Test]
    public void TryGet_of_a_currency_not_in_the_book_or_the_default_value_is_false()
    {
        var book = Book(Healthy(Currency.USD));

        Assert.That(book.TryGet(Currency.EUR, out _), Is.False);
        Assert.That(book.TryGet(default, out _), Is.False);
        Assert.That(book.TryGetLive(Currency.EUR, out _), Is.False);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task TryGet_gives_the_fault_and_the_last_snapshot_of_a_faulted_curve()
    {
        var boom = new InvalidOperationException("boom");
        var failing = Failing(Currency.EUR, boom);
        var book = Book(Healthy(Currency.USD), failing);
        await Fail(failing);

        Assert.That(book.TryGet(Currency.EUR, out var status), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(status.Fault, Is.SameAs(boom));
            Assert.That(status.Snapshot.Version, Is.EqualTo(1));
        });
    }

    [Test]
    public void TryGetLive_gives_the_curve_to_publish_to()
    {
        var usd = Healthy(Currency.USD);
        var book = Book(usd);

        Assert.That(book.TryGetLive(Currency.USD, out var live), Is.True);
        Assert.That(live, Is.SameAs(usd));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Replace_swaps_in_a_new_curve_when_the_old_one_has_faulted()
    {
        var failing = Failing(Currency.EUR, new InvalidOperationException("boom"));
        var book = Book(Healthy(Currency.USD), failing);
        await Fail(failing);
        var fresh = Healthy(Currency.EUR);

        book.Replace(Currency.EUR, fresh);

        Assert.That(book.TryGetLive(Currency.EUR, out var live), Is.True);
        Assert.That(live, Is.SameAs(fresh));
        Assert.That(book.TryGet(Currency.EUR, out var status) && status.Fault is null, Is.True);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Replace_swaps_in_a_new_curve_when_the_old_one_was_stopped()
    {
        var old = Healthy(Currency.EUR);
        var book = Book(old);
        await old.StopAsync().WaitAsync(Token);
        var fresh = Healthy(Currency.EUR);

        book.Replace(Currency.EUR, fresh);

        Assert.That(book.TryGetLive(Currency.EUR, out var live), Is.True);
        Assert.That(live, Is.SameAs(fresh));
    }

    [Test]
    public void Replace_throws_while_the_old_curve_is_running_and_changes_nothing()
    {
        var old = Healthy(Currency.EUR);
        var book = Book(old);

        Assert.Throws<InvalidOperationException>(() => book.Replace(Currency.EUR, Healthy(Currency.EUR)));

        Assert.That(book.TryGetLive(Currency.EUR, out var live), Is.True);
        Assert.That(live, Is.SameAs(old));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Replace_refuses_a_curve_for_another_currency_a_null_curve_and_a_currency_not_in_the_book()
    {
        var old = Healthy(Currency.EUR);
        var book = Book(old);
        await old.StopAsync().WaitAsync(Token);

        Assert.Throws<ArgumentException>(() => book.Replace(Currency.EUR, Healthy(Currency.USD)));
        Assert.Throws<ArgumentNullException>(() => book.Replace(Currency.EUR, null!));
        Assert.Throws<KeyNotFoundException>(() => book.Replace(Currency.JPY, Healthy(Currency.JPY)));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task StopAsync_stops_every_curve()
    {
        var usd = Healthy(Currency.USD);
        var eur = Healthy(Currency.EUR);
        var book = Book(usd, eur);

        await book.StopAsync().WaitAsync(Token);

        Assert.That(usd.IsStopped && eur.IsStopped, Is.True);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task StopAsync_reports_a_worker_that_failed_by_cancellation()
    {
        var canceled = new OperationCanceledException("canceled");
        var eur = Failing(Currency.EUR, canceled);
        var book = Book(eur, Healthy(Currency.USD));
        try
        {
            await eur.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token);
        }
        catch (Exception)
        {
        }
        Assert.That(SpinWait.SpinUntil(() => eur.IsStopped, TimeSpan.FromSeconds(10)), Is.True);

        var thrown = Assert.ThrowsAsync<AggregateException>(async () => await book.StopAsync().WaitAsync(Token));

        Assert.That(thrown!.InnerExceptions, Is.EquivalentTo(new[] { canceled }));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task StopAsync_reports_every_fault_and_still_stops_the_healthy_curves()
    {
        var boomEur = new InvalidOperationException("eur");
        var boomJpy = new InvalidOperationException("jpy");
        var eur = Failing(Currency.EUR, boomEur);
        var jpy = Failing(Currency.JPY, boomJpy);
        var usd = Healthy(Currency.USD);
        var gbp = Healthy(Currency.GBP);
        var book = Book(eur, jpy, usd, gbp);
        await Fail(eur);
        await Fail(jpy);

        var thrown = Assert.ThrowsAsync<AggregateException>(async () => await book.StopAsync().WaitAsync(Token));

        Assert.That(thrown!.InnerExceptions, Is.EquivalentTo(new[] { boomEur, boomJpy }));
        Assert.That(usd.IsStopped && gbp.IsStopped, Is.True);
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task TryGet_tells_a_normal_stop_from_a_running_curve()
    {
        var usd = Healthy(Currency.USD);
        var book = Book(usd, Healthy(Currency.EUR));
        await usd.StopAsync().WaitAsync(Token);

        Assert.Multiple(() =>
        {
            Assert.That(book.TryGet(Currency.USD, out var stopped) && stopped.IsStopped && stopped.Fault is null, Is.True);
            Assert.That(book.TryGet(Currency.EUR, out var running) && !running.IsStopped, Is.True);
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Replace_after_StopAsync_throws()
    {
        var book = Book(Healthy(Currency.USD));
        await book.StopAsync().WaitAsync(Token);

        Assert.Throws<InvalidOperationException>(() => book.Replace(Currency.USD, Healthy(Currency.USD)));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task Replace_of_the_default_currency_throws()
    {
        var usd = Healthy(Currency.USD);
        var book = Book(usd);
        await usd.StopAsync().WaitAsync(Token);

        Assert.Throws<ArgumentException>(() => book.Replace(default, Healthy(Currency.USD)));
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_publish_to_the_old_curve_after_Replace_throws_and_the_new_curve_gets_nothing()
    {
        var old = Healthy(Currency.EUR);
        var book = Book(old);
        await old.StopAsync().WaitAsync(Token);
        var fresh = Healthy(Currency.EUR);
        book.Replace(Currency.EUR, fresh);

        Assert.That(async () => await old.Publish(new SwapQuote(5, 0.04)).AsTask().WaitAsync(Token),
            Throws.TypeOf<System.Threading.Channels.ChannelClosedException>());
        Assert.That(fresh.GetSnapshot().Version, Is.EqualTo(1));
    }

    [Test]
    [CancelAfter(60_000)]
    public async Task Two_Replace_calls_at_once_let_exactly_one_win()
    {
        for (var round = 0; round < 200; round++)
        {
            var old = Healthy(Currency.EUR);
            var book = Book(old);
            await old.StopAsync().WaitAsync(Token);
            var results = new int[2];
            using var barrier = new Barrier(2);

            Parallel.For(0, 2, i =>
            {
                barrier.SignalAndWait(Token);
                try
                {
                    book.Replace(Currency.EUR, Healthy(Currency.EUR));
                    results[i] = 1;
                }
                catch (InvalidOperationException)
                {
                }
            });

            Assert.That(results.Sum(), Is.EqualTo(1), $"round {round}");
            await book.StopAsync().WaitAsync(Token);
        }
    }
}
