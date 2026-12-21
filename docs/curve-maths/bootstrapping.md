# Bootstrapping

Bootstrapping finds the factors one year at a time, using the ones already found.

A quote `r` for year `n` means that paying `r` each year for `n` years prices to par. So `r` times the factors for years 1 to n, plus the last factor, equals 1.

    factor(n) = (1 - r × sum of factors for years 1 to n-1) ÷ (1 + r)

For each year, in order:
1. Add up the factors already found.
2. Multiply by the quote and take that from 1.
3. Divide by `1 + r`, because the last payment includes the principal.
4. Save the result.

## Worked example

Quotes 3%, 3.5% and 4% for years 1 to 3.

| Year | Working | Factor |
|---|---|---|
| 1 | 1 ÷ 1.03 | 0.970874 |
| 2 | (1 - 0.035 × 0.970874) ÷ 1.035 | 0.933352 |
| 3 | (1 - 0.04 × (0.970874 + 0.933352)) ÷ 1.04 | 0.888299 |

## Why it is cheap

Each year needs only the factors before it, so the system is triangular. No equation solving is needed when every year has a quote.

## Check

For every quote, `r × (sum of factors up to that year) + last factor` must equal 1. Tests use a tight tolerance because a loose one can let two small mistakes cancel out.
