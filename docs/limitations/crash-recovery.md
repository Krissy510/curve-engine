# Crash recovery

The latest snapshot file survives a process crash. Power loss is not claimed.

- The file is flushed, but the folder is not. Queued quotes are lost if the process dies.
- One live instance per file is assumed. Nothing enforces it, and `Start` overwrites any file. Only `Restore` checks the currency.
- A failed save stops that currency's worker.

Why: [decisions](../decisions/crash-recovery.md).
