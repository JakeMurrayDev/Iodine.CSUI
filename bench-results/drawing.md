Drawing · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| rasterize a 48 px star path (cache miss) | 2.965 | 3693 B |  |
| stroke a 48 px circle, 4 px wide (cache miss) | 22.055 | 3891 B |  |
| draw a cached path (lookup and one sprite) | 0.073 | 0 B |  |
| parse the same path again and draw it (equal by content: cached) | 0.550 | 760 B | the path is new each time |
| parse a one-path SVG icon | 0.765 | 2160 B |  |
| place an image already in a page | 0.003 | 0 B |  |
| decode a 256 px PNG | 1421.668 | 1079656 B |  |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.069 | 0 B |  |
| frame: all 100 cards fade together | 4.068 | 0 B |  |
| frame: the same window painted from scratch (a fade without layers) | 205.641 | 0 B |  |
| frame: 20 boxes turn (a repaint: transforms change draw order) | 7.032 | 0 B |  |
| frame: 100 clipping cards painted, square (a mask only) | 13.748 | 0 B |  |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 15.825 | 0 B |  |
| frame: a list scrolls 30 px (precise: a repaint) | 5.625 | 0 B |  |
| frame: its scrollbar fades (a restyle) | 5.882 | 0 B | per 1 repaint + 4 fade frames |
| GPU frame: 100 round avatars (10 images), repainted | 2153.537 | 0 B | 1 draw calls, GPU 1.53 ms |
| GPU frame: 100 SVG icons, repainted | 2108.226 | 0 B | 1 draw calls, GPU 1.52 ms |
