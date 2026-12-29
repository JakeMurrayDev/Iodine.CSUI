# Optimization history

These are historical experiments. The GPUI comparisons describe the retired prototype. See [the current benchmark](../design/performance.md) for CSUI measurements.

## Rounds of fixes after phase 8

> **Rerun on a quiet machine at the end of phase 8, then fixed in two rounds.** The quiet rerun found the table benchmark 1.4–1.7× slower, for every model, than the run before the text system. An earlier version of this note blamed another process loading the machine. That was wrong: three quiet runs, one with a warm-up of 60 passes instead of 8, agreed within 5%. Measured since, the time had three causes:
> - **Flex layout.** In an A/B run on a table tree and a grid tree, the phase-6 layout code (wrapping, aspect ratios, grids) took 1.3–1.7× as long as the code before it, for identical boxes. It read each item's style a second time to share out free space, and measured each line again to find its length. It also ran its line machinery for boxes with no children: every grid cell and many of a row's leaves. Now it keeps each item's grow and shrink factors with the item and totals a single line as it collects it. A childless box is laid out directly, and item records come from a stack the tree keeps instead of the shared pool. On the same trees it now takes 0.98–1.09× the old code's time.
> - **Text measuring.** Each label passes through itemizing (a font and a script per character), a bidi check and a font lookup. Printable ASCII that the primary font covers now skips the first two after one scan, and the last font asked for is remembered. Together with the layout fix, signals' layout when creating 1,000 rows went from 0.80 to 0.56 ms; it was 0.39 ms before text.
> - **`Style`'s size, in GPUI only.** GPUI copies a private style for every element every frame, and `Style` grew from 276 to 464 bytes in phases 5–7. An experiment that grew it by another 188 bytes slowed GPUI's table render by 0.07–0.09 ms and its grid render by 0.2 ms. That is all of GPUI's slower grid render and about half of its slower table render. Signals, which shares interned styles, didn't move. Moving the 100-byte gradient into an interned table, as grid tracks are, would win some of it back. But such a table never shrinks, and an animated gradient would add an entry every frame, so the gradient stays inline.
>
> After that fix the table benchmark took 1.1–1.4× the pre-text run's time, against 1.4–1.7× before. Three gaps were left: GPUI's render, the cost of text itself in layout, and painting glyphs, which grew from 8 to 16 bytes.
>
> **Then the gaps.** Several fixes were built for each gap and timed under the JIT and under Native AOT. The fix that allocated least was kept, then the fastest. All the kept ones allocate nothing a frame.
> - **GPUI's render: a smaller `Style`, 464 bytes down to 372.**
>   - *Kept: optional properties in their own bits.* Text colour, font size, hover background, shadow and the rest each take their own bits, with zero meaning unset, instead of a `Nullable<T>` whose flag and padding cost 40 bytes in all.
>   - *Kept: gradient stops at 8 bits a channel.* A gradient fell from 100 to 48 bytes. A colour made with `Rgba.Hex` comes back exactly, any other to the nearest 1/255. Of the pages the benches draw, the only pixels that changed are on the layout page's gradient cards, whose colours come from `Rgba.Hsl`, and none by more than 1/255.
>   - *Rejected: the gradient in an interned table, as grid tracks are.* It made `Style` 328 bytes, but a moving gradient allocated 612 bytes a frame, held 31 MB after 100,000 frames, and ran 6× slower.
>   - *Rejected: every colour in a style at 8 bits.* Smaller still, but a style would hand back a different colour from the one set.
>   - Building and copying 7,000 styles, as GPUI does for each table frame, went from 3.36 to 2.74 MB and from about 300 to 255 µs. GPUI's frames allocate up to 12% less, 7–11% for most.
> - **Text in layout.**
>   - *Kept: plain text in one pass.* ASCII letters, digits, spaces and `. , : ;` are shaped without itemizing, the bidi check or the line breaker. Every shaping row is 15–18% faster.
>   - *Kept: a font known to cover ASCII.* One that has every printable ASCII character no longer has each character checked. A table label shapes about 8% faster again, 15% under AOT.
>   - *Kept: inherited text styles skip styles that set no text property*, as most boxes' styles do, and are about 2× faster for them. A style that sets only a colour copies the parent's and changes it, the fastest of three ways tried under AOT.
>   - *Rejected: a cheaper hash for the word cache.* It was no faster within noise, and it gives up the resistance to hash flooding of .NET's own string hash.
>   - Shaping a table label went from 0.097 to 0.070 µs (0.128 to 0.087 µs under AOT), and the cached 100-word paragraph from 3.1 to 2.6 µs.
> - **Painting glyphs.**
>   - *Kept: a line's glyphs take one draw order.* A profile put 72% of glyph painting in the overlap search that orders each glyph. A line's glyphs now go into the scene together, ordered once from what lies under the whole line. Painting the 641-glyph paragraph went from 27.5 to 8.5 µs (40 to 15.8 µs under AOT).
>   - *Kept: a cache of recent tiles.* 1,024 slots in front of the tile dictionary take off another 8–10%, and 25% under AOT.
>   - *Rejected: an open-addressed tile table in place of the dictionary.* Once lines took one order it was no faster than the cache, and it is more code.
>
> **Then the core.** The same method went over the rest of the framework: a profile and allocation samples by type, several fixes per gap, each timed under the JIT and Native AOT, keeping the one that allocated least, then the fastest.
> - **A window's first frame.** A scene made all its primitive buffers at full size up front: 283 KB for a window that draws nothing.
>   - *Kept: buffers that start empty and take 256 entries on first use.* An empty window mounts with 18 KB, and the 100,000-row virtual list with 78 KB instead of 287.
>   - *Rejected: a first size of 64.* It saved 4 KB more on an empty window, but the table's first frame allocated 33 KB more.
> - **The selector.** `Selector<T>` kept two dictionaries, one from key to node and one back.
>   - *Kept: the key's slot in its graph node*, so releasing a key finds it without the second dictionary. Creating 1,000 rows allocates 56 KB less.
> - **A bound text colour.** Setting one copied the node's style, compared it to rejoin the shared one, and repainted the window.
>   - *Kept: the colour beside the style, as a bound background is.* A subtree that draws nothing with it doesn't repaint. 1,000 rows switching theme went from 1,345 to 73–76 µs.
>   - *Kept: glyphs recoloured in place.* Each text node remembers the glyphs its last paint put in the scene, and a colour change rewrites just their colour. With a label in every row, a theme switch went from 788 to 92–96 µs.
> - **New glyphs and path pieces** each allocated their bitmap, which the atlas then held until it was emptied.
>   - *Kept: one pixel buffer per atlas and a scratch buffer to rasterize into.* A path drawn at a new size allocated 3.7 KB, and now allocates nothing.
>   - *Rejected: rasterizing straight into the atlas's buffer.* It saves one copy of a few hundred bytes, but a tile that empties the atlas would have to move its own pixels.
> - **Error boundaries.**
>   - *Kept: cleanups that carry state.* The framework's own cleanups (boundaries, lists, `Show`, animations, resources) register without a closure.
>   - *Kept: a boundary's reset action made only when a fallback asks for it.* Together these take a boundary from 426 to 298 bytes.
> - **The accessibility tree.** It is made every frame while a screen reader runs, and allocated 915 KB for the 1,000-row table, most of it in names.
>   - *Kept: names read from the text where it lies, gathered in one buffer and kept per node.* A name whose text has not changed is the same string as last time.
>   - *Kept: the node map sized from the last tree, and child lists made with the first child.* A frame's tree now allocates 202 KB. Allocating nothing would take a tree kept up to date between frames.
>   - *Kept, in a round of its own: the tree kept between frames as records, brought up to date by change marks.* The layout tree's flags byte had four bits free, now marks for a node that changed, one below it that did, and states that changed on it or on what it holds. The store's setters already reached each node's parents to mark layout, and now set these as they go. A frame visits only the marked paths, fills the records there again, gathers again the children of a node whose children changed, and sums positions again if it repainted. Records sit in one dense array with a slot map and a free list, children in a shared pool of spans rewritten in place when the new list fits. A frame that swaps two rows now sends what changed in 29 µs and 0 B, against 135 µs and 202 KB, and one that selects a row in 0 µs. Whole-table sends take 182 µs instead of 230, and allocate nothing.
>   - *Rejected: the same records, with every node scanned again after any frame that repainted or moved focus.* It allocated nothing too, but the swap took 83 µs, the time of the frame itself.
>   - *Rejected: records in arrays parallel to the store, indexed by node slot.* They would drop the slot map, one array read per node visited, but the table has 7,030 nodes for 1,012 accessible ones, so the records would take about 1 MB instead of 150 KB.
> - **Thread statics under AOT.** The store and the reactive graph are per thread, and Native AOT on macOS reaches a thread static through a call. Every `Node` method found its store that way, and every style setter is one, so building a table row made 50–60 of these calls.
>   - *Kept: each handle carries its store, and each store its graph.* Handles, bindings, lists and boundaries read the store from a field. A row now makes under 10 lookups: the `UI.Div()` and `UI.Text()` factories, which have no handle to take the store from, and signal reads, which have to find the computation running on this thread. Timed apart from layout and paint, under AOT, building 1,000 rows, replacing them, appending 1,000 and building 10,000 take 7–11% less time, and recolouring the 10,000-cell grid 10% less. With layout and paint, the frame takes 3–4% less for building 1,000 or 10,000 rows and for replacing them, and 10% less for the grid. The JIT reads a thread static inline, so it gains less: 2–3% for the table rows, 6–9% for the grid.
>   - *Kept: lists of nodes keep an index and a generation, not handles.* A handle grew from 8 to 16 bytes. The store's lists (restyles, list items, creation logs) and the window's (pointer paths, scroll bars, scroll motion) know their store, so they keep 8 bytes a node, and every scenario allocates byte for byte what it did before.
>   - *Rejected: the store in the handle, with lists of handles left as they were.* As fast, but creating 1,000 rows allocated 8 KB more (80 KB at 10,000), appending 1,000 rows 16 KB more, and a window's first hover and first scroll 32 and 72 bytes more.
>   - *Rejected: an 8-byte handle holding a store number, an index into a process-wide table of stores.* As fast, and it allocates as little. But a byte for the number caps a process at 255 stores, one per UI thread, and each test runs on a thread of its own. The 24 bits left for the node cap a store at 16.7 million nodes. The table also keeps every finished thread's store alive, 28 MB after a 10,000-row window. Reusing numbers to free them would let a stale handle from a finished thread name a live node in another store.
>   - *Rejected: passing the store along builder and binding paths only, the handle unchanged.* About a third of the gain: style setters, most of the lookups, go through the handle.
> - **Looked at, left: clearing 1,000 rows.** Its 0.1 ms is spread over freeing 8,000 nodes and 1,000 owners, with no part standing out.

