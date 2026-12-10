Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 121.767 | 201952 B | 1,012 accessible nodes of 7,030 |
| which nodes changed after relabelling 100 rows (diff of two trees) | 10.456 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 230.278 | 201992 B | build, describe and push 1,012 nodes |
| adapter: what changed sent, after a frame selecting a row | 141.900 | 201992 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame swapping two rows | 135.400 | 201992 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 85.495 | 8056 B | for comparison |
| accessibility tree of the services page | 1.760 | 9360 B | 42 accessible nodes |
| test step: find a button by role and name, click it, draw | 2.867 | 9632 B | the find makes the tree |
| test step: click a node already found, draw | 0.940 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.139 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 85.896 | 3754 B | a repaint with the panel |
| idle trim, 30 s after closing a 10,000-row window | 3545.700 | 0 B | 28.2 MB open, 28.2 MB kept on close, 0.08 MB after (0.13 MB fresh) |
