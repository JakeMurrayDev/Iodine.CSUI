Drawing · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| rasterize a 48 px star path (cache miss) | 3.055 | 0 B |  |
| stroke a 48 px circle, 4 px wide (cache miss) | 22.798 | 0 B |  |
| draw a cached path (lookup and one sprite) | 0.081 | 0 B |  |
| parse the same path again and draw it (equal by content: cached) | 0.541 | 760 B | the path is new each time |
| parse a one-path SVG icon | 0.837 | 2608 B |  |
| draw a 48 px icon with a radial gradient (cache miss) | 3.154 | 0 B |  |
| draw a 48 px icon (cache miss) | 2.868 | 0 B |  |
| draw a 48 px icon clipped by a circle and masked by a gradient (cache miss) | 17.174 | 0 B | with its label: three shapes |
| parse an SVG icon with a label and lay out its text | 7.354 | 23336 B |  |
| place an image already in a page | 0.004 | 0 B |  |
| decode a 256 px PNG | 1384.921 | 1079664 B |  |
| decode a 256 px PNG in Display P3 (converted to sRGB) | 1518.011 | 1083432 B |  |
| convert 1 MP from Display P3 to sRGB, a pixel at a time | 10314.300 | 0 B |  |
| convert 1 MP from Display P3 to sRGB, four pixels at a time | 2209.700 | 0 B |  |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.075 | 0 B |  |
| frame: all 100 cards fade together | 4.014 | 0 B |  |
| frame: the same window painted from scratch (a fade without layers) | 201.519 | 0 B |  |
| frame: 20 boxes turn (their layers moved in place) | 1.383 | 0 B |  |
| frame: a card of 100 nodes turns (its layer moved in place) | 0.165 | 0 B |  |
| frame: the same card painted afresh each turn | 11.981 | 0 B |  |
| frame: 100 icons with a radial gradient painted | 12.202 | 0 B |  |
| frame: 100 icons clipped, masked and labelled painted | 18.437 | 0 B |  |
| frame: 100 clipping cards painted, square (a mask only) | 11.787 | 0 B |  |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 13.240 | 0 B |  |
| frame: a list scrolls 30 px (precise: a repaint) | 5.092 | 0 B |  |
| frame: its scrollbar fades (a restyle) | 5.347 | 0 B | per 1 repaint + 4 fade frames |
| GPU frame: 100 round avatars (10 images), repainted | 1712.842 | 0 B | 1 draw calls, GPU 1.44 ms |
| GPU frame: 100 SVG icons, repainted | 1723.447 | 0 B | 1 draw calls, GPU 1.52 ms |
| GPU frame: 100 SVG icons with a radial gradient, repainted | 1737.900 | 0 B | 1 draw calls, GPU 1.55 ms |
| decode a 128 px animated GIF (12 frames) | 1604.650 | 907024 B |  |
| GPU frame: 20 GIFs of 128 px step a frame, every frame kept as a layer | 1665.105 | 0 B | 0 KB of prims, GPU 1.13 ms |
| GPU frame: 20 GIFs of 128 px step a frame, each frame uploaded | 1881.853 | 0 B | 0 KB of prims, GPU 1.58 ms |
| GPU frame: a 480×270 GIF step a frame, every frame kept as a layer | 1644.984 | 0 B | 0 KB of prims, GPU 1.52 ms |
| GPU frame: a 480×270 GIF step a frame, each frame uploaded | 1796.305 | 0 B | 0 KB of prims, GPU 1.55 ms |
| GPU frame: a page of 13 px text at 1x, repainted, grey | 2069.105 | 0 B | 3349 glyphs, 2 draw calls, GPU 1.55 ms |
| GPU frame: a page of 13 px text at 1x, repainted, subpixel (3 passes) | 2085.763 | 0 B | 3349 glyphs, 4 draw calls, GPU 1.57 ms |
| GPU frame: 300 cards, repainted, no backdrop blur | 1767.716 | 0 B | 1 draw calls, GPU 1.53 ms, 0.116 ms a frame back to back |
| GPU frame: the same under 1 frosted panel (blur 20 px) | 2051.784 | 0 B | 4 draw calls, GPU 1.55 ms, 0.175 ms a frame back to back |
| GPU frame: the same under 5 frosted panels (blur 20 px) | 3491.442 | 0 B | 16 draw calls, GPU 3.04 ms, 0.574 ms a frame back to back |
