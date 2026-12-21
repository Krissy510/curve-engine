# Sharding

Spread currencies across several processes.

Each currency already has its own worker and can have its own snapshot file, so the split would be natural. It adds coordination and hosting work, so it makes sense only if the load ever needs it. Today it does not.

```mermaid
flowchart TD
    Q[New quotes] --> R{"Router: pick by currency"}
    subgraph A["Process A"]
        U["USD worker"]
        E["EUR worker"]
    end
    subgraph B["Process B"]
        G["GBP worker"]
        J["JPY worker"]
    end
    R -->|USD, EUR| A
    R -->|GBP, JPY| B
```

The diagram shows quotes only: reading the whole book would mean asking both processes. Each currency must live in exactly one process, so one snapshot file never has two writers. The split shown is only an example.
