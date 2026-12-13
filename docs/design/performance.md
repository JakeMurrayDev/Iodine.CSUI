# Benchmark

**Workload.** The table from js-framework-benchmark: rows with an id and a random three-word label, select on click, and a remove button. Three further UI scenarios run on that table: a header counter, hover and scroll. Finally, a 100×100 grid of coloured cells.

**Three implementations** of the same app:
- **gpui**: idiomatic GPUI. One `TableView` entity holds the rows as plain data and renders them in a loop.
- **gpui-cached**: each row is an entity embedded with `.Cached(...)`. Selecting or updating notifies only the affected rows. The counter is its own cached view.
- **signals**.

The rounds of fixes behind these tables, with what was kept and what was rejected, are in [docs/history/optimizations.md](../history/optimizations.md).

> The tables here are from the first of two runs after all three rounds and the three changes that followed them: the handle carrying its store, the accessibility tree kept between frames, and the API fixes. The table rows read as they did before those merges (signals creates 1,000 rows in 0.99 ms and replaces them in 1.21 ms, both runs then and the first run now). The second run read 2–8% higher for both models, signals' replace highest at 1.31 ms. The handle change's gain is mostly under Native AOT, 7–11% of the update phase. Under JIT, which these tables use, it is 2–3% of the update phase, under 1% of the frame. After the first two rounds, the median for most rows was 5–15% below the run before the gaps were closed, and 1.1–1.3× the pre-text run's time (1.19× in the middle). The core round moved the table rows by up to 6% for signals (replace all 1,000 rows 1.28 → 1.23 ms, append 1.04 → 0.99 ms), within what two runs of the same code differ by for most rows. Its gains are in the section tables. Creating 1,000 rows now allocates 676 KB in its timed frame against 651 KB before: the scene's buffers grow in that frame instead of being made at full size when the window mounts, untimed. Over the window's life that is 183 KB less, mount included. Two signals rows, counter +1 and scroll 2 rows, take either 0.05–0.10 or 0.12–0.17 ms from run to run with the same code; this run caught the lower level for both. Signals leads on every scenario it led before. GPUI leads replacing all 1,000 rows (1.14 against 1.21 ms here), as it has in most runs, and clearing them.

**Method.**
- **Setup.** Rendering is headless into an offscreen texture through the same renderer, at 1280×800 @2x on an Apple M5 Pro with Metal and .NET 10.
- **One sample.** Setup is untimed: a fresh app, its starting state, and a first frame. The timed part applies one operation, draws a frame, and waits for the GPU to finish.
- **Warm-up.** Every scenario × model runs 8 times before anything is timed. Without this, tiered JIT favours whichever model runs later, because shared code is already optimized by then. A warm-up of 60 gives medians within 5% of these.
- **Timing.** 25 timed iterations follow, with models interleaved and the starting model rotated. The tables show medians.
- **Thread priority.** The thread runs at user-interactive QoS.

**CPU ms per operation** (update + render + layout + paint; lower is better; best in bold) and **managed bytes allocated** by the operation and its frame:

| scenario | gpui | gpui-cached | signals | allocated (gpui / cached / signals) |
|---|---:|---:|---:|---|
| create 1,000 rows | 1.16 | 1.40 | **0.99** | 9.9 MB / 14.6 MB / 676 KB |
| replace all 1,000 rows | **1.14** | 1.31 | 1.21 | 4.3 MB / 5.9 MB / 451 KB |
| update every 10th row | 1.03 | 0.50 | **0.31** | 3.8 MB / 2.1 MB / 7 KB |
| select row | 0.97 | 0.30 | **0.01** | 3.8 MB / 1.7 MB / 0 KB |
| swap rows | 0.97 | 0.29 | **0.16** | 3.8 MB / 1.7 MB / 8 KB |
| remove row | 0.87 | 1.07 | **0.11** | 3.8 MB / 5.0 MB / 8 KB |
| create 10,000 rows | 12.70 | 15.35 | **9.24** | 118.4 MB / 135.6 MB / 4.8 MB |
| append 1,000 rows to 1,000 | 2.10 | 1.54 | **1.05** | 14.2 MB / 8.8 MB / 522 KB |
| clear 1,000 rows | **0.03** | **0.03** | 0.11 | 16 KB / 14 KB / 0 KB |
| counter +1 (1,000 rows mounted) | 0.98 | 0.29 | **0.06** | 3.8 MB / 1.7 MB / 0 KB |
| hover next row (1,000 rows) | 1.08 | 0.31 | **0.01** | 3.5 MB / 891 KB / 0 KB |
| scroll 2 rows (1,000 rows) | 1.00 | 1.20 | **0.10** | 3.8 MB / 5.0 MB / 0 KB |
| grid 100×100: recolor all cells | 1.73 | 1.78 | **0.48** | 12.1 MB / 12.2 MB / 0 KB |
| grid 100×100: recolor 1% of cells | 1.73 | 1.33 | **0.05** | 12.0 MB / 10.2 MB / 7 KB |
| grid 100×100: recolor 1 cell | 1.70 | 0.56 | **0.00** | 12.0 MB / 6.9 MB / 0 KB |