## Signals core: from objects to handles

The signals graph started as one GC object per effect, memo and owner, each with its own growable arrays of sources and observers. It now lives in per-thread arrays: one record per graph node, one per dependency link, and typed value stores, all addressed by index-and-generation handles (see [Signals](../design/architecture.md#signals)). The app code and the machine are the same; each column is one full benchmark run. Paint and layout vary by about 15% between separate runs, so the table compares the update phase and allocation, which the graph controls.

| signals | objects | handles | change |
|---|---:|---:|---:|
| create 1,000 rows: allocated | 5.8 MB | 5.0 MB | −14% |
| create 1,000 rows: update phase | 0.44 ms | 0.39 ms | −12% |
| replace all 1,000 rows: allocated | 5.6 MB | 4.8 MB | −14% |
| replace all 1,000 rows: update phase | 0.65 ms | 0.51 ms | −21% |
| create 10,000 rows: allocated | 55.8 MB | 47.9 MB | −14% |
| create 10,000 rows: update phase | 4.29 ms | 3.97 ms | −8% |
| append 1,000 rows: allocated | 5.7 MB | 4.9 MB | −14% |
| clear 1,000 rows: update phase | 0.08 ms | 0.05 ms | −43% |
| grid: recolor all cells, update phase | 0.49 ms | 0.31 ms | −37% |
| update every 10th row: update phase | 0.02 ms | 0.03–0.04 ms | slower |
| retained heap, 1,000 rows † | 11.6 MB | 10.1 MB | −12% |
| retained heap, 10,000 rows † | 107.4 MB | 92.8 MB | −14% |
| interaction frames (select, hover, scroll, recolor) | 0 B | 0 B | |

† Not comparable: the "handles" figure leaves out the graph's own arrays, which belong to the thread and outlived the window being measured. [Retained memory, measured again](#retained-memory-measured-again) explains and corrects this.

- **Teardown and propagation gained most.** Disposing a subtree walks arrays and free lists instead of an object graph. When an effect reads the same sources in the same order, re-tracking reuses its link records in place.
- **Most of what creating rows still allocated was not the graph.** More than half of the 5.0 MB for 1,000 rows was the retained `Node` objects and their styles. Shrinking it meant changing the node representation, not the reactivity model; the [next section](#nodes-and-styles-from-objects-to-records) does that.
- **Locality is the cost.** "Update every 10th row" re-runs 100 label effects scattered through the graph, right after a full frame has pushed the graph out of cache. An early version kept each node's references (its ops, function and target) in parallel arrays. That touched extra cache lines per effect and measured about 30% slower on a cold cache. Moving them into the node record recovered most of the loss. What remains is about 10–20 µs per 100 effects, and it does not show in total CPU time (0.27 ms before, 0.27–0.29 ms after).

## Nodes and styles: from objects to records

The previous section moved the reactive graph into arrays. This one does the same for what the graph drives:
- UI nodes become records in the shared `LayoutTree`, plus per-node arrays in the signals store, addressed by `Node` handles.
- Styles move into a `StyleTable` that rows share.

GPUI uses the same layout tree, rebuilt each frame. Each column below is one full benchmark run on the same machine. The grid scenarios run last, and in the "records" run every model was 5–13% slower on them than in the "objects" run, GPUI included. So the grid rows also give two separate runs of just those scenarios. There is no such standalone run for the old version.

| signals | objects | records | change |
|---|---:|---:|---:|
| create 1,000 rows: allocated | 5.0 MB | 1.0 MB | −80% |
| replace all 1,000 rows: allocated | 4.8 MB | 0.9 MB | −81% |
| create 10,000 rows: allocated | 47.9 MB | 8.0 MB | −83% |
| create 10,000 rows: CPU | 9.25 ms | 8.17 ms | −12% |
| retained heap, 1,000 rows † | 10.1 MB | 2.2 MB | −78% |
| retained heap, 10,000 rows † | 92.8 MB | 13.5 MB | −85% |
| hover / scroll: update phase | 0.06 / 0.05 ms | 0.03 / 0.02 ms | −50–60% |
| clear 1,000 rows: update phase | 0.05 ms | 0.09 ms | slower |
| grid paint, 1 cell or 1% | 0.50 ms | 0.60–0.64 ms (0.50–0.53 run alone) | ≈ to slower |
| grid paint, all cells recoloured | 0.50 ms | 0.60 ms (0.57–0.59 run alone) | slower |
| interaction frames (select, hover, scroll, recolor) | 0 B | 0 B | |

| gpui (uncached / cached) | objects | records |
|---|---:|---:|
| retained heap, 10,000 rows | 106.8 / 109.9 MB | 77.0 / 62.2 MB |
| create 10,000 rows: CPU | 13.29 / 12.53 ms | 10.95 / 12.63 ms |
| create 10,000 rows: allocated | 68.8 / 88.6 MB | 102.0 / 117.7 MB |
| one table frame: allocated | 3.3 / 1.4 MB | 3.3 / 1.4 MB |

† Wrong, and the −78% and −85% with them: both signals columns leave out the per-thread arrays, and the "records" column, where all node data lives in them, leaves out most of what signals keeps. Measured with each window on its own thread, signals keeps about 20–30% less than GPUI, not a tenth (see [Retained memory, measured again](#retained-memory-measured-again)). The GPUI rows hold: its arrays belong to the window. They were read with `GC.GetTotalMemory`, which reports more than the live bytes.

- **Creating UI now allocates mostly text.** Rows allocate no node objects, and every row points at the same styles. What is left of the 1.0 MB per 1,000 rows is shaped text lines and the app's own row data and closures.
- **Freeing is now explicit, and it shows in `clear`.** Clearing 1,000 rows frees 7,000 node records and their style references, which takes about 0.04 ms more than before. Before, dropping the rows cost nothing up front, and the GC did the work later, outside the measured frame.
- **Where slots go matters inside the benchmark.** The first version reused freed slots through a LIFO free list. After earlier scenarios had built and freed 70,000 nodes, a new grid's cells landed scattered across the arrays. Grid paint then measured 0.74–0.77 ms in the full run and about 0.6 ms run alone, against 0.50 before. Handing out the lowest free slot instead (a bitmap scan) brought it to 0.60–0.64 ms in the full run and 0.50–0.53 ms run alone. A standalone probe measured 0.49–0.50 ms with either allocator, even after flushing the caches between setup and the timed frame, so the exact mechanism is not pinned down. Lowest-first is the better default regardless: it keeps live nodes packed at the front of the arrays however much the UI has churned.
- **Bound colours belong on the node, not in the style.** The first version changed a bound background through copy-on-write, so recolouring the grid gave all 10,000 cells their own style. The update phase went from 0.31 to 0.80 ms and paint slowed as well. A bound background is now per-node data that overrides the style's, and recolouring all cells is back to 0.32 ms. Paint for that scenario was still slightly slower (0.57–0.59 vs 0.50 ms), for a cause not isolated. Restyling, in the next section, has since taken that scenario's paint to 0.12 ms.
- **GPUI keeps less, but allocates more when a window is first built.** Its layout nodes are no longer objects, so it retains 28–43% less (by the old measure). A fresh window grows its record and style arrays by doubling, and each of its nodes holds a private 276-byte style, so building the first frame allocates more. Later frames allocate what they did before.

## Scene: from repainting to restyling

Until this step, any change in a signals window rebuilt its whole scene, even a single colour change. A repaint visited all 7,000 nodes of the 1,000-row table, gave every primitive a draw order through the overlap grid, sorted, batched, and uploaded every buffer. That cost about 0.17 ms for the table and 0.6 ms for the 10,000-cell grid.

A window now keeps last frame's scene and, each frame, does one of three things:
- **Nothing**, when nothing changed.
- **Restyle**, when only colours changed: a bound background, a border colour, hover, or a text colour. Each setter queues its node; a text colour queues the text nodes under it that take it. The window refills a node's quad with the new colours and writes it back with `Scene.RestyleQuad`, and gives a text node's glyphs, which it paints in one colour, the new one with `Scene.RecolorSprites`. A colour change moves nothing, so draw order, overlap and batches all stay valid. There is no tree walk, no ordering and no sort.
- **Repaint**, for everything else: layout, text, scrolling, a resized window, or a box that now needs a quad it did not draw. This walks the tree as before, but skips any subtree that cannot draw inside the visible area.

That needed five pieces:
- **Reserved quads.** A box whose background is bound, or changes on hover, always gets a quad, even while transparent, so there is one to restyle. The renderer blends premultiplied colour, so a transparent quad changes no pixel. The table scene now holds 61 quads instead of 36, and still takes 2 draw calls.
- **Ink.** Skipping a subtree needs to know where it can draw, and that is not its box. Text can be wider than its box, an absolutely placed child can sit outside its parent, and a shadow reaches past its box. Layout now records each node's ink:
  - its own box and shadow;
  - its children's ink, unless it clips them;
  - for a text leaf, the whole line plus a font size of slack on every side.
- **Paint stamps.** Every node a repaint draws carries that repaint's number. Hit testing and restyling ignore nodes without the current number: ones that were skipped, hidden or added since. A colour change to a node that was not drawn waits for the repaint that draws it.
- **Partial upload.** A scene carries an id, and a version that each repaint increments. The renderer remembers which scene and version its GPU buffers hold. If they match, it uploads only the range of quads restyled since; otherwise it uploads everything. Recolouring one grid cell uploads 96 bytes instead of about 1 MB.
- **Hover after a click.** A click can move the pointer, or move rows under it, without a mouse-move event. A restyle frame that finds the pointer somewhere new recomputes hover, as a repaint does.

Before is the run from the previous section, after is this one:

| signals | before | after |
|---|---:|---:|
| select row: CPU | 0.17 ms | 0.00 ms |
| hover next row: CPU | 0.19 ms | 0.04 ms |
| grid, recolour 1 cell: CPU | 0.65 ms | 0.00 ms |
| grid, recolour 1%: CPU | 0.64 ms | 0.03 ms |
| grid, recolour all: CPU (paint) | 0.92 ms (0.60) | 0.47 ms (0.12) |
| counter, update every 10th, swap, remove, scroll: paint | 0.16–0.17 ms | 0.06–0.08 ms |
| create 1,000 rows: layout / paint | 0.40 / 0.16 ms | 0.48 / 0.07 ms |
| create 10,000 rows: layout / paint / CPU | 3.56 / 1.00 / 8.17 ms | 4.21 / 0.14 / 7.93 ms |
| quads in the table scene | 36 | 61 |
| interaction frames (select, hover, scroll, recolour) | 0 B | 0 B |

- **Restyling costs what changed.** Recolouring every grid cell still re-runs 10,000 effects (0.35 ms) and restyles 10,000 quads (0.12 ms). Recolouring one cell costs neither.
- **Ink costs layout time, and the same frame pays it back.**
  - Recording ink adds 12–20% to laying out new rows (0.40 → 0.48 ms for 1,000, 3.56 → 4.21 ms for 10,000).
  - Skipping subtrees saves more in paint (0.16 → 0.07 ms), so creating 1,000 rows costs the same 0.95 ms of CPU, and creating 10,000 gets faster.
  - The first version kept ink inside each layout record. That added 16 bytes to every node, and building 10,000 rows in GPUI allocated 4 MB more. Ink now lives in its own array, which only a tree that asks for it creates.
- **Sort buffers grow to powers of two.** A repaint with one more glyph than the last used to reallocate the scene's sort buffers, about 4 KB in a fresh window. They now grow to the next power of two.
- **Primitive buffers start empty.** A scene used to make every primitive buffer at full size when created, 283 KB for a window that draws nothing. Each now starts empty, takes 256 entries on first use and doubles from there, so a kind a window never draws costs nothing. GPUI pays for that headroom once per scene (see the note under the benchmark tables).
- **What still repaints.**
  - A text colour change over an editor or over content (an SVG can fill with the text colour).
  - Any change to text, layout or scroll position.
  - A box with a fixed transparent background whose border colour appears later: it repaints once, then restyles.
- **The zero-allocation gate caught a measurement problem.** Restyle frames are fast enough that its warm-up ended before the JIT had finished optimizing. [Tests](../design/tests.md#tests) has the details.

## Text and lists: from objects to arenas

After restyling, what signals still allocated came from text and lists:
- Each text node held a string and a shaped-line object with two arrays. A changed label cost about 280 bytes beyond the app's new string, and building 1,000 rows made 3,000 of these objects.
- A formatted text such as the counter made a new string on every change.
- Each `For` list kept a second copy of its diff buffers, grown on its first reorder. A new window's first swap allocated 67 KB.

Text now lives in a per-thread arena and is written by a builder, and lists share one set of diff buffers per thread ([Signals](../design/architecture.md#signals) describes both). Before is the step-4 run behind the scene section; after is the run behind the [benchmark tables](../design/performance.md#benchmark).

| signals | before | after | change |
|---|---:|---:|---:|
| update every 10th row: allocated | 33 KB | 7 KB | −80% |
| swap rows: allocated | 67 KB | 8 KB | −88% |
| remove row: allocated | 32 KB | 8 KB | −75% |
| counter +1: allocated | 248 B | 0 B | |
| create 1,000 rows: allocated | 1.0 MB | 651 KB | −36% |
| replace all 1,000 rows: allocated | 919 KB | 514 KB | −44% |
| create 10,000 rows: allocated | 8.0 MB | 5.1 MB | −36% |
| append 1,000 rows: allocated | 915 KB | 585 KB | −36% |
| create 1,000 rows: CPU | 0.95 ms | 0.83 ms | −13% |
| replace all 1,000 rows: CPU | 1.19 ms | 1.01 ms | −15% |
| create 10,000 rows: CPU (update / layout) | 7.93 ms (3.57 / 4.21) | 7.80 ms (3.71 / 3.91) | −2% |

- **What these operations allocate now is the app's own.** Updating every 10th row makes 100 new label strings; a swap or removal makes the new `List<Row>` the app hands over. The diff and the text store add nothing. Changing the counter's text and relabelling rows back and forth between short and long labels are now in the zero-allocation gate.
- **Layout got cheaper, the update phase a little dearer.** Shaping writes into the arena instead of allocating two arrays per line, so laying out new rows takes 7–25% less. Making a text node now copies its characters in, and creating 10,000 rows spends about 0.15 ms more in update. The total still went down.
- **Signal-bound text starts with its value.** The first version created a signal-bound text empty, and its binding then replaced the empty run with a bigger one. Starting it with the signal's current value lets the binding's first run find the text in place, and saved about 0.1 ms of the 10,000-row creation.
- **Most of the reorder bytes were the diff's own.** The old per-list buffers were sized once and kept, so a long-lived list paid only on its first reorder. The benchmark builds a fresh window for each sample, so every sample paid it. Sharing per thread means a window inherits buffers already grown.
- **Runs trade space for stable offsets.** A run's capacity is a power of two, so a 17-character label takes 32 slots, and the arrays grow by doubling on top of that. For 10,000 rows the arena holds 524,288 slots, about twice the characters stored, at 10 bytes a slot (character, glyph id, x position): 5 MB.
- **Breaking the code on purpose found a vacuous test and an untestable safeguard.** It showed that the first "identical text changes nothing" test set a signal to an equal value. The signal ignores such writes, so the text never re-ran and the test passed with the compare removed. It now changes an input in a way that leaves the text the same. Renting the shared diff buffers, rather than using them in place, guards against one diff starting inside another. Breaking that fails no test: the graph runs one effect at a time and queues writes made inside one, so no test can make two diffs overlap. It stays as a safeguard and is documented as one.

## Retained memory, measured again

Until this step, the benchmark measured a window's memory on the benchmark's own thread: the live heap with the window open, less the live heap after closing it. For GPUI that counts everything the window keeps, because its arrays belong to the window. For signals it did not. The graph, the node store and, now, the text arena belong to the thread. They keep their capacity after a window closes, so they were live in both readings and cancelled out. From the [signals core](#signals-core-from-objects-to-handles) step on, the signals figure counted only the objects around those arrays, and after [nodes became records](#nodes-and-styles-from-objects-to-records) that was little of the total.

The benchmark now builds each window on a new thread and measures it against the live heap just before it was built. An identical window built first on another thread warms up the shared glyph atlas, so the atlas is not counted for either model. It also reads the live bytes (`GCMemoryInfo.PromotedBytes`) instead of `GC.GetTotalMemory`. After the same full collection, `GetTotalMemory` reported 1.99 MB for 10,000 small objects that a size count puts at 0.92 MB, and the live bytes 0.99 MB. A single 1 MB array read the same either way.

| retained managed heap, same code | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows, before and after closing on one thread | 4.8 MB | 5.4 MB | 0.7 MB |
| 1,000 rows, own thread | 4.9 MB | 5.5 MB | 3.8 MB |
| 10,000 rows, before and after closing on one thread | 55.9 MB | 51.7 MB | 4.7 MB |
| 10,000 rows, own thread | 57.1 MB | 52.4 MB | 42.2 MB |

For 10,000 rows, the signals thread's arrays hold 36.8 MB:

| array | slots × size | MB |
|---|---:|---:|
| layout records | 131,072 × 116 B | 14.5 |
| UI records (hit bounds, bound background, scroll, flags, paint stamp, quad) | 131,072 × 56 B | 7.0 |
| graph records | 65,536 × 88 B | 5.5 |
| text arena (characters, glyph ids, x positions) | 524,288 × 10 B | 5.0 |
| ink | 131,072 × 16 B | 2.0 |
| click handlers | 131,072 × 8 B | 1.0 |
| text runs | 32,768 × 32 B | 1.0 |
| dependency links | 32,768 × 24 B | 0.75 |

- **The arrays are half empty.** The table has about 70,000 nodes, and the node arrays grew to 131,072 slots.
- **The arrays never shrink.** Closing the 10,000-row window leaves its capacity on the thread for the next window to reuse.
- **What earlier steps claimed about memory was wrong.** Signals does not keep a tenth of GPUI's memory. The figures they rest on are marked where they appear. Allocation figures are unaffected: they count bytes allocated during an operation, wherever those bytes end up.

The next section works on the first two, and on the size of the records themselves.

## Per-row memory: smaller records, less headroom, explicit trim

Of the 42.2 MB a 10,000-row table kept, 36.8 MB was the signals thread's arrays. Three things made them that large: records bigger than they needed to be, arrays up to half empty after doubling, and capacity that was never given back. Before is the run behind the previous section; after is the run behind the [benchmark tables](../design/performance.md#benchmark).

**Smaller records.** Each moved what few nodes need into a side table, or dropped what could be worked out instead:

| record | before | after | what left it |
|---|---:|---:|---|
| layout (both models) | 116 B | 92 B | The extent of a scroll container's content, now in a side table kept only for scroll containers. Five booleans, now one flags byte. The layout cache's value: it is the box the same layout already wrote, so the cache keeps only its key. |
| signals UI | 56 B | 16 B | Each node's bounds from the last paint (see hitboxes below). A bound background, now a slot in a table used only by nodes given a colour of their own. A scroll offset, now in a table of the containers that have scrolled. A hover generation, replaced by checking whether the node is among those under the pointer. |
| graph | 88 B | 72 B | Cleanup lists and the apply function of a binding to an object, now in side tables (only `For`, `Show` and selectors have either). A binding to a UI node keeps its apply function in the target field it did not use. |
| text run | 32 B | 24 B | The line's metrics, apart from its font size and width: the rest follow from the font size. |
| text arena slot | 10 B | 8 B | Glyph ids are 16-bit, as TrueType's are. |

**Hitboxes instead of stored bounds.** The UI record held every node's clipped bounds from the last paint, for hit testing. A repaint now leaves a hitbox, the node and its clipped bounds, for each interactive node it draws, in paint order, and input is tested against that list as in GPUI. A list leaves hitboxes only for the rows on screen, however long it is. The first version worked bounds out from layout while walking the tree. With warm caches it was faster than before, but in the benchmark, where GPUI's frames run in between and flush the caches, hover and scroll dispatch took four to seven times as long. That walk follows the scroll container's 1,000 sibling rows as a linked list. Entering each drawn row reads its children in order, which had kept the CPU's prefetcher ahead of the list. Skipping rows that missed the pointer left one cache line per row and a trip to memory per sibling. Hitboxes avoid the walk altogether:

| signals | step 5 | tree walk | hitboxes |
|---|---:|---:|---:|
| mouse move dispatch, caches flushed first (probe) | 12.5 µs | 42 µs | 0.5 µs |
| hover next row: update phase (benchmark) | 0.018 ms | 0.079 ms | 0.004 ms |
| scroll 2 rows: update phase (benchmark) | 0.016 ms | 0.105 ms | 0.004 ms |
| worst frame hovering a 10,000-row table (soak) | 2.45 ms | | 0.01 ms |

**Less headroom.** Arrays grow by half instead of doubling, so a grown array is at most a third empty instead of half. A text run's capacity comes from two size classes per power of two (4, 6, 8, 12, 16, 24 and so on), so a 17-character label takes 24 slots instead of 32. Growing by half is not smaller at every size: the graph's 50,000 records fill 74,724 slots, where doubling had stopped at 65,536.

**An explicit trim.** `UI.TrimExcess()` gives back everything above the highest live slot in each array, which is all of it after the last window on a thread closes. Live nodes and bindings keep their slots, so their handles stay valid. A handle to a slot given back stays stale: a slot made again starts above the highest generation any trimmed slot reached. `UI.ReservedBytes` reports what the thread holds.

Closing a window does not trim. The arrays of any real window are on the large object heap: an array over 85,000 bytes goes there, and the layout records pass that at about 920 slots. Giving them back on close would mean allocating them there again when a similar window opens, and large-object allocations count toward gen-2 collections, the pauses this design is built to avoid. Keeping capacity is the better default for a UI thread that will show a similar window again; the app trims when it knows it will not.

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows, before | 4.9 MB | 5.5 MB | 3.8 MB |
| 1,000 rows, after | 4.8 MB | 5.4 MB | 2.8 MB |
| 10,000 rows, before | 57.1 MB | 52.4 MB | 42.2 MB |
| 10,000 rows, after | 51.6 MB | 46.9 MB | 27.5 MB |
| 10,000 rows, after closing | 1.2 MB | 0.8 MB | 22.9 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | | | 0.8 MB |

For 10,000 rows, the signals thread's arrays now hold 22.1 MB, against 36.8 MB:

| array | slots × size | MB |
|---|---:|---:|
| layout records | 102,272 × 92 B | 9.0 |
| graph records | 74,724 × 72 B | 5.1 |
| text arena (characters, glyph ids, x positions) | 354,294 × 8 B | 2.7 |
| UI records (flags, paint stamp, quad, background slot) | 102,272 × 16 B | 1.6 |
| ink | 102,272 × 16 B | 1.6 |
| click handlers | 102,272 × 8 B | 0.8 |
| text runs | 33,211 × 24 B | 0.8 |
| dependency links | 26,244 × 24 B | 0.6 |

- **Signals keeps 26–35% less; GPUI 2–11% less.** GPUI's share comes from the smaller layout record alone. A signals row now costs about 2.8 KB, against 4.3 KB.
- **The child count stayed.** Dropping it would have saved 4 more bytes a node. Layout then had to count a node's children by walking them before laying them out, a second pass over a 10,000-row list, and the first layout of 10,000 rows took 2–6% longer in both models. With the count kept, layout measures the same as before the step (3.94 against 3.91 ms in the benchmark).
- **No other time moved.** Every signals scenario measures the same as before or faster, and allocation is unchanged in every scenario, interaction frames included at zero. The soak run saw no collection for signals.
- **What is left after a trim is mostly the runtime's.** Of the 0.8 MB, 0.75 MB is the buffer `ArrayPool.Shared` lends layout for a list of 10,000 children (16,384 items of 48 bytes), which the pool keeps for the thread. With that buffer already in the pool before the window opens, a trim leaves 0.09 MB after either table: the arrays' minimum sizes. GPUI's layout rents the same buffer.
- **A trim reaches down only to the highest live slot.** Layout slots are handed out lowest first, so live nodes stay packed at the front, but one long-lived node created after a large list keeps everything below it. Graph records are reused last-freed-first and scatter more.
- **The app's theme was such a node, and later held 5.1 MB.** The thread's theme memo is owned by nothing and made the first time a token is read. In the GPU-drawn table that first read came after the 10,000 rows' graph records, and the memo and its three signals then sat above 50,000 freed records, so a trim after closing the window left 5.1 MB, against 1.2 MB with the memo made first. The README quoted the 1.2 MB while the committed results said 5.1. A trim now lets the theme memo go when nothing reads it, and the next read makes it again low in the array; the committed run is back to 1.2 MB. A trim test makes the memo after 10,000 records and fails without the change.
- **Breaking the code on purpose** checked the new tests. Removing the generation floor from the layout tree or from the graph lets a handle to a trimmed slot come back to life when the slot is made again, and a trim test fails. A click fired on release alone, a repaint that keeps the previous hitboxes, and a handler added on screen without a repaint each fail a test.

## Fragment shaders: fewer values to a pixel

The shaders' shortcuts return a pixel well inside a box or a glyph at once ([Architecture](../design/architecture.md)). The first version carried two rectangles of four numbers for each box, and drew the 10,000-cell grid no faster than before on an RTX 4070 Ti SUPER (0.0950 ms against 0.0932), though a CPU drew it 1.4 times as fast: a card pays for each value a box hands to its pixels, and the grid's cells are small. Four ways to hand over less were timed there, two runs or one each, against the shader without shortcuts:

- *Kept: one rectangle of whole pixels, packed in two numbers.* The table drew 1.39 times as fast (1.21 before), the grid 1.13 (0.98), the gallery 1.33 (1.26). It leaves out a box's corners and the strips between them, so 40 large panels gain a little less than with both rectangles packed (1.71 against 1.79). No pixel changed in 320 random scenes on the card and in software.
- *Rejected: both rectangles, packed in four numbers.* 1.32, 1.04 and 1.33 on the same three.
- *Rejected: taking a pixel's place in the window from its position, not from an interpolated value.* Faster still (1.45, 1.17 and 1.42), but 89 of 120 random scenes changed on the card, by up to 2 levels of 255.
- *Rejected: reading a glyph's colour, luminance and gradient in the fragment shader.* Slower than handing them over.
