# Gap filling

Markets quote only some years. The years in between need a factor too, so the engine fills them.

## Log-linear (the default)

Draw a straight line through the logs of the factors. For one missing year, that is the geometric mean of its neighbours:

    year 4 = √(year 3 × year 5)

The factor after the gap depends on the filled ones, and the filled ones depend on it. So the engine guesses, fills, prices the next quote, and halves the guess range until the quote prices to par.

## Worked example

Quotes 4%, 3.9%, 3.85% and 3.9% for years 1, 2, 3 and 5. Year 4 has no quote.

| Year | 1 | 2 | 3 | 4 (filled) | 5 |
|---|---|---|---|---|---|
| Factor | 0.961538 | 0.926372 | 0.892937 | 0.858738 | 0.825848 |

## Limits of guessing

- No quote checks year 4 alone. The 5-year quote only checks years 4 and 5 together.
- Linear filling gives 0.8594 for year 4 instead of 0.8587, and every quote still matches.
- Fewer quotes mean more guessing. With only the 1-year (4%) and 5-year (3.9%) quotes, year 3 comes out at 0.891180, not the 0.892937 the 3-year quote gives.
