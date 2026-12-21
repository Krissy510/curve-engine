# Risk cost

Risk by quote bumps each quote and rebuilds the curve, so a risk run costs one rebuild per quote. That is fine at 51 quotes and would not be for big portfolios.

Gap filling makes each rebuild slower, because it searches for the factors.

Faster ways are in [next](../next/faster-risk.md). The choice is in [decisions](../decisions/risk-by-bumping.md).
