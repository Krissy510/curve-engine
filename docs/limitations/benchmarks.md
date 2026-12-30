# Benchmarks

`dotnet run -c Release --project src/CurveEngine.Demo -- --bench` times the risk sweep (one thread against `Parallel.For`) and the live path: quote to new snapshot, building a what-if curve, snapshot reads while a writer is busy, and the quotes completed per second.

The numbers come from two machines, shown side by side in the [README](../../README.md#benchmarks) and never averaged:

- **Mac:** Apple M2, 8 cores (4 performance, 4 efficiency), Arm64, .NET 10.0.14. 6 runs at the 5 second warm-up (3 of them with the tail and mean-based throughput figures), plugged in, nothing else heavy running.
- **Windows:** Intel i7, 28 logical cores, x64, Windows 11, .NET 10.0.16. 6 runs, on mains power and the High performance plan, with the usual background software running.

All `--bench` runs are from 22 Dec 2026. They are indicative only, not a live measurement of the running service, and all quotes are synthetic. A winner is named only when the round ranges do not overlap.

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

## Portfolio load test

`dotnet run -c Release --project src/CurveEngine.Demo -- --load` values synthetic portfolios of 1,000, 10,000 and 100,000 swaps, with risk by quote, two ways: **rebuild** the curves for every swap, or build them once and **reuse** them. The swaps come from a fixed seed (42): whole years, fixed rates from 3% to 5%, amounts from 1 to 100 million, paying or receiving. All four modes must give the same totals or the run stops.

The results for 100,000 swaps are in the [README](../../README.md#portfolio-load). They come from one run on the Mac only (30 Dec 2026), on mains power, with other work running (load average about 3.5 to 5). Each 100,000 figure is the middle of 5 timed runs.

Smaller portfolios, rebuild and reuse on one thread:

| Quotes, swap length | 1,000 rebuild | 1,000 reuse | 10,000 rebuild | 10,000 reuse |
|---|---|---|---|---|
| 5, up to 10 years | 58 ms | 0.08 ms | 579 ms | 0.8 ms |
| 51, up to 10 years | 110 ms | 0.65 ms | 1.1 s | 7 ms |
| 51, up to 51 years | 110 ms | 1.5 ms | 1.1 s | 16 ms |

I chose 1 second for a whole portfolio as the point where it is too slow. It is not a real requirement. This many swaps fit in 1 second when rebuilding, scaled in a straight line from the 100,000 runs:

| | 5 quotes | 51 quotes |
|---|---|---|
| 1 thread | about 17,000 | about 8,000 to 9,500 |
| Parallel (8 cores) | about 76,000 | about 16,000 to 19,000 |

- **Slow part:** rebuilding. Valuing the swaps is only about 1% of the rebuild time (worked out by taking the reuse time away, not profiled). The rest is preparing the quotes, allocating memory and building curves, which were not measured separately.
- **One extra build:** rebuild calls `ValueOnQuotes`, which builds the unmoved curve twice. That is 7 builds per swap at 5 quotes and 53 at 51, where 6 and 52 would do.
- **5 against 51 quotes** is not a pure size comparison. The 5-quote curve has gaps to fill, so each of its builds costs more.
- **Reuse** times leave out building the curves once: 0.05 ms for 5 quotes (6 curves) and 0.09 ms for 51 (52 curves).
- **Parallel** helps rebuild about 4 times with 5 quotes and about 2 times with 51. The 51-quote run allocates about 52 GB over 100,000 swaps, so garbage collection is a likely cause. That was not tested.
- **Whole years only.** Swaps could be grouped by year, which would make reuse much cheaper still. The test values them one by one. Dated swaps and rate scenarios are not tested.

## Limits

- `--bench` used two machines and a few runs each, and `--load` one run on the Mac. Not a claim for other machines.
- Neither machine was an isolated lab machine. The Mac load average was 1.5 to 4.6 during the `--bench` runs, and the last set started right after a build and indexing had settled.
- The headroom is closed loop. There is no run at a fixed arrival rate with a queue, no saturation test, and no 4-currency run.
- On the 51-quote sweep the Mac 95th percentile was 240 to 290 microseconds against a 92 microsecond median. That is probably garbage collection, and it was not checked.
- Parallel wins at 51 quotes on both machines. At 5 quotes it wins on Windows (about 1.5 to 1.8 times) and not on the Mac. The Mac has 4 efficiency cores, which may explain it. That was not tested. This is the risk sweep, off the single writer, so it is not an argument for more workers.
- The live curve is only timed with 5 quotes.
- The API does not save to disk, so no disk write is in these numbers. The Demo with `--snapshot` flushes to disk on every swap, and that would cost much more than a curve build. It is not timed.
- The server is not timed. HTTP, JSON and the network are not in these numbers.
