using CurveEngine.Live;

namespace CurveEngine.Tests;

/// <summary>Currency rules around the book: files for another currency, and negative rates. All quotes are synthetic.</summary>
public class CurveBookCurrencyTests
{
    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static readonly SwapQuote[] UsdStart = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    [Test]
    [CancelAfter(30_000)]
    public async Task A_snapshot_file_for_another_currency_gives_WrongCurrency()
    {
        var folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"swapped-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var usdFile = Path.Combine(folder, "USD.json");
            var eurFile = Path.Combine(folder, "EUR.json");
            await LiveCurve.Start(UsdStart, GapFill.LogLinear, usdFile, "USD").Live!.StopAsync().WaitAsync(Token);
            await LiveCurve.Start(SampleQuotes.Eur, GapFill.LogLinear, eurFile, "EUR").Live!.StopAsync().WaitAsync(Token);

            // The files are swapped: EUR is pointed at the USD file and the other way round.
            Assert.That(LiveCurve.Restore(usdFile, "EUR").Error!.Kind, Is.EqualTo(RestoreErrorKind.WrongCurrency));
            Assert.That(LiveCurve.Restore(eurFile, "USD").Error!.Kind, Is.EqualTo(RestoreErrorKind.WrongCurrency));

            var restored = LiveCurve.Restore(eurFile, "EUR").Live;
            Assert.That(restored, Is.Not.Null);
            await restored!.StopAsync().WaitAsync(Token);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Test]
    [CancelAfter(30_000)]
    public async Task A_negative_rate_currency_works_in_the_book_next_to_the_others()
    {
        var negative = LiveCurve.Start(SampleQuotes.Negative, currency: "JPY").Live!;
        var usd = LiveCurve.Start(UsdStart).Live!;
        var book = new CurveBook(new Dictionary<Currency, LiveCurve>
        {
            [Currency.USD] = usd,
            [Currency.JPY] = negative
        });

        try
        {
            var result = await negative.PublishAndWait(new SwapQuote(5, -0.0029)).WaitAsync(Token);
            await usd.PublishAndWait(new SwapQuote(5, 0.04)).WaitAsync(Token);
            await usd.PublishAndWait(new SwapQuote(5, 0.041)).WaitAsync(Token);

            Assert.Multiple(() =>
            {
                Assert.That(result.Snapshot, Is.Not.Null);
                Assert.That(book.TryGet(Currency.JPY, out var jpy), Is.True);
                Assert.That(jpy.Snapshot.Version, Is.EqualTo(2));
                Assert.That(jpy.Snapshot.Curve.FactorAt(1), Is.GreaterThan(1.0));
                Assert.That(book.TryGet(Currency.USD, out var usdStatus), Is.True);
                Assert.That(usdStatus.Snapshot.Version, Is.EqualTo(3));
            });
        }
        finally
        {
            await book.StopAsync().WaitAsync(Token);
        }
    }
}
