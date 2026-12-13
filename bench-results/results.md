Median of 100 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 | cpu p99 | cpu max | total p99 | total max |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.11 | 0.04 | 0.41 | 0.46 | 0.22 | 1.60 | 2.75 | 10.4M | 1.20 | 1.23 | 1.25 | 4.38 | 4.39 |
| create 1,000 rows | gpui-cached | 1.32 | 0.07 | 0.52 | 0.38 | 0.35 | 3.10 | 4.43 | 15.4M | 1.41 | 1.43 | 1.44 | 4.59 | 4.66 |
| create 1,000 rows | signals | **1.01** | 0.47 | 0.00 | 0.51 | 0.04 | 3.09 | 4.12 | 684K | 1.09 | 1.14 | 1.16 | 4.32 | 4.32 |
| replace all 1,000 rows | gpui | **1.13** | 0.04 | 0.36 | 0.49 | 0.24 | 3.12 | 4.26 | 4.4M | 1.15 | 1.17 | 1.18 | 4.31 | 4.38 |
| replace all 1,000 rows | gpui-cached | 1.33 | 0.08 | 0.44 | 0.45 | 0.36 | 3.13 | 4.47 | 6.1M | 1.35 | 1.41 | 1.44 | 4.59 | 4.59 |
| replace all 1,000 rows | signals | 1.29 | 0.67 | 0.00 | 0.57 | 0.05 | 3.12 | 4.41 | 459K | 1.34 | 1.47 | 7.01 | 4.62 | 10.21 |
| update every 10th row | gpui | 1.06 | 0.00 | 0.37 | 0.44 | 0.24 | 3.12 | 4.19 | 4.0M | 1.07 | 1.10 | 1.11 | 4.25 | 4.26 |
| update every 10th row | gpui-cached | 0.43 | 0.01 | 0.13 | 0.11 | 0.18 | 3.13 | 3.56 | 2.2M | 0.44 | 0.47 | 0.49 | 3.63 | 3.63 |
| update every 10th row | signals | **0.18** | 0.02 | 0.00 | 0.11 | 0.05 | 3.12 | 3.30 | 7K | 0.22 | 0.28 | 0.29 | 3.37 | 3.40 |
| select row | gpui | 1.00 | 0.00 | 0.37 | 0.38 | 0.24 | 3.12 | 4.12 | 3.9M | 1.01 | 1.15 | 1.25 | 4.38 | 4.56 |
| select row | gpui-cached | 0.27 | 0.00 | 0.09 | 0.04 | 0.14 | 3.13 | 3.41 | 1.8M | 0.29 | 0.31 | 0.33 | 3.50 | 3.55 |
| select row | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.09 | 3.10 | 0K | 0.01 | 0.01 | 0.01 | 3.22 | 3.26 |
| swap rows | gpui | 1.00 | 0.00 | 0.37 | 0.38 | 0.24 | 3.12 | 4.12 | 3.9M | 1.01 | 1.02 | 1.06 | 4.17 | 4.21 |
| swap rows | gpui-cached | 0.27 | 0.00 | 0.09 | 0.04 | 0.14 | 3.12 | 3.40 | 1.8M | 0.28 | 0.29 | 0.31 | 3.47 | 3.47 |
| swap rows | signals | **0.13** | 0.06 | 0.00 | 0.02 | 0.04 | 3.11 | 3.24 | 8K | 0.13 | 0.14 | 0.14 | 3.31 | 3.33 |
| remove row | gpui | 0.96 | 0.00 | 0.36 | 0.37 | 0.23 | 3.12 | 4.09 | 3.9M | 1.01 | 1.10 | 1.16 | 4.21 | 4.33 |
| remove row | gpui-cached | 1.13 | 0.00 | 0.44 | 0.30 | 0.39 | 3.12 | 4.25 | 5.2M | 1.18 | 1.27 | 1.36 | 4.48 | 4.64 |
| remove row | signals | **0.08** | 0.02 | 0.00 | 0.02 | 0.04 | 3.10 | 3.19 | 8K | 0.10 | 0.11 | 0.12 | 3.27 | 3.33 |
| create 10,000 rows | gpui | 13.16 | 0.34 | 5.89 | 5.04 | 1.96 | 3.23 | 16.40 | 124.9M | 13.52 | 14.67 | 16.60 | 17.97 | 19.82 |
| create 10,000 rows | gpui-cached | 15.49 | 0.71 | 6.54 | 3.68 | 4.48 | 3.22 | 18.69 | 142.9M | 15.87 | 16.72 | 17.34 | 19.96 | 20.56 |
| create 10,000 rows | signals | **9.52** | 4.45 | 0.00 | 4.94 | 0.13 | 3.21 | 12.73 | 4.9M | 9.66 | 10.03 | 10.72 | 13.20 | 14.00 |
| append 1,000 rows to 1,000 | gpui | 2.17 | 0.04 | 0.79 | 0.90 | 0.43 | 3.13 | 5.30 | 14.8M | 2.22 | 2.25 | 2.27 | 5.39 | 5.42 |
| append 1,000 rows to 1,000 | gpui-cached | 1.55 | 0.08 | 0.53 | 0.46 | 0.46 | 3.13 | 4.67 | 9.2M | 1.58 | 4.60 | 4.62 | 6.23 | 7.75 |
| append 1,000 rows to 1,000 | signals | **1.13** | 0.51 | 0.00 | 0.57 | 0.05 | 3.11 | 4.25 | 529K | 1.16 | 1.17 | 1.21 | 4.31 | 4.36 |
| clear 1,000 rows | gpui | **0.01** | 0.00 | 0.00 | 0.00 | 0.01 | 1.57 | 1.59 | 17K | 0.02 | 0.03 | 0.03 | 2.76 | 2.86 |
| clear 1,000 rows | gpui-cached | 0.02 | 0.00 | 0.00 | 0.00 | 0.01 | 1.57 | 1.59 | 15K | 0.02 | 0.03 | 0.03 | 1.65 | 1.68 |
| clear 1,000 rows | signals | 0.12 | 0.11 | 0.00 | 0.00 | 0.01 | 1.57 | 1.68 | 0K | 0.12 | 0.13 | 0.13 | 1.73 | 1.74 |
| counter +1 (1,000 rows mounted) | gpui | 1.00 | 0.00 | 0.37 | 0.38 | 0.24 | 3.12 | 4.12 | 3.9M | 1.04 | 1.11 | 1.45 | 4.36 | 4.69 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.28 | 0.00 | 0.09 | 0.04 | 0.15 | 3.12 | 3.41 | 1.8M | 0.30 | 0.31 | 0.34 | 3.49 | 3.63 |
| counter +1 (1,000 rows mounted) | signals | **0.05** | 0.00 | 0.00 | 0.00 | 0.05 | 3.11 | 3.17 | 0K | 0.09 | 0.16 | 0.19 | 3.37 | 3.41 |
| hover next row (1,000 rows) | gpui | 1.06 | 0.01 | 0.39 | 0.40 | 0.25 | 3.13 | 4.20 | 3.6M | 1.11 | 1.17 | 1.25 | 4.35 | 4.57 |
| hover next row (1,000 rows) | gpui-cached | 0.27 | 0.01 | 0.10 | 0.04 | 0.12 | 3.13 | 3.41 | 970K | 0.30 | 0.35 | 0.76 | 3.66 | 3.89 |
| hover next row (1,000 rows) | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.09 | 3.10 | 0K | 0.01 | 0.02 | 0.03 | 3.16 | 3.52 |
| scroll 2 rows (1,000 rows) | gpui | 1.00 | 0.01 | 0.37 | 0.38 | 0.24 | 3.12 | 4.12 | 3.9M | 1.02 | 1.06 | 1.06 | 4.17 | 4.23 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.16 | 0.01 | 0.44 | 0.31 | 0.39 | 3.13 | 4.29 | 5.3M | 1.20 | 1.29 | 1.30 | 4.39 | 4.44 |
| scroll 2 rows (1,000 rows) | signals | **0.06** | 0.00 | 0.00 | 0.00 | 0.05 | 3.12 | 3.18 | 0K | 0.07 | 0.11 | 0.13 | 3.26 | 3.29 |
| grid 100×100: recolor all cells | gpui | 1.73 | 0.01 | 0.60 | 0.29 | 0.83 | 3.23 | 4.95 | 12.4M | 1.74 | 1.79 | 1.86 | 5.02 | 5.09 |
| grid 100×100: recolor all cells | gpui-cached | 1.78 | 0.03 | 0.62 | 0.27 | 0.85 | 3.22 | 4.99 | 12.6M | 1.80 | 1.86 | 6.37 | 5.12 | 9.60 |
| grid 100×100: recolor all cells | signals | **0.47** | 0.34 | 0.00 | 0.00 | 0.13 | 3.20 | 3.67 | 0K | 0.49 | 0.52 | 1.72 | 3.76 | 4.93 |
| grid 100×100: recolor 1% of cells | gpui | 1.72 | 0.00 | 0.60 | 0.29 | 0.82 | 3.22 | 4.94 | 12.4M | 1.73 | 1.74 | 1.77 | 4.99 | 4.99 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.31 | 0.01 | 0.40 | 0.17 | 0.74 | 3.22 | 4.53 | 10.4M | 1.35 | 1.38 | 1.40 | 4.60 | 4.61 |
| grid 100×100: recolor 1% of cells | signals | **0.02** | 0.02 | 0.00 | 0.00 | 0.01 | 3.20 | 3.22 | 0K | 0.03 | 0.03 | 0.03 | 3.26 | 3.29 |
| grid 100×100: recolor 1 cell | gpui | 1.72 | 0.00 | 0.61 | 0.29 | 0.82 | 3.22 | 4.95 | 12.4M | 1.78 | 1.80 | 1.80 | 5.03 | 5.03 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.56 | 0.00 | 0.02 | 0.01 | 0.54 | 3.22 | 3.78 | 6.9M | 0.59 | 0.61 | 0.62 | 3.85 | 3.85 |
| grid 100×100: recolor 1 cell | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.09 | 3.09 | 0K | 0.00 | 0.01 | 0.01 | 3.16 | 3.25 |

