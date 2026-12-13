# Benchmark

**Workload.** The table from js-framework-benchmark: rows with an id and a random three-word label, select on click, and a remove button. Three further UI scenarios run on that table: a header counter, hover and scroll. Finally, a 100×100 grid of coloured cells.

**Three implementations** of the same app:
- **gpui**: idiomatic GPUI. One `TableView` entity holds the rows as plain data and renders them in a loop.
- **gpui-cached**: each row is an entity embedded with `.Cached(...)`. Selecting or updating notifies only the affected rows. The counter is its own cached view.
- **signals**.

The rounds of fixes behind these tables, with what was kept and what was rejected, are in [docs/history/optimizations.md](../history/optimizations.md).

> Every table on this page is copied from [`bench-results/results.md`](../../bench-results/results.md), the committed run, between `from` markers, and a policy test fails if a copy differs from the file. That run was taken on 2026-12-13, after the audit's reactive-core fixes, with 100 samples per row. Two runs of the same code differ by up to 8% on most rows. Counter +1 and scroll 2 rows take either 0.05–0.10 or 0.12–0.17 ms from run to run; this run caught the lower level for both. Earlier runs, and what each round of fixes changed, are in [docs/history/optimizations.md](../history/optimizations.md) and [docs/history/ab-runs.md](../history/ab-runs.md).

**Method.**
- **Setup.** Rendering is headless into an offscreen texture through the same renderer, at 1280×800 @2x on an Apple M5 Pro with Metal and .NET 10.
- **One sample.** Setup is untimed: a fresh app, its starting state, and a first frame. The timed part applies one operation, draws a frame, and waits for the GPU to finish.
- **Warm-up.** Every scenario × model runs 8 times before anything is timed. Without this, tiered JIT favours whichever model runs later, because shared code is already optimized by then. A warm-up of 60 gives medians within 5% of these.
- **Timing.** 100 timed iterations follow, with models interleaved and the starting model rotated. The tables show medians, and the slowest samples have a table of their own: the 99th percentile and the worst of the 100.
- **Thread priority.** The thread runs at user-interactive QoS.

**CPU ms per operation** (update + render + layout + paint; lower is better; best in bold) and **managed bytes allocated** by the operation and its frame:

<!-- from bench-results/results.md#cpu -->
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
<!-- /from -->

Times are rounded to 0.01 ms: 0.00 is under 5 µs, and 0.01 anything from 5 to 15 µs.

**The slowest samples.** CPU ms at the 99th percentile and the worst of the 100. A worst far above the 99th percentile is one sample: a collection, or the OS taking the core.

<!-- from bench-results/results.md#tails -->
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
<!-- /from -->

**The whole frame**, from the operation until the GPU has finished: CPU and GPU together, median and 99th percentile. Every model submits the same frame, so most of the GPU's share is the same for all three, and where it lands varies with the GPU's clock (below).

<!-- from bench-results/results.md#frame -->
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
<!-- /from -->

**Managed memory a window keeps**: the bytes a full, compacting collection finds live with the table mounted, less those just before. Each window is built on a thread of its own, so the signals model's per-thread arrays are counted ([Retained memory, measured again](../history/optimizations.md#retained-memory-measured-again) explains why that matters). The same reading is taken again after the window closes and, for signals, after `UI.TrimExcess()`:

<!-- from bench-results/results.md#memory -->
| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.4 MB | 6.4 MB | 3.6 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.9 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 61.0 MB | 55.8 MB | 33.0 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.6 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |
<!-- /from -->

Shaped glyphs grew from 8 to 16 bytes, to hold a glyph's character, offsets, font and bidi level. That added about 4 MB to the signals table at 10,000 rows, and 3–4 MB to GPUI's shaped lines. In later runs GPUI's 10,000-row table kept another 9 MB, most of it from `Style`, of which GPUI keeps one per element: it grew from 276 to 464 bytes in phases 5–7. Back down to 372 bytes, it gives back 5.7–5.8 MB, which is 92 bytes for each of the table's 70,000 elements.

