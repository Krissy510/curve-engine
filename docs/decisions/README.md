# Decisions

One file per big choice. Each has: Problem, Options, Choice, Why.

| Decision | In one line |
|---|---|
| [Gap filling](gap-filling.md) | Log-linear by default, linear as the other choice |
| [Risk by bumping](risk-by-bumping.md) | Bump a quote and rebuild, not analytic maths |
| [Publishing snapshots](publishing-snapshots.md) | One writer swaps an immutable snapshot, readers take no lock |
| [Bad quotes](bad-quotes.md) | Reject the whole batch and keep the last good curve |
| [Crash recovery](crash-recovery.md) | One snapshot file, not a journal |
| [One worker per currency](one-worker-per-currency.md) | A fault is reported and not restarted automatically |
