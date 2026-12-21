# Zero rate

The API shows a **zero rate** next to each discount factor. It is the single yearly rate `z` that gives the same factor over that many years.

    factor = 1 / (1 + z)^years
    z = factor^(-1 / years) - 1

Annual compounding matches the yearly payments, so at year 1 the zero rate equals the 1-year quote. A factor above 1 gives a negative rate. Continuous compounding is not used.

## Worked example

The factors below are illustrative. They are not from the quote examples in the other files.

| Year | Factor | Zero rate |
|---|---|---|
| 1 | 0.96 | 1 / 0.96 - 1 = 4.1667% |
| 2 | 0.90 | 1 / √0.90 - 1 = 5.4093% |

Check: 1.054093 squared is 1.11111, which is 1 / 0.90.

The 2-year zero rate sits above the 2-year par rate (0.1 ÷ (0.96 + 0.90) = 5.3763%) because the curve slopes up. That is expected.
