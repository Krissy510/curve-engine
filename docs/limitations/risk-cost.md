# Risk cost

Risk by quote bumps each quote and rebuilds the curve, so a risk run costs one rebuild per quote. One sweep at 51 quotes took about 0.1 ms in one measured run, which is fine here. It would not scale to large portfolios.

Gap filling makes each rebuild slower, because it searches for the factors.

Faster ways are in [next](../next/faster-risk.md). The choice is in [decisions](../decisions/risk-by-bumping.md).
