Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 156.589 | 914592 B | 1,012 accessible nodes of 7,030 |
| which nodes changed after relabelling 100 rows (diff of two trees) | 9.411 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 266.122 | 918952 B | build, describe and push 1,012 nodes |
| adapter: what changed sent, after a frame selecting a row | 151.100 | 918952 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame swapping two rows | 150.900 | 918952 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 86.463 | 8056 B | for comparison |
| accessibility tree of the services page | 2.636 | 22488 B | 42 accessible nodes |
| test step: find a button by role and name, click it, draw | 3.809 | 22760 B | the find makes the tree |
| test step: click a node already found, draw | 0.925 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.138 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 83.091 | 3815 B | a repaint with the panel |
| idle trim, 30 s after closing a 10,000-row window | 3500.500 | 0 B | 27.5 MB open, 27.5 MB kept on close, 0.08 MB after (0.12 MB fresh) |
