using System.Threading.Channels;
using CurveEngine.Live;

namespace CurveEngine.Demo;

public enum SendOutcomeKind { Adopted, Rejected, TimedOut, Failed }

/// <summary>What happened to a quote after it was sent.</summary>
public sealed record SendOutcome(SendOutcomeKind Kind, SwapQuote Quote, Rejection? Rejection, string? Failure = null);

/// <summary>What the demo shows: the current curve and the value of its swap.</summary>
public sealed record DemoView(CurveSnapshot Snapshot, SwapResult SwapValue);

/// <summary>Open sets the session, or the reason there is none. Restored says whether it came from the file.</summary>
public sealed record OpenResult(DemoSession? Session, bool Restored, string? Error);

/// <summary>Removed says whether the quote is gone. If not, Message says why and the curve did not change.</summary>
public sealed record RemoveOutcome(bool Removed, string? Message);

/// <summary>
/// The demo's actions. They only talk to the live curve and return data, so a later UI can reuse them.
/// All quotes are synthetic.
/// </summary>
public sealed class DemoSession
{
    public static readonly SwapQuote[] StartingQuotes = [new(1, 0.04), new(2, 0.039), new(3, 0.0385), new(5, 0.039)];

    public static readonly Swap DemoSwap = new(5, 0.039, 10_000_000);

    /// <summary>5-year quotes, one of them bad (150%), to show a rejection.</summary>
    public static readonly SwapQuote[] ScriptedQuotes =
        [new(5, 0.036), new(5, 0.039), new(5, 0.0391), new(5, 1.5), new(5, 0.044)];

    private LiveCurve _live;
    private readonly TimeSpan _timeout;

    private readonly string? _amountPath;
    private readonly string? _snapshotPath;

    public DemoSession(LiveCurve live, TimeSpan? timeout = null, string? amountPath = null, double? amount = null, string? snapshotPath = null)
    {
        _live = live;
        _snapshotPath = snapshotPath;
        _timeout = timeout ?? TimeSpan.FromSeconds(2);
        _amountPath = amountPath;
        if (amount is not null)
            Swap = DemoSwap with { Amount = amount.Value };
    }

    public static DemoSession Start()
    {
        var result = LiveCurve.Start(StartingQuotes);
        return new DemoSession(result.Live ?? throw new InvalidOperationException(result.Error!.Message));
    }

    /// <summary>
    /// The fixed rate a swap of this many years would pay on this curve. For a quoted year it is the quote.
    /// For a filled-in year it is the rate the filled-in factors imply. It is not a market quote. Throws for a year below 1 or past the end of the curve.
    /// </summary>
    public static double ImpliedRate(Curve curve, int year)
    {
        ArgumentNullException.ThrowIfNull(curve);
        var sumOfFactors = Enumerable.Range(1, year).Sum(curve.FactorAt);
        return (1 - curve.FactorAt(year)) / sumOfFactors;
    }

    /// <summary>Says who gains. The value is the payer's, so the receiver has the opposite sign.</summary>
    public static string DescribeValue(double payerValue, IFormatProvider format)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(double.IsFinite(payerValue), true, nameof(payerValue));

