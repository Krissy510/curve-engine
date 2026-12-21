using CurveEngine.Live;

namespace CurveEngine.Api;

/// <summary>
/// The book behind GET /api/book: four currencies, seeded once at start and never changed by a request.
/// All quotes are synthetic. Nothing is saved to disk (no snapshot path), because a container's disk is wiped on stop.
/// </summary>
public static class BookSeed
{
    /// <summary>The fixed order of the response.</summary>
    public static readonly Currency[] Order = [Currency.USD, Currency.EUR, Currency.GBP, Currency.JPY];

    /// <summary>The currency that is faulted on purpose, so the page can show a fault.</summary>
    public static readonly Currency Staged = Currency.EUR;

    public const string StagedFaultMessage = "Staged fault for the demo.";

    private static readonly int[] Years = [1, 2, 3, 5, 7, 10];

    // USD is the demo's quote set (DemoSession.StartingQuotes). The others are docs/plan.md "Phase 4", in percent.
    private static readonly Dictionary<string, SwapQuote[]> Quotes = new()
    {
        ["USD"] = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)],
        ["EUR"] = Make(2.00, 2.05, 2.15, 2.35, 2.50, 2.65),
        ["GBP"] = Make(3.75, 3.70, 3.70, 3.75, 3.85, 4.00),
        ["JPY"] = Make(0.60, 0.70, 0.80, 1.00, 1.15, 1.35)
    };

    public static IReadOnlyList<SwapQuote> QuotesFor(Currency currency) => Quotes[currency.Code];

    private static SwapQuote[] Make(params double[] percents) =>
        [.. Years.Zip(percents, (years, percent) => new SwapQuote(years, percent / 100))];

    /// <summary>
    /// Starts one curve per currency. The staged currency gets a curve whose maths step throws, and one quote is
    /// published to it here, at start, so its worker faults before the first request. The curve keeps its version 1
    /// snapshot. A failure to start any curve throws, so the app does not run with a broken book.
    /// </summary>
    public static async Task<CurveBook> CreateAsync()
    {
        var curves = new Dictionary<Currency, LiveCurve>();
        foreach (var currency in Order)
        {
            var result = currency == Staged
                ? LiveCurve.Start(QuotesFor(currency), GapFill.LogLinear, ThrowStagedFault, currency: currency.Code)
                : LiveCurve.Start(QuotesFor(currency), GapFill.LogLinear, currency: currency.Code);
            curves[currency] = result.Live
                ?? throw new InvalidOperationException($"The {currency} seed quotes do not build a curve: {result.Error!.Message}");
        }

        try
        {
            await curves[Staged].PublishAndWait(QuotesFor(Staged)[0]);
        }
        catch (InvalidOperationException)
        {
            // Expected: the worker failed, so its fault is now set.
        }

        var book = new CurveBook(curves);
        if (!book.TryGet(Staged, out var status) || status.Fault is null)
            throw new InvalidOperationException($"The staged {Staged} fault did not happen.");
        return book;
    }

    private static BatchResult ThrowStagedFault(CurveSnapshot snapshot, IReadOnlyList<SwapQuote> batch, GapFill gapFill) =>
        throw new InvalidOperationException(StagedFaultMessage);
}
