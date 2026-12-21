# Running sum

**What was wrong:** the AI removed the running sum of factors to keep the code simple. Every quote then re-added every earlier year.

**Who caught it:** me. I asked to see the work step by step and rejected the needless additions.

**What changed:** the running sum went back in, in its own pull request. Same answers on random builds, and faster on 51 quotes in one run.
