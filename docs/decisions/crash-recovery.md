# Crash recovery

**Problem:** after a restart, the curve should come back as it was, with the same version.

**Options**
- A journal of every accepted batch, replayed on start.
- One snapshot file holding the latest state.

**Choice:** one snapshot file per currency (format, version, currency, gap fill, quotes). The curve is rebuilt on load, not saved.

**Why:** replaying every batch ends with the same quotes as loading the last snapshot. A journal adds rules for torn lines, cutting the tail and growth. Its one extra is history, which is not needed. The file is overwritten each save, so it stays about 1.5 KB. Each save goes to a temp file and then moves over the old one, and happens before the publish, so no reader sees a snapshot newer than the file. A missing or wrong file is an error, not a fresh start.

Five AI review agents of one model voted 5 to 0 for this. That is a recommendation, not independent proof.
