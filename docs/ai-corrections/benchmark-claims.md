# Benchmark claims

**What was wrong:** the first benchmark docs said three runs gave the same picture and called the 5-quote case a tie. Parallel timings vary from run to run, so the numbers did not support that.

**Who caught it:** a review agent, who reran the benchmark.

**What changed:** the benchmark now repeats in 5 rounds and prints the spread. It names a winner only when the round ranges do not overlap. The docs say the 5-quote case cannot be told apart.
