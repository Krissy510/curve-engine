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

C# / .NET 10, ASP.NET Core, NUnit, React, TypeScript, Vite, Vitest, Python (matplotlib), Docker, Terraform, GitHub Actions.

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

Two machines, shown side by side and never averaged. Each cell is the middle of the runs, with the range in brackets.

| | Mac | Windows |
|---|---|---|
| Machine | Apple M2, 8 cores, Arm64, macOS, .NET 10.0.14 | Intel i7, 28 logical cores, x64, Windows 11, .NET 10.0.16 |
| Runs | 3 runs, 22 Dec 2026 | 4 runs, 22 Dec 2026 (live path: 9 more runs on 21 Dec) |

**Risk by quote, one thread against `Parallel.For`**

| Quotes | Mac single | Mac parallel | Windows single | Windows parallel |
|---|---|---|---|---|
| 5 | 49 µs (48 to 49) | 52 µs (51 to 53), no faster than single | 88 µs (88 to 89) | 25 to 61 µs, too noisy to name a winner |
| 51 | 93 µs (92 to 93) | 45 µs (44 to 46), about 2.0 to 2.1x faster | 84 µs (83 to 89) | 31 µs (30 to 32), about 2.6 to 2.9x faster |

Parallel pays off on the larger curve on both machines. On the small curve it is a tie on the Mac and not reliable on Windows. The Windows 5-quote single-thread sweep is about twice the Mac's for the same work. The cause is not found, and it does not affect the live path figures below.

**Live path, one currency, one worker**

| | Mac | Windows |
|---|---|---|
| Quote to new snapshot | about 13 to 16 µs | about 14 to 20 µs (one run at 34 µs) |
| What-if curve and value, 5 quotes / 51 quotes | about 7.6 µs / 1.7 µs | about 6.5 µs / 1.6 µs |
| Quotes per second one worker sustains | about 64,000 to 78,000 | about 30,000 to 71,000 |
| Snapshot reads, 4 readers, writer busy | about 6 billion per second (the pointer read only) | about 8 to 10 billion per second (the pointer read only) |

**Headroom of about 50 to 80 times on the Mac and about 30 to 70 times on Windows** against a synthetic load of 1,000 quotes per second. I chose that load as a round number. It is not measured from a feed, and it is counted as all landing on one worker. So no case for more workers at this load. More in [benchmark limits](docs/limitations/benchmarks.md).

**Two machines, indicative, not a live measurement.** This is not a speed claim for other machines.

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
