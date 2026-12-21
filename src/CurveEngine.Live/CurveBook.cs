namespace CurveEngine.Live;

/// <summary>
/// One <see cref="LiveCurve"/> per currency, partitioned by currency: each has its own worker, so a fault in one
/// does not stop the others. The set of currencies is fixed when the book is made. The book owns the curves it
/// holds and stops them all in <see cref="StopAsync"/>. It never restarts a faulted curve: a person decides that,
/// and <see cref="Replace"/> is how.
/// </summary>
public sealed class CurveBook
{
    // Dictionary is not safe for a read during a write, and Replace is check-then-swap, so every access takes the lock.
    private readonly object _gate = new();
    private readonly Dictionary<Currency, LiveCurve> _curves;
    private bool _stopped;

    /// <summary>
    /// Takes a copy of the map. Each curve must be for the currency it is filed under. A null or empty map, the
    /// default currency, a null curve or a mismatched currency throws.
    /// </summary>
    public CurveBook(IReadOnlyDictionary<Currency, LiveCurve> curves)
    {
        ArgumentNullException.ThrowIfNull(curves);
        if (curves.Count == 0)
            throw new ArgumentException("A curve book needs at least one currency.", nameof(curves));

        _curves = [];
        foreach (var (currency, live) in curves)
        {
            Check(currency, live);
            _curves.Add(currency, live);
        }
    }

    public IReadOnlyCollection<Currency> Currencies
    {
        get
        {
            lock (_gate)
                return [.. _curves.Keys];
        }
    }

    /// <summary>The snapshot and the fault of one currency. False if the book has no such currency.</summary>
    public bool TryGet(Currency currency, out CurveStatus status)
    {
        if (!TryGetLive(currency, out var live))
        {
            status = null!;
            return false;
        }

        // IsStopped is read first. The worker sets its fault before it ends, so once a stop is seen, the fault is
        // already there. The other order can report a normal stop for a worker that failed between the two reads.
        var stopped = live.IsStopped;
        status = new CurveStatus(live.GetSnapshot(), live.Fault, stopped);
        return true;
    }

    /// <summary>
    /// The curve itself, to publish quotes to. False if the book has no such currency. To stop every curve,
    /// use <see cref="StopAsync"/>. To replace one curve, stop it with <see cref="LiveCurve.StopAsync"/>, then call
    /// <see cref="Replace"/>.
    /// </summary>
    public bool TryGetLive(Currency currency, out LiveCurve live)
    {
        lock (_gate)
            return _curves.TryGetValue(currency, out live!);
    }

    /// <summary>
    /// Puts a new curve in place of one that has stopped or faulted. Throws if the old one is still running,
    /// if the book has no such currency, or if the new curve is for another currency. The old curve is dropped:
    /// read its <see cref="LiveCurve.Fault"/> first if you want it. A reader that still holds the old curve keeps
    /// seeing its last snapshot, and a publish to it throws, so a quote is never queued for the new curve by mistake.
    /// The caller must not give two curves the same snapshot file. Throws after <see cref="StopAsync"/>.
    /// </summary>
    public void Replace(Currency currency, LiveCurve live)
    {
        Check(currency, live);

        lock (_gate)
        {
            if (_stopped)
                throw new InvalidOperationException("The book was stopped.");
            if (!_curves.TryGetValue(currency, out var old))
                throw new KeyNotFoundException($"The book has no {currency}.");
            if (!old.IsStopped)
                throw new InvalidOperationException($"The {currency} curve is still running. Stop it first.");

            _curves[currency] = live;
        }
    }

    /// <summary>
    /// Stops every curve and waits for each to finish its queue. Every curve is stopped even if another failed.
    /// If any worker failed, including one that failed earlier, this throws an <see cref="AggregateException"/>
    /// holding every failure.
    /// </summary>
    public async Task StopAsync()
    {
        LiveCurve[] all;
        lock (_gate)
        {
            _stopped = true;
            all = [.. _curves.Values];
        }

        try
        {
            await Task.WhenAll(all.Select(live => live.StopAsync()));
        }
        catch
        {
            // Awaiting rethrows only the first failure, and leaves out a worker that was canceled. Every failure is
            // read from the curves below.
        }

        // Each curve's Fault is set before its worker ends, so after the wait every failure is there.
        var failures = all.Select(live => live.Fault).OfType<Exception>().ToList();
        if (failures.Count > 0)
            throw new AggregateException(failures);
    }

    private static void Check(Currency currency, LiveCurve live)
    {
        if (currency.Code is null)
            throw new ArgumentException("The default currency is not a currency.", nameof(currency));
        ArgumentNullException.ThrowIfNull(live);
        if (!string.Equals(live.Currency, currency.Code, StringComparison.Ordinal))
            throw new ArgumentException($"A {live.Currency} curve cannot be filed under {currency}.", nameof(live));
    }
}
