Tools · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 22.089 | 169936 B | 1,012 accessible nodes of 7,030, made from the kept tree |
| which nodes changed after relabelling 100 rows (diff of two trees) | 9.733 | 2192 B | 100 changed |
| adapter: the whole table sent as a screen reader connects | 178.578 | 0 B | walk every node, describe and push all 1,012 |
| adapter: what changed sent, after a frame selecting a row | 0.000 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame that repaints and moves nothing | 0.000 | 0 B | no position summed again |
| adapter: what changed sent, after a frame changing the header's count | 12.900 | 48 B | the header's label and what follows it |
| adapter: what changed sent, after a frame scrolling the rows | 106.300 | 0 B | every row moved |
| adapter: what changed sent, after a frame swapping two rows | 25.500 | 0 B | 3 nodes pushed |
| frame swapping two rows, no screen reader | 88.895 | 8056 B | for comparison |
| adapter: a 200-paragraph text area sent as a screen reader connects | 406.600 | 0 B | every visual line a text run |
| adapter: what changed sent, after a caret move in the area | 30.300 | 0 B | the selection only: the runs are kept |
| adapter: what changed sent, after a keystroke in the area | 55.500 | 197224 B | every run laid out again, the one that changed pushed |
| accessibility tree of the services page | 0.557 | 5400 B | 28 accessible nodes |
| test step: find a button by role and name, click it, draw | 1.264 | 5632 B | the find makes the tree |
| test step: click a node already found, draw | 0.629 | 0 B | for comparison |
| frame: pointer moves over the table, inspector closed | 0.141 | 0 B | hover restyles |
| frame: pointer moves over the table, inspector picking | 106.170 | 3877 B | a repaint with the panel |
| 1,000 effects run again, DevTools closed | 14.527 | 0 B | nothing recorded |
| frame relabelling 100 rows, DevTools closed | 92.184 | 0 B | nothing recorded |
| 1,000 effects run again, DevTools open (recording) | 16.772 | 0 B | each run counted |
| frame relabelling 100 rows, DevTools open (recording) | 92.337 | 0 B | each run counted |
| DevTools catching up with the table (Elements) | 74.479 | 49480 B | the tree flattened again, rows and style fields read again |
| DevTools catching up with the table (Graph of a row's label) | 64.137 | 50944 B | 3 boxes; the graph scanned for the label's bindings |
| idle trim, 30 s after closing a 10,000-row window | 3282.400 | 0 B | 28.8 MB open, 28.8 MB kept on close, 0.08 MB after (0.13 MB fresh) |
