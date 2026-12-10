Median of 25 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.15 | 0.04 | 0.39 | 0.48 | 0.24 | 2.63 | 3.75 | 9.9M | 1.33 |
| create 1,000 rows | gpui-cached | 1.35 | 0.08 | 0.50 | 0.39 | 0.38 | 2.63 | 3.96 | 14.6M | 1.57 |
| create 1,000 rows | signals | **0.99** | 0.42 | 0.00 | 0.52 | 0.05 | 2.63 | 3.62 | 676K | 1.06 |
| replace all 1,000 rows | gpui | **1.14** | 0.04 | 0.33 | 0.50 | 0.27 | 2.65 | 3.82 | 4.3M | 1.29 |
| replace all 1,000 rows | gpui-cached | 1.35 | 0.08 | 0.42 | 0.44 | 0.41 | 2.66 | 4.00 | 5.9M | 1.55 |
| replace all 1,000 rows | signals | 1.23 | 0.65 | 0.00 | 0.55 | 0.05 | 2.65 | 3.86 | 451K | 1.35 |
| update every 10th row | gpui | 1.02 | 0.01 | 0.33 | 0.42 | 0.26 | 2.63 | 3.65 | 3.8M | 1.14 |
| update every 10th row | gpui-cached | 0.44 | 0.02 | 0.12 | 0.12 | 0.18 | 2.65 | 3.08 | 2.1M | 0.51 |
| update every 10th row | signals | **0.26** | 0.05 | 0.00 | 0.16 | 0.05 | 2.62 | 2.88 | 7K | 0.31 |
| select row | gpui | 0.95 | 0.00 | 0.33 | 0.36 | 0.26 | 2.64 | 3.58 | 3.8M | 1.10 |
| select row | gpui-cached | 0.28 | 0.01 | 0.09 | 0.03 | 0.15 | 2.68 | 2.97 | 1.7M | 0.31 |
| select row | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 2.61 | 2.61 | 0K | 0.01 |
| swap rows | gpui | 0.97 | 0.01 | 0.33 | 0.37 | 0.26 | 2.67 | 3.65 | 3.8M | 1.09 |
| swap rows | gpui-cached | 0.28 | 0.01 | 0.09 | 0.04 | 0.15 | 2.70 | 2.97 | 1.7M | 0.32 |
| swap rows | signals | **0.15** | 0.07 | 0.00 | 0.03 | 0.05 | 2.66 | 2.81 | 8K | 0.18 |
| remove row | gpui | 0.87 | 0.00 | 0.30 | 0.32 | 0.23 | 1.36 | 2.27 | 3.8M | 1.03 |
| remove row | gpui-cached | 1.04 | 0.01 | 0.38 | 0.25 | 0.39 | 1.36 | 2.41 | 5.0M | 1.21 |
| remove row | signals | **0.09** | 0.02 | 0.00 | 0.03 | 0.04 | 1.34 | 1.45 | 8K | 0.12 |
| create 10,000 rows | gpui | 12.78 | 0.35 | 5.28 | 5.01 | 2.24 | 2.72 | 15.51 | 118.4M | 14.50 |
| create 10,000 rows | gpui-cached | 14.88 | 0.73 | 5.85 | 3.59 | 4.62 | 2.73 | 17.57 | 135.6M | 16.15 |
| create 10,000 rows | signals | **9.10** | 4.07 | 0.00 | 4.86 | 0.14 | 2.71 | 11.82 | 4.8M | 9.42 |
| append 1,000 rows to 1,000 | gpui | 2.00 | 0.04 | 0.67 | 0.86 | 0.44 | 1.44 | 3.88 | 14.2M | 2.21 |
| append 1,000 rows to 1,000 | gpui-cached | 1.48 | 0.10 | 0.48 | 0.42 | 0.48 | 1.40 | 3.17 | 8.8M | 1.78 |
| append 1,000 rows to 1,000 | signals | **0.99** | 0.42 | 0.00 | 0.51 | 0.05 | 1.36 | 2.47 | 522K | 1.07 |
| clear 1,000 rows | gpui | **0.02** | 0.00 | 0.00 | 0.00 | 0.01 | 1.32 | 1.34 | 16K | 0.03 |
| clear 1,000 rows | gpui-cached | 0.03 | 0.01 | 0.01 | 0.00 | 0.01 | 1.36 | 1.40 | 14K | 0.04 |
| clear 1,000 rows | signals | 0.10 | 0.09 | 0.00 | 0.00 | 0.01 | 1.32 | 1.43 | 0K | 0.12 |
| counter +1 (1,000 rows mounted) | gpui | 0.94 | 0.00 | 0.33 | 0.35 | 0.26 | 2.63 | 3.56 | 3.8M | 1.05 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.26 | 0.00 | 0.08 | 0.03 | 0.14 | 2.64 | 2.90 | 1.7M | 0.29 |
| counter +1 (1,000 rows mounted) | signals | **0.05** | 0.00 | 0.00 | 0.00 | 0.05 | 2.62 | 2.67 | 0K | 0.07 |
| hover next row (1,000 rows) | gpui | 1.03 | 0.01 | 0.36 | 0.37 | 0.27 | 2.63 | 3.65 | 3.5M | 1.15 |
| hover next row (1,000 rows) | gpui-cached | 0.27 | 0.01 | 0.09 | 0.03 | 0.11 | 2.63 | 2.91 | 891K | 0.31 |
| hover next row (1,000 rows) | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 2.60 | 2.60 | 0K | 0.02 |
| scroll 2 rows (1,000 rows) | gpui | 1.03 | 0.01 | 0.35 | 0.38 | 0.27 | 2.66 | 3.71 | 3.8M | 1.16 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.19 | 0.02 | 0.43 | 0.30 | 0.44 | 2.68 | 3.88 | 5.0M | 1.31 |
| scroll 2 rows (1,000 rows) | signals | **0.09** | 0.01 | 0.00 | 0.00 | 0.07 | 2.68 | 2.84 | 0K | 0.17 |
| grid 100×100: recolor all cells | gpui | 1.83 | 0.03 | 0.58 | 0.27 | 0.93 | 2.84 | 4.69 | 12.1M | 1.92 |
| grid 100×100: recolor all cells | gpui-cached | 1.87 | 0.06 | 0.60 | 0.26 | 0.96 | 2.86 | 4.71 | 12.2M | 1.92 |
| grid 100×100: recolor all cells | signals | **0.50** | 0.37 | 0.00 | 0.00 | 0.13 | 2.79 | 3.35 | 0K | 0.52 |
| grid 100×100: recolor 1% of cells | gpui | 1.83 | 0.01 | 0.60 | 0.28 | 0.94 | 2.83 | 4.73 | 12.0M | 1.92 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.39 | 0.02 | 0.39 | 0.16 | 0.81 | 2.81 | 4.24 | 10.2M | 1.46 |
| grid 100×100: recolor 1% of cells | signals | **0.06** | 0.05 | 0.00 | 0.00 | 0.01 | 2.81 | 2.90 | 7K | 0.07 |
| grid 100×100: recolor 1 cell | gpui | 1.82 | 0.00 | 0.60 | 0.28 | 0.94 | 2.85 | 4.72 | 12.0M | 1.91 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.58 | 0.01 | 0.02 | 0.01 | 0.55 | 2.81 | 3.41 | 6.9M | 0.61 |
| grid 100×100: recolor 1 cell | signals | **0.01** | 0.00 | 0.00 | 0.00 | 0.00 | 2.62 | 2.63 | 0K | 0.01 |

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.2 MB | 6.1 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.5 MB | 53.3 MB | 32.4 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.1 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
