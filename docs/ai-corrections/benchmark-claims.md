# Benchmark claims

**What was wrong:** the first benchmark docs said three runs gave the same picture and called the 5-quote case a tie. Parallel timings vary, so the numbers did not support that.

**Who caught it:** a review agent, who reran the benchmark.

**What changed:** the benchmark repeats in 5 rounds and prints the spread. It names a winner only when the round ranges do not overlap. The 5-quote case cannot be told apart.
