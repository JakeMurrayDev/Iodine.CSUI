Median of 25 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.21 | 0.04 | 0.46 | 0.48 | 0.23 | 3.12 | 4.31 | 10.4M | 1.23 |
| create 1,000 rows | gpui-cached | 1.41 | 0.08 | 0.56 | 0.42 | 0.36 | 3.12 | 4.54 | 15.4M | 1.43 |
| create 1,000 rows | signals | **1.07** | 0.48 | 0.00 | 0.54 | 0.05 | 3.10 | 4.17 | 676K | 1.09 |
| replace all 1,000 rows | gpui | **1.15** | 0.04 | 0.38 | 0.50 | 0.24 | 3.12 | 4.27 | 4.4M | 1.18 |
| replace all 1,000 rows | gpui-cached | 1.34 | 0.08 | 0.45 | 0.45 | 0.36 | 3.13 | 4.46 | 6.1M | 1.38 |
| replace all 1,000 rows | signals | 1.29 | 0.69 | 0.00 | 0.56 | 0.05 | 3.11 | 4.41 | 451K | 1.32 |
| update every 10th row | gpui | 1.07 | 0.01 | 0.39 | 0.43 | 0.24 | 3.12 | 4.19 | 4.0M | 1.09 |
| update every 10th row | gpui-cached | 0.44 | 0.01 | 0.13 | 0.12 | 0.17 | 3.13 | 3.57 | 2.2M | 0.46 |
| update every 10th row | signals | **0.24** | 0.04 | 0.00 | 0.15 | 0.05 | 3.11 | 3.35 | 7K | 0.28 |
| select row | gpui | 1.01 | 0.00 | 0.39 | 0.37 | 0.24 | 3.12 | 4.13 | 3.9M | 1.03 |
| select row | gpui-cached | 0.27 | 0.00 | 0.09 | 0.03 | 0.14 | 3.13 | 3.40 | 1.8M | 0.28 |
| select row | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.08 | 3.08 | 0K | 0.01 |
| swap rows | gpui | 1.01 | 0.00 | 0.39 | 0.37 | 0.24 | 3.11 | 4.11 | 3.9M | 1.02 |
| swap rows | gpui-cached | 0.27 | 0.00 | 0.09 | 0.04 | 0.14 | 3.13 | 3.40 | 1.8M | 0.28 |
| swap rows | signals | **0.14** | 0.06 | 0.00 | 0.03 | 0.05 | 3.10 | 3.25 | 8K | 0.17 |
| remove row | gpui | 0.99 | 0.00 | 0.39 | 0.36 | 0.24 | 3.11 | 4.09 | 3.9M | 1.01 |
| remove row | gpui-cached | 1.14 | 0.00 | 0.44 | 0.30 | 0.39 | 3.12 | 4.24 | 5.2M | 1.16 |
| remove row | signals | **0.09** | 0.02 | 0.00 | 0.03 | 0.05 | 3.12 | 3.21 | 8K | 0.10 |
| create 10,000 rows | gpui | 13.25 | 0.34 | 5.68 | 5.23 | 1.98 | 3.21 | 16.46 | 124.9M | 13.60 |
| create 10,000 rows | gpui-cached | 15.91 | 0.72 | 6.65 | 3.76 | 4.76 | 3.20 | 19.07 | 142.9M | 16.29 |
| create 10,000 rows | signals | **9.30** | 4.32 | 0.00 | 4.85 | 0.13 | 3.19 | 12.50 | 4.8M | 9.40 |
| append 1,000 rows to 1,000 | gpui | 2.08 | 0.04 | 0.77 | 0.87 | 0.40 | 1.63 | 3.72 | 14.8M | 2.15 |
| append 1,000 rows to 1,000 | gpui-cached | 1.52 | 0.10 | 0.52 | 0.45 | 0.45 | 1.63 | 3.16 | 9.1M | 1.57 |
| append 1,000 rows to 1,000 | signals | **1.06** | 0.47 | 0.00 | 0.54 | 0.05 | 1.61 | 2.66 | 522K | 1.07 |
| clear 1,000 rows | gpui | **0.02** | 0.00 | 0.00 | 0.00 | 0.01 | 1.57 | 1.59 | 17K | 0.02 |
| clear 1,000 rows | gpui-cached | 0.02 | 0.01 | 0.00 | 0.00 | 0.01 | 1.58 | 1.61 | 15K | 0.02 |
| clear 1,000 rows | signals | 0.11 | 0.10 | 0.00 | 0.00 | 0.01 | 1.57 | 1.68 | 0K | 0.11 |
| counter +1 (1,000 rows mounted) | gpui | 1.00 | 0.00 | 0.39 | 0.37 | 0.24 | 3.12 | 4.12 | 3.9M | 1.01 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.27 | 0.00 | 0.09 | 0.04 | 0.14 | 3.14 | 3.40 | 1.8M | 0.28 |
| counter +1 (1,000 rows mounted) | signals | **0.05** | 0.00 | 0.00 | 0.00 | 0.05 | 3.12 | 3.17 | 0K | 0.06 |
| hover next row (1,000 rows) | gpui | 1.04 | 0.01 | 0.41 | 0.37 | 0.24 | 3.11 | 4.14 | 3.6M | 1.09 |
| hover next row (1,000 rows) | gpui-cached | 0.26 | 0.01 | 0.10 | 0.04 | 0.11 | 3.13 | 3.39 | 970K | 0.30 |
| hover next row (1,000 rows) | signals | **0.01** | 0.00 | 0.00 | 0.00 | 0.00 | 3.08 | 3.09 | 0K | 0.01 |
| scroll 2 rows (1,000 rows) | gpui | 0.99 | 0.01 | 0.39 | 0.35 | 0.24 | 3.12 | 4.10 | 3.9M | 1.01 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.15 | 0.01 | 0.45 | 0.29 | 0.39 | 3.12 | 4.26 | 5.3M | 1.17 |
| scroll 2 rows (1,000 rows) | signals | **0.07** | 0.01 | 0.00 | 0.00 | 0.06 | 3.11 | 3.18 | 0K | 0.08 |
| grid 100×100: recolor all cells | gpui | 1.75 | 0.02 | 0.61 | 0.27 | 0.84 | 3.22 | 4.95 | 12.4M | 1.78 |
| grid 100×100: recolor all cells | gpui-cached | 1.76 | 0.04 | 0.62 | 0.26 | 0.83 | 3.21 | 4.96 | 12.6M | 1.79 |
| grid 100×100: recolor all cells | signals | **0.48** | 0.35 | 0.00 | 0.00 | 0.13 | 3.19 | 3.66 | 0K | 0.49 |
| grid 100×100: recolor 1% of cells | gpui | 1.73 | 0.01 | 0.61 | 0.28 | 0.84 | 3.21 | 4.93 | 12.4M | 1.76 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.31 | 0.01 | 0.40 | 0.17 | 0.72 | 3.21 | 4.50 | 10.5M | 1.34 |
| grid 100×100: recolor 1% of cells | signals | **0.04** | 0.03 | 0.00 | 0.00 | 0.01 | 3.18 | 3.21 | 7K | 0.04 |
| grid 100×100: recolor 1 cell | gpui | 1.72 | 0.00 | 0.61 | 0.27 | 0.84 | 3.20 | 4.90 | 12.4M | 1.77 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.56 | 0.00 | 0.02 | 0.01 | 0.54 | 3.20 | 3.76 | 6.9M | 0.60 |
| grid 100×100: recolor 1 cell | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.08 | 3.09 | 0K | 0.00 |

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.4 MB | 6.4 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.9 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.6 MB |
| 10,000 rows | 61.0 MB | 55.8 MB | 33.0 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.6 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 5.1 MB |
