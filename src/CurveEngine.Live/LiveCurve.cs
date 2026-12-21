using System.Threading.Channels;

namespace CurveEngine.Live;

/// <summary>
/// A curve that follows a stream of quotes. One worker builds new curves and swaps in a new
/// snapshot. Readers do not take a lock, and one writer swaps a reference.
/// </summary>
public sealed class LiveCurve
{
    internal const int QueueSize = 1_000;
    internal const int MaxBatchSize = 1_000;

    /// <summary>The currency name in the snapshot file when the caller gives none. This engine is USD only so far.</summary>
    public const string DefaultCurrency = "USD";

    // The answer is only set when the sender asked for one with PublishAndWait.
    private readonly record struct Item(SwapQuote Quote, TaskCompletionSource<PublishResult>? Answer);

    private readonly Channel<Item> _queue = Channel.CreateBounded<Item>(
        new BoundedChannelOptions(QueueSize)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });

    private readonly GapFill _gapFill;
    private readonly Func<CurveSnapshot, IReadOnlyList<SwapQuote>, GapFill, BatchResult> _apply;
    private readonly Action<CurveSnapshot>? _save;
    private readonly Task _worker;
    private readonly string _currency;

    // Only the worker writes these two fields. Each write is one reference, so readers never see half of one.
    private CurveSnapshot _current;
    private Rejection? _lastRejection;
    private Exception? _fault;

    private LiveCurve(
        CurveSnapshot first,
        GapFill gapFill,
        Func<CurveSnapshot, IReadOnlyList<SwapQuote>, GapFill, BatchResult> apply,
        Action<CurveSnapshot>? save,
        string currency)
    {
        _currency = currency;
        _current = first;
        _gapFill = gapFill;
        _apply = apply;
        _save = save;
        _worker = Task.Run(RunWorker);
    }

    /// <summary>
    /// The newest snapshot. Call it once and use only that, because each call can return a newer one.
    /// It is a method, not a property, because two calls in a row can give different answers.
    /// </summary>
    public CurveSnapshot GetSnapshot() => Volatile.Read(ref _current);

    /// <summary>The currency name this curve was started or restored for. It goes into the snapshot file.</summary>
    public string Currency => _currency;

    /// <summary>
    /// True once the worker has ended, after a normal stop or a fault. A stopped curve cannot take quotes again.
    /// </summary>
    public bool IsStopped => _worker.IsCompleted;

    /// <summary>The last batch that was not adopted, or null. A later good batch does not clear it.</summary>
    public Rejection? LastRejection => Volatile.Read(ref _lastRejection);

    /// <summary>
    /// The exception that stopped the worker, or null while it is healthy. A rejected batch is not a fault.
    /// After a fault <see cref="GetSnapshot"/> still returns the last adopted snapshot (the last saved one, when there is a
    /// file), and nothing restarts the worker: that is a decision for the caller. The worker sets it before it fails the
    /// senders and closes the queue. No test checks that order.
    /// </summary>
    public Exception? Fault => Volatile.Read(ref _fault);

    /// <summary>
    /// Builds the first snapshot (version 1). Bad starting quotes return an error and start nothing.
    /// With a snapshot path, every adopted snapshot is saved there, starting with this one, and an
    /// existing file is overwritten, whatever currency it was for. A null path saves nothing.
    /// The currency name goes into the file, upper-cased. A blank path (when given) throws, a blank or unsupported currency throws, and so does a file fault.
    /// </summary>
    public static LiveCurveResult Start(
        IReadOnlyList<SwapQuote> startingQuotes,
        GapFill gapFill = GapFill.LogLinear,
        string? snapshotPath = null,
        string currency = DefaultCurrency)
    {
        if (snapshotPath is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(snapshotPath);
        currency = Live.Currency.Parse(currency).Code;

        return Start(startingQuotes, gapFill, BatchUpdate.Apply, SaveTo(snapshotPath, currency), currency);
    }

    internal static LiveCurveResult Start(
        IReadOnlyList<SwapQuote> startingQuotes,
        GapFill gapFill,
        Func<CurveSnapshot, IReadOnlyList<SwapQuote>, GapFill, BatchResult> apply,
        Action<CurveSnapshot>? save = null,
        string currency = DefaultCurrency)
    {
        var result = Curve.Build(startingQuotes, gapFill);
        if (result.Curve is null)
            return new LiveCurveResult(null, result.Error);

        var first = new CurveSnapshot(result.Curve, BatchUpdate.Merge([], startingQuotes), 1);
        save?.Invoke(first);
        return new LiveCurveResult(new LiveCurve(first, gapFill, apply, save, currency), null);
    }

    /// <summary>
    /// Rebuilds the live curve from a snapshot file: same quotes, same gap fill, same version.
    /// A file saved for another currency returns WrongCurrency.
    /// The curve is built again from the quotes, not loaded. A missing, damaged or unsupported-format file,
    /// or saved quotes that no longer build a curve (CurveFailed), returns an error and starts nothing,
    /// so the caller chooses whether to Start fresh.
    /// Later snapshots are saved to the same file. A null, empty or blank path throws, and so does a file fault.
    /// </summary>
    public static RestoreResult Restore(string path, string currency = DefaultCurrency) =>
        Restore(path, currency, null);

    internal static RestoreResult Restore(
        string path,
        string currency,
        Action<CurveSnapshot>? saveOverride)
    {
        currency = Live.Currency.Parse(currency).Code;

        var loaded = SnapshotFile.Load(path);
        if (loaded.State is null)
            return new RestoreResult(null, loaded.Error);

        var state = loaded.State;
        // Older files may hold the name as it was given, such as "eur", so compare the normalized name.
        var saved = Live.Currency.TryParse(state.Currency, out var savedCurrency) ? savedCurrency.Code : state.Currency;
        if (!string.Equals(saved, currency, StringComparison.Ordinal))
            return new RestoreResult(null, new RestoreError(
                RestoreErrorKind.WrongCurrency, $"The snapshot file is for {state.Currency}, not {currency}."));

        var built = Curve.Build(state.Quotes, state.GapFill);
        if (built.Curve is null)
            return new RestoreResult(null, new RestoreError(
                RestoreErrorKind.CurveFailed, $"The saved quotes do not build a curve: {built.Error!.Message}", built.Error));

        var snapshot = new CurveSnapshot(built.Curve, BatchUpdate.Merge([], state.Quotes), state.Version);
        var save = saveOverride ?? SaveTo(path, currency);
        return new RestoreResult(new LiveCurve(snapshot, state.GapFill, BatchUpdate.Apply, save, currency), null);
    }

    private static Action<CurveSnapshot>? SaveTo(string? path, string currency) =>
        path is null ? null : snapshot => SnapshotFile.Save(path, snapshot, currency);

    /// <summary>
    /// Queues a quote. Waits if the queue is full. A null quote throws, because that is a bug in the caller.
    /// After the worker has stopped, this throws.
    /// </summary>
    public ValueTask Publish(SwapQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return _queue.Writer.WriteAsync(new Item(quote, null));
    }

    /// <summary>
    /// Queues a quote and waits for what happened to it. Quotes are applied in batches, so a quote
    /// that was valid on its own is rejected if another quote in its batch is bad.
    /// If the worker fails, this throws. A null quote throws. A timeout on the caller's side does not
    /// cancel the quote: it stays queued and is still applied.
    /// </summary>
    public Task<PublishResult> PublishAndWait(SwapQuote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return QueueAndWait(quote);
    }

    private async Task<PublishResult> QueueAndWait(SwapQuote quote)
    {
        var answer = new TaskCompletionSource<PublishResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        await _queue.Writer.WriteAsync(new Item(quote, answer));
        return await answer.Task;
    }

    /// <summary>
    /// Lets the waiting quotes finish, then stops. If the worker failed, this throws its exception.
    /// Await it even if you never wait for answers. Waiting senders and later publishes also fail
    /// when the worker fails, but only this reports the original exception for a quote nobody waits on.
    /// </summary>
    public Task StopAsync()
    {
        _queue.Writer.TryComplete();
        return _worker;
    }

    private async Task RunWorker()
    {
        var items = new List<Item>();
        try
        {
            var reader = _queue.Reader;

            // Wait for one quote, then take the rest that are already waiting, up to a cap,
            // so a flood of quotes cannot keep the worker from publishing. A batch holds at most MaxBatchSize quotes.
            while (await reader.WaitToReadAsync())
            {
                items.Clear();
                while (items.Count < MaxBatchSize && reader.TryRead(out var item))
                    items.Add(item);

                if (items.Count == 0)
                    continue;

                var result = _apply(_current, [.. items.Select(item => item.Quote)], _gapFill);
                if (result.Snapshot is not null)
                {
                    // Save first, so a snapshot a reader has seen is never newer than the file.
                    // If the save throws, the worker stops and GetSnapshot() stays at the last saved snapshot.
                    _save?.Invoke(result.Snapshot);
                    Volatile.Write(ref _current, result.Snapshot);
                }
                else
                    Volatile.Write(ref _lastRejection, result.Rejection);

                var publishResult = new PublishResult(result.Snapshot, result.Rejection);
                foreach (var item in items)
                    item.Answer?.TrySetResult(publishResult);
            }
        }
        catch (Exception exception)
        {
            // Set first, so anyone who hears about the failure below can already read it.
            Volatile.Write(ref _fault, exception);

            // Senders waiting on a full queue must not hang, so close it with the failure.
            // Senders waiting for an answer must not hang either, including the ones still in the queue.
            _queue.Writer.TryComplete(exception);
            foreach (var item in items)
                item.Answer?.TrySetException(exception);
            while (_queue.Reader.TryRead(out var item))
                item.Answer?.TrySetException(exception);
            throw;
        }
    }
}
