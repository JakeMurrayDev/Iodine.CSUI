App metrics · Native AOT · .NET 10.0.15 · Apple M5 Pro (Metal) · macOS 27.2.1, 18 cores

## Cold start to the first frame (10 launches)

A new process opens a 960 × 640 window holding a table of 1,000 rows and runs until its first frame has been presented. Wall time is the parent's clock from starting the process to reading the child's line; the child's own figure counts from the start time the OS gives the process.

<!-- table: cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 1333.0 | 124.7 | 123.0 | 1333.0 |
| since process start, child's clock | 1323.5 | 119.8 | 118.1 | 1323.5 |
<!-- /table -->

## Input to present, and missed frames (60 s in a real window)

The table of 1,000 rows in a 960 × 640 window on a 120 Hz display, presenting with Fifo (vsync). A thread posts an input to the loop every 30–70 ms: a wheel scroll (40%), a click selecting a row (30%), every tenth label changed (15%: " !!!" added, or taken off again, so labels keep their length) or the counter (15%). Before it, every row is selected once, the labels changed both ways and the table scrolled to its end and back, so what is measured is the app in use, not the first time each thing happens. The counter also moves every frame, so each refresh should bring a frame. Latency runs from posting the input to the end of the present that shows it, so it includes waiting for the loop and for the display; the OS's own input queue comes before it and isn't counted.

<!-- table: latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1092 | 12.22 | 16.06 | 16.80 | 17.21 | 0 |
<!-- /table -->

<!-- table: frames -->
| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |
|---:|---:|---:|---:|---:|---:|---:|
| 7200 | 7200 | 0 | 0 | 9.64 | 0.0 KB | 0 |
<!-- /table -->

## Soak: windows opened, used and closed for 30 minutes (offscreen)

Each cycle mounts a 960 × 640 window on an offscreen GPU target with a text field, a virtual list of 10,000 items and a timer ticking every 100 ms; types 20 characters, scrolls 10 times, replaces the items, lets a second pass, draws after each step and closes the window. Samples are taken between cycles, with no window open, after a trim and a full GC. GPU bytes are the buffers and textures the renderer holds; the driver's figure is Metal's `currentAllocatedSize` for the process (macOS only).

<!-- table: soak -->
| minute | cycles | managed MB | resident MB | GPU bytes held | driver MB | UI nodes | graph nodes | reserved KB | renderers | timers |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.0 | 1 | 6.09 | 121.2 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 3.0 | 2715 | 6.07 | 128.7 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 6.0 | 5427 | 6.07 | 128.8 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 9.0 | 8141 | 6.07 | 128.8 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 12.0 | 10853 | 6.07 | 129.4 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 15.0 | 13564 | 6.07 | 129.5 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 18.0 | 16277 | 6.07 | 129.7 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 21.0 | 18990 | 6.07 | 130.1 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 24.0 | 21703 | 6.08 | 130.2 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 27.0 | 24507 | 6.08 | 134.0 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
| 29.3 | 26831 | 6.08 | 134.2 | 0 | 56.4 | 0 | 0 | 86.0 | 0 | 1 |
<!-- /table -->

From the second sample to the last (26151 cycles): managed +0.00 MB, resident +5.2 MB, driver +0.0 MB; UI nodes, graph nodes, renderers, timers and GPU bytes held back where they were. **Flat**: live counts and GPU bytes must match exactly, managed memory may move by under 2 MB, resident memory by under 64 MB and the driver's figure by under 16 MB.

