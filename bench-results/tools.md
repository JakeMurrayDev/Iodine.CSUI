Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 26.067 | 193448 B | 1,012 accessible nodes of 7,030, made from the kept tree |
| which nodes changed after relabelling 100 rows (diff of two trees) | 9.700 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 181.633 | 0 B | walk every node, describe and push all 1,012 |
| adapter: what changed sent, after a frame selecting a row | 0.000 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame swapping two rows | 28.600 | 0 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 83.405 | 8056 B | for comparison |
| accessibility tree of the services page | 1.052 | 8768 B | 42 accessible nodes |
| test step: find a button by role and name, click it, draw | 2.013 | 9000 B | the find makes the tree |
| test step: click a node already found, draw | 0.927 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.139 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 86.802 | 3803 B | a repaint with the panel |
| idle trim, 30 s after closing a 10,000-row window | 3714.700 | 0 B | 28.2 MB open, 28.2 MB kept on close, 0.08 MB after (0.13 MB fresh) |
