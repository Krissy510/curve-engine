# Web page (phase 5, slice 3)

A small React and TypeScript page for the what-if valuation. Set the swap, enter the quote rates, press Calculate. It shows who is in the money, a zero rate chart, the risk by quote and the curve. All quotes are synthetic.

Percent in the boxes, fractions on the wire. Only `src/api.ts` converts. A blank quote rate in the middle means "no quote for that year": the library fills it. Year 1 and the swap's last year are required.

## Run it

Start the API first. The dev server sends `/api` to `http://localhost:5000`.

```powershell
dotnet run --project src/CurveEngine.Api --urls http://localhost:5000
```

Then the page:

```powershell
cd web
npm install
npm run dev
```

Open http://localhost:5173.

## In the Docker image

`npm run build` writes `web/dist`. The `Dockerfile` copies it into the API's `wwwroot`, so one container serves the page and `/api` from the same origin (no CORS). The `/api` proxy in `vite.config.ts` is for `npm run dev` only. The theme script is `public/theme.js`, a separate file, because the Content-Security-Policy (`default-src 'self'`) blocks inline scripts. Do not add inline scripts or `style=""` attributes to `index.html`. See [docs/deploy.md](../docs/deploy.md).

## Checks

```powershell
npm run build
npm test
npm run lint
npm run format:check
```

`npm test` reads the golden JSON files written for the C# tests (`tests/CurveEngine.Api.Tests/golden`), so a change to the API shape fails here too.

## Files

- `src/api.ts`: types, runtime checks, `classify`, percent helpers, `buildRequest`, `postValuation`.
- `src/swap.ts`: the annuity, the par swap rate and who is in the money.
- `src/format.ts`: money, percent and thousands commas.
- `src/App.tsx`: the navbar, the theme toggle and the page list.
- `src/WhatIf.tsx`: the swap form and the Calculate button.
- `src/Results.tsx`: who is in the money, the chart and the tables.
- `test/`: Vitest.
