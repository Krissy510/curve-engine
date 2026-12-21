# Running sum

**What was wrong:** the AI removed the running sum of factors to keep the code simple. Without it, every quote re-added every earlier year, so the build did more work than needed.

**Who caught it:** the owner, who asked to see the work step by step and rejected the needless additions.

**What changed:** the running sum went back in, in its own pull request. It gave the same answers on 240,000 random builds and was about 1.9 times faster on 51 quotes.
