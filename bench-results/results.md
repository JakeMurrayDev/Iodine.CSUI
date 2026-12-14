Median of 100 runs after 8 warm-up runs per scenario · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint. **gpu** = encode + submit + wait for the GPU to finish. **alloc** = managed bytes allocated by the update and the frame.

| scenario | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 | cpu p99 | cpu max | total p99 | total max |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | 1.09 | 0.51 | 0.00 | 0.53 | 0.05 | 1.36 | 3.08 | 685 KB | 1.68 | 1.82 | 2.99 | 6.24 | 6.37 |
| replace all 1,000 rows | 1.26 | 0.68 | 0.00 | 0.52 | 0.04 | 1.35 | 2.69 | 475 KB | 1.35 | 1.54 | 7.17 | 6.47 | 8.59 |
| update every 10th row | 0.15 | 0.02 | 0.00 | 0.09 | 0.04 | 1.33 | 1.48 | 7 KB | 0.23 | 0.27 | 0.29 | 2.94 | 4.08 |
| select row | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 1.34 | 1.42 | 0 B | 0.01 | 0.01 | 0.04 | 5.28 | 5.28 |
| swap rows | 0.14 | 0.08 | 0.00 | 0.02 | 0.05 | 2.62 | 2.76 | 8 KB | 0.20 | 0.23 | 0.71 | 5.32 | 5.36 |
| remove row | 0.10 | 0.03 | 0.00 | 0.02 | 0.05 | 2.62 | 2.72 | 8 KB | 0.15 | 0.21 | 0.22 | 5.30 | 5.35 |
| create 10,000 rows | 9.92 | 4.77 | 0.00 | 5.02 | 0.13 | 2.66 | 12.59 | 5.0 MB | 10.24 | 10.78 | 11.71 | 14.93 | 15.14 |
| append 1,000 rows to 1,000 | 1.10 | 0.52 | 0.00 | 0.53 | 0.05 | 1.33 | 2.48 | 545 KB | 1.18 | 1.25 | 1.26 | 5.00 | 5.13 |
| clear 1,000 rows | 0.14 | 0.13 | 0.00 | 0.00 | 0.01 | 1.33 | 1.53 | 0 B | 0.19 | 0.24 | 0.25 | 4.13 | 5.29 |
| counter +1 (1,000 rows mounted) | 0.05 | 0.00 | 0.00 | 0.00 | 0.05 | 2.60 | 2.65 | 0 B | 0.07 | 0.12 | 0.15 | 5.21 | 5.22 |
| hover next row (1,000 rows) | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 2.61 | 2.61 | 56 B | 0.01 | 0.04 | 0.10 | 5.19 | 5.26 |
| scroll 2 rows (1,000 rows) | 0.06 | 0.00 | 0.00 | 0.00 | 0.06 | 2.62 | 2.68 | 472 B | 0.07 | 0.10 | 0.18 | 5.18 | 5.20 |
| grid 100×100: recolor all cells | 0.47 | 0.34 | 0.00 | 0.00 | 0.13 | 2.69 | 3.17 | 0 B | 0.53 | 0.65 | 1.75 | 5.74 | 5.81 |
| grid 100×100: recolor 1% of cells | 0.03 | 0.02 | 0.00 | 0.00 | 0.01 | 1.41 | 1.45 | 0 B | 0.04 | 0.04 | 0.04 | 4.06 | 5.39 |
| grid 100×100: recolor 1 cell | 0.00 | 0.00 | 0.00 | 0.00 | 0.00 | 1.31 | 1.31 | 0 B | 0.00 | 0.01 | 0.01 | 2.64 | 3.87 |

<!-- table: cpu -->
| scenario | median CPU (ms) | allocated |
|---|---:|---:|
| create 1,000 rows | 1.09 | 685 KB |
| replace all 1,000 rows | 1.26 | 475 KB |
| update every 10th row | 0.15 | 7 KB |
| select row | 0.00 | 0 B |
| swap rows | 0.14 | 8 KB |
| remove row | 0.10 | 8 KB |
| create 10,000 rows | 9.92 | 5.0 MB |
| append 1,000 rows to 1,000 | 1.10 | 545 KB |
| clear 1,000 rows | 0.14 | 0 B |
| counter +1 (1,000 rows mounted) | 0.05 | 0 B |
| hover next row (1,000 rows) | 0.00 | 56 B |
| scroll 2 rows (1,000 rows) | 0.06 | 472 B |
| grid 100×100: recolor all cells | 0.47 | 0 B |
| grid 100×100: recolor 1% of cells | 0.03 | 0 B |
| grid 100×100: recolor 1 cell | 0.00 | 0 B |
<!-- /table -->

<!-- table: tails -->
| scenario | CPU p99 (ms) | CPU max (ms) |
|---|---:|---:|
| create 1,000 rows | 1.82 | 2.99 |
| replace all 1,000 rows | 1.54 | 7.17 |
| update every 10th row | 0.27 | 0.29 |
| select row | 0.01 | 0.04 |
| swap rows | 0.23 | 0.71 |
| remove row | 0.21 | 0.22 |
| create 10,000 rows | 10.78 | 11.71 |
| append 1,000 rows to 1,000 | 1.25 | 1.26 |
| clear 1,000 rows | 0.24 | 0.25 |
| counter +1 (1,000 rows mounted) | 0.12 | 0.15 |
| hover next row (1,000 rows) | 0.04 | 0.10 |
| scroll 2 rows (1,000 rows) | 0.10 | 0.18 |
| grid 100×100: recolor all cells | 0.65 | 1.75 |
| grid 100×100: recolor 1% of cells | 0.04 | 0.04 |
| grid 100×100: recolor 1 cell | 0.01 | 0.01 |
<!-- /table -->

<!-- table: frame -->
| scenario | median frame (ms) | frame p99 (ms) |
|---|---:|---:|
| create 1,000 rows | 3.08 | 6.24 |
| replace all 1,000 rows | 2.69 | 6.47 |
| update every 10th row | 1.48 | 2.94 |
| select row | 1.42 | 5.28 |
| swap rows | 2.76 | 5.32 |
| remove row | 2.72 | 5.30 |
| create 10,000 rows | 12.59 | 14.93 |
| append 1,000 rows to 1,000 | 2.48 | 5.00 |
| clear 1,000 rows | 1.53 | 4.13 |
| counter +1 (1,000 rows mounted) | 2.65 | 5.21 |
| hover next row (1,000 rows) | 2.61 | 5.19 |
| scroll 2 rows (1,000 rows) | 2.68 | 5.18 |
| grid 100×100: recolor all cells | 3.17 | 5.74 |
| grid 100×100: recolor 1% of cells | 1.45 | 4.06 |
| grid 100×100: recolor 1 cell | 1.31 | 2.64 |
<!-- /table -->

<!-- table: memory -->
| rows | open | closed | after trim |
|---:|---:|---:|---:|
| 1,000 | 3.6 MB | 2.9 MB | 0.2 MB |
| 10,000 | 33.2 MB | 28.6 MB | 1.2 MB |
<!-- /table -->
