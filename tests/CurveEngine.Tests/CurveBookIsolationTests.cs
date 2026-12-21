using System.Reflection;
using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>
/// The phase 4 promise: one currency's worker fails and the others carry on. All quotes are synthetic.
/// </summary>
public class CurveBookIsolationTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] UsdStart = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    private readonly List<CurveBook> _books = [];

    // Stops the workers of every book a test made. A faulted book throws from StopAsync, which is expected here.
    [TearDown]
    public async Task StopEveryBook()
    {
        foreach (var book in _books)
        {
            try
            {
                await book.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (AggregateException)
            {
            }
        }
        _books.Clear();
    }

    private static IReadOnlyList<SwapQuote> StartFor(Currency currency) => currency.Code switch
    {
        "EUR" => SampleQuotes.Eur,
        "JPY" => SampleQuotes.Jpy,
        "GBP" => SampleQuotes.Gbp,
        _ => UsdStart
    };

    // A fresh quote each time (a new 5-year rate), so every publish is adopted and the version goes up by 1.
    private static SwapQuote Quote(Currency currency, int step) =>
        new(5, StartFor(currency).First(quote => quote.Years == 5).Rate + (step + 1) * 0.00001);

    private static LiveCurve Healthy(Currency currency) =>
        LiveCurve.Start(StartFor(currency), currency: currency.Code).Live!;

    private static LiveCurve WithApply(
        Currency currency, Func<CurveSnapshot, IReadOnlyList<SwapQuote>, GapFill, BatchResult> apply) =>
        LiveCurve.Start(StartFor(currency), GapFill.LogLinear, apply, currency: currency.Code).Live!;

    // Fails on its first batch, in the save (save 1 is the one Start makes).
    private static LiveCurve FailsInTheSave(Currency currency, Exception boom)
    {
        var saves = 0;
        return LiveCurve.Start(StartFor(currency), GapFill.LogLinear, BatchUpdate.Apply,
            _ =>
            {
                if (++saves == 2)
                    throw boom;
            },
            currency.Code).Live!;
    }

    // Fails on its first batch, in the curve maths.
    private static LiveCurve FailsInTheMaths(Currency currency, Exception boom) =>
        WithApply(currency, (_, _, _) => throw boom);

    private CurveBook Book(LiveCurve eur)
    {
        var book = new CurveBook(new Dictionary<Currency, LiveCurve>
        {
            [Currency.USD] = Healthy(Currency.USD),
            [Currency.EUR] = eur,
            [Currency.JPY] = Healthy(Currency.JPY),
            [Currency.GBP] = Healthy(Currency.GBP)
        });
        _books.Add(book);
        return book;
    }

    private static readonly Currency[] Others = [Currency.USD, Currency.JPY, Currency.GBP];

    private static IEnumerable<TestCaseData> FaultKinds()
    {
        yield return new TestCaseData((Func<Currency, Exception, LiveCurve>)FailsInTheSave).SetName("fault in the save");
        yield return new TestCaseData((Func<Currency, Exception, LiveCurve>)FailsInTheMaths).SetName("fault in the maths");
    }

    private static LiveCurve Live(CurveBook book, Currency currency)
    {
        Assert.That(book.TryGetLive(currency, out var live), Is.True, currency.ToString());
        return live;
    }

    private static async Task PublishTo(CurveBook book, Currency currency, int count)
    {
        var live = Live(book, currency);
        for (var step = 0; step < count; step++)
            await live.PublishAndWait(Quote(currency, step)).WaitAsync(Token);
    }

    // The three healthy currencies publish one after another here. The test below does it at the same time.
    [TestCaseSource(nameof(FaultKinds))]
    [CancelAfter(30_000)]
    public async Task One_currency_faults_and_the_others_keep_publishing_one_after_another(
        Func<Currency, Exception, LiveCurve> failing)
    {
        var book = Book(failing(Currency.EUR, new InvalidOperationException("boom")));

        Assert.That(async () => await PublishTo(book, Currency.EUR, 1), Throws.TypeOf<InvalidOperationException>());
        foreach (var other in Others)
            await PublishTo(book, other, 3);

        Assert.Multiple(() =>
        {
            foreach (var other in Others)
            {
                Assert.That(book.TryGet(other, out var status), Is.True, other.ToString());
                Assert.That(status.Snapshot.Version, Is.EqualTo(4), other.ToString());
                Assert.That(status.Fault, Is.Null, other.ToString());
                Assert.That(status.IsStopped, Is.False, other.ToString());
            }
        });
    }

    [TestCaseSource(nameof(FaultKinds))]
    [CancelAfter(30_000)]
    public void The_faulted_currency_reports_the_fault_and_still_answers_with_its_last_snapshot(
        Func<Currency, Exception, LiveCurve> failing)
    {
        var boom = new InvalidOperationException("boom");
        var book = Book(failing(Currency.EUR, boom));

        Assert.That(async () => await PublishTo(book, Currency.EUR, 1), Throws.TypeOf<InvalidOperationException>());

        Assert.That(book.TryGet(Currency.EUR, out var status), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(status.Fault, Is.SameAs(boom));
            Assert.That(status.Snapshot.Version, Is.EqualTo(1));
            Assert.That(status.Snapshot.Quotes, Is.EqualTo(SampleQuotes.Eur));
        });
    }

    [TestCaseSource(nameof(FaultKinds))]
    [CancelAfter(30_000)]
    public void A_faulted_currency_is_not_restarted_by_the_book(Func<Currency, Exception, LiveCurve> failing)
    {
        var boom = new InvalidOperationException("boom");
        var book = Book(failing(Currency.EUR, boom));
        Assert.That(async () => await PublishTo(book, Currency.EUR, 1), Throws.TypeOf<InvalidOperationException>());

        // A later publish is refused, and the curve stays stopped with the same fault and the same snapshot.
        Assert.That(async () => await Live(book, Currency.EUR).Publish(Quote(Currency.EUR, 5)).AsTask().WaitAsync(Token),
            Throws.TypeOf<System.Threading.Channels.ChannelClosedException>());
        Assert.That(SpinWait.SpinUntil(() => book.TryGet(Currency.EUR, out var s) && s.IsStopped, TimeSpan.FromSeconds(10)),
            Is.True);

        Assert.That(book.TryGet(Currency.EUR, out var status), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(status.IsStopped, Is.True);
            Assert.That(status.Fault, Is.SameAs(boom));
            Assert.That(status.Snapshot.Version, Is.EqualTo(1));
        });
    }

    [Test]
    [CancelAfter(60_000)]
    public async Task The_other_three_are_part_way_through_publishing_when_the_fourth_faults()
    {
        const int Publishes = 50;
        const int Midpoint = 20;
        const int FailsOnCall = 10;
        var calls = 0;
        var boom = new InvalidOperationException("boom");
        using var othersAtMidpoint = new CountdownEvent(Others.Length);
        var eurFaulted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The EUR worker waits until the other three have published 20 quotes, then fails.
        var eur = WithApply(Currency.EUR, (snapshot, batch, gapFill) =>
        {
            if (Interlocked.Increment(ref calls) != FailsOnCall)
                return BatchUpdate.Apply(snapshot, batch, gapFill);
            othersAtMidpoint.Wait(Token);
            throw boom;
        });
        var book = Book(eur);

        // Each of the three signals at the midpoint and then waits for the EUR fault before it goes on,
        // so the fault always lands in the middle of their publishing.
        Task Publisher(Currency currency)
        {
            var live = Live(book, currency);
            return Task.Run(async () =>
            {
                for (var step = 0; step < Publishes; step++)
                {
                    if (step == Midpoint)
                    {
                        othersAtMidpoint.Signal();
                        await eurFaulted.Task.WaitAsync(Token);
                    }
                    await live.PublishAndWait(Quote(currency, step)).WaitAsync(Token);
                }
            }, Token);
        }

        var eurLive = Live(book, Currency.EUR);
        var eurPublisher = Task.Run(async () =>
        {
            try
            {
                for (var step = 0; step < Publishes; step++)
                    await eurLive.PublishAndWait(Quote(Currency.EUR, step)).WaitAsync(Token);
            }
            catch (InvalidOperationException)
            {
                eurFaulted.TrySetResult();
                throw;
            }
        }, Token);
        var healthy = Others.Select(Publisher).ToArray();

        await Task.WhenAll(healthy);
        Assert.That(async () => await eurPublisher, Throws.TypeOf<InvalidOperationException>());

        Assert.Multiple(() =>
        {
            foreach (var other in Others)
            {
                Assert.That(book.TryGet(other, out var status), Is.True, other.ToString());
                Assert.That(status.Snapshot.Version, Is.EqualTo(1 + Publishes), other.ToString());
                Assert.That(status.Fault, Is.Null, other.ToString());
            }
            Assert.That(book.TryGet(Currency.EUR, out var faulted), Is.True);
            Assert.That(faulted.Snapshot.Version, Is.EqualTo(FailsOnCall), "nine adopted batches, then the fault");
            Assert.That(faulted.Fault, Is.SameAs(boom));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_slow_currency_does_not_hold_up_the_others()
    {
        using var gate = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        var boom = new InvalidOperationException("boom");
        var slow = WithApply(Currency.EUR, (_, _, _) =>
        {
            entered.Set();
            gate.Wait(Token);
            throw boom;
        });
        var book = Book(slow);
        var stuck = Live(book, Currency.EUR).PublishAndWait(Quote(Currency.EUR, 0));

        try
        {
            // Wait until EUR's worker is inside the blocked callback, so a shared lock would be exercised.
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10), Token), Is.True, "EUR never reached the apply callback");
            foreach (var other in Others)
                await PublishTo(book, other, 3);

            Assert.Multiple(() =>
            {
                Assert.That(stuck.IsCompleted, Is.False, "EUR is still working on its quote");
                foreach (var other in Others)
                {
                    Assert.That(book.TryGet(other, out var status), Is.True, other.ToString());
                    Assert.That(status.Snapshot.Version, Is.EqualTo(4), other.ToString());
                }
                Assert.That(book.TryGet(Currency.EUR, out var eur), Is.True);
                Assert.That(eur.Snapshot.Version, Is.EqualTo(1));
                Assert.That(eur.Fault, Is.Null);
            });
        }
        finally
        {
            gate.Set();
        }
        Assert.That(async () => await stuck.WaitAsync(Token), Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_faulted_currency_can_be_replaced_while_the_others_carry_on()
    {
        var book = Book(FailsInTheMaths(Currency.EUR, new InvalidOperationException("boom")));
        Assert.That(async () => await PublishTo(book, Currency.EUR, 1), Throws.TypeOf<InvalidOperationException>());
        Assert.That(SpinWait.SpinUntil(() => book.TryGet(Currency.EUR, out var status) && status.IsStopped,
            TimeSpan.FromSeconds(10)), Is.True);

        book.Replace(Currency.EUR, Healthy(Currency.EUR));
        await PublishTo(book, Currency.EUR, 2);
        await PublishTo(book, Currency.USD, 2);

        Assert.Multiple(() =>
        {
            Assert.That(book.TryGet(Currency.EUR, out var eur), Is.True);
            Assert.That(eur.Snapshot.Version, Is.EqualTo(3));
            Assert.That(eur.Fault, Is.Null);
            Assert.That(book.TryGet(Currency.USD, out var usd), Is.True);
            Assert.That(usd.Snapshot.Version, Is.EqualTo(3));
        });
    }

    [Test]
    [CancelAfter(30_000)]
    public void StopAsync_reports_the_fault_and_every_currency_is_stopped()
    {
        var boom = new InvalidOperationException("boom");
        var book = Book(FailsInTheMaths(Currency.EUR, boom));
        Assert.That(async () => await PublishTo(book, Currency.EUR, 1), Throws.TypeOf<InvalidOperationException>());

        var thrown = Assert.ThrowsAsync<AggregateException>(async () => await book.StopAsync().WaitAsync(Token));

        Assert.That(thrown!.InnerExceptions, Is.EqualTo(new[] { boom }));
        foreach (var currency in Currency.All)
        {
            Assert.That(book.TryGet(currency, out var status), Is.True);
            Assert.That(status.IsStopped, Is.True, currency.ToString());
        }
    }

    // This checks only static fields that can be reassigned (and the backing fields of static properties with a setter).
    // A readonly static holding a mutable collection would pass, so it is a guard, not a proof.
    [Test]
    public void No_curve_code_has_a_static_field_that_can_be_reassigned()
    {
        var assemblies = new[] { typeof(LiveCurve).Assembly, typeof(Curve).Assembly };
        var reassignable = assemblies.SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetFields(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(field => !field.IsInitOnly && !field.IsLiteral)
            .Where(field => !field.DeclaringType!.Name.StartsWith("<>", StringComparison.Ordinal))
            .Where(field => !field.Name.StartsWith("<>", StringComparison.Ordinal))
            .Select(field => $"{field.DeclaringType!.Name}.{field.Name}")
            .ToArray();

        Assert.That(reassignable, Is.Empty);
    }
}
