Text · SFNS.ttf · .NET 10.0.9 · word cache after the run: 15,192 words, 49,507,421 hits, 531,352 misses

| operation | median µs | per unit | allocated per op |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.53 | 0.021 µs/word | 0 B |
| shape 100-word paragraph, every word new | 98.48 | 0.985 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 6.98 | 0.036 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.02 | 0.009 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.17 |  | 0 B |
| caret x of an index on a line | 0.03 |  | 0 B |
| hit test a point on a line | 0.05 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 8.64 | 0.013 µs/glyph | 0 B |
| keystroke in a 200-paragraph text area (98,599 chars), frame included | 94.35 |  | 0 B |
|   for comparison: shaping all of that text | 1738.62 |  | 0 B |
|   and breaking all of it into lines (1,235) | 152.31 |  | 0 B |
| caret up or down a line in the text area, frame included | 42.28 |  | 0 B |
| undo or redo a typed character, frame included | 93.63 |  | 0 B |
| an input method's text in progress changes, frame included | 91.62 |  | 0 B |
| keystroke mid-way along a 525-character field, frame included | 8.77 |  | 0 B |
