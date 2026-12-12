Text · SFNS.ttf · .NET 10.0.9 · word cache after the run: 13,150 words, 63,421,724 hits, 559,628 misses

| operation | median µs | per unit | allocated per op |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.69 | 0.023 µs/word | 0 B |
| shape 100-word paragraph, every word new | 94.98 | 0.950 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 22.22 | 0.116 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.02 | 0.009 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.10 |  | 0 B |
| caret x of an index on a line | 0.01 |  | 0 B |
| hit test a point on a line | 0.03 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 9.48 | 0.015 µs/glyph | 0 B |
| paint a COLRv1 glyph at 32 px, first sight (9 kinds) | 7.27 |  | 0 B |
|   for comparison: rasterize an outline glyph at 32 px | 1.74 |  | 0 B |
| keystroke in a 200-paragraph text area (98,599 chars), frame included | 99.05 |  | 0 B |
|   for comparison: shaping all of that text | 1518.89 |  | 0 B |
|   and breaking all of it into lines (1,235) | 147.97 |  | 0 B |
| caret up or down a line in the text area, frame included | 0.29 |  | 0 B |
| undo or redo a typed character, frame included | 98.98 |  | 0 B |
| an input method's text in progress changes, frame included | 97.71 |  | 0 B |
| keystroke in the same text area with formats (1,200 runs), frame included | 114.90 |  | 0 B |
| bold on a selected word, then off, frame included | 91.57 |  | 0 B |
| a colour on a selected word, then none, frame included | 68.03 |  | 0 B |
| copy all of the formatted text, as text and HTML | 163.21 |  | 419624 B |
|   for comparison: shaping all of it in its 1,200 font runs | 1489.41 |  | 0 B |
| keystroke mid-way along a 525-character field, frame included | 9.25 |  | 0 B |
