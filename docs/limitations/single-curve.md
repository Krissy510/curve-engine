# Single curve

One curve discounts the payments and also sets the floating side. The floating side is `1 - last factor`, with yearly payments and no spread.

For swaps on an overnight rate (SOFR, SONIA, TONA, EUR overnight), one curve is a common and reasonable setup. It is not enough for term-rate products, or where the discount curve differs from the projection curve. This engine does not model that split.

The larger gap to a real desk is conventions: real dates, day counts and payment frequencies. Swap values here will not match a desk's numbers.
