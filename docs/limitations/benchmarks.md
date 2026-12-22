# Benchmarks

`dotnet run -c Release --project src/CurveEngine.Demo -- --bench` times the risk sweep (one thread against `Parallel.For`) and the live path: quote to new snapshot, snapshot reads while a writer is busy, building a what-if curve, and the quotes per second one worker sustains.

The numbers come from two machines, shown side by side in the [README](../../README.md#benchmarks) and never averaged:

- **Mac:** Apple M2, 8 cores, Arm64, .NET 10.0.14. 3 runs on 22 Dec 2026, plugged in, nothing else heavy running.
- **Windows:** Intel i7, 28 logical cores, x64, Windows 11, .NET 10.0.16. 4 runs on 22 Dec 2026 for the risk sweep, and 9 more runs on 21 Dec for the live path. A laptop with the usual background software running, on mains power and the High performance plan.

They are indicative only, not a live measurement of the running service, and all quotes are synthetic. Parallel timings vary from run to run, so a winner is named only when the round ranges do not overlap.

## What the live path numbers mean

- **Quote to new snapshot:** one quote published and waited for, one at a time. About 13 to 16 microseconds on the Mac and 14 to 20 on Windows. One Windows run in nine was about 34 microseconds, so treat the figure as a range.
- **Snapshot reads:** 4 reader threads taking the latest snapshot in a tight loop while another thread keeps the worker busy. Billions of reads per second in total. This is only the pointer read, with nothing done with the snapshot, so it shows readers are not blocked by the writer. It is not a request rate, and it is not comparable between machines.
- **What-if curve:** build the curve and value one swap, no risk. About 7.6 microseconds at 5 quotes and 1.7 at 51 on the Mac, and 6.5 and 1.6 on Windows. The 5-quote curve is slower because its years have gaps that gap filling must search. The 51-quote curve has none.
- **Quotes per second one worker sustains:** one second divided by the quote-to-snapshot time (one snapshot per quote, no batching). Quotes queued in a burst are applied in batches with one curve build per batch. That is faster, depends on the quotes, and is not measured.

## Headroom

**About 50 to 80 times on the Mac and 30 to 70 times on Windows** against a synthetic load of 1,000 quotes per second.

The 1,000 is a round number I chose to compare against. It is not measured from a feed. It is treated as all landing on one worker, which is the harder case, because the book is partitioned by currency and each currency has its own worker. Four currencies would split it. At this headroom, adding more workers is not needed for this load. A worker would need to sustain about 30,000 to 80,000 quotes per second to be the limit, and that is where the question would come back.

## Limits

- Two machines and a few runs each. Not a claim for other machines.
- Neither machine was an isolated lab machine. The Mac load average was 2 to 4 during the runs, and one Windows run in nine at 34 microseconds shows it was not perfectly quiet.
- On the 5-quote curve, `Parallel.For` is no faster than one thread on the Mac, and its Windows timings vary from 25 to 61 microseconds between runs, so no winner is named there. On the 51-quote curve it is about 2.0 to 2.1 times faster on the Mac and 2.6 to 2.9 times on Windows.
- The Windows 5-quote single-thread sweep takes about 88 microseconds. The Mac takes about 49 for the same work. Six curve builds at the measured build time would give about 40 to 46 microseconds, which fits the Mac and not Windows. The cause is not found. It was steady across runs, so it is not random background noise. It does not change the live path figures or the headroom.
- The server is not timed. HTTP, JSON and the network are not in these numbers.
