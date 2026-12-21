# Benchmarks

Only the risk sweep is timed: bump each quote and rebuild, one thread against `Parallel.For`. The live curve is not benchmarked.

The numbers come from one machine and are indicative only. Parallel timings vary from run to run, so a winner is named only when the round ranges do not overlap. At 5 quotes the two cannot be told apart.
