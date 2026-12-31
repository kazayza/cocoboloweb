# COCOBOLO performance guidelines (internal)

These rules are for code and review only; never show them in the UI.

## Rules for every screen and service

- Page and filter on the server. Never load a full table and filter in memory when SQL can do it.
- Project only needed columns (`Select`) and use `AsNoTracking` for reads.
- No query inside a row loop (N+1). Batch IDs in chunks and join/group in SQL.
- Do not collect sources a viewer cannot see. Build only the requested scope when counters allow it.
- Share short-lived reference data through a bounded cache with a clear TTL. Never cache a per-user permission decision in a shared entry.
- Lists render 50 rows initially. Use stable `@key` values and compute filters/counters once per change.
- No full-size images in lists when a thumbnail or short private cache is enough. Private stage/attachment images never go in a public cache.
- Background jobs use relevant date/status windows, batch related rows, and stagger daily starts.
- One cold-cache key computes once; concurrent callers share the result.

## Measurement

Set `Performance:LogTimings=true` only while measuring. Logs contain operation names, elapsed milliseconds, and row counts only — no customer, employee, or document names.

Measure in this order, on the same data and account:

1. One user opens My Tasks, Executive Cockpit, and the heaviest daily screens.
2. Two users open the same screens at the same time, plus one extra tab.
3. Compare source/section timings, total load time, database waits, CPU, and memory.
4. Turn timing logs off after measurement.

Do not claim a time improvement that was not measured. Indexes and hosting changes come after query plans and live measurements, not before.
