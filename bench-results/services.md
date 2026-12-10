Services · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| re-run a binding that reads a context ten owners up | 0.020 | 0 B | the walk and the frame lookup |
| re-run the same binding without the context | 0.019 | 0 B | for comparison |
| mount and close 100 boundaries around a row each | 26.653 | 44336 B | 7 µs for the 100 rows alone |
| a binding throws: catch it and show the fallback, then retry | 3.541 | 392 B | two frames and an exception |
| mount and close 100 loading boundaries around a row each, its data loaded | 32.568 | 44336 B | 11 µs for the 100 rows alone |
| mount 100 loading boundaries waiting on one load, land it, draw, close | 112.695 | 166944 B | each boundary swaps its fallback for its row |
| frame: the pointer moves to the next of 40 buttons with a hover style | 0.335 | 0 B | two quads restyled, no repaint |
| frame: the pointer moves to the next of 40 buttons, whose hover style pads it | 10.698 | 0 B | layout and repaint |
| frame: the same, with HoverBg (decided at paint) | 0.174 | 0 B | for comparison |
| mount and close 40 buttons with a hover colour that jumps | 23.716 | 161160 B | for comparison |
| mount and close 40 buttons whose hover colour moves: transition table | 26.089 | 161160 B | one table entry per button |
| frame: 40 colours moving together: transition table | 1.480 | 0 B | restyled in place |
| frame: the pointer on each button for 4 frames: transition table | 0.311 | 0 B | the one left turns back as quickly as it came |
| mount and close 40 buttons whose hover colour moves: a tween per button | 27.532 | 164680 B | a signal, a tween, an effect and a binding per button |
| frame: 40 colours moving together: a tween per button | 1.866 | 0 B | 40 bindings re-run, restyled in place |
| frame: the pointer on each button for 4 frames: a tween per button | 0.237 | 0 B | the one left turns back over the whole time |
| frame: Tab moves focus to the next of 40 buttons | 0.484 | 0 B | the rings restyled in place |
| a key press matched against 101 bindings, its action handled 11 nodes up | 0.341 | 0 B | no frame |
| the same with context expressions, five contexts on the path | 0.406 | 0 B | no frame |
| frame: a card dragged with a preview over 30 drop targets | 2.304 | 0 B | a repaint: the preview moves |
| frame: light ↔ dark under 1,000 rows that bind a background token | 45.158 | 0 B | 1,001 bindings; backgrounds restyle in place |
| frame: light ↔ dark under 1,000 rows that bind a background and a text colour | 75.963 | 0 B | 2,001 bindings; nothing under the rows draws text, so no repaint |
| frame: as above, each row holding a label | 95.068 | 0 B | the labels on screen take the colour in place |
| GPU frame: the services page, hovered, dragged and re-themed | 1726.000 | 0 B | p95 3.31 ms, max 5.12 ms, over the 1,467 of 8,172 ticks that drew |
