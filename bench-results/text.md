Text · SFNS.ttf · .NET 10.0.9 · word cache after the run: 25,791 words, 49,708,160 hits, 541,951 misses

| operation | median µs | per unit | allocated per op |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.58 | 0.022 µs/word | 0 B |
| shape 100-word paragraph, every word new | 98.75 | 0.987 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 7.17 | 0.037 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.05 | 0.009 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.20 |  | 0 B |
| caret x of an index on a line | 0.03 |  | 0 B |
| hit test a point on a line | 0.05 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 8.60 | 0.013 µs/glyph | 0 B |
| keystroke in a 200-paragraph text area (98,599 chars), frame included | 93.55 |  | 0 B |
|   for comparison: shaping all of that text | 1669.28 |  | 0 B |
|   and breaking all of it into lines (1,235) | 150.48 |  | 0 B |
| caret up or down a line in the text area, frame included | 42.27 |  | 0 B |
| undo or redo a typed character, frame included | 93.67 |  | 0 B |
| an input method's text in progress changes, frame included | 93.94 |  | 0 B |
| keystroke mid-way along a 525-character field, frame included | 8.60 |  | 0 B |
