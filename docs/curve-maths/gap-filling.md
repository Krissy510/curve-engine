# Gap filling

Markets quote only some years. The years in between still need a factor, so the engine fills them.

## Log-linear (the default)

Draw a straight line through the logs of the factors. For one missing year that is the geometric mean of its neighbours:

    year 4 = √(year 3 × year 5)

The factor after the gap and the filled factors depend on each other, and there is no closed form. So the engine uses bisection: guess, fill, price the next quote, halve the guess range, repeat until the quote prices to par.

## Worked example

Quotes 4%, 3.9%, 3.85% and 3.9% for years 1, 2, 3 and 5. Year 4 has no quote.

| Year | 1 | 2 | 3 | 4 (filled) | 5 |
|---|---|---|---|---|---|
| Factor | 0.961538 | 0.926372 | 0.892937 | 0.858738 | 0.825848 |

## Limits of guessing

- No quote checks year 4 alone. Linear filling gives 0.8594 instead of 0.8587, and every quote still matches.
- Log-linear gives a constant forward rate across the gap (3.98% in the example), so forward rates jump at each quoted year.
