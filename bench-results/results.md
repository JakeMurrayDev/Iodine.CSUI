Median of 25 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.16 | 0.04 | 0.39 | 0.49 | 0.23 | 1.64 | 2.83 | 9.9M | 1.56 |
| create 1,000 rows | gpui-cached | 1.40 | 0.08 | 0.53 | 0.41 | 0.39 | 1.66 | 3.16 | 14.6M | 2.08 |
| create 1,000 rows | signals | **0.99** | 0.44 | 0.00 | 0.51 | 0.05 | 1.63 | 2.65 | 676K | 1.44 |
| replace all 1,000 rows | gpui | **1.14** | 0.04 | 0.33 | 0.51 | 0.25 | 1.68 | 2.95 | 4.3M | 1.28 |
| replace all 1,000 rows | gpui-cached | 1.31 | 0.08 | 0.42 | 0.43 | 0.38 | 1.64 | 3.07 | 5.9M | 1.42 |
| replace all 1,000 rows | signals | 1.21 | 0.63 | 0.00 | 0.52 | 0.05 | 1.65 | 2.96 | 451K | 1.64 |
| update every 10th row | gpui | 1.03 | 0.01 | 0.34 | 0.43 | 0.25 | 3.16 | 4.18 | 3.8M | 1.14 |
| update every 10th row | gpui-cached | 0.50 | 0.03 | 0.13 | 0.13 | 0.20 | 3.16 | 3.64 | 2.1M | 0.56 |
| update every 10th row | signals | **0.31** | 0.06 | 0.00 | 0.19 | 0.05 | 3.17 | 3.48 | 7K | 0.34 |
| select row | gpui | 0.97 | 0.00 | 0.33 | 0.39 | 0.24 | 3.15 | 4.10 | 3.8M | 1.06 |
| select row | gpui-cached | 0.30 | 0.01 | 0.09 | 0.04 | 0.16 | 3.17 | 3.42 | 1.7M | 0.32 |
| select row | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 3.12 | 3.12 | 0K | 0.01 |
| swap rows | gpui | 0.97 | 0.01 | 0.33 | 0.38 | 0.24 | 3.17 | 4.07 | 3.8M | 1.11 |
| swap rows | gpui-cached | 0.29 | 0.01 | 0.09 | 0.04 | 0.16 | 1.71 | 2.21 | 1.7M | 0.35 |
| swap rows | signals | **0.16** | 0.07 | 0.00 | 0.03 | 0.05 | 3.08 | 3.24 | 8K | 0.19 |
| remove row | gpui | 0.87 | 0.00 | 0.31 | 0.33 | 0.22 | 1.63 | 2.56 | 3.8M | 1.00 |
| remove row | gpui-cached | 1.07 | 0.01 | 0.41 | 0.26 | 0.39 | 1.64 | 2.74 | 5.0M | 1.15 |
| remove row | signals | **0.11** | 0.03 | 0.00 | 0.03 | 0.05 | 1.63 | 1.74 | 8K | 0.12 |
| create 10,000 rows | gpui | 12.70 | 0.34 | 5.36 | 4.91 | 2.09 | 3.24 | 15.93 | 118.4M | 13.73 |
| create 10,000 rows | gpui-cached | 15.35 | 0.72 | 6.25 | 3.72 | 4.56 | 3.24 | 18.48 | 135.6M | 16.65 |
| create 10,000 rows | signals | **9.24** | 4.24 | 0.00 | 4.85 | 0.16 | 3.23 | 12.46 | 4.8M | 9.35 |
| append 1,000 rows to 1,000 | gpui | 2.10 | 0.05 | 0.70 | 0.92 | 0.42 | 1.67 | 3.81 | 14.2M | 2.25 |
| append 1,000 rows to 1,000 | gpui-cached | 1.54 | 0.11 | 0.51 | 0.43 | 0.48 | 1.65 | 3.25 | 8.8M | 1.73 |
| append 1,000 rows to 1,000 | signals | **1.05** | 0.45 | 0.00 | 0.54 | 0.05 | 1.63 | 2.67 | 522K | 1.11 |
| clear 1,000 rows | gpui | **0.03** | 0.00 | 0.01 | 0.01 | 0.01 | 1.60 | 1.64 | 16K | 0.04 |
| clear 1,000 rows | gpui-cached | 0.03 | 0.01 | 0.01 | 0.00 | 0.01 | 1.59 | 1.63 | 14K | 0.04 |
| clear 1,000 rows | signals | 0.11 | 0.10 | 0.00 | 0.00 | 0.01 | 1.58 | 1.70 | 0K | 0.13 |
| counter +1 (1,000 rows mounted) | gpui | 0.98 | 0.00 | 0.35 | 0.38 | 0.25 | 3.14 | 4.11 | 3.8M | 1.11 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.29 | 0.00 | 0.09 | 0.04 | 0.16 | 3.14 | 3.42 | 1.7M | 0.33 |
| counter +1 (1,000 rows mounted) | signals | **0.06** | 0.00 | 0.00 | 0.00 | 0.06 | 3.13 | 3.21 | 0K | 0.16 |
| hover next row (1,000 rows) | gpui | 1.08 | 0.01 | 0.39 | 0.41 | 0.26 | 3.17 | 4.23 | 3.5M | 1.18 |
| hover next row (1,000 rows) | gpui-cached | 0.31 | 0.02 | 0.10 | 0.04 | 0.14 | 3.19 | 3.48 | 891K | 0.35 |
| hover next row (1,000 rows) | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 3.12 | 3.12 | 0K | 0.02 |
| scroll 2 rows (1,000 rows) | gpui | 1.00 | 0.01 | 0.35 | 0.37 | 0.25 | 3.16 | 4.13 | 3.8M | 1.14 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.20 | 0.01 | 0.46 | 0.30 | 0.43 | 3.16 | 4.32 | 5.0M | 1.32 |
| scroll 2 rows (1,000 rows) | signals | **0.10** | 0.01 | 0.00 | 0.00 | 0.10 | 3.14 | 3.27 | 0K | 0.16 |
| grid 100×100: recolor all cells | gpui | 1.73 | 0.02 | 0.57 | 0.27 | 0.86 | 3.25 | 4.96 | 12.1M | 1.85 |
| grid 100×100: recolor all cells | gpui-cached | 1.78 | 0.05 | 0.59 | 0.25 | 0.89 | 3.22 | 4.99 | 12.2M | 1.92 |
| grid 100×100: recolor all cells | signals | **0.48** | 0.35 | 0.00 | 0.00 | 0.13 | 3.24 | 3.68 | 0K | 0.51 |
| grid 100×100: recolor 1% of cells | gpui | 1.73 | 0.01 | 0.60 | 0.27 | 0.84 | 3.23 | 4.97 | 12.0M | 1.80 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.33 | 0.02 | 0.39 | 0.16 | 0.76 | 3.22 | 4.54 | 10.2M | 1.42 |
| grid 100×100: recolor 1% of cells | signals | **0.05** | 0.04 | 0.00 | 0.00 | 0.01 | 3.21 | 3.25 | 7K | 0.08 |
| grid 100×100: recolor 1 cell | gpui | 1.70 | 0.00 | 0.58 | 0.27 | 0.85 | 3.26 | 4.93 | 12.0M | 1.79 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.56 | 0.00 | 0.02 | 0.01 | 0.54 | 3.23 | 3.79 | 6.9M | 0.60 |
| grid 100×100: recolor 1 cell | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 3.10 | 3.11 | 0K | 0.01 |

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.2 MB | 6.1 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.5 MB | 53.3 MB | 32.4 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.1 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
