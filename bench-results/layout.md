Layout · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| lay out a column of 1,000 rows of 5 (single-line flex) | 155.616 | 0 B | 6,001 nodes |
| lay out a wrapping row of 1,000 tags | 37.705 | 0 B | about 30 lines |
| lay out a grid of 1,000 cards in 6 fr columns | 38.589 | 0 B | rows sized by content |
| lay out a grid of 1,000 square cards, columns to fill | 48.105 | 0 B | 7 columns |
| lay out a 250 × 4 table grid, 3 columns sized by content | 52.526 | 0 B | each cell measured narrowest and widest |
| lay out a 500 × 2 label and value grid, cells in the grid | 52.816 | 0 B | the label column sized by content |
| lay out the same, each row a subgrid of its two cells | 162.374 | 0 B | rows line up with the grid's columns |
| lay out the same, each row a grid of its own two columns | 162.384 | 0 B | rows do not line up |
| lay out 1,000 cards of mixed spans in 6 columns, in order | 47.747 | 0 B | holes left where a wide card does not fit |
| lay out the same, packed densely | 54.921 | 0 B | each card searches from the top |
| lay out 1,000 items in 4 columns, placed by named lines | 58.153 | 0 B | names found per item |
| lay out the same, placed by number | 48.542 | 0 B |  |
| frame: 200 tags rewrap as their width changes | 82.220 | 0 B | layout and repaint |
| frame: 120 cards regrid as their width changes | 29.915 | 0 B | columns to fill, 16:9 cards |
| mount and draw a 100,000-row virtual list | 16.078 | 82416 B | 64 nodes |
| mount and draw 10,000 rows made with For | 2893.300 | 1193000 B | 20002 nodes |
| frame: virtual list scrolls 7 px | 5.589 | 0 B | rows reused every 3 or 4 frames |
| frame: virtual list jumps to an index (ScrollToIndex) | 35.426 | 0 B | every row rebound |
| frame: virtual list of three row heights scrolls 7 px | 3.956 | 0 B | rows reused every 3 or 4 frames |
| frame: the same, each row keeping a value per item (RowState) | 6.485 | 0 B | saved and loaded as rows are reused |
| frame: horizontal virtual list scrolls 7 px | 1.896 | 0 B | items 80 px wide, reused every 11 or 12 frames |
| frame: 10,000 rows made with For scroll 7 px | 33.142 | 0 B | a repaint, no layout |
| GPU frame: the layout page, its message list wheeled and jumping | 1676.700 | 0 B | p95 1.72 ms, max 6.02 ms, over 3,177 frames |