GPUI's grid frames allocate about 12 MB partly because GPUI keeps two scenes and alternates between them. The timed frame is the first one drawn into its second scene, so it includes that scene's one-time growth. Scene buffers grow to a power of two (see [the scene section](../history/optimizations.md#scene-from-repainting-to-restyling)), which adds about 0.7 MB for the 10,000-quad grid. Later frames allocate less.

[`bench-results/results.md`](../../bench-results/results.md) has the full breakdown: update, render, layout and paint, GPU time, total, and CPU p90, p99 and worst; [`results.json`](../../bench-results/results.json) has the same as data. The GPU column is not used for ranking. Every model submits the same frame, and the measured GPU time comes out at one of two levels per frame regardless of model: about 1.3–1.6 ms or 2.6–3.2 ms, varying from run to run. That split comes from the GPU's clock and power state, not from the models.

**The other benchmarks** (`bench text`, `timing`, `drawing`, `layout`, `services`, `tools` and `components`, behind the tables in each section) time one operation at a time. Their warm-up runs at least a given number of calls and at least half a second. Until phase 8 it counted calls only, and a quick operation was timed before tiered compilation had optimized it: the runtime waits for 100 ms without new unoptimized code before it starts counting calls. Each section's table read 1.1–10× too slow, the cheapest frames worst: a theme switch under 1,000 rows measured 335 µs and takes 41. All of them were rerun with the fix, twice, and the two runs agree within a few percent. After the gaps were closed they were run twice again; where those two runs differ by more than 10%, a table shows both.

## What the numbers say

1. **Building UI costs about the same in time, not in garbage.** Creating 1,000 rows takes 1.01–1.32 ms in all three, 29–50% of it layout. Beyond layout, signals spends its time in *update*, constructing nodes and effects, while GPUI spends it in *render*. At 10,000 rows signals is 28–39% faster. It allocates 684 KB for 1,000 rows against 10.4–15.4 MB for GPUI.
2. **For small changes, uncached GPUI pays for the whole view.** Selecting one row re-renders and re-lays-out the entire table: about 1.0 ms and 3.9 MB of garbage per frame at 1,000 rows. Signals does the same change in under 0.01 ms of CPU with zero allocation: two effects re-run, and two quads in last frame's scene change colour. Cached GPUI takes 0.27 ms. It still re-renders the parent table view, because `Notify` dirties ancestors, and so allocates 1.8 MB: the 1,000 lightweight cached-view wrappers.
3. **GPUI's cache key includes position, and that is where caching breaks down.**
   - Removing row 5, or scrolling by 2 rows, moves every row below. Each moved row misses the cache and re-renders, and gpui-cached ends up *slower* than uncached (1.13–1.16 vs 0.96–1.00 ms) because it also pays the cache bookkeeping.
   - Real GPUI has the same key (bounds, content mask, text style). For long lists it uses `uniform_list`, which renders only the visible rows.
   - Signals doesn't have this problem (0.08 ms to remove a row, 0.06 ms to scroll, 0.12–0.17 ms in some runs). Position is an output of layout, not something anything subscribes to.
4. **Signals repaints only when a frame's structure changes.**
   - A change that only recolours (a bound background, a border colour, hover, a text colour) edits those quads or glyphs in last frame's scene. Selecting a row, hovering, or recolouring one grid cell costs under 0.01 ms of CPU, and the GPU receives only the edited quads. Cached GPUI replays primitive ranges instead, which still costs 0.56 ms for one grid cell.
   - Text changes, layout changes and scrolling still repaint. Those repaints now skip every subtree that cannot reach the visible area, so painting the 1,000-row table fell from about 0.17 to 0.06–0.08 ms when that landed.
   - [Scene: from repainting to restyling](../history/optimizations.md#scene-from-repainting-to-restyling) has the details.
5. **The real cost of the per-frame tree is allocation.** Uncached GPUI allocates 3.9 MB per table frame and about 12.4 MB per grid frame.
   - No GC ran during these single-frame measurements.
   - At 120 fps, though, that is about 0.5–1.5 GB/s of gen-0 churn.
   - Signals allocates nothing for changes that only restyle or repaint, nor for text changes: the counter's text is written straight into its node.
6. **Signals keeps a little over half of GPUI's memory while a window is open, and more after it closes.** For 10,000 rows it keeps 33.0 MB, about 3.3 KB per row, against 56–61 MB for GPUI; for 1,000 rows 3.6 MB against 5.4–6.4 MB.
   - Signals' rows allocate no objects, but every node is a set of fixed-size records: 132 bytes across the layout tree, the UI record, ink and click arrays, seven nodes a row. Each row also holds five 72-byte graph records, two links and three text runs.
   - The arrays grow by half, so up to a third of each can be empty. The table's 70,000 nodes sit in 102,272 slots.
   - GPUI uses the same 92-byte layout records, builds them every frame, and gives each node a private 372-byte style.
   - GPUI's arrays belong to the window, so closing it gives them back. Signals' belong to the thread and stay for the next window: 28.6 MB after closing the 10,000-row table, 1.2 MB after `UI.TrimExcess()`. That 1.2 MB is mostly the runtime's: the buffer `ArrayPool.Shared` lent layout for a list of 10,000 children, which the pool keeps. [Per-row memory](../history/optimizations.md#per-row-memory-smaller-records-less-headroom-explicit-trim) has the details.
   - Earlier versions of this README reported signals keeping a tenth of GPUI's memory. That measurement left out the per-thread arrays; [Retained memory, measured again](../history/optimizations.md#retained-memory-measured-again) has the details.
7. **A frame still takes the GPU's time.** Selecting a row costs signals under 0.01 ms of CPU, but the frame, until the GPU has finished, takes 3.10 ms against 3.41–4.12 ms for GPUI. The GPU redraws the whole 1280×800 @2x window for every model, about 3 ms on this machine, and that is the floor. The CPU saving matters for what else the thread can do in a frame, for battery, and for slower machines; it does not make a frame on this one 100 times faster.

## Trade-offs met while building them

**GPUI context model**
- ➕ Views are plain classes, and `Render` is ordinary code over plain fields. There are no subscriptions to get wrong: a view re-renders when it is notified.
- ➕ Each frame's tree, hitboxes and listeners are fresh, so a whole class of stale-node bugs can't happen.
- ➖ Performance depends on where you draw view boundaries and which entities you notify. Uncached is 3–4× the CPU for local changes. Making rows cheap meant turning each row into an entity and having `SelectId` notify exactly the old and new row.
- ➖ The lease rule produced a real bug during verification. A row's click listener leased the row entity and then updated the table, which reads every row, so the update threw "entity is being updated". The fix was a listener that captures the row id instead of leasing the row, which is the same discipline GPUI code follows.
- ➖ The per-frame allocation described in finding 5.

**Signals**
- ➕ Fast by default. No tuning was needed, and work is proportional to what changed.
- ➕ Zero allocation for the steady interaction frames the gate drives (about 60: hover, scroll, typing into a field, animation, drags, theme switches), enforced by tests on the CPU and the GPU path, on .NET 10 and .NET 11 without dynamic code. Frames that build UI, open a popup, or hand a screen reader new text do allocate; [the component costs](components-costs.md) list them.
- ➖ Reactivity is implicit. `Text(_label.Value)` compiles and renders, but never updates; `Text(() => _label.Value)` and `Text(_label)` do. Every binding forces a choice between a value and a thunk. Overloads that take a `Signal<T>` make the common case hard to get wrong; an analyzer would cover the rest.
- ➖ Graph records and UI nodes are slots, not objects, so the GC cannot reclaim one that is forgotten.
  - An effect created outside any owner lives until it is disposed (Solid has the same rule). The framework's own parts made outside an owner start late, under the first window that reads them (`LateStart`), so this holds only for an app's own effects.
  - A node is freed with the subtree it belongs to. A node that is created but never attached stays until its thread's store goes away.
  - The leak tests are what keep the books honest.
- ➖ The per-thread arrays outlive the window. A thread that showed 10,000 rows keeps about 29 MB after the window closes, until the app calls `UI.TrimExcess()`, and deciding when is the app's job. Rows allocate no objects, but each one still costs about 3.1 KB of records.
- ➖ Lifetimes come from the owner tree, and the ordering is subtle. Each `For` row needs its own detached owner, disposed when the row leaves. `For`/`Show` had to delay creating their effect until their segment was attached to its node.
- ➖ "Why did this update?" is a question about the dependency graph, and stack traces don't answer it.
- ➖ Frames come from two paths, a repaint and an in-place restyle, and they must agree. The tests compare every restyled scene with a fresh repaint, primitive by primitive.

## App metrics

The tables above time one operation in an offscreen frame. `bench app` measures what a person using an app would notice, on the same 1,000-row table: how long a new process takes to show its first frame, how long an input takes to reach the screen in a real window, how many refreshes go by without a frame, and whether memory stays flat while windows open and close for half an hour. [Running the samples](../running.md) has the command and its flags; [`app.md`](../../bench-results/app.md) and [`app-aot.md`](../../bench-results/app-aot.md) have each run in full, with its method. Both ran on the night of 2026-12-13 on an Apple M5 Pro with a 120 Hz display, the first with the JIT and the second published with Native AOT.

**Cold start to the first frame**, ten new processes each, with the JIT and then with Native AOT:

<!-- from bench-results/app.md#cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 225.9 | 216.2 | 215.3 | 225.9 |
| since process start, child's clock | 211.4 | 209.8 | 208.9 | 212.2 |
<!-- /from -->

<!-- from bench-results/app-aot.md#cold -->
| measure | first launch ms | median ms | min ms | max ms |
|---|---:|---:|---:|---:|
| wall time, parent's clock | 1333.0 | 124.7 | 123.0 | 1333.0 |
| since process start, child's clock | 1323.5 | 119.8 | 118.1 | 1323.5 |
<!-- /from -->

- With Native AOT the median launch takes 125 ms to its first frame, against 216 ms with the JIT, which compiles the startup path first.
- The first launch of the newly published AOT binary took 1.33 s. The likely cause is macOS checking a new executable the first time it runs, which this bench doesn't separate out; the median launch of the same binary takes 125 ms.

**Input to present** over 60 s, an input posted every 30–70 ms, with the JIT and then with Native AOT:

<!-- from bench-results/app.md#latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1175 | 12.36 | 16.15 | 16.90 | 17.21 | 0 |
<!-- /from -->

<!-- from bench-results/app-aot.md#latency -->
| inputs | p50 ms | p95 ms | p99 ms | max ms | inputs that changed nothing |
|---:|---:|---:|---:|---:|---:|
| 1092 | 12.22 | 16.06 | 16.80 | 17.21 | 0 |
<!-- /from -->

- Latency runs from posting an input to the end of the present that shows it, under vsync at 120 Hz, so it includes waiting for the loop and for the next refresh: the median input reaches the screen in about one and a half refreshes.
- No input went unshown: every one changed what the next frame drew.

**Missed frames.** The counter moves every frame, so every refresh should bring one:

<!-- from bench-results/app.md#frames -->
| frames presented | refreshes in the session | late presents (gap over 1.5 refreshes) | refreshes missed | longest gap ms | allocated on the UI thread | gen-0 GCs |
|---:|---:|---:|---:|---:|---:|---:|
| 7200 | 7200 | 0 | 0 | 9.75 | 0.0 KB | 0 |
<!-- /from -->

<!-- from bench-results/app-aot.md#frames -->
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

**Soak.** Each cycle opens a window offscreen with a text field and a virtual list of 10,000 items, types, scrolls, replaces the items, runs a timer and closes the window, for 30 minutes: 30,128 cycles with the JIT and 26,151 with Native AOT after the first sample. Between cycles, with no window open, the UI and graph nodes and the GPU bytes the renderer holds came back to 0 every time, the managed heap moved by 0.01 MB or less, Metal's figure for the process didn't move, and resident memory rose by 3.3–5.2 MB, within the 64 MB the check allows. [`app.md`](../../bench-results/app.md#soak-windows-opened-used-and-closed-for-30-minutes-offscreen) has the samples. The nightly workflow repeats the soak for half an hour on macOS and Linux; [continuous integration](tools.md) says how.
