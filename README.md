# Curve engine

Interest rate swap quotes go in. A discount curve comes out, and it stays up to date as new quotes arrive.

- **All quotes are synthetic. This is not for real trading.**
- **AI wrote the code. I made the design decisions and reviewed the code.** See [AI corrections](docs/ai-corrections/README.md) for where the AI got it wrong.

## Tech stack

C# / .NET 10, ASP.NET Core, NUnit, React, TypeScript, Vite, Vitest, Python (matplotlib), Docker, GitHub Actions.

## How it works

One queue, one worker and one immutable snapshot per currency. Readers take the latest snapshot and never block the writer. The what-if API is a separate path. It builds a throwaway curve and never changes the live one.

```mermaid
flowchart LR
    subgraph C["One per currency (USD, EUR, GBP, JPY)"]
        Q[Quotes] --> QU[Queue] --> W[One worker] --> S[Snapshot] --> R[Readers]
    end
    API[What-if API] -.->|own curve, never touches the live one| V[Value and risk]
```

## Run it

Console demo (menu to play a script of quotes, send your own, and see the curve):

```powershell
dotnet run --project src/CurveEngine.Demo
```

Add `-- --snapshot curve.json` to save each new curve and restore it on the next run.

API (read-only apart from the stateless what-if call; `GET /api/book` shows four curves, and EUR is faulted on purpose to show the others carry on):

```powershell
dotnet run --project src/CurveEngine.Api --urls http://localhost:5000
```

Web page (start the API first, then open http://localhost:5173):

```powershell
cd web
npm install
npm run dev
```

Docker (one container serves the page and the API on http://localhost:8080):

```powershell
docker build -t curve-engine .
docker run -p 8080:8080 curve-engine
```

Chart (writes the curve and risk for a sweep of 5-year rates, then draws it):

```powershell
dotnet run --project src/CurveEngine.Export -- chart.json
uv run --with matplotlib python/plot_sweep.py chart.json
```

Web checks, run in `web/`: `npm run build`, `npm test`, `npm run lint` and `npm run format:check`. The page must not use inline scripts or `style` attributes, because the Content-Security-Policy is `default-src 'self'`.

## Single thread against Parallel.For

Risk by quote bumps each quote and rebuilds the curve. Each bump is independent, so it can run in parallel. Run it with:

```powershell
dotnet run -c Release --project src/CurveEngine.Demo -- --bench
```

One run, one Mac (Arm64, 8 cores, .NET 10, Release build), taken from my earlier notes and not rerun at this commit. Each cell is the middle of 5 round medians, with the range in brackets.

| Quotes | Single thread | Parallel | Result |
|---|---|---|---|
| 5 | 51 µs (50 to 51) | 43 µs (42 to 55) | Cannot be told apart |
| 51 | 95 µs (95 to 96) | 46 µs (46 to 56) | Parallel about 2x faster |

**One machine, one program.** This is not a speed claim for other machines. The thread pool is already warm. Parallel stays nearly flat between 5 and 51 quotes, which points to scheduling overhead more than useful work.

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
