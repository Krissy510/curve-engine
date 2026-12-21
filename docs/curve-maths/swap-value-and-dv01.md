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
