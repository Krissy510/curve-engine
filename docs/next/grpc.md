# gRPC

A typed contract between Python and a running engine, with updates streamed as the curve changes.

Today Python reads a JSON file the C# engine writes, and the HTTP API can give the book and what-if values. It has no typed contract, no way to send quotes to the live curve and no stream of updates. gRPC was dropped because it was too big for the value. It could return if Python needs those.
