# Crash recovery

**Problem:** after a restart, the curve should come back as it was, with the same version.

**Options**
- A journal of every accepted batch, replayed on start.
- One snapshot file holding the latest state.

**Choice:** one snapshot file per currency (format, version, currency, gap fill, quotes). The curve is rebuilt on load, not saved.

**Why:** replaying every batch ends with the same quotes as loading the last snapshot. A journal adds rules for torn lines, cutting the tail and growth. Its one extra is history, which is not needed. The file is overwritten each save, so it stays about 1.5 KB. Each save goes to a temp file and then moves over the old one, and happens before the publish, so no reader sees a snapshot newer than the file. A missing or wrong file is an error, not a fresh start.

**What this does and does not promise:** after a process crash, the file is the old snapshot or the new one, never a torn one. The file is flushed to disk, but the folder is not, so power loss is not claimed. Only `Restore` checks the currency in the file. `Start` overwrites whatever file is there. A failed save stops that currency's worker.

Several AI reviews of one model agreed on a snapshot over a journal. Their views are correlated, so I treat that as a recommendation, not as independent proof.
