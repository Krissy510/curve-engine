# Crash recovery

After a process crash, the latest snapshot file is the old one or the new one, never a torn one. Power loss is not claimed.

- The file is flushed to disk, but the folder is not.
- Quotes still in the queue are lost if the process dies.
- One live instance per file is assumed. Nothing enforces it, and two instances can overwrite each other without an error.
- `Start` overwrites an existing file of any currency. Only `Restore` checks the currency.
- A failed save stops that currency's worker.

The choice is in [decisions](../decisions/crash-recovery.md).
