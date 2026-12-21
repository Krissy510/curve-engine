# Gap filling

Markets quote only some years. The years in between need a factor too, so the engine fills them.

## Log-linear (the default)

Draw a straight line through the logs of the factors. For one missing year, that is the geometric mean of its neighbours:

    year 4 = √(year 3 × year 5)

The factor after the gap depends on the filled ones, and the filled ones depend on it. There is no closed form for that loop, so the engine uses bisection. It guesses the next factor, fills the gap, prices the next quote, and halves the guess range until the quote prices to par.

## Worked example

Quotes 4%, 3.9%, 3.85% and 3.9% for years 1, 2, 3 and 5. Year 4 has no quote.

| Year | 1 | 2 | 3 | 4 (filled) | 5 |
|---|---|---|---|---|---|
| Factor | 0.961538 | 0.926372 | 0.892937 | 0.858738 | 0.825848 |

## Forward rates

Log-linear filling gives a constant forward rate across the gap. In the example it is 3.98% from year 3 to year 5, after 3.74% from year 2 to year 3. The forward rate jumps at each quoted year. That is a known feature of the method.

## Limits of guessing

- No quote checks year 4 alone. The 5-year quote only checks years 4 and 5 together.
- Linear filling gives 0.8594 for year 4 instead of 0.8587, and every quote still matches.
- Fewer quotes mean more guessing. With only the 1-year (4%) and 5-year (3.9%) quotes, year 3 comes out at 0.891180, not the 0.892937 the 3-year quote gives.
