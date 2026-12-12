Layout · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| lay out a column of 1,000 rows of 5 (single-line flex) | 163.042 | 0 B | 6,001 nodes |
| lay out 16 boxes nested in each other, each sized by what it holds | 4.695 | 0 B | 18 nodes |
| lay out a wrapping row of 1,000 tags | 37.942 | 0 B | about 30 lines |
| lay out a grid of 1,000 cards in 6 fr columns | 39.563 | 0 B | rows sized by content |
| lay out a grid of 1,000 square cards, columns to fill | 46.289 | 0 B | 7 columns |
| lay out a 250 × 4 table grid, 3 columns sized by content | 54.200 | 0 B | each cell measured narrowest and widest |
| lay out a 500 × 2 label and value grid, cells in the grid | 50.658 | 0 B | the label column sized by content |
| lay out the same, each row a subgrid of its two cells | 160.632 | 0 B | rows line up with the grid's columns |
| lay out the same, each row a grid of its own two columns | 157.732 | 0 B | rows do not line up |
| lay out 1,000 cards of mixed spans in 6 columns, in order | 48.232 | 0 B | holes left where a wide card does not fit |
| lay out the same, packed densely | 55.005 | 0 B | each card searches from the top |
| lay out 1,000 items in 4 columns, placed by named lines | 55.858 | 0 B | names found per item |
| lay out the same, placed by number | 48.768 | 0 B |  |
| frame: 200 tags rewrap as their width changes | 82.437 | 0 B | layout and repaint |
| frame: 120 cards regrid as their width changes | 27.595 | 0 B | columns to fill, 16:9 cards |
| mount and draw a 100,000-row virtual list | 16.444 | 78400 B | 64 nodes |
| mount and draw 10,000 rows made with For | 2850.300 | 1188984 B | 20002 nodes |
| frame: virtual list scrolls 7 px | 6.410 | 0 B | rows reused every 3 or 4 frames |
| frame: virtual list jumps to an index (ScrollToIndex) | 35.075 | 0 B | every row rebound |
| frame: virtual list of three row heights scrolls 7 px | 4.014 | 0 B | rows reused every 3 or 4 frames |
| frame: the same, each row keeping a value per item (RowState) | 7.017 | 0 B | saved and loaded as rows are reused |
| frame: horizontal virtual list scrolls 7 px | 1.921 | 0 B | items 80 px wide, reused every 11 or 12 frames |
| frame: 10,000 rows made with For scroll 7 px | 34.137 | 0 B | a repaint, no layout |
| frame: 1,000 rows in 50 sections scroll 7 px, headings not sticky | 4.712 | 0 B | for comparison |
| frame: 1,000 rows in 50 sections scroll 7 px, headings sticky | 5.217 | 0 B | the heading in view moved as it paints |
| frame: a list pulled past its top stretches further and back | 3.951 | 0 B | a repaint, no layout |
| frame: a pinch scales a map of 100 boxes | 0.132 | 0 B | its layer moved in place |
| GPU frame: the layout page, its message list wheeled and jumping | 1675.000 | 0 B | p95 1.72 ms, max 6.09 ms, over 3,174 frames |
