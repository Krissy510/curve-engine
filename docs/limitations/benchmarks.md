# Benchmarks

`dotnet run -c Release --project src/CurveEngine.Demo -- --bench` times the risk sweep (one thread against `Parallel.For`) and the live path: quote to new snapshot, snapshot reads while a writer is busy, building a what-if curve, and the quotes per second one worker sustains.

The numbers come from one Windows 11 machine (x64, 28 logical cores, .NET 10.0.16) on 21 Dec 2026. They are indicative only, not a live measurement of the running service, and all quotes are synthetic. Parallel timings vary from run to run, so a winner is named only when the round ranges do not overlap.

## What the live path numbers mean

- **Quote to new snapshot:** one quote published and waited for, one at a time. About 14 to 20 microseconds in most runs. One run in nine was about 34 microseconds, so treat the figure as a range.
- **Snapshot reads:** 4 reader threads taking the latest snapshot in a tight loop while another thread keeps the worker busy. About 8 to 10 billion reads per second in total. This is only the pointer read, with nothing done with the snapshot, so it shows readers are not blocked by the writer. It is not a request rate.
- **What-if curve:** build the curve and value one swap, no risk. About 6.5 microseconds at 5 quotes and 1.6 at 51. The 5-quote curve is slower because its years have gaps that gap filling must search. The 51-quote curve has none.
- **Quotes per second one worker sustains:** one second divided by the quote-to-snapshot time, about 30,000 to 70,000 quotes per second (one snapshot per quote, no batching). Quotes queued in a burst are applied in batches with one curve build per batch. That is faster, depends on the quotes, and is not measured.

## Headroom

**About 30 to 70 times** a synthetic load of 1,000 quotes per second, and 50 to 70 times in most runs.

The 1,000 is a round number I chose to compare against. It is not measured from a feed. It is treated as all landing on one worker, which is the harder case, because the book is partitioned by currency and each currency has its own worker. Four currencies would split it. At this headroom, adding more workers is not needed for this load.

## Limits

- One machine, 9 runs of the program for the live path figures, each with 5 rounds. Not a claim for other machines.
- The release was run with nothing else heavy on the machine, but it was not an isolated lab machine. The 34 microsecond run shows it was not perfectly quiet.
- The single-thread sweep takes about the same time at 5 and at 51 quotes (about 84 to 88 microseconds). This is a coincidence of two effects, not a bug. The 5-quote sweep does 6 curve builds, each slower because its years have gaps to fill. The 51-quote sweep does 52 builds, each fast because it has no gaps. The allocations per sweep differ a lot (about 14 KB against 499 KB), so the work is not the same.
- The server is not timed. HTTP, JSON and the network are not in these numbers.
- At 5 quotes the single thread and `Parallel.For` could not be told apart on an earlier machine. On this one `Parallel.For` is about 2.3 times faster at 5 quotes and about 2.6 times at 51.
