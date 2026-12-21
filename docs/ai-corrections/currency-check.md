# Currency check

**What was wrong:** the AI wanted to add a currency check to the saved snapshot file later. Without it, a EUR curve pointed at the USD file would load with no error.

**Who caught it:** the owner, who chose to do it straight away.

**What changed:** the snapshot file now holds the currency, and `Restore` returns `WrongCurrency` if it differs from the one asked for. Tests cover it.
