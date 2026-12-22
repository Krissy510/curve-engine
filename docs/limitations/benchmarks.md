# Benchmarks

`dotnet run -c Release --project src/CurveEngine.Demo -- --bench` times the risk sweep (one thread against `Parallel.For`) and the live path: quote to new snapshot, building a what-if curve, snapshot reads while a writer is busy, and the quotes completed per second.

The numbers come from two machines, shown side by side in the [README](../../README.md#benchmarks) and never averaged:

- **Mac:** Apple M2, 8 cores (4 performance, 4 efficiency), Arm64, .NET 10.0.14. 6 runs at the 5 second warm-up (3 of them with the tail and mean-based throughput figures), plugged in, nothing else heavy running.
- **Windows:** Intel i7, 28 logical cores, x64, Windows 11, .NET 10.0.16. 6 runs, on mains power and the High performance plan, with the usual background software running.

All runs are from 22 Dec 2026. They are indicative only, not a live measurement of the running service, and all quotes are synthetic. A winner is named only when the round ranges do not overlap.

## Warm-up

Each timed case warms up for at least 5 seconds before timing. The snapshot pointer reads are the exception: they run for one second with no warm-up, which is another reason not to rely on that figure. The first version used 0.5 seconds, and that was too short. On the Windows machine it left the 5-quote single-thread sweep at about 85 to 88 microseconds. A 3 second warm-up settled it at about 39, with no runtime settings changed. The earlier explanation, that the two sweeps cost the same by coincidence, was wrong: it was just under-warming. On the Mac the longer warm-up changed almost nothing.

A sweep is one baseline build plus one build per quote. At 5 quotes that is 6 builds, about 6.5 microseconds each on Windows and 7.6 on the Mac, which gives the measured 40 and 47 microseconds. At 51 quotes it is 52 faster builds, about 1.6 microseconds each, which gives about 85 on Windows and 88 on the Mac, close to the 86 and 93 measured. The 5-quote curve has gaps to fill, so each build costs more.

## What the live path numbers mean

- **Quote to new snapshot:** one quote published and waited for, one at a time, so it is an ack round trip. It includes the queue write, the worker waking, the curve build and the hand-back to the caller. It is not the worker's own service time. Mac about 13 microseconds. Windows 9 to 15, and it differs between runs (about 9 to 10 in some, 14 to 15 in others). The cause is not found.
- **Tail:** on Windows the 99th percentile was 24 to 38 microseconds and the slowest quote 91 to 135 microseconds (6 runs, every timed quote pooled). On the Mac it was 21 to 26 microseconds and 76 to 93 microseconds (3 runs), and its single rounds reached about 19 microseconds.
- **What-if curve:** build the curve and value one swap, no risk. About 7.6 microseconds at 5 quotes and 1.7 at 51 on the Mac, and 6.5 and 1.6 on Windows.
- **Quotes completed per second:** the quotes completed in a round divided by the time the round took, one at a time and one snapshot per quote. Slow quotes count, so this is one over the mean latency, not the median. About 62,000 to 66,000 on the Mac (3 runs) and 62,000 to 102,000 on Windows (4 runs, which differ because the quote-to-snapshot time does). Quotes queued in a burst are applied in batches with one curve build per batch. That is faster, depends on the quotes, and is not measured.
- **Snapshot pointer reads:** 4 reader threads taking the latest snapshot in a tight loop while another thread keeps the worker busy. About 6 billion per second in total on the Mac and 10 billion on Windows. This is only a field load, with nothing done with the snapshot. It shows readers are not blocked by the writer. It is not a request rate, and it is not comparable between machines.

## Headroom

**At least about 54 times** a synthetic load of 1,000 quotes per second. The worst single round, rounded down, was 54 times on the Mac and 58 times on Windows, both worked out from the mean.

The 1,000 is a round number I chose to compare against. It is not measured from a feed. It is treated as all landing on one worker, which is the harder case, because the book is partitioned by currency and each currency has its own worker. Four currencies would split it.

At that load a worker would be busy about 1 to 2% of the time, if one ack round trip is taken as its service time. That is conservative, because the round trip includes hand-offs between threads that are not the worker's own work.

This is a latency measurement with one quote in flight. No queue builds, so it says nothing about queue depth, bursts, or the load at which a worker would saturate. It supports one claim only: at this load there is no case for more workers. It does not size a worker or say where more would be needed.

## Limits

- Two machines and a few runs each. Not a claim for other machines.
- Neither machine was an isolated lab machine. The Mac load average was 1.5 to 4.6 during the runs, and the last set started right after a build and indexing had settled.
- The headroom is closed loop. There is no run at a fixed arrival rate with a queue, no saturation test, and no 4-currency run.
- On the 51-quote sweep the Mac 95th percentile was 240 to 290 microseconds against a 92 microsecond median. That is probably garbage collection, and it was not checked.
- Parallel wins at 51 quotes on both machines. At 5 quotes it wins on Windows (about 1.5 to 1.8 times) and not on the Mac. The Mac has 4 efficiency cores, which may explain it. That was not tested. This is the risk sweep, off the single writer, so it is not an argument for more workers.
- The live curve is only timed with 5 quotes.
- The API does not save to disk, so no disk write is in these numbers. The Demo with `--snapshot` flushes to disk on every swap, and that would cost much more than a curve build. It is not timed.
- The server is not timed. HTTP, JSON and the network are not in these numbers.
