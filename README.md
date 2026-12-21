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

Risk by quote bumps each quote and rebuilds the curve. Each bump is independent, so it can run in parallel. The same `--bench` run also times the live path.

One run, one Windows 11 machine (x64, Intel i7, 28 logical cores, .NET 10.0.16, Release build), 21 Dec 2026. Each cell is the middle of 5 round medians, with the range in brackets. All quotes are synthetic.

| Quotes | Single thread | Parallel | Result |
|---|---|---|---|
| 5 | 84 µs (84 to 85) | 37 µs (36 to 38) | Parallel about 2.3x faster |
| 51 | 84 µs (84 to 85) | 32 µs (31 to 36) | Parallel about 2.6x faster |

| Live path | Result (spread across 9 runs) |
|---|---|
| Quote to new snapshot | about 14 to 20 µs (one run at 34 µs) |
| Snapshot reads, 4 readers, writer busy | about 8 to 10 billion per second (the pointer read only) |
| What-if curve and value, 5 quotes / 51 quotes | about 6.5 µs / 1.6 µs |
| Quotes per second one worker sustains | about 30,000 to 70,000 |

**Headroom of about 30 to 70 times** against a synthetic load of 1,000 quotes per second. I chose that load as a round number. It is not measured from a feed, and it is counted as all landing on one worker.

**One machine, indicative, not a live measurement.** This is not a speed claim for other machines. More in [benchmark limits](docs/limitations/benchmarks.md).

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
