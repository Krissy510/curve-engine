# Gap filling

**Problem:** markets quote only some years. The curve still needs a factor for every year.

**Options**
- Log-linear: a straight line through the logs of the factors.
- Linear: a straight line through the factors.
- Refuse curves with gaps.

**Choice:** always fill. Log-linear is the default, linear is the other choice. `FilledYears` says which years were guessed.

**Why:** refusing gaps would make the engine useless on real quote sets. Log-linear never gives a negative factor and matches a constant forward rate between quotes. Linear stays available for comparison. The method is a `switch` with two cases. The factor after a gap has no closed form, so the engine finds it by bisection (guess, check, halve the range). A class per method waits until a third method needs more than the two ends of the gap.

See [gap filling maths](../curve-maths/gap-filling.md).