CPU ms per operation (median; best in bold) and managed bytes the operation and its frame allocate. The docs copy this table.

<!-- table: cpu -->
| scenario | gpui | gpui-cached | signals | allocated (gpui / gpui-cached / signals) |
|---|---:|---:|---:|---|
| create 1,000 rows | 1.11 | 1.32 | **1.01** | 10.4 MB / 15.4 MB / 684 KB |
| replace all 1,000 rows | **1.13** | 1.33 | 1.29 | 4.4 MB / 6.1 MB / 459 KB |
| update every 10th row | 1.06 | 0.43 | **0.18** | 4.0 MB / 2.2 MB / 7 KB |
| select row | 1.00 | 0.27 | **0.00** | 3.9 MB / 1.8 MB / 0 KB |
| swap rows | 1.00 | 0.27 | **0.13** | 3.9 MB / 1.8 MB / 8 KB |
| remove row | 0.96 | 1.13 | **0.08** | 3.9 MB / 5.2 MB / 8 KB |
| create 10,000 rows | 13.16 | 15.49 | **9.52** | 124.9 MB / 142.9 MB / 4.9 MB |
| append 1,000 rows to 1,000 | 2.17 | 1.55 | **1.13** | 14.8 MB / 9.2 MB / 529 KB |
| clear 1,000 rows | **0.01** | 0.02 | 0.12 | 17 KB / 15 KB / 0 KB |
| counter +1 (1,000 rows mounted) | 1.00 | 0.28 | **0.05** | 3.9 MB / 1.8 MB / 0 KB |
| hover next row (1,000 rows) | 1.06 | 0.27 | **0.00** | 3.6 MB / 970 KB / 0 KB |
| scroll 2 rows (1,000 rows) | 1.00 | 1.16 | **0.06** | 3.9 MB / 5.3 MB / 0 KB |
| grid 100×100: recolor all cells | 1.73 | 1.78 | **0.47** | 12.4 MB / 12.6 MB / 0 KB |
| grid 100×100: recolor 1% of cells | 1.72 | 1.31 | **0.02** | 12.4 MB / 10.4 MB / 0 KB |
| grid 100×100: recolor 1 cell | 1.72 | 0.56 | **0.00** | 12.4 MB / 6.9 MB / 0 KB |
<!-- /table -->

