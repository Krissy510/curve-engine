# Two curves

Use one curve to discount payments and another to project the floating side.

Today one curve does both. For swaps on an overnight rate that is a common setup. Separate curves matter for term rates and for collateral that differs from the floating index. Adding them would change the bootstrapping, the risk run and every hand-checked example.

The bigger step towards a desk's numbers is conventions: real dates and day counts.

See [single curve](../limitations/single-curve.md).
