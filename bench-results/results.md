Median of 25 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.23 | 0.04 | 0.41 | 0.54 | 0.24 | 2.66 | 3.83 | 9.9M | 1.34 |
| create 1,000 rows | gpui-cached | 1.55 | 0.08 | 0.53 | 0.47 | 0.45 | 1.49 | 3.37 | 14.6M | 1.73 |
| create 1,000 rows | signals | **1.01** | 0.42 | 0.00 | 0.53 | 0.05 | 1.40 | 2.45 | 676K | 1.10 |
| replace all 1,000 rows | gpui | 1.29 | 0.05 | 0.34 | 0.62 | 0.27 | 2.70 | 4.06 | 4.3M | 1.47 |
| replace all 1,000 rows | gpui-cached | 1.52 | 0.09 | 0.42 | 0.52 | 0.49 | 2.70 | 4.32 | 5.9M | 1.65 |
| replace all 1,000 rows | signals | **1.27** | 0.64 | 0.00 | 0.58 | 0.06 | 2.69 | 3.94 | 451K | 1.46 |
| update every 10th row | gpui | 1.15 | 0.02 | 0.36 | 0.50 | 0.26 | 2.72 | 3.85 | 3.8M | 1.26 |
| update every 10th row | gpui-cached | 0.51 | 0.03 | 0.13 | 0.14 | 0.21 | 2.69 | 3.21 | 2.1M | 0.63 |
| update every 10th row | signals | **0.33** | 0.07 | 0.00 | 0.20 | 0.06 | 2.69 | 3.02 | 7K | 0.39 |
| select row | gpui | 0.95 | 0.01 | 0.32 | 0.38 | 0.24 | 1.43 | 2.50 | 3.8M | 1.05 |
| select row | gpui-cached | 0.29 | 0.01 | 0.09 | 0.04 | 0.16 | 1.43 | 1.76 | 1.7M | 0.33 |
| select row | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 1.39 | 1.41 | 0K | 0.01 |
| swap rows | gpui | 1.02 | 0.01 | 0.35 | 0.41 | 0.26 | 2.69 | 3.81 | 3.8M | 1.16 |
| swap rows | gpui-cached | 0.29 | 0.01 | 0.09 | 0.04 | 0.16 | 2.68 | 2.99 | 1.7M | 0.33 |
| swap rows | signals | **0.16** | 0.08 | 0.00 | 0.03 | 0.05 | 2.65 | 2.81 | 8K | 0.19 |
| remove row | gpui | 1.04 | 0.01 | 0.35 | 0.42 | 0.26 | 2.71 | 3.81 | 3.8M | 1.15 |
| remove row | gpui-cached | 1.35 | 0.01 | 0.43 | 0.41 | 0.50 | 2.70 | 4.09 | 5.0M | 1.50 |
| remove row | signals | **0.13** | 0.03 | 0.00 | 0.04 | 0.06 | 2.72 | 2.84 | 8K | 0.15 |
| create 10,000 rows | gpui | 14.16 | 0.38 | 5.73 | 5.96 | 2.30 | 2.76 | 16.93 | 118.4M | 16.52 |
| create 10,000 rows | gpui-cached | 16.96 | 0.75 | 6.48 | 4.62 | 5.08 | 2.76 | 19.72 | 135.6M | 18.67 |
| create 10,000 rows | signals | **9.52** | 4.16 | 0.00 | 5.27 | 0.16 | 2.74 | 12.26 | 4.8M | 9.88 |
| append 1,000 rows to 1,000 | gpui | 2.22 | 0.05 | 0.74 | 0.99 | 0.46 | 2.75 | 4.99 | 14.2M | 2.62 |
| append 1,000 rows to 1,000 | gpui-cached | 1.78 | 0.12 | 0.51 | 0.54 | 0.61 | 2.74 | 4.51 | 8.8M | 2.42 |
| append 1,000 rows to 1,000 | signals | **1.12** | 0.46 | 0.00 | 0.60 | 0.06 | 2.73 | 3.86 | 522K | 1.24 |
| clear 1,000 rows | gpui | **0.03** | 0.01 | 0.01 | 0.01 | 0.01 | 1.39 | 1.43 | 16K | 0.05 |
| clear 1,000 rows | gpui-cached | 0.04 | 0.01 | 0.01 | 0.01 | 0.01 | 1.39 | 1.44 | 14K | 0.05 |
| clear 1,000 rows | signals | 0.12 | 0.10 | 0.00 | 0.01 | 0.01 | 1.40 | 1.52 | 0K | 0.13 |
| counter +1 (1,000 rows mounted) | gpui | 0.86 | 0.00 | 0.30 | 0.32 | 0.22 | 1.34 | 2.21 | 3.8M | 1.08 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.25 | 0.00 | 0.08 | 0.03 | 0.14 | 1.35 | 1.63 | 1.7M | 0.29 |
| counter +1 (1,000 rows mounted) | signals | **0.07** | 0.00 | 0.00 | 0.00 | 0.05 | 1.35 | 1.44 | 0K | 0.15 |
| hover next row (1,000 rows) | gpui | 1.03 | 0.01 | 0.36 | 0.40 | 0.25 | 2.68 | 3.67 | 3.5M | 1.19 |
| hover next row (1,000 rows) | gpui-cached | 0.28 | 0.02 | 0.10 | 0.04 | 0.13 | 2.68 | 2.95 | 891K | 0.40 |
| hover next row (1,000 rows) | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 2.63 | 2.62 | 0K | 0.02 |
| scroll 2 rows (1,000 rows) | gpui | 0.96 | 0.01 | 0.34 | 0.36 | 0.25 | 2.67 | 3.67 | 3.8M | 1.16 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.29 | 0.02 | 0.43 | 0.35 | 0.48 | 2.69 | 3.96 | 5.0M | 1.38 |
| scroll 2 rows (1,000 rows) | signals | **0.08** | 0.01 | 0.00 | 0.00 | 0.07 | 2.66 | 2.76 | 0K | 0.18 |
| grid 100×100: recolor all cells | gpui | 1.79 | 0.04 | 0.58 | 0.27 | 0.88 | 2.83 | 4.66 | 12.1M | 1.93 |
| grid 100×100: recolor all cells | gpui-cached | 1.85 | 0.07 | 0.58 | 0.24 | 0.97 | 2.85 | 4.84 | 12.2M | 1.94 |
| grid 100×100: recolor all cells | signals | **0.46** | 0.34 | 0.00 | 0.00 | 0.12 | 2.79 | 3.27 | 0K | 0.47 |
| grid 100×100: recolor 1% of cells | gpui | 1.72 | 0.02 | 0.58 | 0.26 | 0.85 | 2.82 | 4.53 | 12.0M | 1.84 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.30 | 0.02 | 0.37 | 0.15 | 0.75 | 2.81 | 4.16 | 10.2M | 1.41 |
| grid 100×100: recolor 1% of cells | signals | **0.06** | 0.05 | 0.00 | 0.00 | 0.01 | 2.77 | 2.82 | 7K | 0.08 |
| grid 100×100: recolor 1 cell | gpui | 1.68 | 0.01 | 0.57 | 0.26 | 0.84 | 2.80 | 4.48 | 12.0M | 1.81 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.57 | 0.01 | 0.02 | 0.01 | 0.53 | 2.79 | 3.38 | 6.9M | 0.61 |
| grid 100×100: recolor 1 cell | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 2.65 | 2.70 | 0K | 0.01 |

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.2 MB | 6.1 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.5 MB | 53.3 MB | 32.4 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.1 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
