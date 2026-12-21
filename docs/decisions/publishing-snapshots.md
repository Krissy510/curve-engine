# Publishing snapshots

**Problem:** many readers want the live curve while quotes keep arriving. A reader must never see half an update.

**Options**
- A lock around the curve for readers and writer.
- Copy the curve for each reader.
- One writer builds a complete immutable snapshot and swaps it in.

**Choice:** one writer swaps an immutable snapshot. Readers take no lock.

**Why:** a snapshot holds the curve and its quotes together, so a reader holds one consistent picture. Only one worker ever writes, so a plain volatile swap is enough. Readers should call `GetSnapshot()` once and keep the result. Two calls can return two different snapshots, and nothing enforces this, so the docs say it plainly. The wording is "readers take no lock", never "lock-free".
