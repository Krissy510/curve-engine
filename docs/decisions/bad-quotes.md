# Bad quotes

**Problem:** a batch of live quotes may contain one that breaks a rule, such as a rate outside the allowed range.

**Options**
- Skip the bad quote and use the rest.
- Reject the whole batch.
- Accept it and publish a broken curve.

**Choice:** reject the whole batch. Keep the last good snapshot, and report the reason.

**Why:** the new quotes are merged over the last good ones and built once, so the result is either one valid curve or none. Skipping one quote would publish a curve nobody asked for. Readers never see a broken curve, and the version does not change on a rejection.

**Trade-off:** a batch can hold quotes from more than one sender. One sender's bad quote then rejects another sender's good quote in the same batch. `PublishAndWait` tells each sender the answer for their quote, so the loser knows why and can resend. A batch holds at most 1,000 quotes.