Times are rounded to 0.01 ms: 0.01 is anything from 5 to 15 µs.

**Managed memory a window keeps**: the bytes a full, compacting collection finds live with the table mounted, less those just before. Each window is built on a thread of its own, so the signals model's per-thread arrays are counted ([Retained memory, measured again](../history/optimizations.md#retained-memory-measured-again) explains why that matters). The same reading is taken again after the window closes and, for signals, after `UI.TrimExcess()`:

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.2 MB | 6.1 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.5 MB | 53.3 MB | 32.4 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.1 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |

Shaped glyphs grew from 8 to 16 bytes, to hold a glyph's character, offsets, font and bidi level. That added about 4 MB to the signals table at 10,000 rows, and 3–4 MB to GPUI's shaped lines. In later runs GPUI's 10,000-row table kept another 9 MB, most of it from `Style`, of which GPUI keeps one per element: it grew from 276 to 464 bytes in phases 5–7. Back down to 372 bytes, it gives back 5.7–5.8 MB, which is 92 bytes for each of the table's 70,000 elements.

GPUI's grid frames allocate about 12 MB partly because GPUI keeps two scenes and alternates between them. The timed frame is the first one drawn into its second scene, so it includes that scene's one-time growth. Scene buffers grow to a power of two (see [the scene section](../history/optimizations.md#scene-from-repainting-to-restyling)), which adds about 0.7 MB for the 10,000-quad grid. Later frames allocate less.

[`bench-results/results.md`](../../bench-results/results.md) has the full breakdown: update, render, layout and paint, GPU time, total, and CPU p90. The GPU column is not used for ranking. Every model submits the same frame, and the measured GPU time comes out at one of two levels per frame regardless of model: about 1.3–1.6 ms or 2.6–3.2 ms, varying from run to run. That split comes from the GPU's clock and power state, not from the models.

**The other benchmarks** (`bench text`, `timing`, `drawing`, `layout`, `services`, `tools` and `components`, behind the tables in each section) time one operation at a time. Their warm-up runs at least a given number of calls and at least half a second. Until phase 8 it counted calls only, and a quick operation was timed before tiered compilation had optimized it: the runtime waits for 100 ms without new unoptimized code before it starts counting calls. Each section's table read 1.1–10× too slow, the cheapest frames worst: a theme switch under 1,000 rows measured 335 µs and takes 41. All of them were rerun with the fix, twice, and the two runs agree within a few percent. After the gaps were closed they were run twice again; where those two runs differ by more than 10%, a table shows both.

## What the numbers say

1. **Building UI costs about the same in time, not in garbage.** Creating 1,000 rows takes 0.99–1.40 ms in all three, 29–52% of it layout. Beyond layout, signals spends its time in *update*, constructing nodes and effects, while GPUI spends it in *render*. At 10,000 rows signals is 27–40% faster. It allocates 676 KB for 1,000 rows against 9.9–14.6 MB for GPUI.
2. **For small changes, uncached GPUI pays for the whole view.** Selecting one row re-renders and re-lays-out the entire table: about 1.0 ms and 3.8 MB of garbage per frame at 1,000 rows. Signals does the same change in about 0.01 ms with zero allocation: two effects re-run, and two quads in last frame's scene change colour. Cached GPUI takes 0.30 ms. It still re-renders the parent table view, because `Notify` dirties ancestors, and so allocates 1.7 MB: the 1,000 lightweight cached-view wrappers.
3. **GPUI's cache key includes position, and that is where caching breaks down.**
   - Removing row 5, or scrolling by 2 rows, moves every row below. Each moved row misses the cache and re-renders, and gpui-cached ends up *slower* than uncached (1.07–1.20 vs 0.87–1.00 ms) because it also pays the cache bookkeeping.
   - Real GPUI has the same key (bounds, content mask, text style). For long lists it uses `uniform_list`, which renders only the visible rows.
   - Signals doesn't have this problem (0.11 ms to remove a row, 0.08–0.10 ms to scroll, 0.15–0.17 ms in some runs). Position is an output of layout, not something anything subscribes to.
4. **Signals repaints only when a frame's structure changes.**
   - A change that only recolours (a bound background, a border colour, hover, a text colour) edits those quads or glyphs in last frame's scene. Selecting a row, hovering, or recolouring one grid cell costs about 0.01 ms, and the GPU receives only the edited quads. Cached GPUI replays primitive ranges instead, which still costs 0.56 ms for one grid cell.
   - Text changes, layout changes and scrolling still repaint. Those repaints now skip every subtree that cannot reach the visible area, so painting the 1,000-row table fell from about 0.17 to 0.06–0.08 ms when that landed.
   - [Scene: from repainting to restyling](../history/optimizations.md#scene-from-repainting-to-restyling) has the details.
5. **The real cost of the per-frame tree is allocation.** Uncached GPUI allocates 3.8 MB per table frame and about 12 MB per grid frame.
   - No GC ran during these single-frame measurements.
   - At 120 fps, though, that is about 0.5–1.4 GB/s of gen-0 churn.
   - Signals allocates nothing for changes that only restyle or repaint, nor for text changes: the counter's text is written straight into its node.
6. **Signals keeps a little over half of GPUI's memory while a window is open, and more after it closes.** For 10,000 rows it keeps 32.4 MB, about 3.2 KB per row, against 53–59 MB for GPUI; for 1,000 rows 3.5 MB against 5.2–6.1 MB.
   - Signals' rows allocate no objects, but every node is a set of fixed-size records: 132 bytes across the layout tree, the UI record, ink and click arrays, seven nodes a row. Each row also holds five 72-byte graph records, two links and three text runs.
   - The arrays grow by half, so up to a third of each can be empty. The table's 70,000 nodes sit in 102,272 slots.
   - GPUI uses the same 92-byte layout records, builds them every frame, and gives each node a private 372-byte style.
   - GPUI's arrays belong to the window, so closing it gives them back. Signals' belong to the thread and stay for the next window: 28.1 MB after closing the 10,000-row table, 1.2 MB after `UI.TrimExcess()`. [Per-row memory](../history/optimizations.md#per-row-memory-smaller-records-less-headroom-explicit-trim) has the details.
   - Earlier versions of this README reported signals keeping a tenth of GPUI's memory. That measurement left out the per-thread arrays; [Retained memory, measured again](../history/optimizations.md#retained-memory-measured-again) has the details.

## Trade-offs met while building them

**GPUI context model**
- ➕ Views are plain classes, and `Render` is ordinary code over plain fields. There are no subscriptions to get wrong: a view re-renders when it is notified.
- ➕ Each frame's tree, hitboxes and listeners are fresh, so a whole class of stale-node bugs can't happen.
- ➖ Performance depends on where you draw view boundaries and which entities you notify. Uncached is 3–4× the CPU for local changes. Making rows cheap meant turning each row into an entity and having `SelectId` notify exactly the old and new row.
- ➖ The lease rule produced a real bug during verification. A row's click listener leased the row entity and then updated the table, which reads every row, so the update threw "entity is being updated". The fix was a listener that captures the row id instead of leasing the row, which is the same discipline GPUI code follows.
- ➖ The per-frame allocation described in finding 5.

**Signals**
- ➕ Fast by default. No tuning was needed, and work is proportional to what changed.
- ➕ Zero allocation for every interaction frame, enforced by tests on the CPU and the GPU path, on .NET 10 and .NET 11 without dynamic code.
- ➖ Reactivity is implicit. `Text(_label.Value)` compiles and renders, but never updates; `Text(() => _label.Value)` and `Text(_label)` do. Every binding forces a choice between a value and a thunk. Overloads that take a `Signal<T>` make the common case hard to get wrong; an analyzer would cover the rest.
- ➖ Graph records and UI nodes are slots, not objects, so the GC cannot reclaim one that is forgotten.
  - An effect created outside any owner lives until it is disposed (Solid has the same rule).
  - A node is freed with the subtree it belongs to. A node that is created but never attached stays until its thread's store goes away.
  - The leak tests are what keep the books honest.
- ➖ The per-thread arrays outlive the window. A thread that showed 10,000 rows keeps about 27 MB after the window closes, until the app calls `UI.TrimExcess()`, and deciding when is the app's job. Rows allocate no objects, but each one still costs about 3.1 KB of records.
- ➖ Lifetimes come from the owner tree, and the ordering is subtle. Each `For` row needs its own detached owner, disposed when the row leaves. `For`/`Show` had to delay creating their effect until their segment was attached to its node.
- ➖ "Why did this update?" is a question about the dependency graph, and stack traces don't answer it.
- ➖ Frames come from two paths, a repaint and an in-place restyle, and they must agree. The tests compare every restyled scene with a fresh repaint, primitive by primitive.
