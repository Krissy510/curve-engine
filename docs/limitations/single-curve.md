# Single curve

One curve discounts the payments and sets the floating side (`1 - last factor`, yearly payments, no spread).

For overnight-rate swaps (SOFR, SONIA, TONA) that is a common setup. It does not cover term-rate products or a separate discount curve.

The bigger gap to a real desk is conventions: real dates, day counts and payment frequencies. Values here will not match a desk's numbers.
