# Running sum

**What was wrong:** the AI removed the running sum of factors to keep the code simple. Without it, every quote re-added every earlier year, so the build did more work than needed.

**Who caught it:** me. I asked to see the work step by step and rejected the needless additions.

**What changed:** the running sum went back in, in its own pull request. It gave the same answers as the old code on a large set of random builds, and was faster on a 51-quote curve in one measured run.
