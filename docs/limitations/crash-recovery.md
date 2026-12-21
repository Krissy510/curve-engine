# Crash recovery

The latest snapshot survives a process crash. Power loss is not claimed.

The save flushes to disk, but a flush is not a power-loss promise on every system.

Queued quotes that have not been processed are lost if the process dies. One live instance per file is assumed. Nothing enforces it, and two instances can overwrite each other without an error.

The choice is in [decisions](../decisions/crash-recovery.md).
