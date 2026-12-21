# Journal design

**What was wrong:** the AI proposed a journal of every accepted batch for crash recovery, with torn-line rules, a header and replay. That is more than the job needs.

**Who caught it:** a review agent. Replaying every batch ends with the same quotes as the last snapshot, and the AI's reason for a journal only argued against logging raw quotes.

**What changed:** one snapshot file per currency replaced the journal. See [crash recovery](../decisions/crash-recovery.md).
