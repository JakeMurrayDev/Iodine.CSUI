Services · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| re-run a binding that reads a context ten owners up | 0.020 | 0 B | the walk and the frame lookup |
| re-run the same binding without the context | 0.020 | 0 B | for comparison |
| mount and close 100 boundaries around a row each | 26.168 | 41088 B | 6 µs for the 100 rows alone |
| a binding throws: catch it and show the fallback, then retry | 3.619 | 392 B | two frames and an exception |
| frame: the pointer moves to the next of 40 buttons with a hover style | 0.162 | 0 B | two quads restyled, no repaint |
| frame: the pointer moves to the next of 40 buttons, whose hover style pads it | 2.341 | 0 B | layout and repaint |
| frame: the same, with HoverBg (decided at paint) | 0.116 | 0 B | for comparison |
| a key press matched against 101 bindings, its action handled 11 nodes up | 0.229 | 0 B | no frame |
| frame: a card dragged with a preview over 30 drop targets | 2.463 | 0 B | a repaint: the preview moves |
| frame: light ↔ dark under 1,000 rows that bind a background token | 40.568 | 0 B | 1,001 bindings; backgrounds restyle in place |
| frame: light ↔ dark under 1,000 rows that bind a background and a text colour | 69.132 | 0 B | 2,001 bindings; nothing under the rows draws text, so no repaint |
| frame: as above, each row holding a label | 87.511 | 0 B | the labels on screen take the colour in place |
| GPU frame: the services page, hovered, dragged and re-themed | 1870.300 | 0 B | p95 3.60 ms, max 5.15 ms, over the 1,252 of 6,972 ticks that drew |