The slowest samples: CPU ms at the 99th percentile and the worst of the runs.

<!-- table: tails -->
| scenario | gpui p99 / max | gpui-cached p99 / max | signals p99 / max |
|---|---:|---:|---:|
| create 1,000 rows | 1.23 / 1.25 | 1.43 / 1.44 | 1.14 / 1.16 |
| replace all 1,000 rows | 1.17 / 1.18 | 1.41 / 1.44 | 1.47 / 7.01 |
| update every 10th row | 1.10 / 1.11 | 0.47 / 0.49 | 0.28 / 0.29 |
| select row | 1.15 / 1.25 | 0.31 / 0.33 | 0.01 / 0.01 |
| swap rows | 1.02 / 1.06 | 0.29 / 0.31 | 0.14 / 0.14 |
| remove row | 1.10 / 1.16 | 1.27 / 1.36 | 0.11 / 0.12 |
| create 10,000 rows | 14.67 / 16.60 | 16.72 / 17.34 | 10.03 / 10.72 |
| append 1,000 rows to 1,000 | 2.25 / 2.27 | 4.60 / 4.62 | 1.17 / 1.21 |
| clear 1,000 rows | 0.03 / 0.03 | 0.03 / 0.03 | 0.13 / 0.13 |
| counter +1 (1,000 rows mounted) | 1.11 / 1.45 | 0.31 / 0.34 | 0.16 / 0.19 |
| hover next row (1,000 rows) | 1.17 / 1.25 | 0.35 / 0.76 | 0.02 / 0.03 |
| scroll 2 rows (1,000 rows) | 1.06 / 1.06 | 1.29 / 1.30 | 0.11 / 0.13 |
| grid 100×100: recolor all cells | 1.79 / 1.86 | 1.86 / 6.37 | 0.52 / 1.72 |
| grid 100×100: recolor 1% of cells | 1.74 / 1.77 | 1.38 / 1.40 | 0.03 / 0.03 |
| grid 100×100: recolor 1 cell | 1.80 / 1.80 | 0.61 / 0.62 | 0.01 / 0.01 |
<!-- /table -->

