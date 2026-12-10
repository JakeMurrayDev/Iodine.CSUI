Timing · .NET 10.0.9

| operation | median µs | allocated per op |
|---|---:|---:|
| schedule and cancel a timer | 0.011 | 0 B |
| run 10,000 repeating timers, all due (per timer) | 0.030 | 0 B |
| post from another thread and run here (per post, 10,000 at a time) | 0.007 | 0 B |
| evaluate an easing curve (CSS ease) | 0.006 | 0 B |
| tick 1,000 values moving along a curve (per value) | 0.010 | 0 B |
| tick 1,000 springs (per value, a 60 Hz frame in 1/240 s steps) | 0.013 | 0 B |
| frame: 100 row backgrounds moving (restyle, no layout) | 5.032 | 0 B |
| frame: 100 row widths springing (layout and repaint) | 14.452 | 0 B |
