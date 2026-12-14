# Benchmark

**Workload.** The table from js-framework-benchmark: rows with an id and a random three-word label, select on click, and a remove button. Three further UI scenarios run on that table: a header counter, hover and scroll. Finally, a 100×100 grid of coloured cells.

**Method.** The [recorded run](../performance/results.md) used an Apple M5 Pro with Metal and .NET 10 on 2026-12-14. The renderer draws into a 1280×800 offscreen surface at 2×. The UI thread runs at user-interactive priority.

Each scenario warms up eight times before the timed runs. Each of the 100 samples starts with a fresh app in the required state. Timing starts just before the operation and ends when the GPU finishes the frame. For a comparison between revisions, use the [same settings and machine](../running.md) and compare the same scenario in [the JSON results](../performance/results.json). The policy tests check the tables below against the committed report.

**CPU time and allocation.** CPU time includes the update, rendering, layout and painting. Times round to the nearest 0.01 ms. The table reports allocations for one operation in a fresh window. Hovering and scrolling here allocated 56 B and 472 B respectively. The [allocation tests](tests.md) measure repeated interactions in an already warmed window.

<!-- from docs/performance/results.md#cpu -->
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
<!-- /from -->

**Slow samples.** The 99th percentile and maximum expose delays that the median hides.

<!-- from docs/performance/results.md#tails -->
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
<!-- /from -->

**Whole frame.** Selecting a row changes its colours in place. The GPU still redraws the window, so the median frame took 1.42 ms in this run.

<!-- from docs/performance/results.md#frame -->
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
<!-- /from -->

