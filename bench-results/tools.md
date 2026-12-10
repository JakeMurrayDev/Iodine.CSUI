Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 26.744 | 210368 B | 1,012 accessible nodes of 7,030, made from the kept tree |
| which nodes changed after relabelling 100 rows (diff of two trees) | 10.278 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 173.756 | 0 B | walk every node, describe and push all 1,012 |
| adapter: what changed sent, after a frame selecting a row | 0.000 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame swapping two rows | 30.500 | 0 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 85.305 | 8056 B | for comparison |
| accessibility tree of the services page | 0.655 | 6312 B | 28 accessible nodes |
| test step: find a button by role and name, click it, draw | 1.612 | 6544 B | the find makes the tree |
| test step: click a node already found, draw | 0.919 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.171 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 86.851 | 3802 B | a repaint with the panel |
| idle trim, 30 s after closing a 10,000-row window | 3582.700 | 0 B | 28.2 MB open, 28.2 MB kept on close, 0.08 MB after (0.13 MB fresh) |
