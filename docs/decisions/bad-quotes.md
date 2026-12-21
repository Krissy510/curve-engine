# Bad quotes

**Problem:** a batch of live quotes may contain one that breaks a rule, such as a rate outside the allowed range.

**Options**
- Skip the bad quote and use the rest.
- Reject the whole batch.
- Accept it and publish a broken curve.

**Choice:** reject the whole batch. Keep the last good snapshot and report the reason.

**Why:** new quotes are merged over the last good ones and built once, so the result is one valid curve or none. Skipping one would publish a curve nobody asked for. Readers never see a broken curve. The cost: one sender's bad quote also rejects another sender's good quote in the same batch. `PublishAndWait` tells each sender why, so they can resend.