**Retained memory.** A full compacting collection measures the live heap before mounting, with the table open, after closing it and after `UI.TrimExcess()`. Each window gets a new thread so the measurement includes its [per-thread buffers](../archive/optimizations.md#retained-memory-measured-again). The figures below subtract the initial live heap.

<!-- from docs/performance/results.md#memory -->
| rows | open | closed | after trim |
|---:|---:|---:|---:|
| 1,000 | 3.6 MB | 2.9 MB | 0.2 MB |
| 10,000 | 33.2 MB | 28.6 MB | 1.2 MB |
<!-- /from -->

**The other benchmarks** (`bench text`, `timing`, `drawing`, `layout`, `services`, `tools` and `components`, behind the tables in each section) time one operation at a time. Their warm-up runs at least a given number of calls and at least half a second. Until phase 8 it counted calls only, and a quick operation was timed before tiered compilation had optimized it: the runtime waits for 100 ms without new unoptimized code before it starts counting calls. Each section's table read 1.1–10× too slow, the cheapest frames worst: a theme switch under 1,000 rows measured 335 µs and takes 41. All of them were rerun with the fix, twice, and the two runs agree within a few percent. After the gaps were closed they were run twice again; where those two runs differ by more than 10%, a table shows both.

## Trade-offs in a retained UI

- Zero allocation for the steady interaction frames the gate drives (about 60: hover, scroll, typing into a field, animation, drags, theme switches), enforced by tests on the CPU and the GPU path, on .NET 10 and .NET 11 without dynamic code. Frames that build UI, open a popup, or hand a screen reader new text do allocate; [the component costs](components-costs.md) list them.
- Reactivity is implicit. `Text(_label.Value)` compiles and renders, but never updates; `Text(() => _label.Value)` and `Text(_label)` do. Every binding forces a choice between a value and a thunk. Overloads that take a `Signal<T>` make the common case hard to get wrong; an analyzer would cover the rest.
- Graph records and UI nodes are slots, not objects, so the GC cannot reclaim one that is forgotten.
  - An effect created outside any owner lives until it is disposed (Solid has the same rule). The framework's own parts made outside an owner start late, under the first window that reads them (`LateStart`), so this holds only for an app's own effects.
  - A node is freed with the subtree it belongs to. A node that is created but never attached stays until its thread's store goes away.
  - The leak tests are what keep the books honest.
- The per-thread arrays outlive the window. A thread that showed 10,000 rows keeps about 29 MB after the window closes, until the app calls `UI.TrimExcess()`, and deciding when is the app's job. Rows allocate no objects, but each one still costs about 3.1 KB of records.
- Lifetimes come from the owner tree, and the ordering is subtle. Each `For` row needs its own detached owner, disposed when the row leaves. `For`/`Show` had to delay creating their effect until their segment was attached to its node.
- "Why did this update?" is a question about the dependency graph, and stack traces don't answer it.
- Frames come from two paths, a repaint and an in-place restyle, and they must agree. The tests compare scene primitives and verify the GPU output of 13 table steps against a second window that repaints each time.

## App metrics

The tables above time one operation in an offscreen frame. `bench app` measures what a person using an app would notice, on the same 1,000-row table: how long a new process takes to show its first frame, how long an input takes to reach the screen in a real window, how many refreshes go by without a frame, and whether memory stays flat while windows open and close for half an hour. [Running the samples](../running.md) has the command and its flags; [`app.md`](../performance/app.md) and [`app-aot.md`](../performance/app-aot.md) have each run in full, with its method. Both ran on the night of 2026-12-13 on an Apple M5 Pro with a 120 Hz display, the first with the JIT and the second published with Native AOT.

**Cold start to the first frame**, ten new processes each, with the JIT and then with Native AOT:

<!-- from docs/performance/app.md#cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 225.9 | 216.2 | 215.3 | 225.9 |
| since process start, child's clock | 211.4 | 209.8 | 208.9 | 212.2 |
<!-- /from -->

<!-- from docs/performance/app-aot.md#cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 1333.0 | 124.7 | 123.0 | 1333.0 |
| since process start, child's clock | 1323.5 | 119.8 | 118.1 | 1323.5 |
<!-- /from -->

- With Native AOT the median launch takes 125 ms to its first frame, against 216 ms with the JIT, which compiles the startup path first.
- The first launch of the newly published AOT binary took 1.33 s. The likely cause is macOS checking a new executable the first time it runs, which this bench doesn't separate out; the median launch of the same binary takes 125 ms.

**Input to present** over 60 s, an input posted every 30–70 ms, with the JIT and then with Native AOT:

<!-- from docs/performance/app.md#latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1175 | 12.36 | 16.15 | 16.90 | 17.21 | 0 |
<!-- /from -->

<!-- from docs/performance/app-aot.md#latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1092 | 12.22 | 16.06 | 16.80 | 17.21 | 0 |
<!-- /from -->

- Latency runs from posting an input to the end of the present that shows it, under vsync at 120 Hz, so it includes waiting for the loop and for the next refresh: the median input reaches the screen in about one and a half refreshes.
- No input went unshown: every one changed what the next frame drew.

**Missed frames.** The counter moves every frame, so every refresh should bring one:

<!-- from docs/performance/app.md#frames -->
| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |
|---:|---:|---:|---:|---:|---:|---:|
| 7200 | 7200 | 0 | 0 | 9.75 | 0.0 KB | 0 |
<!-- /from -->

<!-- from docs/performance/app-aot.md#frames -->
| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |
|---:|---:|---:|---:|---:|---:|---:|
| 7200 | 7200 | 0 | 0 | 9.64 | 0.0 KB | 0 |
<!-- /from -->

- Every one of the 7,200 refreshes brought a frame, with the JIT and with Native AOT; the longest gap was 9.8 ms, under 1.2 refreshes. The run before, whose labels grew to about 750 characters (below), went without a frame on 12 and 17 refreshes.
- **Nothing allocated in the window.** Over the 60 s the UI thread allocated 0.0 KB and collected nothing, with the JIT and with Native AOT: the loop, the input, the frames, taking a drawable and presenting it.
- **What the earlier 4 KB a frame was.** The run before reported 28–30 MB, about 4 KB a frame, and three gen-0 collections. Measured piece by piece, none of it was the window's path:
  - Its "every tenth label changed" appended " !!!" about 180 times, so 100 labels grew from 28 to about 750 characters. The app's own strings were 7,864 + 800·n bytes on the n-th change.
  - The framework's text stores grew by half as that text grew.
  - The line breaker's scratch grew only to the length it needed, so every longer text cost a new array as long as itself. It now grows to twice its size or more.
- **What changed in the session.**
  - The session changes the labels back and forth instead, as a person using the app would. It warms up first: every row selected, the labels changed both ways, and the table scrolled to its end and back.
  - Its own clock and thread start are no longer inside what it measures.
- **What holds it now.** `bench shell lifecycle`, which CI runs on macOS, holds a real window's frames, with input posted from another thread, to 0 bytes.
- **Text that only grows still allocates as it grows** ([limitations](../limitations.md)): a test holds a label grown to 2,005 characters under 512 bytes a character.

**Soak.** Each cycle opens a window offscreen with a text field and a virtual list of 10,000 items, types, scrolls, replaces the items, runs a timer and closes the window, for 30 minutes: 30,128 cycles with the JIT and 26,151 with Native AOT after the first sample. Between cycles, with no window open, the UI and graph nodes and the GPU bytes the renderer holds came back to 0 every time, the managed heap moved by 0.01 MB or less, Metal's figure for the process didn't move, and resident memory rose by 3.3–5.2 MB, within the 64 MB the check allows. [`app.md`](../performance/app.md#soak-windows-opened-used-and-closed-for-30-minutes-offscreen) has the samples. The nightly workflow repeats the soak for half an hour on macOS and Linux; [continuous integration](tools.md) says how.
