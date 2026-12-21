# Curve maths

All quotes are synthetic. Every year counts as one equal step.

A **discount factor** is what $1 paid in a future year is worth today. A **discount curve** is the list of those factors, one per year.

A **quote** is the fair fixed rate for a swap of that length. Pay that rate for N years and the deal is worth exactly zero today. The engine works backwards from the quotes to the factors.

| Topic | What it covers |
|---|---|
| [Bootstrapping](bootstrapping.md) | Turning quotes into factors |
| [Gap filling](gap-filling.md) | Years with no quote |
| [Swap value and DV01](swap-value-and-dv01.md) | Pricing a swap and its risk per quote |
| [Zero rate](zero-rate.md) | The rate shown next to each factor |