        // Judge the cents we show. A value of -0.0000001 shows as "0.00", not "-0.00".
        var dollars = Math.Round(payerValue, 2, MidpointRounding.AwayFromZero);
        var size = Math.Abs(dollars).ToString("N2", format);
        return dollars switch
        {
            > 0 => $"Swap value: +{size} dollars. The payer gains, the receiver loses.",
            < 0 => $"Swap value: -{size} dollars. The payer loses, the receiver gains.",
            _ => $"Swap value: {size} dollars. Neither side gains."
        };
    }

    /// <summary>The swap the demo values. It starts as <see cref="DemoSwap"/>.</summary>
    public Swap Swap { get; private set; } = DemoSwap;

    /// <summary>
    /// Changes the swap's amount. The years and fixed rate stay the same.
    /// With a snapshot file, the amount is also saved next to it. The amount changes even if that save throws a file fault.
    /// </summary>
    public void SetAmount(double amount)
    {
        Swap = Swap with { Amount = amount };
        if (_amountPath is not null)
            SwapAmountFile.Save(_amountPath, amount);
    }

    /// <summary>
    /// Changes the whole swap. Only the amount is saved (next to the snapshot file), so after a restart the years and
    /// fixed rate are the demo's again. The swap changes even if that save throws a file fault.
    /// </summary>
    public void SetSwap(Swap swap)
    {
        ArgumentNullException.ThrowIfNull(swap);
        Swap = swap;
        if (_amountPath is not null)
            SwapAmountFile.Save(_amountPath, swap.Amount);
    }

    /// <summary>
    /// Takes one year's quote away, so the curve fills that year in again (or ends earlier if it was the last one).
    /// The live curve has no remove, so this builds a new one from the other quotes. Its version starts again at 1, and with a
    /// snapshot file the new curve is saved over the old. If there is no such quote, or the rest would not build a curve,
    /// nothing changes. A failed save throws, and then the demo is finished.
    /// </summary>
    public async Task<RemoveOutcome> RemoveQuote(int years)
    {
        var refused = CheckRemoval(_live.GetSnapshot(), years);
        if (refused is not null)
            return refused;

        // Stopping finishes the quotes still in the queue, so read the snapshot again after it, or those quotes would be lost.
        await _live.StopAsync();
        var final = _live.GetSnapshot();

        // A finished quote can change the answer, so check again. If the removal is now refused, the live curve restarts from
        // the quotes it had, so the demo keeps working (its version starts again at 1, as for any restart).
        refused = CheckRemoval(final, years);
        var quotes = refused is null ? [.. final.Quotes.Where(quote => quote.Years != years)] : final.Quotes;
        var started = LiveCurve.Start(quotes, final.Curve.GapFill, _snapshotPath);
        _live = started.Live ?? throw new InvalidOperationException(started.Error!.Message);
        return refused ?? new RemoveOutcome(true, null);
    }

    // Checked before anything is stopped, so a refusal never stops the working curve. It keeps the curve's gap fill.
    private static RemoveOutcome? CheckRemoval(CurveSnapshot snapshot, int years)
    {
        if (!snapshot.Quotes.Any(quote => quote.Years == years))
            return new RemoveOutcome(false, $"There is no {years}-year quote to remove.");

        var built = Curve.Build([.. snapshot.Quotes.Where(quote => quote.Years != years)], snapshot.Curve.GapFill);
        return built.Curve is null
            ? new RemoveOutcome(false, $"Without the {years}-year quote: {built.Error!.Message}")
            : null;
    }

    /// <summary>
    /// With a snapshot path, restores from it if the file exists, and starts fresh (saving there) if it does not.
    /// A file it cannot restore (damaged, another currency, unsupported format, quotes that do not build) returns an
    /// error and is left alone, so the demo never overwrites what it could not read.
    /// The swap amount is kept in a second file next to it (the amount is demo state, not curve state). A missing amount file
    /// means the default amount, a damaged one is refused and left alone (even on a fresh start), and a fresh start saves the default.
    /// A blank path throws, and so do file faults such as a missing folder or permission denied.
    /// </summary>
    public static OpenResult Open(string? snapshotPath)
    {
        if (snapshotPath is null)
            return new OpenResult(Start(), false, null);

        // The amount file is read first, so a damaged one is refused before any worker starts.
        var amountPath = SwapAmountFile.PathFor(snapshotPath);
        double? savedAmount = null;
        var loaded = SwapAmountFile.Load(amountPath);
        if (loaded is not null)
        {
            if (loaded.Amount is null)
                return new OpenResult(null, false, loaded.Error);

            savedAmount = loaded.Amount;
        }

        var restored = LiveCurve.Restore(snapshotPath);
        if (restored.Live is not null)
            return new OpenResult(new DemoSession(restored.Live, amountPath: amountPath, amount: savedAmount, snapshotPath: snapshotPath), true, null);

        if (restored.Error!.Kind != RestoreErrorKind.FileMissing)
            return new OpenResult(null, false, restored.Error.Message);

        SwapAmountFile.Save(amountPath, DemoSwap.Amount);
        var started = LiveCurve.Start(StartingQuotes, GapFill.LogLinear, snapshotPath);
        return new OpenResult(new DemoSession(started.Live ?? throw new InvalidOperationException(started.Error!.Message), amountPath: amountPath, snapshotPath: snapshotPath), false, null);
    }

    public DemoView Show()
    {
        var snapshot = _live.GetSnapshot();
        return new DemoView(snapshot, Swap.Value(snapshot.Curve));
    }

    public async Task<SendOutcome> Send(SwapQuote quote)
    {
        // Each quote gets its own answer, so a late answer for an earlier quote cannot be mistaken for this one.
        try
        {
            var result = await _live.PublishAndWait(quote).WaitAsync(_timeout);
            return result.Snapshot is not null
                ? new SendOutcome(SendOutcomeKind.Adopted, quote, null)
                : new SendOutcome(SendOutcomeKind.Rejected, quote, result.Rejection);
        }
        catch (TimeoutException)
        {
            return new SendOutcome(SendOutcomeKind.TimedOut, quote, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ChannelClosedException)
        {
            // The worker has stopped (in practice a failed save), so the curve will not change again.
            // Quotes sent after the first failure find the queue closed, with the original error inside.
            var reason = exception is ChannelClosedException { InnerException: { } inner } ? inner.Message : exception.Message;
            return new SendOutcome(SendOutcomeKind.Failed, quote, null, reason);
        }
    }

    public Task Stop() => _live.StopAsync();
}
