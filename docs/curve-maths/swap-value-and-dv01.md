# Swap value and DV01

The swap is a payer swap that starts today, with annual payments and no spread.

## Value

Paying fixed rate `K` for 5 years on amount `N`:

    value = N × ((1 - year 5 factor) - K × sum of factors for years 1 to 5)

The first part is the floating side. The second is the fixed side. The amount never changes hands. It only sizes the payments.

Paying 3.9% on $10m, with the 5-year quote moved:

| 5-year quote | Swap value |
|---|---|
| 3.60% | -$134,541 |
| 3.90% | $0 |
| 3.91% | +$4,465 |

A positive value means the deal beats today's market price. It does not mean rates are expected to rise.

## DV01 by quote

The risk by quote is a key-rate DV01: the change in swap value when one quote moves up by 1 basis point (0.01%), with the others held. A positive number means the payer swap gains when that quote rises. The bump is one-sided (up only). For each quote:
1. Value the swap.
2. Move that one quote up by 1 basis point.
3. Rebuild the curve and value again.
4. The difference is the risk for that quote.

## Worked example

The 5-year swap, moving the 5-year quote from 3.90% to 3.91%.

| | Floating side | Fixed side | Value on $10m |
|---|---|---|---|
| At 3.90% | 0.174152 | 0.174152 | $0 |
| At 3.91% | 0.174573 | 0.174127 | +$4,465 |

The risk for the 5-year quote is +$4,465. Year 4 moved too, because it is filled in from years 3 and 5.

Only the 5-year quote moves a 5-year swap at its market rate, so its other rows are zero.

**Sanity check:** value change ≈ amount × sum of factors × 1 basis point = $10m × 4.4654 × 0.0001 = $4,465. This matches the bumped result.
