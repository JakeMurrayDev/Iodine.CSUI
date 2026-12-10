Drawing · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| rasterize a 48 px star path (cache miss) | 2.973 | 0 B |  |
| stroke a 48 px circle, 4 px wide (cache miss) | 21.310 | 0 B |  |
| draw a cached path (lookup and one sprite) | 0.083 | 0 B |  |
| parse the same path again and draw it (equal by content: cached) | 0.534 | 760 B | the path is new each time |
| parse a one-path SVG icon | 0.807 | 2608 B |  |
| draw a 48 px icon with a radial gradient (cache miss) | 2.703 | 0 B |  |
| draw a 48 px icon (cache miss) | 2.738 | 0 B |  |
| draw a 48 px icon clipped by a circle and masked by a gradient (cache miss) | 16.967 | 0 B | with its label: three shapes |
| parse an SVG icon with a label and lay out its text | 7.262 | 23336 B |  |
| place an image already in a page | 0.004 | 0 B |  |
| decode a 256 px PNG | 1383.995 | 1079664 B |  |
| decode a 256 px PNG in Display P3 (converted to sRGB) | 1509.184 | 1083432 B |  |
| convert 1 MP from Display P3 to sRGB, a pixel at a time | 10311.400 | 0 B |  |
| convert 1 MP from Display P3 to sRGB, four pixels at a time | 2208.800 | 0 B |  |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.072 | 0 B |  |
| frame: all 100 cards fade together | 3.881 | 0 B |  |
| frame: the same window painted from scratch (a fade without layers) | 200.447 | 0 B |  |
| frame: 20 boxes turn (their layers moved in place) | 1.272 | 0 B |  |
| frame: a card of 100 nodes turns (its layer moved in place) | 0.163 | 0 B |  |
| frame: the same card painted afresh each turn | 11.646 | 0 B |  |
| frame: 100 icons with a radial gradient painted | 12.059 | 0 B |  |
| frame: 100 icons clipped, masked and labelled painted | 17.708 | 0 B |  |
| frame: 100 clipping cards painted, square (a mask only) | 12.262 | 0 B |  |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 13.593 | 0 B |  |
| frame: a list scrolls 30 px (precise: a repaint) | 4.915 | 0 B |  |
| frame: its scrollbar fades (a restyle) | 5.143 | 0 B | per 1 repaint + 4 fade frames |
| GPU frame: 100 round avatars (10 images), repainted | 1689.379 | 0 B | 1 draw calls, GPU 1.53 ms |
| GPU frame: 100 SVG icons, repainted | 1689.468 | 0 B | 1 draw calls, GPU 1.53 ms |
| GPU frame: 100 SVG icons with a radial gradient, repainted | 1708.921 | 0 B | 1 draw calls, GPU 1.53 ms |
| decode a 128 px animated GIF (12 frames) | 1298.325 | 907024 B |  |
| GPU frame: 20 GIFs of 128 px step a frame, every frame kept as a layer | 1630.316 | 0 B | 0 KB of prims, GPU 1.54 ms |
| GPU frame: 20 GIFs of 128 px step a frame, each frame uploaded | 1800.674 | 0 B | 0 KB of prims, GPU 1.53 ms |
| GPU frame: a 480×270 GIF step a frame, every frame kept as a layer | 1588.932 | 0 B | 0 KB of prims, GPU 1.51 ms |
| GPU frame: a 480×270 GIF step a frame, each frame uploaded | 1740.463 | 0 B | 0 KB of prims, GPU 1.52 ms |
| GPU frame: a page of 13 px text at 1x, repainted, grey | 2042.326 | 0 B | 3349 glyphs, 2 draw calls, GPU 1.53 ms |
| GPU frame: a page of 13 px text at 1x, repainted, subpixel (3 passes) | 1881.658 | 0 B | 3349 glyphs, 4 draw calls, GPU 1.54 ms |
