# One worker per currency

**Problem:** the engine holds a curve for each of USD, EUR, GBP and JPY. One currency failing must not stop the others.

**Options**
- One worker for all currencies.
- One worker per currency, restarted automatically on a fault.
- One worker per currency, with a fault reported and not restarted.

**Choice:** one worker per currency. A fault is reported and the worker stays stopped.

**Why:** separate workers mean a failure stays in its own currency, and a test can prove the others carry on. An automatic restart loop would hide a real problem, such as a full disk. A stopped worker says so: `StopAsync` throws the fault and later publishes throw too, so senders never hang. Replacing an entry is allowed only when it is stopped or faulted, so one file never has two workers.
