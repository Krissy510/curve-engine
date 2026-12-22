# Swap value and DV01

The swap is a payer swap (you pay fixed, receive floating) that starts today, with annual payments and no spread.

## Value

    value = amount × ((1 - year 5 factor) - K × sum of factors for years 1 to 5)

The first part is the floating side. The second is the fixed side. The amount never changes hands. It only sizes the payments.

Paying 3.9% on $10m, with the 5-year quote moved:

| 5-year quote | Swap value |
|---|---|
| 3.60% | -$134,541 |
| 3.90% | $0 |
| 3.91% | +$4,465 |

A positive value means the deal beats today's market price. It does not mean rates are expected to rise.

## DV01 by quote

DV01 is the change in swap value for a 1 basis point (0.01%) move. Here it is worked out one quote at a time, so it is a key-rate DV01. A positive number means the payer swap gains when that quote rises.

1. Value the swap.
2. Move one quote up by 1 basis point.
3. Rebuild the curve and value again.
4. The difference is the risk for that quote.

For the 5-year swap and the 5-year quote, the value goes from $0 to +$4,465, so the risk is +$4,465.

**Sanity check:** $10m × 4.4654 (sum of factors) × 0.0001 = $4,465. Year 4 also moved, because it is filled in from years 3 and 5.

The other quotes show zero for this swap. At its market rate only the 5-year quote can change its value.

## Worked example, checked by a test

Use the curve from the [bootstrapping](bootstrapping.md) worked example: quotes 3%, 3.5% and 4% for years 1 to 3, with factors 0.970874, 0.933352 and 0.888299. The swap is a 3-year payer at 3.9% on $10m.

**Value**

    floating side = 1 - 0.888299                      = 0.111701
    fixed side    = 0.039 × (0.970874 + 0.933352 + 0.888299) = 0.039 × 2.792525 = 0.1089085
    value         = $10m × (0.111701 - 0.1089085)     = +$27,925

**3-year DV01** (the value change when the 3-year quote rises 1 basis point, from 4% to 4.01%, with the curve rebuilt). Factors 1 and 2 do not move. Factor 3 falls by (factors 1 to 2 summed + factor 3) ÷ (1 + 0.0401) × 0.0001 = (1.904226 + 0.888299) ÷ 1.0401 × 0.0001 = 0.000268486. The value moves by 1.039 times that factor change (the floating side rises by the full change and the fixed side falls by 3.9% of it), so 1.039 × 0.000268486 × $10m = +$2,789.57.

The 1-year and 2-year quotes each cost the payer a little (-$0.88 and -$1.77). A higher early quote lowers the early factors, and that alone helps the payer, because the fixed side falls. But the curve is rebuilt so that the 3-year quote stays the same, which raises factor 3 slightly. A higher factor 3 cuts the floating side (1 - factor 3) by slightly more than the fixed side fell, so the net is a small loss. The three bucket values add up to the parallel DV01 within cross terms.

Tests: `Worked_example_3_year_swap_on_the_bootstrapping_curve` in `SwapRiskTests`. The sum check is `Bucketed_DV01_sums_to_the_parallel_DV01`.
