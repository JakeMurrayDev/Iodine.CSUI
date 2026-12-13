App metrics · JIT · .NET 10.0.9 · Apple M5 Pro (Metal) · macOS 27.2.1, 18 cores

## Cold start to the first frame (10 launches)

A new process opens a 960 × 640 window holding a table of 1,000 rows and runs until its first frame has been presented. Wall time is the parent's clock from starting the process to reading the child's line; the child's own figure counts from the start time the OS gives the process.

<!-- table: cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 275.6 | 253.1 | 245.3 | 275.6 |
| since process start, child's clock | 261.1 | 246.3 | 238.7 | 261.1 |
<!-- /table -->

## Input to present, and missed frames (60 s in a real window)

The table of 1,000 rows in a 960 × 640 window on a 120 Hz display, presenting with Fifo (vsync). A thread posts an input to the loop every 30–70 ms: a wheel scroll (40%), a click selecting a row (30%), every tenth label changed (15%) or the counter (15%). The counter also moves every frame, so each refresh should bring a frame. Latency runs from posting the input to the end of the present that shows it, so it includes waiting for the loop and for the display; the OS's own input queue comes before it and isn't counted.

<!-- table: latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1189 | 12.47 | 16.50 | 18.06 | 20.76 | 0 |
<!-- /table -->

<!-- table: frames -->
| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |
|---:|---:|---:|---:|---:|---:|---:|
| 7177 | 7200 | 12 | 12 | 13.75 | 29807.4 KB | 3 |
<!-- /table -->

## Soak: windows opened, used and closed for 30 minutes (offscreen)

Each cycle mounts a 960 × 640 window on an offscreen GPU target with a text field, a virtual list of 10,000 items and a timer ticking every 100 ms; types 20 characters, scrolls 10 times, replaces the items, lets a second pass, draws after each step and closes the window. Samples are taken between cycles, with no window open, after a trim and a full GC. GPU bytes are the buffers and textures the renderer holds; the driver's figure is Metal's `currentAllocatedSize` for the process (macOS only).

<!-- table: soak -->
| minute | cycles | managed MB | resident MB | GPU bytes held | driver MB | UI nodes | graph nodes | reserved KB | renderers | timers |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.0 | 1 | 11.06 | 186.5 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 3.0 | 3470 | 11.06 | 189.3 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 6.0 | 6902 | 11.06 | 189.4 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 9.0 | 10177 | 11.06 | 189.4 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 12.0 | 13288 | 11.06 | 190.2 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 15.0 | 16412 | 11.06 | 190.2 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 18.0 | 19550 | 11.06 | 190.2 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 21.0 | 22943 | 11.07 | 119.1 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 24.0 | 26050 | 11.07 | 125.8 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 27.0 | 29313 | 11.07 | 127.9 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
| 29.3 | 31652 | 11.07 | 128.0 | 0 | 65.9 | 0 | 0 | 86.0 | 0 | 1 |
<!-- /table -->

From the second sample to the last (30793 cycles): managed +0.01 MB, resident -61.6 MB, driver +0.0 MB; UI nodes, graph nodes, renderers, timers and GPU bytes held back where they were. **Flat**: live counts and GPU bytes must match exactly, managed memory may move by under 2 MB, resident memory by under 64 MB and the driver's figure by under 16 MB.

