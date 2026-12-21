# Crash recovery

**Problem:** after a restart, the curve should come back as it was, with the same version.

**Options**
- A journal of every accepted batch, replayed on start.
- One snapshot file holding the latest state.

**Choice:** one snapshot file per currency. The curve is rebuilt on load, not saved.

**Why:** replaying every batch ends with the same quotes as loading the last snapshot. A journal adds extra rules and growth for one benefit, history, which is not needed. The file is overwritten each save (about 1.5 KB). It is written to a temp file and moved over the old one, before the publish, so no reader sees a snapshot newer than the file. A missing or wrong file is an error, not a fresh start.

Several AI reviews agreed. Their views are correlated, so I treat that as a recommendation, not proof.

What this does not promise is in [limitations](../limitations/crash-recovery.md).
