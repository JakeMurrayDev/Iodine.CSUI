Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 25.222 | 210368 B | 1,012 accessible nodes of 7,030, made from the kept tree |
| which nodes changed after relabelling 100 rows (diff of two trees) | 9.578 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 170.511 | 0 B | walk every node, describe and push all 1,012 |
| adapter: what changed sent, after a frame selecting a row | 0.000 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame that repaints and moves nothing | 0.000 | 0 B | no position summed again |
| adapter: what changed sent, after a frame changing the header's count | 15.000 | 48 B | the header's label and what follows it |
| adapter: what changed sent, after a frame scrolling the rows | 104.500 | 0 B | every row moved |
| adapter: what changed sent, after a frame swapping two rows | 25.000 | 0 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 91.311 | 8056 B | for comparison |
| accessibility tree of the services page | 0.634 | 6312 B | 28 accessible nodes |
| test step: find a button by role and name, click it, draw | 1.409 | 6544 B | the find makes the tree |
| test step: click a node already found, draw | 0.634 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.145 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 91.068 | 3880 B | a repaint with the panel |
| idle trim, 30 s after closing a 10,000-row window | 3536.700 | 0 B | 28.8 MB open, 28.8 MB kept on close, 0.08 MB after (0.13 MB fresh) |
