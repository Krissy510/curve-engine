# Risk by bumping

**Problem:** show which quote moves a swap's value, and by how much.

**Options**
- Bump one quote by 1 basis point, rebuild the curve, value again, subtract.
- Analytic sensitivities, worked out by formula.
- Automatic differentiation.

**Choice:** bump and rebuild.

**Why:** it works with any gap-filling method and reuses code that is already tested. Analytic maths needs a separate version for each fill method, which is too much for a one-person project. The cost is one rebuild per quote, which is slow on large curves. That cost is listed in [limitations](../limitations/risk-cost.md), and faster risk is in [next](../next/faster-risk.md).
