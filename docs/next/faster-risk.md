# Faster risk

Replace bump-and-rebuild with analytic sensitivities or automatic differentiation.

Risk now rebuilds the curve once per quote. Maths-based risk would need one version per gap-filling method, which was too large for this project. Automatic differentiation could avoid that, at the cost of a bigger design.

See [risk by bumping](../decisions/risk-by-bumping.md) and [risk cost](../limitations/risk-cost.md).
