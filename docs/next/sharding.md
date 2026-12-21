# Sharding

Spread currencies across several processes.

Each currency already has its own worker and its own snapshot file, so the split would be natural. It adds coordination and hosting work, so it makes sense only if the load ever needs it. Today it does not.
