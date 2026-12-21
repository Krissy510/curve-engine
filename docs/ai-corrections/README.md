# AI corrections

The AI wrote the code. I made the design decisions and reviewed the code. These are examples where the AI was wrong or went too far, who caught it, and what changed.

| Example | Caught by |
|---|---|
| [Year limit](year-limit.md): a limit of 50 shown as a rule | Me |
| [Running sum](running-sum.md): removed for "simplicity", which made the build slower | Me |
| [Currency check](currency-check.md): left for later, which risked loading the wrong file | Me |
| [Journal design](journal-design.md): bigger than needed | A review agent |
| [Benchmark claims](benchmark-claims.md): the docs claimed more than the numbers showed | A review agent |

The pattern: the AI tends to state things more firmly than it has checked, and to cut or defer work that matters. Questions and independent review catch both.
