Median of 25 interleaved runs after a global warm-up of 8 runs per scenario and model · Apple M5 Pro · 1280x800@2x · .NET 10.0.9

Times in ms. **cpu** = state update + render + layout + paint (best per scenario in bold). **gpu** = encode + submit + wait for the GPU to finish; every model draws a pixel-identical frame, so differences in that column are GPU clock/power-state noise, not model cost. **alloc** = managed bytes allocated by the update and the frame.

| scenario | model | cpu | update | render | layout | paint | gpu | total | alloc | cpu p90 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| create 1,000 rows | gpui | 1.17 | 0.04 | 0.39 | 0.50 | 0.24 | 1.61 | 2.85 | 9.8M | 1.27 |
| create 1,000 rows | gpui-cached | 1.41 | 0.08 | 0.49 | 0.48 | 0.37 | 1.66 | 3.26 | 14.4M | 1.54 |
| create 1,000 rows | signals | **0.97** | 0.42 | 0.00 | 0.50 | 0.05 | 1.62 | 2.73 | 651K | 1.05 |
| replace all 1,000 rows | gpui | **1.16** | 0.04 | 0.34 | 0.51 | 0.27 | 3.15 | 4.31 | 4.2M | 1.25 |
| replace all 1,000 rows | gpui-cached | 1.45 | 0.08 | 0.42 | 0.55 | 0.39 | 3.15 | 4.55 | 5.8M | 1.59 |
| replace all 1,000 rows | signals | 1.28 | 0.65 | 0.00 | 0.57 | 0.05 | 3.16 | 4.41 | 514K | 1.39 |
| update every 10th row | gpui | 1.04 | 0.01 | 0.34 | 0.42 | 0.27 | 3.17 | 4.09 | 3.8M | 1.14 |
| update every 10th row | gpui-cached | 0.47 | 0.02 | 0.13 | 0.14 | 0.19 | 3.16 | 3.58 | 2.0M | 0.52 |
| update every 10th row | signals | **0.28** | 0.06 | 0.00 | 0.18 | 0.05 | 3.14 | 3.38 | 7K | 0.35 |
| select row | gpui | 1.01 | 0.00 | 0.35 | 0.38 | 0.27 | 3.16 | 4.12 | 3.7M | 1.10 |
| select row | gpui-cached | 0.28 | 0.00 | 0.09 | 0.03 | 0.15 | 3.14 | 3.42 | 1.6M | 0.31 |
| select row | signals | **0.01** | 0.00 | 0.00 | 0.00 | 0.00 | 3.11 | 3.12 | 0K | 0.01 |
| swap rows | gpui | 0.98 | 0.00 | 0.34 | 0.37 | 0.27 | 3.15 | 4.10 | 3.7M | 1.03 |
| swap rows | gpui-cached | 0.29 | 0.00 | 0.09 | 0.04 | 0.16 | 3.16 | 3.43 | 1.6M | 0.31 |
| swap rows | signals | **0.16** | 0.07 | 0.00 | 0.03 | 0.05 | 3.14 | 3.29 | 8K | 0.19 |
| remove row | gpui | 1.00 | 0.00 | 0.35 | 0.37 | 0.27 | 3.14 | 4.10 | 3.7M | 1.12 |
| remove row | gpui-cached | 1.28 | 0.01 | 0.43 | 0.43 | 0.41 | 3.16 | 4.42 | 4.9M | 1.41 |
| remove row | signals | **0.10** | 0.02 | 0.00 | 0.03 | 0.05 | 3.12 | 3.23 | 8K | 0.12 |
| create 10,000 rows | gpui | 12.93 | 0.35 | 5.01 | 5.24 | 2.24 | 3.24 | 15.96 | 118.2M | 14.06 |
| create 10,000 rows | gpui-cached | 16.52 | 0.71 | 6.69 | 4.78 | 4.33 | 3.26 | 19.76 | 135.4M | 16.99 |
| create 10,000 rows | signals | **9.21** | 4.13 | 0.00 | 4.93 | 0.14 | 3.21 | 12.38 | 5.1M | 9.54 |
| append 1,000 rows to 1,000 | gpui | 2.08 | 0.04 | 0.70 | 0.90 | 0.46 | 1.66 | 3.91 | 14.1M | 2.33 |
| append 1,000 rows to 1,000 | gpui-cached | 1.67 | 0.11 | 0.49 | 0.55 | 0.53 | 1.66 | 3.43 | 8.7M | 2.49 |
| append 1,000 rows to 1,000 | signals | **1.04** | 0.44 | 0.00 | 0.54 | 0.05 | 1.64 | 2.69 | 585K | 1.09 |
| clear 1,000 rows | gpui | **0.02** | 0.00 | 0.00 | 0.00 | 0.01 | 1.58 | 1.60 | 16K | 0.03 |
| clear 1,000 rows | gpui-cached | 0.03 | 0.01 | 0.01 | 0.00 | 0.01 | 1.61 | 1.65 | 14K | 0.04 |
| clear 1,000 rows | signals | 0.11 | 0.10 | 0.00 | 0.00 | 0.01 | 1.59 | 1.73 | 0K | 0.13 |
| counter +1 (1,000 rows mounted) | gpui | 0.99 | 0.00 | 0.34 | 0.37 | 0.27 | 3.15 | 4.08 | 3.7M | 1.16 |
| counter +1 (1,000 rows mounted) | gpui-cached | 0.29 | 0.00 | 0.09 | 0.04 | 0.16 | 3.15 | 3.43 | 1.6M | 0.32 |
| counter +1 (1,000 rows mounted) | signals | **0.12** | 0.00 | 0.00 | 0.00 | 0.11 | 3.15 | 3.24 | 0K | 0.16 |
| hover next row (1,000 rows) | gpui | 1.08 | 0.02 | 0.37 | 0.39 | 0.28 | 3.16 | 4.17 | 3.5M | 1.23 |
| hover next row (1,000 rows) | gpui-cached | 0.29 | 0.02 | 0.10 | 0.04 | 0.13 | 3.17 | 3.41 | 881K | 0.32 |
| hover next row (1,000 rows) | signals | **0.01** | 0.01 | 0.00 | 0.00 | 0.00 | 3.11 | 3.07 | 0K | 0.02 |
| scroll 2 rows (1,000 rows) | gpui | 0.99 | 0.01 | 0.34 | 0.36 | 0.27 | 3.15 | 4.13 | 3.7M | 1.07 |
| scroll 2 rows (1,000 rows) | gpui-cached | 1.29 | 0.01 | 0.44 | 0.42 | 0.41 | 3.15 | 4.37 | 4.9M | 1.37 |
| scroll 2 rows (1,000 rows) | signals | **0.15** | 0.01 | 0.00 | 0.00 | 0.14 | 3.15 | 3.25 | 0K | 0.18 |
| grid 100×100: recolor all cells | gpui | 1.78 | 0.03 | 0.56 | 0.27 | 0.90 | 3.26 | 5.02 | 11.9M | 1.88 |
| grid 100×100: recolor all cells | gpui-cached | 1.78 | 0.05 | 0.58 | 0.25 | 0.90 | 3.26 | 5.04 | 12.1M | 1.86 |
| grid 100×100: recolor all cells | signals | **0.49** | 0.36 | 0.00 | 0.00 | 0.13 | 3.21 | 3.69 | 0K | 0.51 |
| grid 100×100: recolor 1% of cells | gpui | 1.64 | 0.01 | 0.54 | 0.25 | 0.84 | 1.77 | 3.50 | 11.9M | 1.77 |
| grid 100×100: recolor 1% of cells | gpui-cached | 1.26 | 0.02 | 0.35 | 0.15 | 0.73 | 3.23 | 4.48 | 10.1M | 1.35 |
| grid 100×100: recolor 1% of cells | signals | **0.05** | 0.04 | 0.00 | 0.00 | 0.01 | 1.78 | 1.90 | 7K | 0.07 |
| grid 100×100: recolor 1 cell | gpui | 1.59 | 0.00 | 0.52 | 0.25 | 0.81 | 1.71 | 3.31 | 11.9M | 1.70 |
| grid 100×100: recolor 1 cell | gpui-cached | 0.51 | 0.00 | 0.02 | 0.01 | 0.49 | 1.69 | 2.24 | 6.7M | 0.54 |
| grid 100×100: recolor 1 cell | signals | **0.00** | 0.00 | 0.00 | 0.00 | 0.00 | 1.57 | 1.58 | 0K | 0.01 |

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.4 MB | 6.3 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.7 MB | 53.5 MB | 32.1 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 27.4 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
