# Curve engine

Interest rate swap quotes go in. A discount curve comes out, and it stays up to date as new quotes arrive.

**[Try the live what-if page](https://curve-engine-bedliw2pea-nw.a.run.app)** (the first load after a pause can be slow).

**What this shows:** a live-updating service with a clear concurrency design, maths checked against hand-worked numbers, honest benchmarking, and AI-written code that I reviewed and corrected.

- **All quotes are synthetic. This is not for real trading.**
- **AI wrote the code. I made the design decisions and reviewed the code.** See [AI corrections](docs/ai-corrections/README.md).

## Terms in one line each

- **Swap:** a deal to exchange a fixed rate for a floating rate.
- **Quote:** the fixed rate that makes a swap worth zero today (the par swap rate).
- **Discount curve:** what $1 in each future year is worth today.
- **Snapshot:** one complete, unchangeable copy of the curve and its quotes.
- **DV01:** how much a swap's value changes when a quote moves 0.01%.
- **What-if:** valuing a swap on quotes you type in, without touching the live curve.

More in [Curve maths](docs/curve-maths/README.md).

## Tech stack

- **Backend:** C# / .NET 10, ASP.NET Core
- **Frontend:** React, TypeScript, Vite
- **Testing:** NUnit, Vitest
- **Charts:** Python (matplotlib)
- **Infra and CI:** Docker, Terraform, GitHub Actions

## How it works

One queue, one worker and one immutable snapshot per currency. Readers take the latest snapshot and never block the writer. The what-if API is a separate path. It builds a throwaway curve and never changes the live one.

```mermaid
flowchart TD
    subgraph L["Live curve, one per currency (USD, EUR, GBP, JPY)"]
        Q[New quotes] --> QU[Queue] --> W[One worker builds the curve]
        W -->|bad batch| X[Rejected, last good curve stays]
        W -->|good batch| F["Save to file (if set)"] --> S[Swap in new snapshot]
        S --> R[Readers]
    end
    subgraph I["What-if, never touches the live curve"]
        T[Quotes you type] --> API[What-if API] --> C[Throwaway curve] --> V[Value and risk]
    end
```

## Run it

**You need:** the .NET 10 SDK. For the web page, Node 22. For the chart, `uv`. For Docker, Docker.

| What | Command | Notes |
|---|---|---|
| Console demo | `dotnet run --project src/CurveEngine.Demo` | A menu: play a script of quotes, send your own, show the curve. Add `-- --snapshot curve.json` to save and restore. |
| API | `dotnet run --project src/CurveEngine.Api --urls http://localhost:5000` | `GET /api/book` shows four curves. EUR is faulted on purpose, so you can see the others carry on. |
| Web page | `cd web`, `npm install`, `npm run dev` | Open http://localhost:5173. Start the API first. |
| Docker | `docker build -t curve-engine .` then `docker run -p 8080:8080 curve-engine` | Page and API on http://localhost:8080. |
| Chart | `dotnet run --project src/CurveEngine.Export -- chart.json` then `uv run --with matplotlib python/plot_sweep.py chart.json` | Swap value across a sweep of 5-year rates. |
| Benchmark | `dotnet run -c Release --project src/CurveEngine.Demo -- --bench` | See below. |
| Load test | `dotnet run -c Release --project src/CurveEngine.Demo -- --load` | Portfolios up to 100,000 swaps. Takes several minutes. See below. |

Terraform for running the container on Cloud Run is in `infra/`. The full steps are in [docs/deploy](docs/deploy/README.md).

The page must not use inline scripts or `style` attributes, because the Content-Security-Policy is `default-src 'self'`.

To deploy, open the Actions tab, pick Deploy, and run it on `main`. It only deploys a commit whose CI passed. One-time setup, after `terraform apply`:

```
gh variable set GCP_WIF_PROVIDER --body "$(terraform -chdir=infra output -raw workload_identity_provider)"
gh variable set GCP_DEPLOY_SA --body "$(terraform -chdir=infra output -raw deploy_service_account)"
```

## Test it

| Part | Command | What it checks |
|---|---|---|
| C# | `dotnet test` | Engine and API tests. |
| Web | In `web/`: `npm install`, then `npm run build`, `npm test`, `npm run lint`, `npm run format:check` | Build, tests, lint and format. |
| Python | `dotnet run --project src/CurveEngine.Export -- chart.json` then `uv run --with matplotlib python/plot_sweep.py chart.json` | Checks the engine's JSON file: quotes price back, years 1 to 3 rebuilt in Python, the starting swap value, and the value never falls. Not risk or gap filling. Prints `Checks passed`, or `CHECK FAILED` and exits with 1. |

Python has no unit tests. The script's own checks are the test, and CI does not run them.

## Benchmarks

Risk by quote bumps each quote and rebuilds the curve. Each bump is independent, so it can run in parallel. The same `--bench` run also times the live path. All quotes are synthetic.

Two machines, shown side by side and never averaged. Each run warms up for 5 seconds, then times 5 rounds. The snapshot pointer reads are the exception: one second each, with no warm-up. Cells are the middle of the runs, with the range of the runs in brackets.

| | Mac | Windows |
|---|---|---|
| Machine | Apple M2, 8 cores (4 performance, 4 efficiency), Arm64, .NET 10.0.14 | Intel i7, 28 logical cores, x64, Windows 11, .NET 10.0.16 |
| Runs | 6 runs | 6 runs |
| Date | 22 Dec 2026 | 22 Dec 2026 |

**Risk by quote, one thread against `Parallel.For`.** This is the risk sweep, not the single writer.

| Quotes | Mac single | Mac parallel | Windows single | Windows parallel |
|---|---|---|---|---|
| 5 | 48 µs (47 to 48) | 51 µs (50 to 51), no faster than single | 40 µs (39 to 42) | 25 µs (23 to 26), about 1.5 to 1.8x faster |
| 51 | 93 µs (92 to 93) | 46 µs (46), about 2.0x faster | 86 µs (83 to 90) | 33 µs (31 to 36), about 2.4 to 2.7x faster |

**Live path, one currency, one worker**

| | Mac | Windows |
|---|---|---|
| Quote to new snapshot, publish and wait for the ack (median) | 13 µs (12.7 to 15.7), single rounds up to 19 µs | 9 to 15 µs, it differs between runs |
| 99th percentile and slowest quote | 21 to 26 µs and 76 to 93 µs (3 runs) | 24 to 38 µs and 91 to 135 µs (6 runs) |
| What-if curve and value, 5 quotes / 51 quotes | 7.6 µs / 1.7 µs | 6.5 µs / 1.6 µs |
| Quotes completed per second, one at a time | about 62,000 to 66,000 (3 runs) | about 62,000 to 102,000 (4 runs, it differs between runs) |

**Headroom: at least about 54 times** against a synthetic load of 1,000 quotes per second. The worst round, rounded down, was 54x on the Mac and 58x on Windows, both worked out from the mean. I chose the 1,000 as a round number. It is not measured from a feed, and it is counted as all landing on one worker.

At that load a worker would be busy about 1 to 2% of the time, if one ack round trip is taken as its service time. This is a closed-loop latency measurement with one quote in flight, so no queue builds. It supports one claim only: no case for more workers at this load. It says nothing about where a worker would saturate, or about bursts. More in [benchmark limits](docs/limitations/benchmarks.md).

**Two machines, indicative, not a live measurement.** This is not a speed claim for other machines. The API does not save to disk, so no disk write is in these numbers.

### Portfolio load

Value and risk by quote for 100,000 synthetic whole-year swaps, on the Mac above, one run of `--load` on 30 Dec 2026.

| Quotes, swap length | Rebuild, 1 thread | Rebuild, parallel | Reuse, 1 thread | Reuse, parallel |
|---|---|---|---|---|
| 5, up to 10 years | 5.8 s | 1.3 s | 9 ms | 3 ms |
| 51, up to 10 years | 10.6 s | 5.2 s | 70 ms | 28 ms |
| 51, up to 51 years | 12.1 s | 6.2 s | 159 ms | 63 ms |

With curves built once and reused, value and risk for 100,000 swaps took under 0.2 seconds on one thread. Only the load test does this: `RiskByQuote` and `ValueOnQuotes` still rebuild for every swap.

Building the curves again for every swap is the slow part. Building them once and reusing them is about 75 to 640 times faster on one thread. More in [benchmarks](docs/limitations/benchmarks.md#portfolio-load-test).

## The order I built it

1. Build a curve from swap quotes, and fill the gaps between years.
2. Value a swap and show its risk (DV01).
3. Update the curve live: one queue, one worker, readers always see a complete curve.
4. Restore the curve after a restart.
5. Value on "what if" quotes without touching the live curve.
6. Python chart, and a single-thread against `Parallel.For` timing.
7. One curve per currency (USD, EUR, GBP, JPY), so one can fail while the others keep running.
8. Web API and what-if page, in one Docker container.

## Docs

- [Decisions](docs/decisions/README.md): the big choices and why
- [AI corrections](docs/ai-corrections/README.md): where the AI was wrong
- [Limitations](docs/limitations/README.md): what it does not do
- [Next](docs/next/README.md): what could come next
- [Curve maths](docs/curve-maths/README.md): the finance, with worked examples

## License

[Apache-2.0](LICENSE). Copyright 2026 Kris Raviphas. All quotes are synthetic. Not for real trading.
