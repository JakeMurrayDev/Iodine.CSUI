Layout · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| lay out a column of 1,000 rows of 5 (single-line flex) | 160.358 | 0 B | 6,001 nodes |
| lay out a wrapping row of 1,000 tags | 37.916 | 0 B | about 30 lines |
| lay out a grid of 1,000 cards in 6 fr columns | 35.447 | 0 B | rows sized by content |
| lay out a grid of 1,000 square cards, columns to fill | 45.137 | 0 B | 7 columns |
| lay out a 250 × 4 table grid, 3 columns sized by content | 63.500 | 0 B | each cell measured narrowest and widest |
| frame: 200 tags rewrap as their width changes | 84.328 | 0 B | layout and repaint |
| frame: 120 cards regrid as their width changes | 30.302 | 0 B | columns to fill, 16:9 cards |
| mount and draw a 100,000-row virtual list | 15.333 | 78736 B | 64 nodes |
| mount and draw 10,000 rows made with For | 2865.800 | 1189800 B | 20002 nodes |
| frame: virtual list scrolls 7 px | 5.871 | 0 B | rows reused every 3 or 4 frames |
| frame: virtual list jumps to an index (ScrollToIndex) | 33.969 | 0 B | every row rebound |
| frame: virtual list of three row heights scrolls 7 px | 4.168 | 0 B | rows reused every 3 or 4 frames |
| frame: 10,000 rows made with For scroll 7 px | 57.113 | 0 B | a repaint, no layout |
| GPU frame: the layout page, its message list wheeled and jumping | 1669.000 | 0 B | p95 3.47 ms, max 6.57 ms, over 2,215 frames |
