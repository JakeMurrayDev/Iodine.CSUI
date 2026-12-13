# Iodine.CSUI

A GPU-rendered UI framework for .NET 10 and .NET 11, built on fine-grained signals (`Iodine.CSUI`). Its goals are no garbage-collector pauses (interaction frames allocate nothing), Native AOT with no reflection, and immutable values throughout.

It began as two prototypes sharing one WebGPU renderer, one flexbox layout engine, one text system and one styling API. The signals model was chosen and is now the framework. The GPUI port stays under `bench/`, frozen, as the baseline every benchmark and pixel check compares against. The two differ only in how a state change reaches the screen:

| | **Iodine.CSUI.Gpui** | **Iodine.CSUI** |
|---|---|---|
| Model | GPUI's context model (Zed's Rust UI framework), ported | Fine-grained signals in the style of SolidJS |
| Where state lives | Entities owned by `App`, changed through `entity.Update(cx, (state, cx) => …)` | `Signal<T>` cells, read inside tracking scopes |
| What a change triggers | `cx.Notify()` marks the view and its ancestors dirty | Only the effects that read that signal re-run |
| UI tree | Rebuilt by `Render()` on every frame where the view is dirty (immediate-mode elements) | Built once, then patched in place (retained nodes) |
| How work is skipped | Opt-in: `view.Cached(...)` replays last frame's output when the view wasn't notified and didn't move | Built in: only bound properties are touched |

Both draw through WebGPU via wgpu-native: Metal on macOS, and Vulkan/D3D12 elsewhere (untested). Driven through the same 13 interactions, all three variants (the two models plus GPUI with cached views) produce **pixel-identical frames**.

![table](docs/table-signals.png)

## Running

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --model signals
```

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --model gpui --grid
```

In the demo, **M** cycles the model (gpui → gpui-cached → signals), **G** switches between the table and a 100×100 animated grid, **Space** pauses the grid, and **Esc** quits. The title bar shows smoothed CPU frame time, drawn fps, primitive counts and draw calls. Buttons, row selection, the remove (×) buttons, hover and scrolling all work.

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --form
```

`--form` opens a small contact form built with the framework's text fields (signals only). The name field has focus from the start. **Tab** and **Shift+Tab** move between fields, **Enter** adds the contact, and **Esc** quits once no field wants it. The note field counts its characters as you type without making a string. The About box is a text area: it wraps, scrolls, and starts a new line on **Enter**.

![form](docs/form-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --gallery
```

`--gallery` shows the drawing features (signals only): gradient cards that fade and turn while hovered, SVG icons tinted by their text colour, images clipped round, a canvas chart, a menu drawn as an overlay above a clipped panel, and a list that scrolls by wheel, by its scrollbar, or by dragging and flinging.

