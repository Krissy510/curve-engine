# Publishing snapshots

**Problem:** many readers want the live curve while quotes keep arriving. A reader must never see half an update.

**Options**
- A lock around the curve for readers and writer.
- Copy the curve for each reader.
- One writer builds a complete immutable snapshot and swaps it in.

**Choice:** one writer swaps an immutable snapshot. There is no lock on the snapshot read path.

**Why:** a snapshot holds the curve and its quotes together, so a reader holds one consistent picture. Only one worker ever writes. The swap uses `Volatile.Write` and readers use `Volatile.Read`, which give release and acquire ordering, so a reader sees a fully built snapshot or the previous one. Readers should call `GetSnapshot()` once and keep the result. Two calls can return two different snapshots, and nothing enforces this, so the docs say it plainly.

The claim is limited to the snapshot read. Looking up a currency in the book takes a short lock. The docs never say "lock-free".

## The queue in front of the writer

Quotes wait in a bounded queue of 1,000. When it is full, the sender waits (backpressure), so no quote is dropped for being full. The worker takes at most 1,000 quotes per batch, so a flood cannot stop publishing. Queued quotes are lost if the process dies.
