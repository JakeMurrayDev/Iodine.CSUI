Drawing · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| rasterize a 48 px star path (cache miss) | 2.906 | 0 B |  |
| stroke a 48 px circle, 4 px wide (cache miss) | 21.714 | 0 B |  |
| draw a cached path (lookup and one sprite) | 0.072 | 0 B |  |
| parse the same path again and draw it (equal by content: cached) | 0.562 | 760 B | the path is new each time |
| parse a one-path SVG icon | 0.749 | 2160 B |  |
| place an image already in a page | 0.003 | 0 B |  |
| decode a 256 px PNG | 1452.342 | 1079656 B |  |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.066 | 0 B |  |
| frame: all 100 cards fade together | 3.954 | 0 B |  |
| frame: the same window painted from scratch (a fade without layers) | 209.755 | 0 B |  |
| frame: 20 boxes turn (a repaint: transforms change draw order) | 7.326 | 0 B |  |
| frame: 100 clipping cards painted, square (a mask only) | 12.798 | 0 B |  |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 15.023 | 0 B |  |
| frame: a list scrolls 30 px (precise: a repaint) | 5.779 | 0 B |  |
| frame: its scrollbar fades (a restyle) | 6.185 | 0 B | per 1 repaint + 4 fade frames |
| GPU frame: 100 round avatars (10 images), repainted | 1736.368 | 0 B | 1 draw calls, GPU 1.47 ms |
| GPU frame: 100 SVG icons, repainted | 1692.337 | 0 B | 1 draw calls, GPU 1.53 ms |