![gallery](docs/gallery-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --layout
```

`--layout` shows the layout features (signals only): tags that wrap onto new lines and toggle when clicked, a grid of 16:9 cards with as many columns as fit (resize the window), a table grid whose label column is as wide as its widest label, and a virtual list of 20,000 messages whose rows differ in height, with buttons that jump to its top, middle and end.

![layout](docs/layout-signals.png)

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Demo -- --services
```

`--access-check` opens the services page and reads it back through the OS's accessibility API, as a screen reader would, then presses buttons through it and checks the app saw the presses (macOS; see [the platform adapter](docs/design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory)).

`--services` shows the framework services (signals only): a board whose cards drag between columns, with a preview under the pointer and the column beneath lit up; colours from theme tokens that follow the OS, or the System, Light and Dark buttons; buttons styled by hover, press and keyboard focus; shortcuts from a keymap (**⌘N** adds a card, **⌘K** then **⌘T** switches the theme); a Clear done button disabled while Done is empty; and a panel inside an error boundary that can be broken and retried. **Esc** cancels a drag, and otherwise quits. Its [menus](docs/design/shell.md#native-app-shell-windows-menus-dialogs-the-tray-notifications-and-drags-between-apps) dispatch the same actions, with File > Export Board… saving the board through the OS's save dialog. Text or files dragged in from other apps become cards, and a card dragged out of the window carries its title to any app that takes text.

![services](docs/services-signals.png)

On every signals page and the signals table, **⌥⌘I** (Ctrl+Alt+I elsewhere) opens [DevTools](docs/design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory) in a window of its own and picks a node in the page; **Esc** stops picking before it quits. Run the demo with `IODINE_DEVTOOLS=1` to have the reactive graph keep where each signal was made and how often each computation runs from the start, not only from when DevTools opens. Run it with `dotnet watch run --project samples/Iodine.CSUI.Demo -- --services` to have each saved edit rebuild the page in place ([hot reload](docs/design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory)).

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground
```

The playground is a window of its own for trying everything by hand: each feature of the framework, and every headless family, on 25 pages with controls that change what they show (signals, text, editing, drawing, layout, lists, drag and drop, collections, forms, motion, services, the native shell, accessibility and tools; then buttons, choices, displays, disclosure, inputs, popups, menus, pickers and toasts; then the [Mac skin](docs/design/skins.md#skins-iodinecsuiskinsmac), every control in light and dark side by side). **⌥1** to **⌥9** jump between pages, **F6** takes focus to the toasts, and **⌥⌘I** opens DevTools on whatever is showing. `--check` visits every page with the pointer and Tab, prints anything that threw and quits; `--shots DIR` draws every page off screen, whole, into PNGs (`--light` for the light theme). A macOS publish (`dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/playground`) also makes `Iodine Playground.app`, from which notifications show.

The demo also publishes as a Native AOT executable (about 5 MB, plus `libSDL3`, `libwgpu_native`, `libHarfBuzzSharp` and `libaccesskit`). On macOS the publish also makes `Iodine Demo.app`, which notifications need; `--notify-check`, run from inside it (`"out/demo/Iodine Demo.app/Contents/MacOS/Iodine.CSUI.Demo" --notify-check`), shows, replaces and removes notifications. Iodine's own assemblies and the SDL bindings produce no trim or AOT warnings. The six remaining warnings come from Silk.NET's native-library path probing for WebGPU and are harmless when the libraries sit next to the executable.

Three demo flags measure the event loop: `--exit-after N` sits idle and reports the CPU used from second 1 to second N; `--latency N` has another thread post a pointer move every 50 ms and reports the time to wake and to present; `--smoke N` drives every model through the real window, then the gallery, the layout page and the services page, and exits.

```bash
dotnet publish samples/Iodine.CSUI.Demo -c Release -r osx-arm64 -p:PublishAot=true -o out/demo
```

```bash
dotnet test tests/Iodine.CSUI.Tests -c Release
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- run
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- verify
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- screenshot --out docs
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- text
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- timing
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- drawing
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- layout
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- services
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- tools
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- components
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- skins
```

```bash
dotnet run -c Release --project bench/Iodine.CSUI.Bench -- shell
```

- `run` executes the full benchmark and writes `bench-results/results.{md,json}`. It accepts `--iterations N --warmup N --filter text --models gpui,signals --out dir`.
- `verify` drives every model through the same 13 interactions, including real clicks and hover routed through hit testing, then compares GPU readbacks pixel by pixel.
- `screenshot` renders the table and grid for each model to PNG.
- `text` times the text system on its own (shaping, wrapping, caret queries, paint) and editing through a window, and writes `bench-results/text.md`.
- `timing` times timers, posted work and animation, and writes `bench-results/timing.md`.
- `drawing` times paths, SVG, images, fades, transforms, clips and scrolling, writes `bench-results/drawing.md`, and renders the gallery to `bench-results/gallery.png`.
- `layout` times wrapping, grids and virtual lists, writes `bench-results/layout.md`, and renders the layout page to `bench-results/layout.png`.
- `services` times contexts, error and loading boundaries, state styles, transitions, Tab with focus rings, key bindings, a drag and a theme switch, writes `bench-results/services.md`, and renders the services page mid-drag in both themes to `bench-results/services-{light,dark}.png`.
- `shell` opens a real window and checks the native shell through the OS: the menu bar as AppKit holds it, items chosen by AppKit's own calls and by a ⌘N posted as the OS would, save and open sheets, the clipboard holding text, HTML and a type of the app's own at once (as AppKit holds them, then put back as it was), a tray's entries clicked through SDL and following signals, what a drag out of the app hands AppKit, and windows opened with options: placed, held to their limits, moved, maximized and restored, a hidden title bar with its buttons and drag region, a transparent window, the material, and a backdrop blur's surface. `shell windows` runs only the windows. It runs before the bench's headless GPU starts.
- `tools` times the accessibility tree and its diff, test steps, an idle trim, the inspector and DevTools, writes `bench-results/tools.md`, and renders the inspector over the services page to `bench-results/inspector.png` and DevTools on it to `bench-results/devtools.png` and `devtools-graph.png`.
- `components` times the headless primitives (building toggle and radio groups, the arrow keys, presses of toggles, switches and check boxes, a parent check box, a moving progress bar and meter, a part opening and closing, typeahead), each with the frame it causes, and writes `bench-results/components.md`.
- `skins` times the Mac skin's controls, each beside the same interaction on the bare headless control under it, so the difference is what the look costs, and writes `bench-results/skins.md`. Like `components`, it takes `--alloc-check`.
- `dotnet test -c Release` runs the reactive-core tests, the zero-allocation gate and the leak checks (see [Tests](docs/design/tests.md#tests)). The gate needs Release: a Debug build turns off the JIT optimizations it measures, and steady frames that change text then allocate.

## Repository

| Path | Contents |
|---|---|
| `src/Iodine.CSUI.Core` | Geometry, `Style` with a fluent API, gradients and transforms, vector paths (`PathBuilder`, SVG path data, a stroker, the path cache), SVG documents, images (decoding and texture pages), the shared `StyleTable`, the `LayoutTree`, flexbox (with wrapping and aspect ratios) and grid layout (named lines and areas, dense packing, subgrids), text (HarfBuzz shaping, fonts and fallback, Unicode 17 line breaking, graphemes and bidi, wrapping, a glyph rasterizer with LCD sub-pixel coverage, a COLR version 1 painter, mono and colour atlases, the `SlotArena`s and `TextBoundaries`), input events and the `InputEvent` union, the `Scene`, the WebGPU renderer and WGSL shaders, the headless host, the platform layer: SDL3 windows and the event loop (`Platform`, `PlatformWindow`), the AccessKit binding and each window's adapter (its native libraries in `native/accesskit`), and each UI thread's `Dispatcher` (timers, posted work, a synchronization context) with `Easing` curves (cubic Bézier and steps) |
| `src/Iodine.CSUI` | The framework: reactive core (signal, memo, effect, owner, batch, selector), retained `Node`s, the `TextBuilder`, `For`/`Show`, focus and keyboard routing, `TextField`, `TextArea` and `RichTextArea` (undo, input methods, a blinking caret, character formats), timers, `Animated<T>` values, frame callbacks and `Resource<T>`, opacity, transforms and overlays, image, SVG and canvas nodes, scrollbars, eased and flung scrolling, `ScrollIntoView`, `VirtualList<T>` (either way, with `RowState` for values that follow items), contexts, error and loading boundaries, state styles, style transitions, focus rings, actions and keymaps, drag and drop, theme tokens, the behaviour controls are made of (`Popup`, `Composite`, `VirtualFocus`, `Typeahead`, `TextFilter`, `Presence`, `Anchoring`, `ChangeDetails`), the building blocks (platform conventions, collections, selection, selectable lists, dialog buttons, access keys, forms), the accessibility tree, idle trim, the inspector, DevTools, hot reload, and `SignalWindow` |
| `src/Iodine.CSUI.Testing` | `TestWindow`: drives a `SignalWindow` on a host with no GPU, finding nodes by role and name, with pointer, keyboard and accessibility input and manual time |
| `src/Iodine.Headless.CSUI` | Headless primitives, a port of Base UI's behaviour, made of the framework's: the families so far, from `Button`, `Toggle` and `Checkbox` to `Tabs`, `Slider`, `Dialog`, `Menu`, `NavigationMenu`, `Select`, `Combobox`, `Autocomplete`, `Toast`, and on the building blocks `ListBox`, `Tree` and `Table` |
| `src/Iodine.Validation.CSUI` | The validation adapter: a model's `Iodine.Validation` validator as a form's |
| `src/Iodine.CSUI.Skins.Mac` | The Mac skin: the headless controls drawn as AppKit draws its own, in light and dark |
| `src/Shared` | `UnionPolyfill.cs`: the union attribute and interface for .NET 10 builds |
| `samples/Iodine.CSUI.Apps` | The table app and colour grid for each model, the signals contact form, the drawing gallery, the layout page and the services page |
| `samples/Iodine.CSUI.Demo` | Interactive window |
| `samples/Iodine.CSUI.Playground` | Every feature and headless family on a page of its own, to try by hand |
| `.github/workflows` | CI: build, tests and Native AOT on macOS, Linux and Windows |
| `external/Iodine.Validation` | Iodine.Validation, a git submodule on its `master` branch, which the adapter builds against until it is on NuGet |
| `eng` | `update-public-api.sh`, and the allow-list of suppressions with their reasons |
| `tests/Iodine.CSUI.Policy.Tests` | The repository's rules as tests: no comments, no suppressions, the documentation wording, project boundaries, packages, and exception messages |
| `tests/Iodine.CSUI.Tests` | Unicode conformance, typography, reactive-core, node store, text, retained-scene, trim, focus, text-field, rich text, colour font, sub-pixel text, drawing, layout, virtual-list, services, accessibility, testing-package and headless-primitive tests, the zero-allocation gate, leak checks, and the boxing watchlist |
| `bench/Iodine.CSUI.Gpui` | Frozen: the GPUI port (`App`, `Entity<T>`, `Context<T>`, the `Window` frame pipeline, elements, view caching), kept as the benchmark baseline |
| `bench/Iodine.CSUI.Bench` | Benchmark, pixel verification and screenshots |

**Packages and namespaces.** An app references `Iodine.CSUI`, which brings `Iodine.CSUI.Core`, and writes `using Iodine.CSUI;` and `using static Iodine.CSUI.UI;`. Tests add `Iodine.CSUI.Testing`. The names follow the pattern of the other Iodine projects: this framework's own packages are `Iodine.CSUI.*`, and another Iodine product adapted to it is `Iodine.<Product>.CSUI`. The headless primitives are `Iodine.Headless.CSUI` ([Headless primitives](docs/design/components.md#headless-primitives-iodineheadlesscsui)), beside `Iodine.Headless.Blazor`; the validation adapter is `Iodine.Validation.CSUI`; and each platform's look is a library of its own, `Iodine.CSUI.Skins.Mac` first ([Skins](docs/design/skins.md#skins-iodinecsuiskinsmac)).

> **Decisions for the names**
> - *Kept: one namespace, `Iodine.CSUI`, for the core and the framework.* No type names clash between the two assemblies, and an app needs one `using`.
> - *Changed: nothing stays in the bare `Iodine` namespace.* C# looks in a namespace's parents before a file's `using`s, so types in `Iodine` would come before the imports of any code under `Iodine.*`, another Iodine project's included. The rename showed it within this repository: under `Iodine.CSUI`, the samples' constants class `Theme` lost to the framework's `Theme`, and GPUI's `Context<T>` to the framework's context type. The samples' class became `AppTheme`, and the GPUI sample imports GPUI inside its namespace, where imports come first.

## Documentation

- [docs/design](docs/design) has a file per area: how it works, the decisions behind it and what it costs. [AGENTS.md](AGENTS.md) says which file covers what.
- [docs/history](docs/history) has the A/B runs against earlier commits, and the optimizations with what was kept and what was rejected.
- [docs/CONTEXT.md](docs/CONTEXT.md) has the terms.
- [site/content](site/content) is the guide, a page per area, built by `python3 -I site/build.py`.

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
   - [Scene: from repainting to restyling](docs/history/optimizations.md#scene-from-repainting-to-restyling) has the details.
5. **The real cost of the per-frame tree is allocation.** Uncached GPUI allocates 3.8 MB per table frame and about 12 MB per grid frame.
   - No GC ran during these single-frame measurements.
   - At 120 fps, though, that is about 0.5–1.4 GB/s of gen-0 churn.
   - Signals allocates nothing for changes that only restyle or repaint, nor for text changes: the counter's text is written straight into its node.
6. **Signals keeps a little over half of GPUI's memory while a window is open, and more after it closes.** For 10,000 rows it keeps 32.4 MB, about 3.2 KB per row, against 53–59 MB for GPUI; for 1,000 rows 3.5 MB against 5.2–6.1 MB.
   - Signals' rows allocate no objects, but every node is a set of fixed-size records: 132 bytes across the layout tree, the UI record, ink and click arrays, seven nodes a row. Each row also holds five 72-byte graph records, two links and three text runs.
   - The arrays grow by half, so up to a third of each can be empty. The table's 70,000 nodes sit in 102,272 slots.
   - GPUI uses the same 92-byte layout records, builds them every frame, and gives each node a private 372-byte style.
   - GPUI's arrays belong to the window, so closing it gives them back. Signals' belong to the thread and stay for the next window: 28.1 MB after closing the 10,000-row table, 1.2 MB after `UI.TrimExcess()`. [Per-row memory](docs/history/optimizations.md#per-row-memory-smaller-records-less-headroom-explicit-trim) has the details.
   - Earlier versions of this README reported signals keeping a tenth of GPUI's memory. That measurement left out the per-thread arrays; [Retained memory, measured again](docs/history/optimizations.md#retained-memory-measured-again) has the details.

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

## Limitations

This is a prototype.
- **Text:**
  - **Colour fonts.** COLR version 1 clips are coverage masks multiplied together, so where two clip edges fall on the same pixel the edge comes out lighter than exact: on the test font at 37 px, one pixel per edge by up to 28 levels of 255. (Chrome is lighter still there.) Painted glyphs larger than 2,048 px are cut to that size.
  - **Font files.** A registered font file is tried in fallback before the system's fonts, but a family named in a style must be one of its faces' names: a registered face isn't matched by its PostScript name or a family's localized names.
  - **Fonts.** Font tracking tables (`trak`) are not applied.
  - **Windows and Linux** font lookup and fallback are written but untried.
  - **Faces drawn by the platform** (PingFang UI on macOS 26) are grey coverage only, and bold through CoreText's bold trait rather than the exact weight asked for. Elsewhere such a face is passed over.
  - **Wrapping.** A long word in right-to-left text overflows rather than splitting.
  - **Line height.** A line holding glyphs from a fallback outline font that stands a tenth of an em or more above or below the primary font grows to fit them, as a browser's line box does; one that stands less keeps the paragraph's height. A colour font never grows a line, as emoji are drawn within the em on the baseline, so an emoji line doesn't jump: on Windows, Segoe UI Emoji stands 0.15 em off the UI font. Other fallback faces there may stand as far off and grow their lines; Windows is untried. Rich text sizes its lines by its own runs, not by fallback fonts.
  - **Selection.** A selection across a direction change highlights one span per line, from its leftmost to its rightmost edge.
  - **LCD antialiasing** takes three draws where one would do with dual-source blending, which the bundled wgpu lacks. It is off on Linux unless `IODINE_SUBPIXEL` turns it on, and it has been checked on Windows only through its tests, not by eye yet.
- **Text input:**
  - **Rich text** has character formats only: no paragraph formats (alignment, lists, indents), links or images. Text pasted from other apps comes in plain, HTML or not, though a copy gives them HTML. A format change inside a right-to-left word allows a line break there. `RichTextArea` takes no bound signal: read formats from `Formatting.Runs`. Page Up and Page Down move by rows of the area's own text size, whatever sizes the lines hold.
  - **Input methods.** A real input method has not been tried by hand, only through composition events. The caret's affinity is not kept through the input method's own cursor moves.
  - **Selection.** A selection across a direction change in a text area highlights one span per line, as in selectable text.
  - **Caret moves** repaint the visible lines (about 110 µs at 30 lines) where moving the caret's quad would do.
  - **Undo.** Undo is per editor, with no window-wide history.
- **Services:**
  - **State styles.** Their functions are not bindings (see [state styles](docs/design/services.md)): a signal one reads does not restyle the node, though a theme switch, the app's or a provided one, works them out again.
  - **Keymaps** are one per window, set by the app. A keymap file can only name actions registered in code.
  - **Drag and drop.** A drag held over the window from another app lights a node that takes files or text whatever its filter says, since the OS says what it holds only as it drops. Dragging out works on macOS and Windows, not on Linux, and has been tried on macOS only by its parts (see [the decisions](docs/design/shell.md)); the dragged image is the system's icon, not the app's preview.
- **Timing:**
  - **Frame time.** Animations read the time `Draw` starts, not the display's predicted present time, so motion can show up to a frame of jitter when frames are uneven.
  - **Transitions** move between matrices, so a full turn is the same as none: spin with an `Animated<float>` or a frame callback. Sizes move only between two lengths of one kind.
  - **Loading boundaries** wait only for `Resource`s: a task awaited in a handler holds none up.
  - **Frame callbacks** are per thread, not per window: one keeps every window on that thread drawing.
- **Drawing:**
  - **Transforms.** The first change after a node is drawn repaints once, to give it a live layer. Nothing inside a live layer is culled, so a large subtree that turns draws all of it every frame, in view or not.
  - **Paths** are rasterized on the CPU into the shared atlas. One covering more than half the atlas (about 1,450 px square at 2048²) is not drawn, and a large path under a turn or scale can show faint seams between its pieces. A path whose size changes every frame rasterizes every frame and fills the atlas, which is then emptied.
  - **SVG** is a subset: no patterns, markers, images, `use`, `textPath`, filters or CSS selectors, and no clip or mask inside a clip path or mask. A group's opacity, clip or mask applies to each shape in it rather than to the group composited as one; they differ only where its shapes overlap. Text takes the first of a list of positions, not one per character, and lays out left to right (right-to-left runs are ordered within themselves). A colour glyph (an emoji) draws only the outline its font has, often none.
  - **Images.** Colour profiles made of lookup tables are not read, and their pixels are taken as sRGB. Wide-gamut colour is clipped to sRGB, the space everything is drawn in. An animated GIF decodes all its frames when it is loaded, so a long, large one takes their memory (width × height × 4 bytes a frame). Animated PNG and WebP are not read.
  - **Scrollbars** under a transformed node draw but cannot be dragged.
  - **The GPU device.** A lost device (a driver reset, a GPU removed) is not recovered, and nothing reports it to the app. The device gets WebGPU's default limits, so a window wider or taller than 8,192 device pixels is drawn at 8,192 and stretched to fit, and after one frame of more than about a million quads (128 MiB of storage) the window draws blank from then on.
  - **Overlays** report their layout position from `WindowPosition`, not where snapping moved them.
  - **Backdrop blur** ends the render pass at each backdrop and blurs what is under it, about 0.07–0.09 ms of GPU time a backdrop at 2× on an M5 Pro, so dozens in one window cost a frame's budget. It blurs only what the window drew: under a transparent window or the material, the desktop behind isn't blurred, and a blur that reaches the window's edge repeats its last pixels. A layer that turns or skews it blurs the box around it, clipped to its shape.
- **Layout:**
  - **Grid** is a subset: no `grid-auto-columns` (columns past the list are auto), no column-major flow, and no negative line numbers, `span name` or `name n`. Auto tracks share spare space equally rather than by how far each is from its limit, and `JustifyContent: Stretch` does not stretch auto columns. A subgrid uses its parent's gaps and does not see its parent's line names; a subgrid that shares rows but has its own fill columns sizes them as if one fits; a subgrid nested in a subgrid's own (unshared) axis is sized approximately.
  - **Flex.** An item's automatic minimum is its content's narrowest size only in the simple cases; `min-content` of nested flex rows is approximated by laying them out with no room.
  - **Sticky boxes** are placed as the window paints, so the accessibility tree and `WindowBounds` give where layout put them, not where they stick, and a virtual list's rows can't hold a section's heading for the rows after them. A sticky box takes the path nodes with effects take: a list's scroll frame took 5.9 µs under Native AOT with its section headings sticky against 5.4 without, and 5.2–5.3 against 4.7–5.0 under the JIT.
  - **Elastic ends** follow a trackpad's precise scrolling, not a drag on a `.DragScroll()` view or the keys, and only macOS says which scrolls are momentum: elsewhere a stretched view springs back 80 ms after the last scroll, and momentum stretches it like fingers do. Pinches come from SDL, which reports them on macOS; elsewhere they are untried.
  - **Virtual lists.** Rows are reused, so state a row keeps of its own (a text field's text, a hover) travels to the next item it shows: keep it in the items or a `RowState`. Focus doesn't: a focused row that scrolls out or is given another item gives up focus, to the nearest node holding it that can take it, unless a list moves focus to the row now showing the item. Tab reaches only rows that exist. A list of a new length forgets measured heights. The list needs a bounded height (or width, sideways), and its gap is ignored. `RowState` keeps a value for every item set away from the initial one until it is reset, including items no longer in the list.
- **Accessibility:**
  - **Tried with AppKit, not with a voice.** The macOS adapter is checked through AppKit's accessibility API in process (`--access-check`), but VoiceOver itself hasn't been run against it by hand.
  - **Windows and Linux.** The UI Automation and AT-SPI adapters are written but untried. Linux's `libaccesskit.so` isn't shipped: the release's is a 23.6 MB debug build. CI strips it for its own run, where the adapter's tests use it, but until the stripped library is committed a Linux app runs with no adapter. The release has no 64-bit Arm build for Linux at all.
  - **A value read only by accessibility.** A value an accessibility function reads that changes without anything being drawn (a checked state whose box looks the same) is sent with the next frame that draws.
  - **A scroll container reads as a plain group** until it is first scrolled: the store marks a node as one only when it keeps a scroll offset for it.
  - **Text outside fields** is named per node: a label or a paragraph is read whole, not as runs a screen reader can move through by character. Fields and areas send runs.
- **DevTools:**
  - **Edits are the live node's.** A binding or state style that writes the same property later writes over an edit. On a node with state styles, an edit changes its base style, so a hover style still shows while hovered. A property not in the list (a grid's tracks, a shadow, an outline, a gradient) shows only in the inspector's panel, read-only. Colours don't step.
  - **Copy as code** writes a margin or radius with four different sides as a comment, since no builder sets them in one call.
  - **The graph view** goes back at most six columns and shows at most 60 boxes; a computation reading something already shown points back to it. A selector key shows as one, with no value. Sites and run counts start when recording starts, so a signal made before shows only its name, if it has one.
  - **One thread.** DevTools looks at a window on its own thread. Run counts are per thread's graph.
  - **The tree** is read again in full on each catch-up, which is fine for thousands of rows open but not for a hundred thousand.
- **Popups:**
  - **Inside the window.** A popup is placed and kept within its window, never past its edges: a menu near the bottom of a small window flips or shifts rather than hanging below it, as a native popup window could.
  - **Transforms.** A trigger's place is read without the transforms around it, so a popup beside a turned or scaled trigger sits where the trigger would be unturned.
  - **Tried through tests.** Tooltips, popovers, preview cards and toasts are driven by pointer, keys and focus in the test window; they haven't been used by hand in a running app yet.
  - **Toasts reach the stack by F6.** Tab in page order passes over the viewport, which Base UI's guards would stop at.
  - **Filterable submenus.** Only a menu at the top can have a filter field; a submenu of a filtered menu is a plain one.
- **Building blocks:**
  - **Conventions.** The Windows and Linux presets are written from those platforms' guidelines and untried there. iOS and Android are presets for touch, for later. macOS's Keyboard Navigation setting is read once, at start.
  - **Forms** have no fieldset or form-wide error summary part yet, and a field joins the form it is built in, so a field moved to another form keeps the first.
- **The Mac skin:**
  - **Not every control yet.** There is no Mac secure text field yet, though the framework now has `SecureField`, nor a menu bar drawn in the window, which a Mac app gets from the OS (`NativeMenuBar`).
  - **Glass and materials.** Menus are drawn flat in AppKit's fallback colours, without the glass macOS 27 draws them with, and the sidebar's translucent materials aren't drawn. Menus open and close at once, without AppKit's fade.
  - **The accent** is read on macOS only; elsewhere it is AppKit's blue unless the app picks one.
  - **A menu's highlight** wasn't compared with AppKit's, which couldn't be photographed (see [the decisions](docs/design/skins.md)).
  - **Shortcuts** show in a menu but aren't told to assistive technology.
  - **Compared by eye.** The skin was matched against AppKit's renders side by side, at the same scale, in both modes; no test compares their pixels.
- **Native shell:**
  - **Windows and Linux are untried.** The Windows menu bar, dialogs, tray, notifications, drag out and clipboard by MIME type are written but haven't run; nor has anything on Linux, where tray icons need a StatusNotifier host and dialogs a portal or zenity.
  - **Linux has no menu bar,** which waits for an in-window one among the components.
  - **Notifications on macOS** need an app bundle, so they don't show under `dotnet run`. Pressing a notification's action has been checked through SDL's event layout, not yet by hand.
  - **Menus** are per window and built whole when set: a changed list of items means setting the bar again. Only a single keystroke can be a macOS key equivalent; a sequence shows no shortcut there.
  - **Windows.** A transparent window or the material needs a surface that keeps alpha: on Windows, wgpu's surface on a window handle doesn't, so both are untried there and may draw opaque. A double click on a drag region hasn't been checked automatically on macOS: AppKit only delivers a posted click to the active app, and a check run from a terminal can't make itself active. Full screen isn't checked automatically either, as it moves the screen to a Space of its own. Linux does nothing on a double click.
- **Hot reload:** a rebuild starts the root function's own state again, so what an app wants kept goes outside it. An edit to code that ran only before the window was built (the app's startup, a model's constructor) takes effect at the next start, not at the rebuild. Edits the runtime can't apply in place (a new field on an existing class, a changed signature) need a restart, as for any .NET app.
- **Platform:** every window runs on one thread (on macOS, the main thread, which opening a window elsewhere now says). Only macOS has run: the Windows (HWND) and Linux (X11, Wayland) surface paths are written but untried. A CI workflow builds and tests on all three, with GPU tests off on Windows runners (see [Continuous integration](docs/design/tools.md#tools-accessibility-testing-the-inspector-and-idle-memory)). Live resize, a real input method and trackpad scrolling haven't been tried by hand. Per SDL's source, trackpad deltas arrive at the scale GLFW used, so scrolling should feel unchanged. Keys are named by position (`Key.Z` is the key there on a US layout), as before, so shortcuts on other layouts follow position, not label.
- **Memory:** the signals store's arrays shrink when the app calls `UI.TrimExcess()` or the thread has been idle for a while, and only down to the highest live slot. A small window still open after a large one closes can hold more than it needs: graph records and text runs are reused last-freed-first, so its records sit in high slots. In the idle-trim test, a small window kept 4.1 MB of a 27.5 MB thread.
- **Testing:** benchmarked only on macOS/Metal. Unit tests cover the signals model; the GPUI model is checked end to end by `verify`.
