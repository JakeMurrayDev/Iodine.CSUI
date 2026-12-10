Text · SFNS.ttf · .NET 10.0.9 · word cache after the run: 26,565 words, 59,860,367 hits, 542,725 misses

| operation | median µs | per unit | allocated per op |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.67 | 0.022 µs/word | 0 B |
| shape 100-word paragraph, every word new | 96.61 | 0.966 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 10.26 | 0.053 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.01 | 0.008 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.13 |  | 0 B |
| caret x of an index on a line | 0.03 |  | 0 B |
| hit test a point on a line | 0.05 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 9.67 | 0.015 µs/glyph | 0 B |
| paint a COLRv1 glyph at 32 px, first sight (9 kinds) | 7.61 |  | 0 B |
|   for comparison: rasterize an outline glyph at 32 px | 1.75 |  | 0 B |
| keystroke in a 200-paragraph text area (98,599 chars), frame included | 99.94 |  | 0 B |
|   for comparison: shaping all of that text | 1467.50 |  | 0 B |
|   and breaking all of it into lines (1,235) | 145.02 |  | 0 B |
| caret up or down a line in the text area, frame included | 0.30 |  | 0 B |
| undo or redo a typed character, frame included | 100.07 |  | 0 B |
| an input method's text in progress changes, frame included | 99.32 |  | 0 B |
| keystroke in the same text area with formats (1,200 runs), frame included | 118.06 |  | 0 B |
| bold on a selected word, then off, frame included | 92.05 |  | 0 B |
| a colour on a selected word, then none, frame included | 71.39 |  | 0 B |
|   for comparison: shaping all of it in its 1,200 font runs | 1513.38 |  | 0 B |
| keystroke mid-way along a 525-character field, frame included | 9.32 |  | 0 B |
