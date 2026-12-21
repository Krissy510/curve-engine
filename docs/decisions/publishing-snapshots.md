# Publishing snapshots

**Problem:** many readers want the live curve while quotes keep arriving. A reader must never see half an update.

**Options**
- A lock around the curve.
- Copy the curve for each reader.
- One writer builds a complete immutable snapshot (it never changes after it is built) and swaps it in.

**Choice:** one writer swaps in an immutable snapshot. There is no lock on the snapshot read path.

**Why:** think of readers getting a printed copy, never the page being edited. A snapshot holds the curve and its quotes together. The swap uses `Volatile.Write` and readers use `Volatile.Read`, which guarantee a reader sees a fully built snapshot or the previous one. Call `GetSnapshot()` once and keep the result, because two calls can return two snapshots.

Looking up a currency in the book takes a short lock, so the docs never say "lock-free".

**Queue:** quotes wait in a queue of 1,000. When it is full the sender waits, so nothing is dropped for being full. The worker takes at most 1,000 per batch.
