Layout · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| lay out a column of 1,000 rows of 5 (single-line flex) | 160.353 | 0 B | 6,001 nodes |
| lay out a wrapping row of 1,000 tags | 37.311 | 0 B | about 30 lines |
| lay out a grid of 1,000 cards in 6 fr columns | 35.958 | 0 B | rows sized by content |
| lay out a grid of 1,000 square cards, columns to fill | 44.442 | 0 B | 7 columns |
| lay out a 250 × 4 table grid, 3 columns sized by content | 49.453 | 0 B | each cell measured narrowest and widest |
| frame: 200 tags rewrap as their width changes | 81.629 | 0 B | layout and repaint |
| frame: 120 cards regrid as their width changes | 28.945 | 0 B | columns to fill, 16:9 cards |
| mount and draw a 100,000-row virtual list | 18.822 | 294200 B | 64 nodes |
| mount and draw 10,000 rows made with For | 2848.900 | 1405520 B | 20002 nodes |
| frame: virtual list scrolls 7 px | 6.085 | 0 B | rows reused every 3 or 4 frames |
| frame: virtual list jumps to an index (ScrollToIndex) | 34.789 | 0 B | every row rebound |
| frame: virtual list of three row heights scrolls 7 px | 3.825 | 0 B | rows reused every 3 or 4 frames |
| frame: 10,000 rows made with For scroll 7 px | 57.235 | 0 B | a repaint, no layout |
| GPU frame: the layout page, its message list wheeled and jumping | 1693.000 | 0 B | p95 3.53 ms, max 5.98 ms, over 2,258 frames |