The whole frame, CPU and GPU: ms from the operation to the GPU finishing, median and 99th percentile.

<!-- table: frame -->
| scenario | gpui median / p99 | gpui-cached median / p99 | signals median / p99 |
|---|---:|---:|---:|
| create 1,000 rows | 2.75 / 4.38 | 4.43 / 4.59 | 4.12 / 4.32 |
| replace all 1,000 rows | 4.26 / 4.31 | 4.47 / 4.59 | 4.41 / 4.62 |
| update every 10th row | 4.19 / 4.25 | 3.56 / 3.63 | 3.30 / 3.37 |
| select row | 4.12 / 4.38 | 3.41 / 3.50 | 3.10 / 3.22 |
| swap rows | 4.12 / 4.17 | 3.40 / 3.47 | 3.24 / 3.31 |
| remove row | 4.09 / 4.21 | 4.25 / 4.48 | 3.19 / 3.27 |
| create 10,000 rows | 16.40 / 17.97 | 18.69 / 19.96 | 12.73 / 13.20 |
| append 1,000 rows to 1,000 | 5.30 / 5.39 | 4.67 / 6.23 | 4.25 / 4.31 |
| clear 1,000 rows | 1.59 / 2.76 | 1.59 / 1.65 | 1.68 / 1.73 |
| counter +1 (1,000 rows mounted) | 4.12 / 4.36 | 3.41 / 3.49 | 3.17 / 3.37 |
| hover next row (1,000 rows) | 4.20 / 4.35 | 3.41 / 3.66 | 3.10 / 3.16 |
| scroll 2 rows (1,000 rows) | 4.12 / 4.17 | 4.29 / 4.39 | 3.18 / 3.26 |
| grid 100×100: recolor all cells | 4.95 / 5.02 | 4.99 / 5.12 | 3.67 / 3.76 |
| grid 100×100: recolor 1% of cells | 4.94 / 4.99 | 4.53 / 4.60 | 3.22 / 3.26 |
| grid 100×100: recolor 1 cell | 4.95 / 5.03 | 3.78 / 3.85 | 3.09 / 3.16 |
<!-- /table -->

Managed memory a window keeps: the live heap after a full, compacting collection, less the live heap before it was built.

<!-- table: memory -->
| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.4 MB | 6.4 MB | 3.6 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.9 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 61.0 MB | 55.8 MB | 33.0 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.6 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
<!-- /table -->
