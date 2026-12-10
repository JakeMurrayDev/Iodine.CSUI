Services · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| re-run a binding that reads a context ten owners up | 0.020 | 0 B | the walk and the frame lookup |
| re-run the same binding without the context | 0.021 | 0 B | for comparison |
| mount and close 100 boundaries around a row each | 33.247 | 323360 B | 12 µs for the 100 rows alone |
| a binding throws: catch it and show the fallback, then retry | 3.596 | 392 B | two frames and an exception |
| frame: the pointer moves to the next of 40 buttons with a hover style | 0.150 | 0 B | two quads restyled, no repaint |
| frame: the pointer moves to the next of 40 buttons, whose hover style pads it | 2.375 | 0 B | layout and repaint |
| frame: the same, with HoverBg (decided at paint) | 0.109 | 0 B | for comparison |
| a key press matched against 101 bindings, its action handled 11 nodes up | 0.235 | 0 B | no frame |
| frame: a card dragged with a preview over 30 drop targets | 2.441 | 0 B | a repaint: the preview moves |
| frame: light ↔ dark under 1,000 rows that bind a background token | 42.774 | 0 B | 1,001 bindings; backgrounds restyle in place |
| frame: light ↔ dark under 1,000 rows that bind a background and a text colour | 1322.474 | 0 B | 2,001 bindings; a text colour re-interns the style and repaints |
| GPU frame: the services page, hovered, dragged and re-themed | 1800.600 | 0 B | p95 4.70 ms, max 5.54 ms, over the 1,286 of 7,105 ticks that drew |
