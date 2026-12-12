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

`--access-check` opens the services page and reads it back through the OS's accessibility API, as a screen reader would, then presses buttons through it and checks the app saw the presses (macOS; see [the platform adapter](#tools-accessibility-testing-the-inspector-and-idle-memory)).

`--services` shows the framework services (signals only): a board whose cards drag between columns, with a preview under the pointer and the column beneath lit up; colours from theme tokens that follow the OS, or the System, Light and Dark buttons; buttons styled by hover, press and keyboard focus; shortcuts from a keymap (**⌘N** adds a card, **⌘K** then **⌘T** switches the theme); a Clear done button disabled while Done is empty; and a panel inside an error boundary that can be broken and retried. **Esc** cancels a drag, and otherwise quits. Its [menus](#native-app-shell-menus-dialogs-the-tray-notifications-and-drags-between-apps) dispatch the same actions, with File > Export Board… saving the board through the OS's save dialog. Text or files dragged in from other apps become cards, and a card dragged out of the window carries its title to any app that takes text.

![services](docs/services-signals.png)

On every signals page and the signals table, **⌥⌘I** (Ctrl+Alt+I elsewhere) opens [DevTools](#tools-accessibility-testing-the-inspector-and-idle-memory) in a window of its own and picks a node in the page; **Esc** stops picking before it quits. Run the demo with `IODINE_DEVTOOLS=1` to have the reactive graph keep where each signal was made and how often each computation runs from the start, not only from when DevTools opens. Run it with `dotnet watch run --project samples/Iodine.CSUI.Demo -- --services` to have each saved edit rebuild the page in place ([hot reload](#tools-accessibility-testing-the-inspector-and-idle-memory)).

```bash
dotnet run -c Release --project samples/Iodine.CSUI.Playground
```

The playground is a window of its own for trying everything by hand: each feature of the framework, and every headless family, on 25 pages with controls that change what they show (signals, text, editing, drawing, layout, lists, drag and drop, collections, forms, motion, services, the native shell, accessibility and tools; then buttons, choices, displays, disclosure, inputs, popups, menus, pickers and toasts; then the [Mac skin](#skins-iodinecsuiskinsmac), every control in light and dark side by side). **⌥1** to **⌥9** jump between pages, **F6** takes focus to the toasts, and **⌥⌘I** opens DevTools on whatever is showing. `--check` visits every page with the pointer and Tab, prints anything that threw and quits; `--shots DIR` draws every page off screen, whole, into PNGs (`--light` for the light theme). A macOS publish (`dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/playground`) also makes `Iodine Playground.app`, from which notifications show.

The demo also publishes as a Native AOT executable (about 4 MB, plus `libSDL3`, `libwgpu_native`, `libHarfBuzzSharp` and `libaccesskit`). On macOS the publish also makes `Iodine Demo.app`, which notifications need; `--notify-check`, run from inside it (`"out/demo/Iodine Demo.app/Contents/MacOS/Iodine.CSUI.Demo" --notify-check`), shows, replaces and removes notifications. Iodine's own assemblies and the SDL bindings produce no trim or AOT warnings. The six remaining warnings come from Silk.NET's native-library path probing for WebGPU and are harmless when the libraries sit next to the executable.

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
- `shell` opens a real window and checks the native shell through the OS: the menu bar as AppKit holds it, items chosen by AppKit's own calls and by a ⌘N posted as the OS would, save and open sheets, a tray's entries clicked through SDL and following signals, and what a drag out of the app hands AppKit. It runs before the bench's headless GPU starts.
- `tools` times the accessibility tree and its diff, test steps, an idle trim, the inspector and DevTools, writes `bench-results/tools.md`, and renders the inspector over the services page to `bench-results/inspector.png` and DevTools on it to `bench-results/devtools.png` and `devtools-graph.png`.
- `components` times the headless primitives (building toggle and radio groups, the arrow keys, presses of toggles, switches and check boxes, a parent check box, a moving progress bar and meter, a part opening and closing, typeahead), each with the frame it causes, and writes `bench-results/components.md`.
- `skins` times the Mac skin's controls, each beside the same interaction on the bare headless control under it, so the difference is what the look costs, and writes `bench-results/skins.md`. Like `components`, it takes `--alloc-check`.
- `dotnet test -c Release` runs the reactive-core tests, the zero-allocation gate and the leak checks (see [Tests](#tests)). The gate needs Release: a Debug build turns off the JIT optimizations it measures, and steady frames that change text then allocate.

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

**Packages and namespaces.** An app references `Iodine.CSUI`, which brings `Iodine.CSUI.Core`, and writes `using Iodine.CSUI;` and `using static Iodine.CSUI.UI;`. Tests add `Iodine.CSUI.Testing`. The names follow the pattern of the other Iodine projects: this framework's own packages are `Iodine.CSUI.*`, and another Iodine product adapted to it is `Iodine.<Product>.CSUI`. The headless primitives are `Iodine.Headless.CSUI` ([Headless primitives](#headless-primitives-iodineheadlesscsui)), beside `Iodine.Headless.Blazor`; the validation adapter is `Iodine.Validation.CSUI`; and each platform's look is a library of its own, `Iodine.CSUI.Skins.Mac` first ([Skins](#skins-iodinecsuiskinsmac)).

> **Decisions for the names**
> - *Kept: one namespace, `Iodine.CSUI`, for the core and the framework.* No type names clash between the two assemblies, and an app needs one `using`.
> - *Changed: nothing stays in the bare `Iodine` namespace.* C# looks in a namespace's parents before a file's `using`s, so types in `Iodine` would come before the imports of any code under `Iodine.*`, another Iodine project's included. The rename showed it within this repository: under `Iodine.CSUI`, the samples' constants class `Theme` lost to the framework's `Theme`, and GPUI's `Context<T>` to the framework's context type. The samples' class became `AppTheme`, and the GPUI sample imports GPUI inside its namespace, where imports come first.

## Shared foundation

**Rendering** follows GPUI's design.

- Painting produces a `Scene`: flat lists of primitives in device pixels. There are five kinds:
  - quads: rounded rectangles with per-side borders, rendered as an SDF in the fragment shader, filled with a colour or a gradient
  - shadows: blurred rounded rectangles using Evan Wallace's closed-form Gaussian approximation
  - glyph sprites: coverage sampled from an R8 atlas and tinted with the text colour (rasterized paths draw this way too)
  - colour glyph sprites (emoji): premultiplied colour sampled from an RGBA atlas
  - images: premultiplied texels sampled, with mipmaps, from image pages
- Three small tables sit beside the primitives: layers (a transform and an opacity), clips (rounded rectangles) and gradients. A primitive names its layer and, if a quad, its gradient. See [Drawing](#drawing-layers-clips-images-paths-and-scrolling).
- Each primitive gets a draw order one higher than the highest-ordered earlier primitive it overlaps. A grid of 128 px cells replaces GPUI's bounds tree.
- Primitives of each kind are sorted by draw order. The sorted lists are cut into the longest runs that don't interleave with another kind.
- Each run is one instanced draw of a 4-vertex strip. The vertex shader reads its instance from a storage buffer.
- The result: the 1,000-row table takes 2 draw calls, and the 10,000-cell grid takes 1.
- A finished scene can be edited. `RestyleQuad` changes a quad's colours, borders and corners in place, both in the list and in the sorted copy the GPU reads, as long as its bounds and clip stay the same. The renderer then uploads only the edited range, if its buffers already hold that scene.

**Text.** Shaped by HarfBuzz, with system font fallback, colour emoji, bidi and wrapping; [Text](#text-shaping-fonts-and-paragraphs) has the details. GPUI's views get shaped lines from a cache that evicts a line unused for a whole frame. Signals keeps characters, glyphs and line breaks in arenas, with no object per line (see [Prototype B](#prototype-b-signals)).

**Layout.**
- One flexbox implementation for both models: row/column, grow/shrink/basis, gap, padding, margin, border, align/justify, absolute positioning, and scrolling overflow.
- Layout nodes are 92-byte records in one array inside a `LayoutTree`, addressed by integer id, with children as linked lists. The records hold no references, so a tree of any size is a handful of objects for the GC to look at. The extent of a scroll container's content, which only scroll containers need, is kept in a side table.
- GPUI rebuilds its tree every frame and clears it in one step. Signals keeps one long-lived tree, frees subtrees as they leave, and reuses their slots, lowest first. That keeps live nodes packed at the front of the arrays and puts a new subtree in ascending order, so walks read memory mostly forwards.
- Each node keeps its latest size answer and its latest full layout, and a box holding others up to seven earlier size answers, taken from a pool as it is asked under more constraints. A box asked its size with both sizes given answers at once. Boxes sized by what they hold, nested to any depth, lay out in time that grows with their number ([Layout](#layout-wrapping-grids-aspect-ratios-and-virtual-lists)). Invalidation walks up to the root.
- A tree can also keep each node's *ink*: everywhere its subtree can draw, which can reach outside its box. Signals uses it to skip subtrees that cannot be seen. GPUI's trees don't keep it.

**Input.** Events are values: `MouseMoveEvent`, `KeyDownEvent`, `TextInputEvent` and the rest are `readonly record struct`s, and `InputEvent` is a union of them (see [Input events](#input-events-a-union-that-does-not-box)). A mouse move arrives every frame while the pointer moves, so delivering one must not allocate. Every event carries the modifier keys held; key repeat and double- and triple-click counts come from the OS, at the user's own settings ([Platform](#platform-windows-and-the-event-loop)).

**Styling.** Both models use one fluent API with GPUI's method names, for example `Div().Flex().ItemsCenter().H(28).Px(16).BorderB(1).HoverBg(c)`.
- A node's style lives in a shared `StyleTable` and the node holds its id.
- Signals deduplicates styles when a node is attached, so every row of a table points at the same few entries.
- A bound background (`.Bg(() => …)`) is per-node state, so it lives on the node and overrides the style's. Selecting a row or recolouring every cell of a grid therefore never touches the style table. A text colour set with `SetTextColor` or bound to a theme token lives on the node in the same way.
- Any other change to a shared style gives that node its own copy first (copy-on-write). A copy changed through a setter such as `SetTextColor` rejoins the shared entry when it becomes identical again.
- GPUI rebuilds its elements every frame, so each node gets a fresh private copy, as before.

## Prototype A: GPUI's context model

`App` owns the state of every entity. `Entity<T>` is a typed handle, not a reference.

- **Reading and writing.** You read with `entity.Read(cx)` and write with `entity.Update(cx, (state, cx) => …)`.
- **Leases.** For the duration of an update, the state is leased out of `App`. A nested update or read of the same entity throws. GPUI panics in the same case. This rule is what makes "`&mut T` plus a context" safe without a borrow checker.
- **Notify, events and observers.** `cx.Notify()` means "my rendered output may have changed". `cx.Emit(e)` sends a typed event to subscribers. `cx.Observe(other, …)` runs when another entity notifies.
  - All three are queued as effects and flushed when the outermost update returns.
  - Notifications are deduplicated, so a burst of changes notifies each observer once.
- **Views.** Views are entities that implement `IRender<T>`. `Render` returns a new element tree. A child view is embedded either inline with `entity.View()` or with caching through `entity.Cached(style)`.
- **Frame pipeline.** Each frame runs four phases:
  1. **Request layout:** build elements and layout nodes.
  2. **Layout:** compute the flexbox.
  3. **Prepaint:** compute bounds, hitboxes and scroll offsets.
  4. **Paint:** emit primitives and register mouse listeners for this frame.
- **Input.** Input is hit-tested against the hitboxes and listeners from the last frame.
- **Listeners.** A listener that needs its view's state is wrapped with `cx.Listener(...)`, which leases the entity when the event fires.
- **Dirty tracking.** `Notify` dirties the view and every view it was rendered inside. The window records the parent of each view.
- **Caching.** `Cached(...)` is GPUI's `AnyView::cached`.
  - The view becomes a fixed-size layout leaf for its parent and lays itself out as its own root.
  - If the view wasn't notified and its cache key (bounds, content mask and text style, as in GPUI) is unchanged, the window replays last frame's hitboxes, listeners and scene primitives by index range instead of rendering.
  - A fresh render inside a cached view forces its whole subtree to render fresh.

```csharp
public sealed class CounterView : IRender<CounterView>
{
    public int Count;
    public Element Render(Window window, Context<CounterView> cx) =>
        Div().Flex().ItemsCenter().Gap(10)
            .Child($"Clicks: {Count}")
            .Child(Button("+1", cx.Listener<ClickEvent>((self, _, _, c) => { self.Count++; c.Notify(); })));
}
```

## Prototype B: signals

- **`Signal<T>`** is a value cell. Reading `.Value` inside a computation subscribes that computation to it.
- **`Memo<T>`** is a cached, lazily evaluated derived value.
- **`Effect`** runs a side effect.
- **Propagation** is push-pull with three colours.
  - A write marks direct observers *dirty* and everything further downstream *check*.
  - Effects then pull. A *check* node first brings its sources up to date and re-runs only if one of them actually changed.
  - This is glitch-free: nothing sees a half-updated graph. It also stops at memos that recompute to the same value.
- **Ownership.** Every computation belongs to whatever was running when it was created. Re-running or disposing an owner first disposes everything it created and runs its `OnCleanup`s.
- **Batching.** `Batch`/`BatchScope` group writes so that effects run once at the end.
- **From `UI`.** What a component uses is on `UI` as well as `Reactive` (`Signal`, `Memo`, `Effect`, `Batch`, `BatchScope`, `Untrack`, `OnCleanup`, `Root`), so a file with `using static Iodine.CSUI.UI` needs nothing else.
- **`Selector<TKey>`** is Solid's `createSelector`. `IsSelected(id)` subscribes to a single key, so changing the selection re-runs 2 row effects instead of 1,000. **`SetSelector<TKey>`** does the same for a set of keys (an `ImmutableArray<TKey>`): `Contains(id)` subscribes to one key, and a new set re-runs the effects of the keys that came or went.
- **`For(each, map)`** reconciles a keyed list:
  - It skips the common prefix and suffix and matches the middle by key.
  - It moves existing nodes instead of rebuilding them.
  - It disposes the owner of each removed row.
  - Its diff works in scratch buffers shared by every list of that item type on the thread, then copies the result into the list's own storage. A reorder or removal allocates nothing beyond the list the app hands it, even in a window that has never reordered before.
- **`Show(when, then)`** renders content conditionally.

**The graph is stored as data, not objects** (`Graph` in `Reactive.cs`):
- `Memo<T>`, `Effect` and `Owner` are `readonly struct` handles (an index and a generation) into per-thread arrays. Disposing frees the slot and bumps its generation, so a stale handle is detected rather than silently pointing at whatever reused the slot.
- Each dependency edge is a record in a `Link[]` array, on two intrusive doubly-linked lists: the subscriber's dependencies and the source's subscribers. Subscribing and unsubscribing are O(1).
- While a computation runs, a cursor walks last run's dependency list (the scheme alien-signals uses). A read that matches the next link just advances the cursor, so a computation that reads the same things in the same order touches no allocator; links left after the cursor are dropped.
- Memo values live in typed arrays, one per value type, so a `Memo<float>` never boxes.
- Owner trees, cleanup lists and the effect queue are integer-linked too. Creating or disposing a computation allocates no object of its own, and the collector sees a few large arrays instead of thousands of small objects.
- A graph record is 72 bytes. What few nodes have lives in side tables: cleanups, which only the owners of a `For` or `Show` register, and the apply function of a binding to an object (a list, a branch, a selector). A binding to a UI node keeps its apply function in the record's target field, which it does not otherwise use.
- `Signal<T>` is the one exception: it stays a small GC object. Data-model signals, such as a row's label, outlive any UI scope, and a pure handle would leak unless something freed it. A signal joins the graph only while something observes it and leaves with its last observer.

The UI function runs once and builds retained nodes. **The nodes are stored as data too** (`UiStore` in `Nodes.cs`):
- `Node` is a `readonly struct` handle into the thread's node store, like `Effect`, and it carries the store, so its methods reach it without a thread-static lookup. The framework's own lists of nodes (the restyle queue, list items, the window's pointer paths) keep only the index and generation. A node's links, style id and layout results are a record in the shared `LayoutTree`. What only signals needs sits in arrays indexed by the same id: a 16-byte record (flags, the repaint that last drew the node, and its quad in that repaint's scene), and click handlers in their own array. Data few nodes have lives in side tables: bound backgrounds, scroll offsets, mouse-down and hover handlers, and the child plans of nodes that host `For` or `Show`.
- No node keeps its bounds. A repaint leaves a hitbox, the node and its bounds clipped as drawn, for each interactive node it draws, and input is tested against those, as in GPUI. Rows scrolled out of view leave none, so a hit test reads only what is on screen. A click needs its node under the pointer at both press and release.
- Creating a row allocates no node objects. The store fills 7 records, and the row's styles are the shared ones.
- `For` frees a removed item's subtree, `Show` frees the branch it replaces, and disposing the window frees the rest. A handle to a freed node reports `IsAlive` as false and throws if used. A binding whose node has been freed stops applying.
- The arrays belong to the thread. They grow by half when full and keep their size when a window closes, so the next window on the thread reuses them. `UI.TrimExcess()` gives back what lies above the highest live slot in each, all of it once the thread's windows are closed, and `UI.ReservedBytes` reports what the thread holds. [Per-row memory](#per-row-memory-smaller-records-less-headroom-explicit-trim) explains why closing a window does not trim.

**Text is stored as data too** (`TextArena`, and the text part of `UiStore`):
- A text node's characters, its shaped glyphs and, once it wraps, its lines sit in three large arrays (`SlotArena<char>`, `SlotArena<ShapedGlyph>`, `SlotArena<TextLine>`). There is no string and no shaped-line object per node.
- Each node owns one run in each array it uses. Its capacity comes from size classes, two per power of two (4, 6, 8, 12, 16, 24 and so on), so no run is more than a third empty. Freed runs wait on a free list for their size. Text that changes length keeps its run, or trades it for a freed one of the new size; it moves only when it outgrows the run or shrinks to a quarter of it. The arrays grow by half, and once every run is freed the arena starts again from the front.
- A glyph is 16 bytes: pen position, the character it came from, offsets in 1/64 px, glyph id, font slot and bidi level. A text that fits on one line keeps no line records. A text node's layout payload indexes a record with the three runs, and once shaped its font size, line height, ascent, width, widest line and the width it was wrapped at.
- Setting text compares the new characters with the stored ones, and identical text changes nothing. Different text is copied in and marked unshaped. Layout shapes it once, straight into the arena, and paint reads the glyphs from there.
- `Text(t => t.Append($"Clicks: {count.Value}"))` writes through a C# interpolated-string handler into a buffer on the store. Values format through `ISpanFormattable`, so numbers never become strings, and a change of count allocates nothing. `Text(row.Id)` formats a value straight into its node.
- `node.Text` still reads and writes strings. Reading makes one, for tests and tools; `node.SetText(span)` writes from any span.

A binding such as `.Bg(() => …)` or `Text(() => …)` is an effect that calls a setter on its node.
- `Reactive.Bind(node, compute, static (node, value) => …)` keeps the node handle in the effect's own record, so a binding costs only the caller's `compute` lambda.
- `Reactive.Bind(node, state, static (node, state) => …)` hands its lambda an object the caller already has, such as the record of a list's row, so the bindings that share it need no closure at all.
- `Text(signal)`, `Bg(signal)` and `For(signal, map)` bind a signal directly, with no closure at all.
- **A value styles, a function binds.** A style method given a value sets the style once: `.Bg(red)`, `.Hidden(true)`. Its twin given a function or a signal binds it: `.Bg(() => …)`, `.Hidden(() => …)`, `.Bg(t => t.Surface)` for a theme token. The twins work on any styled node, a `VirtualList` included (`IStyledNode`).

A setter marks the window dirty in one of three ways:
- *Layout dirty*, for text, size or visibility changes. Layout caches are invalidated from the node up to the root.
- *Paint dirty*, for a text colour that an editor or content under the node draws with (an SVG can fill with it).
- *Restyle*, for a box's background or border colour, for hover, and for a text colour that only text under the node draws with. The node, or those text nodes, is queued for its window. A text colour nothing under the node draws with costs no frame at all.

Each frame re-runs layout only when it is dirty. If layout or paint is dirty, the frame repaints: it walks the retained tree, skips subtrees that cannot reach the visible area, and builds a new scene. Otherwise it applies the restyle queue to last frame's scene in place. No tree is allocated per frame, and a window where nothing changed skips the frame.

```csharp
Node RowNode(Row r) =>
    Div().Flex().ItemsCenter().H(28).Px(16).HoverBg(Theme.RowHover)
        .Bg(() => _isSelected.IsSelected(r.Id) ? Theme.Selected : Rgba.Transparent)
        .OnClick(_ => _selected.Value = r.Id)
        .Child(Div().W(72).Child(Text(r.Id)))                // an int, formatted into the node
        .Child(Div().Flex1().Child(Text(r.Label)));          // Signal<string>: bound directly

Div().Flex1().FlexCol().OverflowYScroll().For(_rows, RowNode)
```

## Input events: a union that does not box

C# 15 (.NET 11) adds unions. A `union Pet(Cat, Dog);` declaration lowers to a struct with one `object` field, so a struct case is boxed every time a union value is made: 24 bytes per event, measured. An event stream that must not allocate cannot use that form.

The language also accepts a hand-written union, and `InputEvent` is one:
- It is a struct marked `[Union]` that implements `IUnion`. It has a constructor per case and a `TryGetValue(out T)` per case.
- The cases' fields share one flat layout (positions, key, button, modifiers, a click count or a code point, a kind byte, and one string for the two cases that carry text: an input method's composition and a dropped file's path), so an `InputEvent` is 40 bytes. The string is a reference, not a box: no case is boxed to store it.
- The compiler's union patterns call `TryGetValue`. `switch (e) { case KeyDownEvent { Key: Key.Enter }: … }` matches without boxing and is checked for exhaustiveness like any union. `IUnion.Value` exists for the interface and does box; nothing in the framework calls it.
- On .NET 11 it implements the runtime's own `IUnion`. On .NET 10, where the language feature works but the types are missing, `src/Shared/UnionPolyfill.cs` supplies internal copies, so both builds compile the same patterns.
- It implements `IEquatable<InputEvent>`, so comparisons and collections never fall back to `object.Equals`.

The cases are the pointer (move, down, up, wheel), keys (down, up), text (typed, and `CompositionEvent` while an input method composes), and the window (`PointerLeaveEvent`, `WindowFocusEvent`, `FileDropEvent`). `SignalWindow.Dispatch(InputEvent)` is one such switch over them. It returns whether anything took the event, so an app can give keys nobody took to its own shortcuts.

## Keyboard, focus, text fields and text areas

**Focus.** A window has at most one focused node.
- `.Focusable()` makes a node a Tab stop that takes focus when pressed. So does a click handler: a node with `.OnClick` is a button, which Tab reaches and Enter and Space click. `.Focusable(false)` takes that back, for a surface only the pointer uses, such as the backdrop behind a dialog. Pressing focuses the innermost focusable node under the pointer; pressing anywhere else clears focus.
- **Tab** and **Shift+Tab** walk focusable nodes in tree order, skip hidden subtrees and wrap at either end. They move focus only when no handler took the key. Which nodes they reach follows the [platform's conventions](#building-blocks-platform-conventions-collections-selection-and-forms): every control on Windows and Linux, and on macOS only text fields and lists unless Keyboard Navigation is on in System Settings.
- `node.Focus()` focuses a node. Called while the tree is still being built, it takes effect when the window mounts.
- `.OnFocus(focused => …)` hears gaining and losing it. A focused node that is removed simply stops being focused.

**Key routing.** A key goes to the focused node's `.OnKeyDown` first, then to each ancestor's, until a handler returns true. With nothing focused, only the root is asked. Text typed (`.OnTextInput`) follows the same path. A text field handles its own keys before its handlers see them, and passes on the ones it does not use: **Enter**, **Escape**, **Tab** and unknown shortcuts. A text area keeps **Enter** for a new line.

**Activation.** A focused node with a click handler is clicked by **Enter** and **Space** that no binding or key handler took, as a native button is: Enter clicks it, and Space clicks it when let go, in its `Active` style while held. A held key clicks once. Focus moving away, or the node being disabled, while Space is down cancels the click. Like Tab, this is the window's default for a key nobody wanted, so a node's own `.OnKeyDown` can give Enter another meaning (a row that selects on click and opens on Enter). Neither key clicks with a modifier, in a text field, or on a disabled node. A button needs only `.OnClick(…)`.

**Pointer capture.** A press on a text field, or on a node with `.OnMouseMove`, captures the pointer until release, so a drag keeps reaching it outside its bounds.

**Text fields.** `TextField(signal, placeholder)` is a single-line field bound both ways to a `Signal<string>`. `TextField(text, placeholder, changed: span => …)` reports each edit as a span of the field's own characters, so typing makes no string.
- The caret moves by grapheme cluster, so an accent and its letter, a surrogate pair or a joined emoji family is one step and one deletion (`TextBoundaries`, from the runtime's grapheme data).
- Word moves and deletes: **⌥** on macOS, **Ctrl** elsewhere. Line moves: **⌘←/⌘→** on macOS, **Home/End** everywhere.
- Selection by **Shift** with any move, by dragging, a double click (word) or a triple click (line). `node.Selection` reads it, `node.Select(anchor, caret)` sets it.
- Cut, copy, paste and select all with **⌘** on macOS, **Ctrl** elsewhere, through the host's clipboard (or the window's own, `SignalWindow.Clipboard`). Pasted line breaks and tabs become spaces.
- Undo with **⌘Z**, redo with **⌘⇧Z** (**Ctrl+Z**, **Ctrl+Shift+Z** and **Ctrl+Y** elsewhere).
- The field is a focusable box holding a text node, so it is styled like any node: `TextField(name).W(280).Bg(…)`. Its colours come from its theme (`TextFieldColors.FromTheme`) and follow it when the theme changes, a theme provided to its subtree included; a background or border the app sets on the field stays. Pass `colors:` to fix them instead.
- Its characters live in the text arena like any text node's. An edit composes the new line in the store's scratch buffer and copies it into the node's run. The caret and selection are drawn as two quads during the field's paint, under and over its glyphs. A line wider than the field scrolls to keep the caret in view.

Typing, moving the caret and drag-selecting allocate nothing, enforced by the zero-allocation gate. A field bound to a `Signal<string>` makes one string per edit for its signal, by design.

**Text areas.** `TextArea(signal, placeholder, rows)` and `TextArea(text, placeholder, rows, changed: span => …)` work like the fields but hold many lines. Text wraps at the area's width, and the area scrolls: with the wheel, and to keep the caret in view after a key or an edit. `rows` sets the height in lines, and `.H(…)` overrides it.
- **Enter** starts a new line. Pasted line breaks of any kind become line feeds, and tabs stay.
- **Up** and **Down** move by visual line and keep the caret's column across shorter lines. **Page Up** and **Page Down** move by the visible height.
- **Home** and **End** go to the ends of the visual line, **⌘↑/⌘↓** (Ctrl+Home/End elsewhere) to the ends of the text. **⌥↑/⌥↓** move by paragraph.
- **Caret affinity.** Where a line wraps, the end of one line and the start of the next are the same index. The caret remembers which one it is at, so **End** leaves it at the end of the line it was on and a click past a line's end puts it there.
- A triple click selects a paragraph. Text that ends in a line break ends on an empty line, where the caret goes after it.

**Undo.** Each field and area keeps its own history, made at its first edit.
- **Grouping.** A run of typing is one step, as on macOS. Backspacing over what was just typed shrinks the step instead of starting another. Consecutive Backspaces join, and so do consecutive Deletes. Moving the caret, clicking, cut, paste and focus changes end a step.
- **Undoing** puts back the text and the selection as they were before the step. Redo is lost at the next edit.
- **Limits.** The newest 200 steps and 64K characters are kept, oldest dropped first. Steady typing allocates nothing.
- Setting the text from outside (code or the bound signal) starts the history over.

**Input methods.** While an input method composes (Japanese, Chinese, Korean, or an accent from a dead key), its text in progress shows in place of the selection, underlined thinly, with the part it is converting underlined thickly.
- **Not text yet.** The text in progress is not the editor's text: `node.Text`, the bound signal and `changed` don't see it, and undo skips it. The keys are the input method's while it composes.
- **Committing.** The result arrives as typed text, which replaces the text in progress and is one undo step. Losing focus while composing keeps what was composed. An empty composition cancels.
- **Placement.** The input method's candidate window opens under the caret's line, at the caret, and follows it across lines.

**The caret** blinks every 530 ms (`SignalWindow.CaretBlinkInterval`; zero keeps it solid), shows solid again after any key, click or edit, and shows only while the window is active.
- **Blinking redraws one quad.** The caret is a quad in the kept scene, and a blink restyles it in place, so the GPU receives 96 bytes and nothing is walked or laid out.
- **Moving it moves that quad.** A move with nothing selected, no text in progress and no scroll of the field rewrites the quad's bounds in place. Its draw order was taken when the field was painted as if it covered the field's whole inside, so it lands over the text and under nothing it shouldn't wherever it goes. A move that selects, composes or scrolls the field repaints.
- **Waking.** The window sets one dispatcher timer for the next change, moved only when that time moves, so an idle window with a focused field wakes twice a second and otherwise sleeps.

**Editing long text.** An edit reshapes only the paragraphs it touches and splices their glyphs in, shifting those after it. Then it breaks into lines again only from the hard break before them to the one after, and shifts the lines after that. A property test makes 3,000 random edits (two at a time on some steps) over mixed scripts, right-to-left text, emoji sequences, combining marks and every kind of line break. After each, it compares glyphs and lines with shaping and breaking the whole text afresh. `bench text` measures each operation through a window, frame included, in a 600 px area holding 200 paragraphs (98,599 characters, 1,235 lines):

| operation | JIT µs | AOT µs | allocated |
|---|---:|---:|---:|
| keystroke in the text area, frame included | 97 | 119 | 0 B |
| &nbsp;&nbsp;shaping all of that text, for comparison | 1,449 | 2,063 | 0 B |
| &nbsp;&nbsp;breaking all of it into lines, for comparison | 142 | 211 | 0 B |
| caret up or down a line, frame included | 0.30 | 0.32 | 0 B |
| undo or redo a typed character, frame included | 97 | 119 | 0 B |
| an input method's text in progress changes, frame included | 96 | 117 | 0 B |
| keystroke mid-way along a 525-character field, frame included | 9.0 | 11.4 | 0 B |

About half of a keystroke is the frame's repaint of the visible lines. A caret move repaints nothing: its quad moves in place (see [the caret](#keyboard-focus-text-fields-and-text-areas)), where the repaint took 46 µs (67 under AOT). Before these changes an edit reshaped and re-broke everything, about 1.8 ms here.

**Timing under Native AOT.** An AOT executable's timings can move by a third or more with where its code and stack happen to land, which shifts with the program's size and even with the size of the environment it starts in. One build timed a caret move here, when it still repainted, at 101 µs with one environment and 67 µs with two others, with no code reading the difference. So the AOT columns in these tables are medians of runs started with three environment sizes, and two AOT builds are compared at a dozen or more sizes, pair by pair.

**Rich text areas.** `RichTextArea(text, placeholder, rows, changed)` is a text area whose text carries formats: bold, italic, underline, strikethrough, a colour, a size and a font family, on any stretch of it.
```csharp
var doc = RichTextArea(rows: 12);
doc.Formatting.SetText("Notes\nPlain, then bold.", [new FormatRun(0, 5, new TextFormat(FormatFlags.Bold, Size: 24))]);
doc.Formatting.Toggle(FormatFlags.Italic);     // the selection, or what is typed next at the caret
doc.Formatting.SetColor(Rgba.Hex(0xC0392B));   // null puts back the area's own colour
foreach (var run in doc.Formatting.Runs) Save(run.Start, run.Length, run.Format);
```
- **Formats are differences.** A `TextFormat` holds only what a stretch changes from the area's text style: flags, and a size, colour and family that are unset by default. Text with none follows the area's style and theme as plain text does.
- **Typing** takes the format of the character before the caret; at the start of a paragraph, of the paragraph's first. A command with nothing selected sets the format of what is typed next, until the caret moves. Typing over a selection takes its first character's format.
- **Commands.** `Toggle`, `Set`, `SetSize`, `SetColor`, `SetFamily` and `Clear` act on the selection; **Primary+B**, **I** and **U** toggle bold, italic and underline. `Has(flags)` says whether all of the selection has them, for a toolbar's state. Pressing a toolbar button takes focus from the area, but the area keeps its selection, so the button applies its command and calls `Focus()` on the area to give focus back.
- **Undo.** A command is one step. An edit's step keeps the formats of what it removed, so undoing a deletion puts the text back as it was.
- **Copy and paste** within the app keep formats. Text from other apps comes in plain, in the format typing would take.
- **Lines** are as tall as their largest text needs above and below the baseline, and the caret, clicks, selections and scrolling follow each line's own height. A word whose format changes partway is shaped in parts in each part's font, but a line still breaks only where the text allows.
- **Storage.** The formats are two arrays beside the characters: where each run starts, and its format's number in a table the area keeps. An edit rewrites a few numbers and makes no objects. Shaping goes run by run, and an edit or a command that changes the font or size reshapes only the paragraphs it touches, as in a plain area; one that changes only colours or lines repaints.

`bench text` measures the same 200 paragraphs with each opening in bold, every fifth at a larger size, and an italic and a coloured stretch in most (1,200 runs):

| operation | JIT µs | AOT µs | allocated |
|---|---:|---:|---:|
| keystroke in the plain text area, frame included, for comparison | 97 | 119 | 0 B |
| keystroke in the same text with formats, frame included | 114 | 138 | 0 B |
| bold on a selected word, then off, frame included | 90 | 114 | 0 B |
| a colour on a selected word, then none, frame included | 70 | 93 | 0 B |
| &nbsp;&nbsp;shaping all of the formatted text in its runs, for comparison | 1,480 | 2,122 | 0 B |


## Platform: windows and the event loop

Windows, input, the clipboard and cursors come from SDL3, through ppy's SDL3-CS bindings. These are the raw C API: blittable pointers and structs, no marshalling stubs, so they compile under Native AOT without warnings. SDL3 replaced GLFW (through Silk.NET.Windowing and Silk.NET.Input). Rendering still uses Silk.NET's WebGPU bindings. From SDL the framework takes:
- key events that carry their modifiers and the OS's own key repeat, and click counts from the system's double-click time and distance, so the window no longer emulates any of them;
- typed text as UTF-8, decoded into whole code points (a typed 😀 is one `TextInputEvent`), and an input method's text in progress as `CompositionEvent`, its selection converted from code points to UTF-16 offsets;
- system cursors, the clipboard, files and text dragged in from other apps, window focus, the pointer leaving the window, scale changes when a window moves between displays, and light or dark mode (`Platform.Theme`, `Platform.ThemeChanged`);
- and, from AppKit itself on macOS, the accent colour chosen in System Settings (`Platform.AccentColor`, `Platform.AccentColorChanged`), null elsewhere for now;
- the native handle for the WebGPU surface: a CAMetalLayer on macOS, the HWND on Windows, and the X11 window or Wayland surface on Linux.

**The loop sleeps.** Silk.NET's loop polled for events and called the app on every pass; measured idle, it kept a whole core busy while drawing nothing. `Platform.Run()` waits in `SDL_WaitEventTimeout` until one of these arrives:
- input from the OS;
- an action posted from any thread (`Platform.Post`, or the thread's `Dispatcher`);
- a timer falling due, or a wake asked for at a time (`Platform.WakeAt`, `Platform.WakeAfter`);
- a frame asked for (`window.RequestFrame()`, for animation).

It then delivers the input and raises `Frame` on each visible window, where the app draws if anything changed (`SignalWindow.Draw` returns at once when nothing did). A window that asked for a frame and presented one doesn't sleep at all: its present waits for the display (`Fifo`), which paces animation to the refresh rate. One that asked but drew nothing waits a refresh interval, so a stray request cannot spin the loop. Hidden, minimized and fully covered windows don't draw, because on macOS presenting to a covered window can block for up to a second. While the user drags a window's edge, macOS and Windows run a loop of their own; SDL sends a live-resize expose for each step, and an event watch draws it, so the content follows the edge.

**Text input follows focus.** A signal window turns text input on only while what has focus takes text: a text field, or a node in the focus path with `.OnTextInput`. Elsewhere keys arrive as keys alone, so an input method doesn't open over shortcuts such as the demo's **M**. The input method's candidate window opens under the caret's line, at the caret.

**Cursors.** `.Cursor(CursorStyle.Pointer)` sets the pointer's shape over a node and what it holds, unless something inside sets its own. Text fields show an I-beam. While a press is held, the node that took it keeps its cursor, so dragging a selection out of a field keeps the I-beam until release.

**Window events.** The pointer leaving the window ends hover. A window that stops being the active one ends any drag in progress, since the release will go elsewhere. `SignalWindow.IsWindowFocused` reports which.

Several windows can be open at once; they share one loop and one GPU device (the first window's). Each window keeps its own surface and renderer.

Measured on an Apple M5 Pro with a 120 Hz display, with `--exit-after 6` and `--latency 10`:

| | GLFW loop (Silk.NET) | SDL3 loop | SDL3 loop, Native AOT |
|---|---|---|---|
| CPU while idle (form or table, nothing changing) | 100.4% of a core | 0.0% (2 ms over 5 s) | 0.0% (2 ms over 5 s) |
| Animated grid (10,000 cells, 1% recoloured per frame) | not measured | 120 fps, 12.5% of a core | 120 fps, 13.7% of a core |
| Posted from another thread → loop awake | not measured | median 0.17 ms, p95 0.25 ms | median 0.15 ms, p95 0.23 ms |
| Posted → frame presented (hover restyle, 1,000 rows) | not measured | median 0.52 ms, p95 0.74 ms | median 0.41 ms, p95 0.59 ms |

The old loop was replaced before its animation and latency were measured. It used a whole core even idle, so its animation could cost no less. Rendering is unchanged: `verify` still finds identical frames across the models.

## Native app shell: menus, dialogs, the tray, notifications and drags between apps

What an app does with the OS around its windows. Menus, dialogs, the tray and notifications go through the OS's own controls, so they look and behave as the platform's do. On macOS all of it is checked in a real window by `bench shell` and the demo's `--notify-check`; on Windows and Linux it is written but untried (see [Limitations](#limitations)).

**Menus.** A `NativeMenu` is a title and a list of `NativeMenuItem`s, and a window's `NativeMenuBar` is a list of menus. These are the OS's own menus; menus drawn in the window are the headless `Menu`, `ContextMenu` and `Menubar` ([below](#headless-primitives-iodineheadlesscsui)).

```csharp
window.MenuBar = new NativeMenuBar(
    NativeMenuBar.App("Board"),                                   // About, Services, Hide, Quit…
    new NativeMenu("File", NativeMenuItem.For("New Card", new NewCard()), NativeMenuItem.Separator(), NativeMenuItem.For("Export…", new Export())),
    NativeMenuBar.Edit(),                                         // Undo, Redo, Cut, Copy, Paste, Select All
    new NativeMenu("View", NativeMenuItem.For("Dark", new UseTheme(ThemeMode.Dark)).Checked(() => Themes.Mode == ThemeMode.Dark)),
    NativeMenuBar.Window());                                      // Minimize, Zoom, Full Screen
```

- `NativeMenuItem.For(label, action)` dispatches a typed [action](#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes) from the focused node, as its key binding would. It shows the keymap's binding for an equal action, so the menu always says what the keys do, and it is enabled while the action would find a handler.
- `NativeMenuItem.Press(label, "secondary-c")` presses keys in the window: the Edit menu works this way, so Copy does whatever ⌘C does where focus is.
- `NativeMenuItem.Run(label, () => …)` runs a function, for what belongs to no window.
- `.Enabled(…)`, `.Checked(…)` and `.Label(…)` are read as the menu opens. `NativeMenuItem.Standard(role)` is an item the OS provides, left out where it has none.
- **macOS** builds an `NSMenu`, whose items call one target object of a class of our own (`objc_allocateClassPair`, with `[UnmanagedCallersOnly]` methods). The bar shown is the active window's; the Window menu lists the app's windows, and Services is filled by the system. A key equivalent that fires reaches the window as the key press it is, so the keymap acts on it once. If SDL already queued the same press, the menu stands aside.
- **Windows** gives each window an `HMENU`, its window procedure wrapped so that `WM_INITMENUPOPUP` (the menu opening) and `WM_COMMAND` (an item chosen) reach the model. Shortcuts show after a tab; the keys themselves still go through SDL to the keymap, with no accelerator table.
- **Linux** keeps the bar but shows none: an in-window menu bar is a component, for the components phase.

**File dialogs.** `Dialogs.OpenFile`, `SaveFile` and `OpenFolder` show the OS's dialogs and return a task: the paths chosen, or null if cancelled.

```csharp
var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
var path = await Dialogs.SaveFile([new FileFilter("Text", "txt")], Path.Combine(documents, "Board.txt"), owner: platformWindow);
if (path != null) await File.WriteAllLinesAsync(path, lines);
```

With an owner, the dialog belongs to the window (a sheet on macOS). The task completes on the UI thread, so code after `await` can touch the UI. Where the OS calls back on a thread of its own (Windows), the paths are copied there and sent over with `Platform.Post`. A filter lists extensions without dots (`"png;jpg"`), or `"*"`. A location is a full path: a folder to start in, or for Save a file whose folder opens with its name offered.

**Tray.** `Tray.Create(icon, tooltip, menu, target)` puts an icon in the menu bar's status area or the taskbar's notification area, with a menu of the same items. A tray's menu opens without telling the app, so its items' `.Enabled`, `.Checked` and `.Label` functions run in effects that update each entry when a signal they read changes. `Tooltip` and `SetIcon` change it, and disposing it takes it away.

**Notifications.**

```csharp
uint id = Notifications.Show("Export finished", "Board.txt is in Documents", [new("open", "Open")], image: icon);
Notifications.Responded += r => { if (r.Notification == id && r.Action == "open") Open(path); };
```

They go to Notification Center on macOS, toasts on Windows 10 and later, and the freedesktop service on Linux. `replaces` updates one in place, `Remove` takes it away, and `RequestPermission` asks the person on macOS. Pressing an action, or the notification itself (`"default"`), arrives as `Responded` on the UI thread. macOS shows notifications only from an app bundle, so a macOS publish of the demo also makes `Iodine Demo.app`: the executable and its libraries under `Contents/MacOS`, an `Info.plist`, signed ad hoc. These functions are newer than the rest of SDL's API used here, and the C# bindings lack them, so they are imported directly and `Notifications.Supported` checks the library has them.

**Drags from other apps.** A file or text held over the window puts the innermost node that takes `DroppedFile` or `DroppedText` in `DragOver`. A drop delivers it there as `OnDrop<DroppedFile>` or `OnDrop<DroppedText>`. The OS says what a drag holds only as it drops, so while it hovers, a node taking either kind lights up, whatever its `accept` function would say. The demo's board columns take both, as new cards.

**Drags to other apps.** `DragOut` lets an in-app drag leave the app:

```csharp
Div().Draggable(() => card, preview).DragOut((Card c) => DragData.Text(c.Title))
```

Inside the window it is the app's own drag, with its preview and typed drops. When the pointer leaves the window with the button held, it passes to the OS carrying the files (`DragData.Files(paths)`) or text, and any app that takes them can be dropped on. On macOS it is a dragging session with a source class of our own, shown as the system's icon for the file or for text. On Windows it is OLE's `DoDragDrop` with a data object (`CF_HDROP`, `CF_UNICODETEXT`) and a drop source, COM objects made by source-generated `ComWrappers`, which needs no reflection. Linux has no drag out yet. Drag a card from the demo's board into TextEdit to see its title arrive.

**Every window on the UI thread.** AppKit, and SDL's windows and event pump, work on one thread, and on macOS it must be the main thread. Opening a window anywhere else now fails with an error that says so. Work that would hold the UI goes to another thread, and its result comes back with `Platform.Post`, or with `await`, whose continuation the loop's synchronization context runs on the UI thread:

```csharp
var rows = await Task.Run(() => LoadRows(path));   // read on the thread pool
table.Rows.Value = rows;                           // back on the UI thread
```

> **Decisions for the native app shell (phase 3)**
> - *Kept: one menu model for the bar and the tray, with items that carry the framework's actions.* A menu item and a key binding for the same action dispatch the same way, from focus, so the menu's shortcut text comes from the keymap and its enabled state from whether a handler would take the action.
> - *Kept: a key equivalent is delivered as a key press.* On macOS the same ⌘N reaches both SDL and the menu. Choosing a side once (the keymap, with its contexts and sequences) keeps one behaviour for one press. The menu stands aside when SDL has the press queued, and sends it to the window itself when SDL won't see it. A shortcut set on an item by hand is the menu's own, so the menu runs that item. `bench shell` posts ⌘N as the OS does and counts one card added.
>   - *Rejected: Windows accelerator tables.* They would act on keys SDL also delivers, which is the double firing this avoids.
> - *Kept: menu state read as the menu opens* (`validateMenuItem:` on macOS, `WM_INITMENUPOPUP` on Windows), so nothing runs while menus are closed. A tray menu opens without telling the app, so its state follows signals through effects instead.
> - *Kept: SDL's dialogs, tray and notifications, imported where the bindings stop.* The calls take function pointers and plain handles, so they need no delegates and work under Native AOT.
> - *Worked around: SDL's macOS tray changes enabled only on checkbox entries* (`SDL_SetTrayEntryEnabled` returns early otherwise). An entry whose enabled state changes is made again in its place, through SDL's own remove and insert. Other platforms use the setter.
> - *Changed after checking: a Save location that is a folder gets a trailing separator.* SDL reads a location without one as a file to offer: the check's first Save offered the folder's own name, with `.txt` added.
> - *Kept: the OS's own icon as a dragged item's image.* It is what Finder and Explorer show, and rendering the in-app preview to an image would need a GPU readback for each drag.
>   - *Not checked automatically: a real drag session.* It follows the real pointer and drops wherever that is, maybe into another app. `bench shell` checks what AppKit is given (the items, their URL or string, the icons, the source's methods) and stops there.
> - *Kept: dialog paths copied on the OS's thread and posted.* The list is SDL's only until the callback returns, and posting brings the result to the UI thread on every platform.

## Time: timers, animation and async work

**The dispatcher.** Each UI thread has a `Dispatcher` (`Dispatcher.Current`). It holds that thread's timers, the work other threads post to it, and the time animations read. The platform loop runs what is due on every pass and sleeps until the next timer, so a timer costs nothing until it fires.
- **Timers.** `UI.After(delay, action)` and `UI.Every(period, action)` return a `TimerHandle`, and are cancelled when the owner they were made in is disposed: a component's timers end with it. An exception in one goes to the error boundary around where it was made. A repeating timer keeps its phase. One that falls behind, through a long frame or a sleeping laptop, runs once and then on its next tick in step, not once for every tick it missed.
- **Tickers.** `UI.Ticker(action)` is a timer made once and started, stopped and started again as often as needed: `Start(delay, period)`, `Stop()`, `IsRunning`. Starting it again moves its next tick rather than adding one, and allocates nothing, where `UI.After` makes a handle per call. It ticks under the owner it was made in, so an exception goes to the boundary around it, and it stops for good with that owner. A held stepper button is one: started on each press, stopped on each release.
- **Posting.** `dispatcher.Post(action)` and `InvokeAsync(fn)` are safe from any thread and wake the loop. Work posted, and timers made, while due work runs wait for the next pass, so a callback that schedules itself cannot keep the loop in one pass.
- **Await.** The platform thread's `SynchronizationContext` is its dispatcher's, so code after an `await` in an event handler runs back on the UI thread.
- **Batching.** A timer or a posted action that sets several signals runs their effects once, as an event handler does.
- **Tests run on manual time.** `UseManualTime()` stops the clock and `AdvanceTime(span)` moves it on, running each timer at the time it falls due, so timer and animation tests run the same way every time.
- **Bookkeeping.** Timers are records in reused slots, ordered by a heap. Cancelling one leaves its heap entry to be skipped. A timer cancelled and made again on every keystroke, as the caret's blink is, would pile entries up, so the heap is rebuilt from the live timers once stale entries pass 32 and outnumber them.

**Animated values.** An `Animated<T>` is a value that moves to a new target over time instead of jumping. Reading `.Value` in a binding subscribes to it like a signal, so the binding follows each frame of the motion.
- **Curves.** `AnimateTo(target, duration, easing)` moves along an `Easing` curve. Most are a CSS `cubic-bezier`: `Linear`, `Ease`, `EaseIn`, `EaseOut`, `EaseInOut`, or your own, overshoot included. `Easing.Steps(count, position)` is CSS's `steps()`: the value holds for equal shares of the time and jumps between them, at the end of each share (`JumpEnd`, the default), at the start, at both or at neither, with `StepStart` and `StepEnd` for one step. It is a field of the same record struct, not a second type, so an easing still compares and stores without boxing.
- **Springs.** `SpringTo(target, spring)` moves like a spring, with presets (`Default`, `Gentle`, `Wobbly`, `Stiff`) or your own stiffness, damping and mass. It integrates in steps of at most 1/240 s and moves at most 1/15 s after a stall, so it never leaps.
- **Following a target.** `UI.Tween(() => …, duration)` and `UI.Spring(() => …)` make a value that follows a computation: when what the computation reads changes, the value moves to the new result. Make it once where the component is built, then read it in bindings: `var bg = Tween(() => hovered.Value ? hot : cold, 120 ms); … .Bg(() => bg.Value)`.
- **Retargeting.** A new target mid-motion starts from where the value is. A curve starts over from there, and a spring keeps its speed.
- **Types.** It animates `float`, `double`, `Point`, `Size`, `Bounds` and `Rgba`, as up to four floats, with no boxing. Colours move with premultiplied alpha, so a fade in from transparent stays the colour it fades to and does not pass through grey.
- **Per-frame callbacks.** `UI.EveryFrame(dt => …)` runs at the start of every frame until disposed or until its owner is. An exception in one goes to the error boundary around where it was made.

**Frames.** A window moves every running animation at the start of `Draw`, in one batch, then draws if anything changed. While any still moves, it asks the host for another frame; once all stop, it goes back to drawing only on change, and the loop sleeps. A colour animation reaches the screen through the restyle path: each frame rewrites the quads whose colour moved, with nothing walked, laid out or sorted. The form demo's button eases to its hover colour this way.

**Resources.** `UI.Resource(() => source, (source, ct) => fetchAsync(…))` loads data asynchronously as signals: `Value`, `Latest`, `Loading`, `Error` and `State` (`Unresolved`, `Pending`, `Ready`, `Refreshing`, `Errored`).
- **Reloading.** It loads when made and again whenever the source changes. A `null` source waits.
- **Overtaken loads.** A newer load cancels the one under way through its token, and a load that was overtaken never lands, even if it finishes.
- **Threads.** The result is applied on the UI thread, whatever thread the task finished on.
- **While reloading,** the last value stays. `Refetch()` loads again, and `Mutate(value)` sets the value by hand, for an optimistic update.
- **Ownership.** Disposing the owner cancels it.
- **Errors.** `Value` read after a load has failed throws that load's exception, so a binding that shows the value goes to the nearest error boundary, as if it had thrown itself. `Error` and `State` never throw, for code that handles the failure where it is, and `Latest` is the last value loaded, whatever the state.
- **Loading boundaries.** `Value` read while `Pending` holds up the nearest `.Suspense(…)` boundary, which shows its fallback until the load is over (see [Loading boundaries](#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes)).

**What it costs**, measured by `bench timing` on one thread after warm-up (Apple M5 Pro, .NET 10). Animation rows advance a 60 Hz frame of manual time per operation:

| operation | median µs | allocated |
|---|---:|---:|
| schedule and cancel a timer | 0.011 | 0 B |
| run 10,000 repeating timers, all due (per timer) | 0.030 | 0 B |
| post from another thread and run here (per post, 10,000 at a time) | 0.007 | 0 B |
| evaluate an easing curve (CSS ease) | 0.006 | 0 B |
| tick 1,000 values moving along a curve (per value) | 0.010 | 0 B |
| tick 1,000 springs (per value, a 60 Hz frame in 1/240 s steps) | 0.013 | 0 B |
| frame: 100 row backgrounds moving (restyle, no layout) | 4.7 | 0 B |
| frame: 100 row widths springing (layout and repaint) | 14.5 | 0 B |

## Drawing: layers, clips, images, paths and scrolling

**Layers.** Every primitive names a layer: an entry in a table the GPU reads, holding a 2D transform and an opacity, both already combined with the layers around it. Layer 0 is the window itself. A node with an opacity or a transform draws itself and everything it holds through a layer of its own:

```csharp
Div().Opacity(0.5f)                                  // fixed
Div().Opacity(() => fade.Value)                      // bound: a change rewrites one table entry
Div().Transform(Transform.Rotate(15).Then(Transform.Scale(1.1f)))   // about its centre unless .About(x, y)
Div().Transform(() => Transform.Translate(drag.Value.X, 0))
```

- **Opacity fades in place.** Each primitive's alpha is multiplied by its layer's opacity in the shader, so a change rewrites one entry in the layer table (and those of the layers inside it) and uploads that table: nothing is walked, laid out, sorted or re-recorded, however much the node holds. A bound opacity keeps its layer even at 1, so the first change takes this path too.
- **Transforms are visual only.** They change where a node is drawn and hit, not its layout. Text and paths keep the coverage rasterized at their size and are scaled by the GPU.
- **Transforms move in place.** The first change after a node is drawn repaints once and gives the node a *live* layer. From then on a change rewrites that layer and the layers and clips inside it, in the tables the GPU reads, and the hitboxes drawn in it: nothing is walked, laid out, sorted or re-recorded. Moving things changes what overlaps, which decides draw order, so a live layer is ordered as a block: everything in it draws above what came before it, and everything after draws above it, wherever it moves. Inside, it is ordered and culled in its own space, so moving it in place draws the same pixels a repaint where it now lies would (the tests compare both, on the GPU too). Its content is not culled by the window, since it may move into view, and boxes in it that clip do so exactly, through clips in its space. Hover is worked out again on the next frame, as when content moves under a still pointer.

**Clipping.** A box that clips (`OverflowHidden`, a scroll view) gives what it holds a rectangular content mask, as before. When it has rounded corners, or sits under a turned layer, it also pushes a clip: a rounded rectangle in its layer's space that every primitive inside is tested against in the fragment shader, through its chain of parent clips. The edge is antialiased and exact under any transform. An image whose corners are rounded (`.RoundedFull()` for an avatar) is clipped the same way.

**Overlays.** `.Overlay(priority, snapToWindow)` draws a node after everything else in its window, outside its ancestors' clips, transforms and opacity, where layout put it (moved, never resized, to stay in the window if asked). Menus, popovers and tooltips are overlays. Higher priorities draw above lower ones, and equal ones keep tree order.

**Hit testing follows what is on top.** The pointer goes to the topmost hitbox under it (the last one painted) and to those of its ancestors under it, so a sibling or an overlay drawn over a node keeps the pointer from it. Hitboxes under a transform hold its inverse and are tested in their layer's space. Hover is settled the same way after each repaint.

**Gradients.** `.Bg(Gradient.Linear(135, a, b))` and `Gradient.Radial(center, stops)` take two to four stops. A gradient is a plain value of 48 bytes: its stops are held inline, so a style holds it as it holds a colour and styles with equal gradients are shared. Stop colours are kept at 8 bits a channel, as the screen shows them: a colour from `Rgba.Hex` comes back exactly, any other to the nearest 1/255. Stops blend in premultiplied alpha, so a stop fading to transparent keeps its hue, and the shader adds a little noise so slow gradients do not band.

**Images.** `UI.Image(imageData)`, `UI.Image(path)` (read and decoded on the thread pool, shown when ready) or `UI.Image(() => current)`. An image's natural size (at `pixelScale` image pixels per logical pixel) sizes its box unless the style does, and narrowed it keeps its shape. `ImageFit` places it: `Contain`, `Cover`, `Fill`, `None`, `ScaleDown`.
- **Decoding.** StbImageSharp (PNG, JPEG, BMP, GIF, TGA, PSD, HDR), premultiplied once. A side larger than 8,192 px is halved until it fits.
- **Colour.** Everything is drawn in sRGB, and an image in another colour space is converted to sRGB as it is decoded. The framework reads the colour space itself, because stb_image does not expose it:
  - a PNG's `iCCP` profile, else its `sRGB` chunk, else its `gAMA` and `cHRM` chunks;
  - a JPEG's ICC profile, put back together from its `APP2` chunks in order.

  A profile of the matrix and curve kind (Display P3, Adobe RGB, ProPhoto, a camera's or a scanner's, and grey ones) is applied: each channel through its curve, into linear light, through one 3×3 matrix to linear sRGB, and through an 8,192-entry table back to sRGB. The matrix takes the source primaries to XYZ, adapted to D50 as profiles store them, and from there to sRGB. A profile that would change nothing (sRGB's own, or gamma 1/2.2 alone) is skipped. A profile made of lookup tables, a Lab connection space or CMYK is not read, and the pixels are taken as sRGB. On macOS the window's Metal layer is tagged sRGB, so the system converts what is drawn to the display's own colours. Untagged, a P3 display would show every colour more saturated than it is.
- **Animated GIFs.** A GIF of more than one image decodes every frame, each composed as it shows, into `ImageData.Animation`: frames, delays (10 ms or less counts as 100 ms, as in browsers) and plays (its loop count, or once if it has none). The image is its first frame, so `UI.Image`, `UI.Image(path)` and a canvas all play it. Its clock starts the first time a window draws it, and keeps time while the image is not drawn.
  - **Playing costs no repaint.** After each repaint the window notes which of the images it drew are animated, then wakes on a timer when the next of their frames is due and presents the kept scene again. An image culled away, or in a window that is not drawing, is not in the scene, so it costs nothing.
  - **On the GPU.** If its frames take at most `ImagePages.ResidentAnimationBytes` (32 MB) together and number at most 256, each frame is a layer of one texture, uploaded once, and a new frame only binds another layer. A larger one keeps one frame there and uploads the next as it comes.
- **Pages.** Images up to 256 px share 1,024 px pages, packed on shelves, so a hundred avatars from ten images draw in one call. Larger ones get a page each with a mipmap chain made on the CPU. An animated image gets a page of its own, without mipmaps. An image is uploaded once, when first drawn.
- **Eviction.** Pages hold up to `ImagePages.Budget` (256 MB). Past it, at the end of a frame, the images drawn longest ago are let go, never one drawn that frame.

**Paths and SVG.** `VectorPath` is an immutable outline: lines, quadratic and cubic Béziers, and arcs (made into cubics). Build one with `PathBuilder` (with rectangles, rounded rectangles, ellipses and circles) or parse SVG path data. A path is drawn by rasterizing its coverage into the text system's atlas, the same rasterizer and atlas glyphs use, then drawing it as a tinted sprite.
- **Caching.** Coverage is kept per path, transform (2×2 part and quarter-pixel offset), stroke and fill rule. Paths are equal by content, so a canvas that builds the same path on every paint finds it cached.
- **Strokes** are turned into outlines first: a quad per segment, a wedge or disc per join (miter, round, bevel), a cap per open end (butt, round, square). All are wound the same way, so the non-zero rule unions them.
- **Large paths** are cut into pieces of at most 256 px a side, each its own tile and sprite. Each piece is filled from the whole outline: a line crossing a piece's side is split where it crosses, so its slope inside stays true.
- **A full atlas is emptied.** When a glyph or a path no longer fits, the atlas is emptied and its generation moves on. A window whose kept scene drew from an older generation repaints, and one that emptied it while painting paints again at once. Whatever is still on screen is rasterized again as it is drawn. A renderer clears its atlas texture and uploads from the first tile.
- **SVG.** `SvgDocument.Parse(markup)` reads `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, `g` and `text`, with fills, strokes, opacities, fill rules, `transform` and `style` attributes, and `currentColor`. `UI.Svg(doc)` fits it in its box (`xMidYMid meet`), and `currentColor` is the node's text colour, so an icon follows `.TextColor(…)`. The XML reader is the framework's own small one: elements, attributes and the text inside `text`, with comments, processing instructions and a DOCTYPE skipped, and no DTD read. The BCL's `XmlReader` would have added 3.6 MB to the AOT executable.
  - **Gradients.** Linear and radial gradients fill and stroke (`url(#id)`, with a fallback colour), defined anywhere in the document: stops, `objectBoundingBox` and `userSpaceOnUse` units, `gradientTransform`, `spreadMethod`, focal points and `href` templates. The GPU works out the colour at each pixel. The sprite of a path's coverage names a gradient in the scene's gradient table, which maps device pixels back into the gradient's space, and the stops sit in a table of their own with no limit on how many. The coverage is the same whatever paints it, so one tile serves every colour and gradient a shape is drawn with. Box backgrounds use the same tables, still with up to four stops each.
  - **Clips and masks.** `clip-path` (with `clipPathUnits` and `clip-rule`) and `mask` (luminance, with its region and units) on shapes and groups, defined anywhere. They multiply a shape's coverage when it is rasterized, on the CPU, so a cached shape still draws as one sprite and costs nothing more a frame. A group's clip or mask applies to each shape in it, which differs from clipping the group drawn whole only where its shapes overlap at the clip's antialiased edge.
  - **Text.** `text` and `tspan`, with `x`, `y`, `dx` and `dy` (the first of each list), `font-family` (the first the system has, else serif, as browsers draw it), `font-size`, `font-weight`, `font-style` and `text-anchor`. White space collapses as CSS collapses it, or stays with `xml:space="preserve"`. Text needs fonts, so a document shapes it the first time a window draws it, with that window's text system (or at `LayOutText`). Each run's glyph outlines then become a shape, so transforms, gradients, clips and masks apply as they do to any path.
- **Canvas.** `UI.Canvas(c => …)` draws paths, rectangles and images in its box whenever the window repaints. `UI.Canvas(() => data, (c, data) => …)` redraws when what it reads changes.

**Scrolling.**
- **Scrollbars.** Scroll views draw overlay thumbs inside their border. A thumb shows while the view scrolls, stays for `ScrollbarLinger` (900 ms), then fades over 250 ms. The fade restyles the thumb's quad in the kept scene, and one timer wakes the loop when it is due to start. Drag a thumb to scroll in proportion, or press the track to page. `Scrollbars` and `ScrollbarColor` on the window set them.
- **Wheel and trackpad.** A trackpad sends pixel-precise deltas many times a gesture, with the system's momentum included, and they move the view at once. A mouse wheel's notches are not precise: the view eases through each over 120 ms, and notches that come quickly add to the target. `ScrollWheelEvent.Precise` says which a delta is.
- **Drag and fling.** `.DragScroll()` lets a press and drag on a scroll view's content scroll it, as on a touch screen. Let go while moving (speed taken over the last 80 ms) and it coasts, its speed falling by e every 0.325 s, until slow or at an end. A press stops a coasting view; a drag is never a click.
- **Into view.** `node.ScrollIntoView(ScrollAlign.Nearest | Start | Center | End, animate)` scrolls every scroll view around the node, after the next layout, so a node just added can be scrolled to. Tab does it for the node it focuses.
- **Keys.** A key no node takes scrolls the innermost scroll view holding focus (the focused node, if it is one) that can move that way, gliding as a wheel notch does: the arrows by 40 px, Page Up and Page Down by seven eighths of the view, Space and Shift+Space likewise, and Home and End to the ends. A view already at its end that way leaves the key to the view around it. A text field keeps its keys, Space included, and a key with a modifier is left to the app.
- **State as a signal.** `view.ScrollState()` reads a scroll view's offset (clamped to its content, as it shows), its content's size and its own as a signal: a binding that reads it runs again when the view scrolls, and after a layout that resizes the view or its content, in the same frame, as `BoundsIn` does. `ByUser` says whether input moved it last (the wheel, a drag or fling, keys, its scrollbars, Tab bringing a node into view) or code did (`ScrollOffset`, `ScrollIntoView`).
- **Scrollbars of its own.** `.Scrollbars(false)` keeps the window's overlay bars off a view that draws its own, a scroll area's (below).

**What it costs**, measured by `bench drawing` on one thread after warm-up (Apple M5 Pro, .NET 10). Frames run on a host with no GPU, except the last two:

| operation | median µs | allocated |
|---|---:|---:|
| rasterize a 48 px star path (cache miss) | 2.9 | 0 B |
| stroke a 48 px circle, 4 px wide (cache miss) | 21.7–21.9 | 0 B |
| draw a cached path (lookup and one sprite) | 0.072–0.073 | 0 B |
| parse the same path again and draw it (cached: equal by content) | 0.56 | 760 B |
| parse a one-path SVG icon | 0.82–0.84 | 2,608 B |
| draw a 48 px icon with a radial gradient (cache miss) | 2.6–3.4 | 0 B |
| draw a 48 px icon clipped by a circle and masked by a gradient, with a label (cache miss) | 17.5–18.2 | 0 B |
| parse an SVG icon with a label and lay out its text | 7.3–7.6 | 23 KB |
| place an image already in a page | 0.003 | 0 B |
| decode a 256 px PNG | 1,452 | 1.08 MB |
| decode the same PNG in Display P3 (converted to sRGB) | 1,496–1,505 | 1.08 MB |
| convert 1 MP from Display P3 to sRGB, four pixels at a time (as decoding does) | 2,203–2,211 | 0 B |
| convert 1 MP from Display P3 to sRGB, a pixel at a time | 10,329–10,365 | 0 B |
| decode a 128 px animated GIF of 12 frames | 1,310–1,323 | 886 KB |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.066 | 0 B |
| frame: all 100 cards fade together | 4.0 | 0 B |
| frame: the same window painted from scratch (a fade without layers) | 210 | 0 B |
| frame: 20 boxes turn (their layers moved in place) | 1.3–1.4 | 0 B |
| frame: a card of 100 nodes turns (its layer moved in place) | 0.15–0.16 | 0 B |
| frame: the same card painted afresh each turn | 12.4–13.8 | 0 B |
| frame: 100 clipping cards painted, square (a mask only) | 13.3–14.0 | 0 B |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 14.7–14.9 | 0 B |
| frame: 100 SVG icons with a radial gradient painted | 12.4–12.7 | 0 B |
| frame: 100 SVG icons clipped, masked and labelled painted | 17.7–18.5 | 0 B |
| frame: a list scrolls 30 px (precise: a repaint) | 5.3–5.7 | 0 B |
| frames: one scroll, then 4 frames of its scrollbar fading (restyles) | 6.1 | 0 B |
| GPU frame: 100 round avatars from 10 images, repainted | 1,770–2,154 (GPU 1.53 ms) | 0 B |
| GPU frame: 100 SVG icons, repainted | 1,685–1,715 (GPU 1.53 ms) | 0 B |
| GPU frame: 100 SVG icons with a radial gradient, repainted | 1,705 (GPU 1.53 ms) | 0 B |
| GPU frame: 20 GIFs of 128 px step a frame, every frame kept as a layer | 1,617–1,618 (GPU 1.52 ms) | 0 B |
| GPU frame: the same, each frame uploaded | 1,785–1,802 (GPU 1.53 ms) | 0 B |
| GPU frame: a 480×270 GIF steps a frame, every frame kept as a layer | 1,600–1,605 (GPU 1.52 ms) | 0 B |
| GPU frame: the same, each frame uploaded | 1,736–1,741 (GPU 1.52 ms) | 0 B |

A fading card costs 0.07 µs a frame where repainting the window costs about 200 µs; a turning card of 100 nodes costs 0.15 µs where painting it afresh costs about 13 µs, and 20 turning boxes went from 7.2 µs (a repaint each frame) to 1.3. Under Native AOT the turns take 1.8 and 0.18 µs. A rounded clip costs about 10–20 ns a card more than a square one. The avatars and the icons each take one draw call, with or without gradients. Their frame time is the GPU's (clearing and drawing 2,560 × 1,600 px, waited for), not the CPU's. Under AOT a clipped, masked and labelled icon misses in 19–20 µs, and the frames of 100 icons take 15.1 (gradients) and 19.7 µs (clipped, masked and labelled).

> **SVG gradients, clips and masks: how each was chosen.** Each was built at least two ways, timed under the JIT and Native AOT, and the one that allocated least, then ran fastest, kept.
> - **Gradients.**
>   - *Kept: the colour worked out on the GPU from a gradient table.* A 48 px icon with a radial gradient misses the cache in 2.5–2.7 µs and allocates nothing, as a plain icon does. A frame of 100 takes 11.2–12.0 µs. Its coverage takes 1 byte a pixel in the 2,048 px mono atlas and serves every colour.
>   - *Rejected: the gradient baked into a colour tile on the CPU.* A miss took 19.6–20.8 µs and allocated 13 KB, a frame 16.0–16.2 µs. It takes 4 bytes a pixel in the 1,024 px colour atlas, and a tile per colour. The GPU's time was the same, 1.52–1.53 ms.
>   - WebGPU gives a shader stage 8 storage buffers by default, and the stop table would have been the ninth. Sprites, colour sprites and images now share one buffer, in regions each drawn from its own instance offset.
> - **Clips and masks, multiplied into the shape's coverage on the CPU.** The GPU still draws one sprite, and a cached shape costs what any path does. A clip in the renderer would need arbitrary paths as clips there and would cost every frame.
>   - *Kept: a mask kept as luminance times alpha, one float a pixel.* Source-over is linear in each premultiplied channel and luminance is their weighted sum, so that is all composing a mask's shapes needs. Its gradients' stops go in a 256-entry table, within half a step of 8-bit coverage, and a linear gradient's position steps along each row. A miss for an icon clipped by a circle and masked by a gradient went from 44 to 17.5–18.2 µs. A solid mask's share fell from 15.6 to 3.2 µs, a gradient mask's from 32 to 6.7.
>   - *Rejected: a mask composited in four floats a pixel, its gradient's colour worked out at each pixel:* the 44 µs above.
>   - *Kept: a rectangle around the whole tile covers it without being rasterized.* Mostly a mask's region.
> - **The parser's state.** Parsing a one-path icon allocates 2,608 B, against 2,160 B before gradients. The state copied for each element names gradients by their url and carries only colours (3,216 B while it carried whole paints), and the collections for gradients, clips, masks and text are made only when a document has them.

> **Colour profiles and animated GIFs: how each was chosen.**
> - **Converting colour.** Both ways allocate nothing and give the same bytes (a test checks every channel of 1,001 random pixels).
>   - *Kept: four pixels at a time in 128-bit vectors.* The curves are looked up a lane at a time, and the matrix and clamps work on four pixels at once. A megapixel converts in 2.2 ms (2.25 under Native AOT), so a 256 px PNG in Display P3 decodes in 1.50 ms against 1.45 ms for one that needs nothing.
>   - *Rejected: a pixel at a time*, 10.3 ms a megapixel (9.9 under Native AOT).
> - **Where conversion happens: once, as the image is decoded.** The pixels are in sRGB from then on, so pages, mipmaps and shaders need nothing new. Converting in the shader would cost every pixel of every frame, and would need a profile per page.
> - **A GIF's next frame.** Both ways allocate nothing a frame and repaint nothing: a timer wakes the window, which presents its kept scene again. The window's frame is mostly the GPU's 1.52 ms.
>   - *Kept, while the frames fit a budget: every frame a layer of one texture,* and a new frame only binds another layer. Twenty 128 px GIFs step a frame in 1.62 ms, and a 480×270 GIF in 1.60 ms, under the JIT and Native AOT alike.
>   - *Kept, past the budget: one layer, the next frame uploaded into it.* It costs 130–180 µs more a step (1.79–1.81 and 1.73–1.74 ms) and holds one frame on the GPU, not all of them. Past 32 MB of frames, memory matters more than that time. A GIF of more than 256 frames is uploaded too, because WebGPU only promises 256 layers.
>   - *Not built: each frame placed as an image of its own, the sprite's texture coordinates moved.* The scene would need editing in place for every frame, and a subtree replayed from the last scene would move the sprite, so the window would have to follow it.

## Layout: wrapping, grids, aspect ratios and virtual lists

**Wrapping.** `.FlexWrap()` lets a flex container break its items onto several lines; `.FlexWrapReverse()` stacks the lines the other way.
- **Breaking.** Items go on a line until the next would pass the container's inner size (its own if set, else the most it may be). Each line then grows and shrinks its own items, and aligns them with `JustifyContent`.
- **Lines across.** A line is as tall as its tallest item. A single line fills the container. Several share whatever space is left by `AlignContent`: `Stretch` (the default, as in CSS), `Start`, `Center`, `End`, `SpaceBetween`, `SpaceAround`. `AlignItems` and `AlignSelf` then place items within their line.
- **Gaps.** `.Gap(n)` sets both gaps. `.GapX(n)` is the gap between columns and `.GapY(n)` the gap between rows, so in a wrapping row `GapX` separates items and `GapY` separates lines.

**Aspect ratio.** `.Aspect(w / h)`, `.AspectSquare()`, `.AspectVideo()` (16:9). The ratio is of the border box. When one side is known, from the style, a stretch or a grid cell, it gives the other. When neither is known, the box takes its content's width and its height follows. A flex item with a ratio may shrink below its content, so a row of square cards narrows rather than overflows.

**Grids.** `.Grid()` with `.GridCols(…)` and `.GridRows(…)`, or the shorthands `.GridCols(3)` (three equal columns) and `.GridColsFill(160)` (as many columns at least 160 px wide as fit):

```csharp
Div().GridColsFill(200).Gap(12).Children(cards)                                    // cards reflow with the width
Div().GridCols(GridTrack.Auto, GridTrack.Fr(), GridTrack.Px(80)).GapX(16)          // label, value, fixed column
Div().GridCols(4).Children(Div().ColSpan(2).RowSpan(2), Div().ColStart(4), …)      // spans and fixed places
Div().GridAreas("head head", "side main").GridCols(200, GridTrack.Fr())             // named areas
    .Children(Div().GridArea("head"), Div().GridArea("side"), Div().GridArea("main"))
Div().GridCols(GridTracks.Named("full-start", 16, "content-start", GridTrack.Fr(), "content-end", 16, "full-end"))
    .Children(Div().GridColumn("content"), Div().GridColumn("full"))                // named lines
Div().GridCols(GridTrack.Auto, GridTrack.Fr()).GapX(12).Children(                  // rows whose labels line up
    Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Text("Name"), name),
    Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Text("Email address"), email))
```

- **Tracks.** `Px`, `Percent`, `Fr`, `Auto`, and `MinMax(min, max)` of those. `Fr(n)` is `minmax(0, n fr)`, as Tailwind's `grid-cols-*` uses: columns stay equal however wide their content, which wraps or overflows instead. `MinMax(Auto, Fr())` is CSS's plain `1fr`, which content can widen.
- **Sizing.** Auto tracks take what their items need: at least their narrowest (laid out with no room, so text wraps at every chance), at most their natural width. Items that span several tracks widen the auto tracks they cross. Fixed tracks grow towards their maximum while there is room, and fr tracks share what is left. When the grid's own size is unknown, an fr track takes its items' natural size per share. A list of tracks is stored once per process and the style holds a number naming it, so styles stay free of references and are still shared by content.
- **Placement.** `ColStart`, `ColSpan`, `RowStart` and `RowSpan` fix an item's lines. The rest are placed in reading order into the first free cells that fit them after the last one placed (CSS's sparse `grid-auto-flow: row`), after the items whose row is fixed. `.GridDense()` places each from the top instead, filling holes that wider items left (`row dense`). Rows past those listed take `.AutoRows(track)` (auto by default).
- **Names.** `GridTracks.Named(…)` mixes line names (strings, several to a line separated by spaces) between the tracks. `.GridAreas("head head", "side main")` draws areas as rows of cells, `.` for an empty one; each area must be a rectangle and each row the same length, or it throws. An area's edges are lines named `name-start` and `name-end`, and the areas make the grid at least as many columns and rows as they draw. An item names its lines with `.GridColumn("a", "b")` and `.GridRow(…)`, or its area with `.GridArea("main")`. A name `x` looks first for `x-start` (or `x-end`, for the end), then for `x`, so `.GridColumn("content")` spans `content-start` to `content-end`. Names are interned to numbers once per process when the style is set, so layout compares numbers, never strings. A name the grid has no line for leaves that end to automatic placement.
- **Subgrids.** A grid item that is a grid with `GridTracks.Subgrid` columns or rows takes those tracks from its parent. Its items are placed in its own cells and then size the parent's tracks they land in, as the parent's own items do, so the labels of every row decide one label column. The subgrid's margin, border and padding push in the items at its edges. Each axis is shared or not on its own: cards with `GridRows(GridTracks.Subgrid).RowSpan(3)` line up their titles, bodies and footers across a row of cards while keeping their own columns. Subgrids nest. A subgrid uses its parent's gaps.
- **Alignment.** Items stretch to their cells unless `JustifyItems`/`JustifySelf` (across) or `AlignItems`/`AlignSelf` (down) say otherwise. `JustifyContent` places the columns in spare width, and `AlignContent` the rows in spare height, where `Stretch` grows auto rows to fill it.

**Virtual lists.** `UI.VirtualList(items, itemSize, row => …)` scrolls through any number of items and makes rows only for those in view, plus `overscan` (4) either side:

```csharp
UI.VirtualList<Message>(() => inbox.Value, 56, row =>
    Div().Px(12).Py(8).Children(
        Text(() => row.Item.From).SemiBold(),
        Text(() => row.Item.Body)))
  .Flex1()
```

- **Rows are reused.** A row leaving one end of the view is given the item coming in at the other: its `Index` and `Item` signals change, and the bindings that read them run. A scroll frame makes no nodes and allocates nothing. Rows are built with their item already set, so a binding never sees an empty row.
- **Heights.** Every row is assumed `itemSize` tall until it has been laid out; from then its own height is kept. Heights live in a Fenwick tree made only once a row measures differently from the estimate, so a list whose rows all match keeps none, and finding the row at an offset or the offset of a row is a logarithmic walk. Spacers above and below the rows keep the scroll range the list's full height.
- **Anchoring.** When rows above the view turn out taller or shorter than assumed, the view moves by the difference, so the row at its top stays where it was. A window lays out again (up to three times a frame) until the rows in view have their heights.
- **Jumping.** `list.ScrollToIndex(i, ScrollAlign.Start | Center | End | Nearest, animate)` scrolls to an item that may not exist yet, by its offset, gliding if asked. `OffsetOf(i)`, `Count` and `Rendered` report where things are.
- **When rows change.** A new list of items rebinds the rows in view in place. A list of a different length forgets measured heights; the same length keeps them. A shorter list pulls the view back within range.
- **Its view.** The list's own node is the scroll view: give it a height or let flex size it. Rows are made only once the view has a size, so the first frame makes just what fits. Its gap is not used; space rows with their own padding or margins.
- **Sideways.** `orientation: Orientation.Horizontal` runs items left to right and scrolls sideways: a strip of cards or a timeline. Everything above holds with widths for heights, `ScrollToIndex` included.
- **State that follows items.** A row's own signals stay with the row as it moves from item to item. A value that should stay with the item, such as whether it is expanded or checked, goes in a `RowState`:
  ```csharp
  var expanded = UI.RowState(false, (Message m) => m.Id);
  UI.VirtualList<Message>(() => inbox.Value, 56, row =>
  {
      var open = expanded.For(row);   // the value for whichever message the row shows
      return Div().OnClick(_ => open.Value = !open.Value).Children(…);
  })
  ```
  When a row stops showing an item, its value is saved under the item's key, and the value for the next item it shows is loaded. A new list of items moves the values with their keys, so a reordered or filtered list keeps them. Only values other than the initial one are kept. `expanded[item]` reads or writes any item's value, shown or not; `Clear()` resets them all. The state outlives the list, and one state can serve several lists of the same items.

**What it costs**, measured by `bench layout` on one thread after warm-up (Apple M5 Pro, .NET 10, two runs each). The first thirteen lay out a bare layout tree whose leaves have fixed sizes; frames run through a window with real text on a host with no GPU, except the last:

| operation | JIT µs | AOT µs | allocated | note |
|---|---:|---:|---:|---|
| lay out a column of 1,000 rows of 5 (single-line flex) | 165–168 | 218 | 0 B | 6,001 nodes, for comparison |
| lay out 16 boxes nested in each other, each sized by what it holds | 4.6–5.0 | 4.9–5.4 | 0 B | 18 nodes, rows and columns in turn |
| lay out a wrapping row of 1,000 tags | 39 | 47 | 0 B | about 30 lines |
| lay out a grid of 1,000 cards in 6 fr columns | 41–42 | 44–45 | 0 B | rows sized by content |
| lay out a grid of 1,000 square cards, columns to fill | 47–48 | 51–52 | 0 B | 7 columns |
| lay out a 250 × 4 table grid, 3 columns sized by content | 55 | 68 | 0 B | each cell measured narrowest and widest |
| lay out a 500 × 2 label and value grid, cells in the grid | 52–53 | 63–64 | 0 B | the label column sized by content |
| lay out the same, each row a subgrid of its two cells | 165 | 185–188 | 0 B | rows line up with the grid's columns |
| lay out the same, each row a grid of its own two columns | 162–164 | 193–196 | 0 B | rows do not line up |
| lay out 1,000 cards of mixed spans in 6 columns, in order | 50 | 53–54 | 0 B | holes left where a wide card does not fit |
| lay out the same, packed densely (`GridDense`) | 58 | 64–65 | 0 B | holes filled |
| lay out 1,000 items in 4 columns, placed by named lines | 58–59 | 65–66 | 0 B | names found per item |
| lay out the same, placed by number | 50–51 | 51–52 | 0 B |  |
| frame: 200 tags rewrap as their width changes | 81–84 | 96–97 | 0 B | layout and repaint |
| frame: 120 cards regrid as their width changes | 28 | 32 | 0 B | 16:9 cards, columns to fill |
| mount and draw a 100,000-row virtual list | 16 | 19–20 | 80 KB | 64 nodes |
| mount and draw 10,000 rows made with `For` | 2,880–2,889 | 3,184–3,218 | 1.14 MB | 20,002 nodes |
| frame: virtual list scrolls 7 px | 5.7–6.0 | 7.2–7.3 | 0 B | rows reused every 3 or 4 frames |
| frame: virtual list of three row heights scrolls 7 px | 3.7–4.0 | 4.7 | 0 B | as above |
| frame: the same as the first, each row keeping a value per item (`RowState`) | 6.3–6.6 | 7.6–7.8 | 0 B | saved and loaded as rows are reused |
| frame: horizontal virtual list scrolls 7 px | 1.8–1.9 | 2.2–2.3 | 0 B | items 80 px wide, reused every 11 or 12 frames |
| frame: virtual list jumps to an index (`ScrollToIndex`) | 35 | 38 | 0 B | every row rebound |
| frame: 10,000 rows made with `For` scroll 7 px | 34–35 | 38–39 | 0 B | a repaint, no layout |
| GPU frame: the layout page, its message list wheeled and jumping | 1,666 |  | 0 B | most of it the GPU's, which varies from run to run (1,676 in the other run) |

A virtual list of 100,000 rows mounts about 170 times faster than 10,000 rows made with `For`, keeps 64 nodes instead of 20,002, and scrolls five to six times cheaper under JIT and AOT, because it lays out only the rows in view. (Under AOT the ratio was ten until C3a made culling the rows out of view cheaper: see its decisions.) Wrapping and grids allocate nothing: a container's item records come from a stack the layout tree keeps, as do a grid's tracks, and line records from the stack, or from a shared pool past 128.

> **Decisions for named lines, dense packing, subgrids and lists (phase 5d)**
> - *Kept: dense placement starts each search where the last one of the same width ended.* Cells only fill up, so rows with no free run of a width never gain one. Searching from the top for every card took 557 µs for 1,000 cards of mixed spans, against 51 in order; now it takes 55. A test checks it against a plain search from the top on random mixes of spans, row spans and fixed columns.
> - *Kept: a grid's items, tracks and cells come from stacks the layout tree keeps, not the shared pool.* A grid inside a grid takes more on top. Rows that are grids of their own went from 182 to 156–162 µs on JIT. A subgrid row costs the same as a nested grid row: lining up adds nothing over the extra containers.
> - *Kept: the item count from the node's child count, and every subgrid pass skipped when there is no subgrid.* The first version counted items by walking the children and reading each style before anything else, and ran four passes for subgrids whatever the grid held. Grids that used none of the new features took 20% longer than before; now they take 4–8% longer (2–4 µs per 1,000 items). The rest is spread over a larger item record and the checks each pass makes. Inlining name lookups and the track filter changed nothing measurable, and neither did the shared pool in place of the stacks. Flex rows and window frames are unchanged.
> - *Kept: a subgrid gets its parent's tracks through a frame the parent pushes before laying it out.* The frame holds the sizes, positions and gap of the tracks it spans, and how far its edges push in. Its layout cache is dropped first, because its layout depends on those tracks and the cache keys only its own constraints.
> - *Changed from the plan: `UI.RowState(initial, key)` is made apart from the list, not as `list.RowState(initial)`.* The row function is given when the list is made, so a state made from the list could only be named inside it through a variable declared ahead. Made apart, it takes the key itself, needs nothing of the list, outlives it, and can serve several lists. Each row costs 16 bytes more for its slots, which is the 480 bytes more the 100,000-row list mounts with.

> **Decisions for the layout cache (L1)**
> - *Found: nested boxes sized by what they hold doubled their layout time with each level.* A test drawing 80 levels didn't finish; 16 took 25 ms and 18 took 94. A box asks the box it holds for its size under a few constraints a pass: its basis with its main size unknown, its cross size once that is known, and each again under every constraint it is asked under itself. Each node kept one size answer, so each answer put out the one before, and the box held worked out everything it holds again for each.
> - *Kept: a size asked with both sizes given is answered at once and not kept.* A box asked that way answers them, held to its minimum and maximum: the flex, grid and leaf paths all came to that, after laying out their content. A box whose style or aspect ratio gives both sizes answers the same way. Not keeping it leaves the entry for a constraint that cost something.
> - *Kept: a box holding others keeps up to seven earlier size answers, in a chain from a pool the tree shares; a leaf keeps none.* Logging every query on chains that turn between rows and columns found at most eight constraints per box: each axis known, unknown with the room the window gives, or unknown with the room its content takes. Counting the work on chains of 4, 8 and 16 boxes in one direction, turning every level and turning every third: with one or two earlier answers, chains in one direction were linear but those that turn still doubled every two levels; with three or four, the work grew as a power of the depth; with six or eight, it grew with the boxes in every shape. Seven and the latest cover the eight. A leaf works out only itself again, one measure, so it keeps none. A box's chain grows only when it is asked under a new constraint and is kept from pass to pass, so a steady layout allocates nothing. A freed box gives its entries back, `TrimExcess` packs the pool, and frees it when no box holds any. A list whose rows are asked their size once holds none: `run`'s retained heap is unchanged at 10,000 rows.
> - *Rejected: one earlier answer for every node, in an array as long as the tree's.* It made chains in one direction linear and cost 2 MB more retained heap at 10,000 rows (34.8–35.3 MB open against 32.5–33.0, 30.9 closed against 28.6), for rows asked once.
> - *Rejected: one earlier answer per box holding others, in a pooled slot.* Chains in one direction were linear, but 16 boxes turning between rows and columns still took 4.3 ms under JIT.
> - *Rejected: Taffy's looser matching.* Taffy takes a cached answer when a known size equals the answer's, and ignores the available space on an axis whose size is known. That isn't exact here for percent sizes, which resolve as auto when the size is unknown, for stretched children with an aspect ratio, and for custom measurers.
> - *Kept: the layout call checks only the latest answer for the mode asked, inlined into its callers, and hands every miss to one method.* With the known-size answer, the earlier lookup and the keep in the layout call itself, flat layouts that never reach them, such as a wrapping row of 1,000 leaf tags, were 5–12% slower under AOT. Bisected over AOT builds with a harness of three trees: moving the three into methods of their own changed nothing, and removing any one of them changed little, but a build with none of them matched the base. The calls written into the function every query goes through cost on every query, even on branches not taken. With the miss path in a method of its own, each miss made one call more and the column of rows was 7% slower; with the hit check inlined into its callers, the column matched the base. What is left is about 1 ns a leaf's cache miss: under AOT the wrapping row took 47 µs against 44, and under JIT the grids 2–4% longer (fr columns 41–42 against 39). Several grids and frames are 3–8% faster, as fewer queries reach work: under AOT, cards regridding as their width changes took 32 µs against 35–36.

## Framework services: context, error and loading boundaries, state styles, transitions, focus rings, actions, drag and drop, themes

**Context.** A `Context<T>` names a value that one part of the tree provides and anything built inside it can read, without passing it through every function in between:

```csharp
static readonly Context<Signal<User>> CurrentUser = new(Guest);

UI.Provide(CurrentUser, signedIn, () => Shell())       // everything Shell builds can read signedIn
Text(() => CurrentUser.Value.Value.Name)                // the nearest value provided above, or the default
```

- **How it is found.** Each owner points at the chain of values provided above where it was made, set once when it is created: a provider adds a link, and every other owner shares its parent's chain. A read walks up from the running code to the nearest owner, then along that chain. So the branches of `Show`, the rows of `For` and `VirtualList`, bindings and effects all see what was provided above where they were made, even when they run much later.
- **Change.** The value itself is fixed for the subtree. Provide a signal, or a `Func<T>`, when it should change; bindings that read through it follow it.
- **Cost.** A binding that reads a context provided ten owners up re-runs as fast as one that reads none: the walk is a few pointer hops.

**Error boundaries.** `.ErrorBoundary(content, (error, retry) => fallback)` builds `content`, and shows the fallback in its place if anything in it throws:

```csharp
Div().ErrorBoundary(
    () => Chart(data),
    (error, retry) => Div().Children(Text(error.Message), Button("Retry", retry)))
```

- **What it catches.** An exception while the content is built; one from a binding or effect inside it when that runs later; one from an event handler (click, key, action, drop) on a node inside it; and one from a timer or frame callback made inside it, which runs later with no node of its own. A failed `Resource` load is caught where its `Value` is read. An exception in a memo goes to whatever read it, so it is caught where it is used.
- **Nothing leaks.** When the content fails part way through being built, everything it had made is freed: nodes, bindings and owners. The tests count them.
- **Retrying.** `retry` builds the content again from scratch. An exception in the fallback itself goes to the next boundary out, so a broken fallback cannot loop.
- **Without one.** An exception with no boundary above it comes out of `Dispatch` or `Draw`, or out of the dispatcher for a timer, as before.

**Loading boundaries.** `.Suspense(content, fallback)` shows the fallback until every resource the content reads has loaded for the first time:

```csharp
var user = UI.Resource(() => userId.Value, (id, ct) => LoadUser(id, ct));
Div().ErrorBoundary(
    () => Div().Suspense(() => Profile(user), () => Spinner()),   // Profile reads user.Value
    (error, retry) => Text("Could not load: " + error.Message))
```

- **What holds it up.** Reading a resource's `Value` while it is `Pending` (loading, with nothing loaded yet) holds up the nearest boundary above where it is read, once per resource, until that load ends: it lands, fails, is replaced by `Mutate`, or the resource goes. The boundary provides itself as a context value, so the read finds it the way a binding finds a provided value. Reads in the fallback hold up the next boundary out, not their own.
- **The content keeps running.** It is built at once and kept while it waits, out of the tree: its bindings run and its loads go on, so it shows the moment the last one lands, with nothing left to build. Detached rather than hidden in place, it takes no layout, paint, hit test, Tab stop or accessibility node, and none of those paths needs a check to skip it.
- **What does not.** Loading again with a value in hand (`Refreshing`) keeps the content, so a list being refreshed does not flash a spinner; read `Loading` to show that. A resource with no source yet (`Unresolved`) holds nothing up: nothing is loading, and a detail pane with nothing selected would otherwise show its spinner for ever. A failed load lets the content show, and its `Value` throws to the nearest error boundary, so an `ErrorBoundary` around the `Suspense` puts the error where the spinner was.
- **Later reads.** Something built inside later, a `Show` branch or a list row, that reads a resource still on its first load brings the fallback back until it lands.
- **Cost.** A boundary costs about 0.19 µs to mount and close, close to an error boundary's 0.2 µs; landing one load under 100 boundaries, each swapping its fallback for its row, is part of the 101 µs row below.

**State styles.** A node can change its style while it is hovered, pressed, focused, dragged over or disabled:

```csharp
Div().Bg(t => t.Surface).Border().Focusable()
    .Hover(s => s.Bg(t => t.SurfaceRaised))
    .Active(s => s.Bg(t => t.Border))
    .FocusVisible(s => s.BorderColor(t => t.Focus))
    .Disabled(() => done.Value.Count == 0, s => s.TextColor(t => t.TextMuted))
```

- **States.** `Hover`; `Active`, pressed with the left button until it is let go anywhere, or with Space while focused; `Focused`; `FocusVisible`, focused from the keyboard rather than by a click; `FocusWithin`, it or something inside it focused; `DragOver`, a drag it would take is over it; and `Disabled`. `.When(states, style)` styles a combination.
- **Component states.** What a control holds or shows: `Highlighted`, `Open`, `Checked`, `Indeterminate`, `Selected`, `Starting` and `Ending` (a transition's first frame and its exit), `ReadOnly`, `Required`, `Filled`, `Dirty`, `Touched`, `Valid`, `Invalid`, `Complete` (a progress bar at its maximum) and `Emphasized` (a selected row while its list holds focus in the active window). A control sets them with `.State(NodeStates.Open, () => open.Value)`, several at once with `.State(mask, () => states)`, or through the accessibility setters that mean the same: `.Checked(…)` sets `Checked` or `Indeterminate`, `.Expanded(…)` sets `Open`, `.Selected(…)` sets `Selected`. `ReadOnly`, `Required` and `Invalid` also reach assistive technology. `node.States` reads what holds now.
- **Which wins.** When several states hold, their styles apply in a fixed order: Hover, FocusWithin, Focused, FocusVisible, Active, DragOver, then the component states in the order above, then Disabled. So a pressed button looks pressed while hovered, a checked one looks checked while pressed, a closing popup takes its exit style whatever else holds, and a disabled control looks disabled. Styles for one state apply in the order written.
- **Base and effective style.** What the node is given directly, by the fluent API or a binding, is its base. Before layout, the window works out the effective style of only those nodes whose state changed. A change to box colours alone restyles the quad in place, and one that also changes the text colour restyles the quad and recolours the text under the node where it lies, as a bound text colour does. Anything else, such as padding, size or border width, lays out again.
- **Disabled.** A disabled node and everything in it take no pointer, key, action or drop events, lose focus if they had it, and are skipped by Tab.
- **When the functions run.** A style function runs each time its node's style is worked out. It is not a binding, so a signal it reads does not by itself restyle the node; bind the state instead (`Disabled(() => …)`). Theme tokens are the exception. `s.Bg(t => …)`, `s.TextColor(t => …)` and `s.BorderColor(t => …)` read the node's own theme, the one provided to its subtree or else the app's, as does `Themes.Current` inside a style function. A switch of the app's theme, or of a provided one, works out every state style again.

**Transitions.** `.Transition(props, duration, easing, delay)` makes the listed style properties move to a new value instead of jumping, whatever gives the value: a state style, a binding, a theme switch or a setter:

```csharp
Div().Bg(t => t.Surface).P(8)
    .Hover(s => s.Bg(t => t.SurfaceRaised).P(10))
    .Transition(StyleProps.Colors, 120)                                         // ms, on CSS's ease
    .Transition(StyleProps.Padding, TimeSpan.FromMilliseconds(200), Easing.EaseOut, delay: TimeSpan.FromMilliseconds(50))
```

- **Properties.** Colours (`Background`, `BorderColor`, `TextColor`; `Colors` for the three), `Opacity`, `Transform`, `CornerRadii`, `Shadow` and `BorderWidths` move without layout: colours, opacity and transforms by the in-place paths (a quad restyled, a layer's opacity or matrix rewritten), corners by a restyle too unless the node clips or holds text, and shadows by a repaint. `Width`, `Height`, `Padding`, `Margin` and `Gap` lay out again each frame. Calls add up, and a property given two timings takes the last.
- **As in CSS.** A move starts from what shows, so a new value mid-way turns from where the property is. Going back to where it came from before it arrives takes as long as it has come (CSS's reversing shortening), so a pointer that only crosses a button gets a quick fade back. Nothing moves before the node is first drawn, and a value that goes back during the delay never starts moving.
- **How things move.** Colours move premultiplied, as animated values do. A transform moves taken apart into translation, scale, turn and skew, so a turning card keeps its size half way, where moving the matrix would shrink it, and a turn goes the short way round. A size moves between two lengths of one kind, pixels or percent; auto, or a change of kind, jumps, as do auto margins and a text colour inherited at either end.
- **What the app reads.** The style holds where a property is going, not where it is: `node.Style.Background` mid-way reads the target, and a write sets a new one.
- **The frame.** Setters mark a transitioned property as written before their own "unchanged" check, since a value equal to what a moving property shows is still a new target. After state styles are worked out and before layout, the window takes up new targets, then moves everything running, so a move never writes over a value just given. A value given on the frame a transition ends starts the next one (the test fails if the two steps swap).

> **Decision: one table per thread over a tween per property.** Each transitioned node has an entry in its store's table, from a pool: per property where it started, where it is going and where it is now (eight floats each), and its timing. One driver keeps frames coming while any run. The other candidate gave each property an `Animated` value bound to the style, as an app writes by hand today. Measured by `bench services` (Apple M5 Pro, .NET 10; JIT / Native AOT):
>
> | | transition table | a tween per button |
> |---|---:|---:|
> | frame: 40 hover colours moving together | 1.41–1.47 / 1.83 µs | 1.74 / 2.20–2.33 µs |
> | frame: the pointer on each button for 4 frames | 0.28 / 0.33 µs | 0.24 / 0.31 µs |
> | mount and close 40 buttons | 22.2–22.3 / 26.7–27.5 µs | 23.8–24.0 / 28.6–28.9 µs |
> | allocated by that mount (JIT) | 160,472 B | 164,632 B |
>
> The table takes about a fifth less time with every button moving, allocates nothing per frame either way, and its mount allocates what 40 buttons whose hover colour jumps do, for 1.8 µs more. The tween wins the dwell row, which mostly times a hover handler against a state style. Only the table follows state styles, themes and layout properties without the app's help, and only it can shorten a reversal, since it keeps where each move began.

**Focus rings.** Every focusable node draws a ring while focus on it is visible, that is, from the keyboard and not a click: as wide, and as far outside its box, as its theme says (`FocusRingWidth` and `FocusRingOffset`, 2 px and 2 px unless changed: `FocusRing.Width` and `FocusRing.Offset`), its corners following the box's, in the theme's `Focus` colour, the theme provided to its subtree or else the app's.

```csharp
Div().Rounded(6).Focusable()                                        // the default ring
Div().Rounded(6).Focusable().FocusRing(false)                       // none: it shows focus some other way
Div().Rounded(6).Focusable().FocusVisible(s => s.Outline(3, 1, t => t.Accent))   // its own
Div().Outline(1, 4, Rgba.Hex(0x3D8BFD))                             // an outline on any box
```

- **Outline** is a style of its own on any box, as in CSS: it takes no room in layout, draws over the node's children, and is clipped by the node's ancestors but not by its own clip. A colour change restyles it in place; a new width or offset repaints.
- **A node's own ring.** A node whose focus styles set an outline draws that instead of the default; this is found once, the first time its states are worked out. Text fields and areas draw none: their border shows focus.
- **Tab restyles.** While a ring shows in a window, each focusable node there keeps its ring's quad in the scene, clear until shown, so Tab rewrites two quads with no repaint: 0.48 µs (JIT) / 0.51 µs (AOT) among 40 buttons. A theme switch recolours the rings showing; one to a theme whose ring is another size repaints them.
- **No ring quads until one shows.** A window used with the pointer alone draws none, so clickable rows, buttons all, cost no more than plain boxes. The Tab that shows the first ring repaints to add them, and the click that hides the last one repaints to drop them.
- **A fix on the way.** Tab used to repaint the whole window, ring or not, because scrolling the focused node into view asked for a repaint even when it was in view: the same row read 9.3 / 11.7 µs before phase 5c. A scroll request now just asks for a frame.

**Actions and keymaps.** A shortcut names an action, and the nearest node on the path from the focused node to the root that handles that action carries it out:

```csharp
sealed record Save;
sealed record GoToLine(int Line);

window.Keymap = new Keymap()
    .Bind("secondary-s", new Save())                         // ⌘S on macOS, Ctrl+S elsewhere
    .Bind("ctrl-g", new GoToLine(1), context: "Editor")
    .Bind("secondary-k secondary-s", new ShowShortcuts());   // a sequence of two keystrokes

Div().KeyContext("Editor").OnAction<Save>(_ => document.Save())
```

- **Actions** are plain classes. A binding holds an instance, which can carry data, and handlers are found by its type.
- **Keystrokes.** Modifiers are `cmd`, `ctrl`, `alt`, `shift`, and `secondary` (or `mod`) for the platform's main modifier. Keys are letters, digits, punctuation, `f1`–`f12` and named keys; `ctrl--` is Ctrl and minus. A keystroke prints in the platform's own style (⇧⌘P, Ctrl+Shift+P), and `keymap.BindingsFor<Save>()` lists an action's shortcuts for menus and tooltips.
- **Contexts.** `.KeyContext("Editor")` gives a node a name; a node can have several, and values too: `.KeyContext("mode", "insert")`, or `.KeyContext("mode", () => mode.Value)` to follow a signal. A binding's context is an expression over the focus path, and the binding applies only while it holds:
  - `Editor` holds where a node on the path has that name, and `mode == insert` or `mode != insert` where one has that value;
  - `!`, `&&`, `||` and parentheses combine them on one node;
  - `Workspace > Editor` holds where an `Editor` is inside a `Workspace`. It binds looser than `&&`, so `Pane > Editor && mode == insert` is an editor in insert mode inside a pane.

  A binding whose context holds deeper on the path, nearer the focused node, beats one that holds further out or has none, and among equals the newest wins. If the winning binding's action has no handler on the path, the next binding for those keys is tried, so an Escape bound for a dialog falls through to the window's Escape when nothing in the dialog closes it. A malformed expression throws from `Bind`, saying where.
- **Speed.** Expressions are parsed once, when bound, into a flat list of terms over interned names. A key press checks only the bindings for that key against the path, with nothing allocated: 0.28 µs against 101 bindings with expressions, 0.23 µs with plain names. Matching the keys before the contexts also took the plain case under Native AOT from 0.38 to 0.28 µs.
- **Sequences.** A keystroke that begins a longer binding waits for the next (`PendingKeystrokes` shows what is waiting). After a second (`SequenceTimeout`) the sequence lapses, and a key that breaks one is tried on its own.
- **Order.** A focused text field or selectable text takes keys first, so typing never fires a one-letter binding. Then come bindings, then `OnKeyDown` handlers bubbling up, then the window's defaults: Enter and Space click a focused node with a click handler, and Tab moves focus.
- **From code.** `window.DispatchAction(new Save())` runs an action from a menu or a button by the same path, and `CanDispatch<Save>()` says whether anything would handle it now.

**Keymap files.** Users can rebind keys in a JSON file, which layers over the bindings made in code:

```csharp
Keymap.Register("file::Save", () => new Save());                                   // names a file may use
Keymap.Register("editor::GoToLine", (double line) => new GoToLine((int)line));
using var watch = window.Keymap.Watch("keymap.json", errors => ShowProblems(errors));
```

```jsonc
[
  { "bindings": { "secondary-s": "file::Save" } },
  {
    "context": "Editor && mode == normal",
    "bindings": { "ctrl-g": ["editor::GoToLine", 1], "secondary-s": null },   // null: no binding here
  }
]
```

- **Actions** are named app-wide with `Keymap.Register`, taking nothing, a string, a number, or true or false; the file gives the argument as `["name", argument]`.
- **Layering.** A file's bindings count as newer than those made before it loads, so they win among equals. `null` takes the keys away where its section applies, so they go on to `OnKeyDown`. Loading again replaces what the last load bound and leaves the code's bindings alone.
- **Mistakes.** `Load(json)` returns each problem as a `KeymapError` with its line and column: an unknown action, a wrong argument, a bad keystroke or context. Only the binding or section at fault is left out. A file that is not JSON at all changes nothing, so a half-saved edit keeps the keys working.
- **Watching.** `Watch(path)` loads now and again when the file changes, on the UI thread, once for each burst of writes an editor makes when saving.
- **No reflection.** The file is read with `Utf8JsonReader`, with comments and trailing commas allowed, so it works under Native AOT.

**Drag and drop.**

```csharp
CardView(card).Draggable(() => card, c => Div().W(220).Bg(t => t.Accent).Child(Text(c.Title)))

Column(n).OnDrop<Card>((card, at) => Move(card, n), accept: card => card.Column != n)
         .DragOver(s => s.BorderColor(t => t.Accent))

Div().OnDrop<DroppedFile>((file, at) => Import(file.Path))     // files dropped from the system
```

- **Starting.** A press on a draggable node that then moves 4 px picks up its payload. The press is then not a click, and not a drag-scroll of the list it began in.
- **Targets.** While dragging, the drop target is the innermost node under the pointer that takes the payload's type and accepts it. It is in the `DragOver` state, and letting go drops there. Escape, or the window losing focus, cancels.
- **The preview** is a node built for the drag, laid out at its own size and drawn under the pointer where it was grabbed, above everything, at 85 % opacity (`SignalWindow.DragPreviewOpacity`). It is never hit, and it is freed when the drag ends.
- **Files** dropped from the system arrive as `DroppedFile`, through the same `OnDrop`.

**Themes.** A `Theme` is a record of tokens named for what they are for: `Background`, `Surface`, `SurfaceRaised`, `Overlay`, `Text`, `TextMuted`, `TextOnAccent`, `Border`, `BorderStrong`, `Accent`, `AccentHover`, `AccentPressed`, `Focus`, `Selection`, `Danger`, `Warning`, `Success`, three radii, and the focus ring's width and offset. `Theme.Light` and `Theme.Dark` are built in; derive others with `with`.

```csharp
Div().Bg(t => t.Surface).TextColor(t => t.Text).BorderColor(t => t.Border)

Themes.Mode = ThemeMode.System;                              // follow the OS (the default), or Light or Dark
Themes.DarkTheme = Theme.Dark with { Accent = Rgba.Hex(0x8E4EC6) };
UI.ProvideTheme(() => Theme.Dark, () => Sidebar())           // a dark sidebar in a light app
```

- **Bindings.** `.Bg(t => …)`, `.TextColor(t => …)` and `.BorderColor(t => …)` are bindings, on any styled node: when the theme changes, they alone run again. `Themes.Current` reads the theme inside any other binding.
- **Provided themes.** Inside `ProvideTheme`, token bindings, state styles and text fields read the provided theme, and follow it when the function given returns another (`ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, …)`). `Themes.App` is always the app's theme, wherever it is read.
- **Following the OS.** A window on the platform reads the OS's mode when it opens and listens for it to change. Headless hosts and tests set `Themes.System` themselves.
- **One dependency.** The app's theme is a single memo of the mode, the OS's mode and the two themes, so each token binding depends on that one value. A switch under 1,000 rows went from 1.58 to 1.24 ms when bindings stopped depending on all four.

**What it costs**, measured by `bench services` on one thread after warm-up (Apple M5 Pro, .NET 10). Frames run through a window with real text on a host with no GPU, except the last:

| operation | median µs | allocated | note |
|---|---:|---:|---|
| re-run a binding that reads a context ten owners up | 0.020 | 0 B | the same reading none |
| mount and close 100 error boundaries around a row each | 26–27 | 41 KB | 6 µs for the 100 rows alone |
| a binding throws: show the fallback, then retry | 3.5–3.6 | 392 B | two frames and an exception |
| mount and close 100 loading boundaries around a row each, its data loaded | 29–30 | 43 KB | 11 µs for the 100 rows alone |
| mount 100 loading boundaries waiting on one load, land it, draw, close | 101 | 163 KB | each boundary swaps its fallback for its row |
| frame: the pointer moves to the next of 40 buttons with a hover style | 0.31 | 0 B | two quads restyled, no repaint; 0.17 µs with `HoverBg` |
| frame: as above, the hover style padding the button | 10.0–10.3 | 0 B | layout and repaint |
| frame: 40 hover colours moving together (transitions) | 1.41–1.47 | 0 B | restyled in place |
| frame: Tab moves focus to the next of 40 buttons | 0.48 | 0 B | two focus rings restyled, no repaint |
| a key press matched against 101 bindings, handled 11 nodes up | 0.22–0.24 | 0 B | no frame |
| the same with context expressions, five contexts on the path | 0.28–0.29 | 0 B | no frame |
| frame: a card dragged with a preview over 30 drop targets | 2.3–2.5 | 0 B | a repaint: the preview moves |
| frame: light ↔ dark under 1,000 rows binding a background token | 40–41 | 0 B | backgrounds restyle in place |
| frame: as above, the rows also binding a text colour | 68–69 | 0 B | nothing under the rows draws text, so nothing repaints |
| frame: as above, each row also holding a label | 87–88 | 0 B | the labels on screen take the new colour in place |
| GPU frame: the services page, hovered, dragged and re-themed | 1,762–1,870 | 0 B | p95 1.9–4.7 ms; most of it the GPU's |

An error boundary costs about 0.2 µs and 0.3 KB to mount: an owner, a segment and its bookkeeping. A theme switch costs what its bindings do. A bound text colour is kept beside the style, as a bound background is, so it never copies a style: rows that draw no text under it don't repaint, and text under it takes the new colour where it lies in the scene. That puts text colours at about twice what backgrounds alone cost. Hover, actions, drags and theme switches are all in the zero-allocation gate, and so are transitions and Tab with focus rings.

The hover rows were wrong until now. They pointed at fixed spots, but the buttons' wrapped lines stretch to fill the window, so 32 of every 40 frames hovered nothing. They now point at each button where it lies, and read 0.31 and 10 µs where they read 0.15 and 2.4. Outlines made `Style` 24 bytes larger, and a hovered button's restyle, which compares up to three styles field by field to tell how much changed, went from 0.35–0.36 to 0.38–0.41 µs. It now compares their bytes, as the style table does, and reads 0.31 µs (AOT: 0.46 at the last commit, 0.38–0.40 now).

## Tools: accessibility, testing, the inspector and idle memory

**Accessibility tree.** `window.Accessibility()` describes the window as a screen reader would see it: a tree of `AccessNode`s, each with a role, a name, a value, states, bounds and children. Most of it comes from what nodes already are, so an app writes little:

- **Roles from node kinds.** A text field is a textbox, a text area a multi-line one, a text a label, a node with a click handler a button, a scroll container a scroll view. A focusable or labelled box is a group. Every other box is left out, and its children join its parent, so the dozens of layout boxes in a card collapse to the card's text.
- **Names from content.** A button, link, tab, checkbox, menu item, heading, list item, cell, column header or tooltip with no label is named by the text inside it, with whitespace collapsed (`Div().OnClick(…).Child(Text("Save"))` is a button "Save"). Their plain text is their name and never a node of its own, labelled or not, so `Div().Role(Role.ListItem).Label(title).Child(Text(title))` reads once. A button and the other controls are leaves: everything in them is part of them. A list item, cell, heading or tooltip keeps as children what has a role of its own, such as a button in a list row. What names itself (a button, a link, a field, an image) stays out of its name, while text inside a plain group still counts.
- **What an app adds** is what nodes cannot say: `.Role(Role.List)`, `.Label("Close")` for an icon button, `.Heading(1)`, `.Checked(() => on)`, `.Expanded`, `.Selected`, `.Range(() => v, 0, 10)` for a slider (NaN for "no value now"), `.AccessOrientation(…)`, `.Description`, `.AccessValue`, `.LabelledBy(label)` to be named by another node's text and follow it, and `.AccessibilityHidden()` for decoration. Each takes a function where the value changes, bound like any other value, so a change marks the node for the tree.
- **States** come from the store where it knows them (focused, focusable, disabled from `.Disabled`, multi-line for a text area) and from the app for the rest (checked, expanded, selected).
- **Actions.** `window.DoAccessAction(node, action, value)` does what an assistive tool asks. Click runs the click handler (or focuses the node), Focus focuses, ScrollIntoView scrolls, SetValue replaces a text field's text as one undo step, and `.OnAccessAction(AccessAction.Increment, …)` handles the rest. A disabled node refuses, and a handler that throws goes to its error boundary.
- **Live regions.** A node marked `.Live()` (polite) or `.Live(LiveRegion.Assertive)` raises `window.Announced` with its new name when the tree, brought up to date, finds it changed. `tree.ChangedSince(previous)` lists the nodes whose role, name, value, states or bounds differ.
- **Kept once asked for.** Nothing is made until something asks: a test, or a screen reader connecting. From then the window keeps the tree as records, one per accessible node, with its role, states, bounds, the strings for its name and value, and its children as a span of one shared array. Asking again brings the records up to date by following the marks the store leaves on a node, and on each node above it, when its text, children, visibility, layout, focus, `.Disabled` or anything an app said about it changes. A frame that changed nothing a screen reader sees visits no node. Positions follow move marks of their own: layout marks a node whose box it changed or that joined a new parent, scrolling marks the container whose offset changed, and each mark leaves a mark on the nodes above that one is below. Positions are summed again only down those paths, so a repaint that moved nothing sums none. Layout compares old and new boxes only once a tree is kept, so a window nobody reads costs what it did. `Accessibility()` makes `AccessNode` objects from the records, and an idle trim lets the records go unless a screen reader is connected. Each node of the store carries an `Access` flag only if the app said something about it, so an app that never asks pays one table it never fills.

**The platform adapter.** On a window on screen, the tree reaches screen readers through [AccessKit](https://github.com/AccessKit/accesskit-c) (accesskit-c 0.24, MIT or Apache-2.0): VoiceOver through NSAccessibility on macOS, Narrator and NVDA through UI Automation on Windows, Orca through AT-SPI on Linux.

- **Made with the window.** `PlatformWindow` makes the adapter before the window first shows, as Windows requires. A `SignalWindow` on it describes itself; anything else drawn there shows as an empty window with its title.
- **Nothing until a screen reader asks.** No tree is built and nothing crosses to AccessKit while none is running. When one connects, the whole tree goes across once. After that, each drawn frame (and a focus move or an announcement that draws nothing) sends only the nodes whose role, name, value, states, bounds or children changed, and the focus. Each record notes the update that last changed it, so nothing is compared against an older tree, and once its arrays have grown an update allocates only the strings for names and values with new text. A node's AccessKit id is its handle, slot and generation, so a slot reused later is a new node to the screen reader.
- **Coordinates** are logical px, with the window's scale as the root's transform: AccessKit works in physical pixels.
- **Requests** (press, focus, set value, increment, expand, scroll into view) run `DoAccessAction` on the UI thread. They are posted, because AT-SPI calls from a thread of its own, and an adapter must not be updated from inside its own callback.
- **Announcements.** `Announce` becomes a live label under the window, which is how AccessKit has the screen reader speak it.
- **Checked from end to end on macOS.** `--access-check` opens the services page and reads it back through AppKit's accessibility API, in process, as VoiceOver would: buttons titled by their text, the three lists with their cards, static text and the heading. It then presses Light (or Dark) and Add a card through the same API, and sees the theme switch and the new card appear (one element: a card is named by its title, with no text nodes of its own). The Windows and Linux adapters are written but untried, and Linux's library isn't shipped yet (see [Limitations](#limitations)).

```csharp
var tree = window.Accessibility();
tree.Get(Role.List, "To do").QueryAll(Role.ListItem)    // the cards of a column, by role and name
tree.Focus?.Name                                         // what has focus, as a screen reader would read it
Console.Write(tree.Dump());                              // one line per node: role "name" value states
```

**The testing package.** `Iodine.CSUI.Testing` drives a real `SignalWindow` on a host with no GPU and no OS window. Real text is shaped and laid out; input goes through the same hit testing, focus and keymaps as in an app, and time is manual. Tests find nodes the way a user does, by role and name, so they keep passing when the layout changes:

```csharp
[Fact]
public void A_card_dragged_by_role_lands_in_the_next_column() => TestWindow.Run(() =>
{
    using var w = new TestWindow(() => Board());
    var card = w.Get(Role.List, "To do").QueryAll(Role.ListItem)[0];
    w.Drag(card, w.Get(Role.List, "Doing"));
    Assert.Equal(card.Name, w.Get(Role.List, "Doing").QueryAll(Role.ListItem)[^1].Name);
    w.Key("secondary-n");                       // ⌘N on macOS, Ctrl+N elsewhere
    w.Click(w.Get(Role.TextField)).Type("Write the README").Key("enter");
    w.Advance(TimeSpan.FromMilliseconds(300));  // animations finish, timers fire, one frame per 1/60 s
});
```

- **`TestWindow.Run`** runs the test on a fresh thread of its own, on manual time, so tests start from an empty store and run in parallel. A text system serves one thread at a time, so each window borrows one from a pool and gives it back when it closes. Given a function, it returns what the test returns: plain values, since nodes and signals belong to the test's thread.
- **Finding.** `Get` (exactly one, else an error listing what is there), `Query` (one or none), `QueryAll`, `GetByText`, scoped to any node with the same calls. A role and a name, exact or by substring.
- **Input.** `Hover`, `Click` (with a button, modifiers and a count), `DoubleClick`, `Press`/`Release`, `Drag` in steps, `Wheel`, `DropFile`, `Key` with keystroke text as keymaps take it (`"secondary-k secondary-t"` is a sequence), `Type` (one text event per character), `Tab`. Each draws a frame afterwards, as the loop would.
- **Targets** are accessible nodes, framework nodes or points.
- **`Snapshot()`** prints the tree, for a test that pins a whole screen's structure. `Do(node, action)` performs an accessibility action and fails if nothing took it.
- **`TestWindow.Attach`** mounts an app that builds its own `SignalWindow`, such as the sample pages.

**The inspector.** **⌥⌘I** (Ctrl+Alt+I elsewhere) opens it in any `SignalWindow`; the shortcut is `window.InspectorShortcut`, and `null` turns it off. Point at anything, plain boxes and text included, to outline its margin, border, padding and content, with its kind and size above it. A side panel shows its path from the window, text, position and size, the style properties that differ from the defaults, its states (hovered, focused, disabled, the state styles in force, scroll offset) and what it handles (click, keys, drag, drop, actions, key context, role), with the last frame's times and counts. A click keeps the node; the arrow keys walk to its parent, first child and siblings; Enter or Esc stops picking. Once a node is kept, the app has its input back, and the panel follows the node's values live; ⌥⌘I picks again, and again closes.

![inspector](docs/inspector-signals.png)

It draws straight into the window's scene, after overlays and the drag preview, and makes no nodes: the app's tree, hit testing, accessibility tree and live counts are what they were. The same is true while it is closed: its only cost is one keystroke compare per event.

**DevTools.** On a window on screen, the inspector's shortcut opens DevTools instead: a second window, built from the framework's own nodes, `VirtualList` and text fields, on the same thread and in the same store as the window it looks at. It picks in that window as the inspector does, outlining what the pointer is over; a click shows the node in DevTools and leaves the app its input. `window.OpenDevTools()` opens it from code, and `window.OpenDevTools(host)` opens it on any host, such as a test's.

- **The tree.** The window's nodes, one row each, by kind (`div`, `text`, `textfield`, `image`, …), with a text node's text, or how a box lays out and what it answers to (`row · scroll · click`). Rows open and close with a click on the triangle or a double click, and the arrow keys walk them: Up and Down to the next row, Right to open a row or go into it, Left to close it or go to its parent. Hovering a row outlines its node in the window. Picking or selecting a node opens the rows above it and scrolls to it. The tree follows the window: when the window draws, DevTools catches up within `RefreshInterval` (100 ms), so it keeps up without slowing an animation.
- **Elements.** The selected node's kind and slot, its path from the window, its position and size, its states (hovered, focused, disabled, the state styles in force, scroll offset), what it handles, and its style: 29 properties, from width to cursor, each a text field showing what the node draws with now, bound colours included. A property's name is grey while it is at its default.
- **Editing.** A value typed and entered, or left by Tab or a click elsewhere, is written to the live node, and the window lays out and paints again. Lengths take `auto`, `120` or `50%`; padding, margin, border and radius take one to four numbers as in CSS (`8 12`); colours take `#rgb`, `#rrggbb`, `#rrggbbaa` or `transparent`; choices take their name (`row`, `space-between`, `semibold`). ↑ and ↓ step a number by 1, Shift by 10, Alt by 0.1; a length in percent steps by percent, and `auto` starts from the node's laid-out size. Dragging a property's name sideways steps it too, one step every 2 px. A value that doesn't parse is refused, and the pane says why. Edited properties are marked with a dot; Revert puts them back.
- **Copy as code** puts on the clipboard the builder calls that make the edited properties, one per line (`.W(200)`, `.Px(8).Py(4)`, `.Bg(Rgba.Hex(0xFF0000))`), or, with nothing edited, those for every property not at its default.
- **Graph.** What writes to the selected node, from right to left: the node, the bindings that write to it, what they read, and on back to the signals at the start, as boxes in columns joined by paths. Each box gives what it is (signal, memo, binding, effect), its name or where it was made (`Board.cs:42`), its value with its type for a signal (`3 : int`) or a memo's last value, how many times it has run, and how many other computations read it. One that runs again flashes, and its paths light up.
- **Names and sites.** `.Named("query")` names a signal, memo or effect for the graph, at any time. Where each was made comes from `[CallerFilePath]` and `[CallerLineNumber]` on `Signal`, `Memo` and `Effect`, and run counts from the graph's update loop. Both are kept only while a graph records: while a DevTools window is open on its thread, or from the start with `IODINE_DEVTOOLS=1`. Otherwise the only cost is a test of a field on each run and of a static on each signal made; the table benchmark measured the same before and after, under the JIT and Native AOT.
- **Values** are shown through their own `ToString`, called without boxing a struct, with strings quoted, `true` and `false` as C# writes them, collections as a count, and line breaks as ⏎, cut to 60 characters. A computation with neither a name nor a site shows as *unnamed, made before recording*.

![DevTools: the tree of the services page with a card's text picked, and its style as text fields](docs/devtools-signals.png)

![DevTools' graph: the signal "chart broken", false, read by a binding that writes the throughput text](docs/devtools-graph-signals.png)

```csharp
var query = Signal("").Named("query");
var results = Memo(() => Search(query.Value)).Named("results");
Effect(() => status.Value = $"{results.Value.Count} found").Named("status line");

var tools = window.OpenDevTools();   // or ⌥⌘I; OpenDevTools(host) for a host of your own
tools.Select(row);                   // show a node; tools.Pick() picks one in the window
```

**Hot reload.** With `dotnet watch` or an IDE applying edits to a running app, each signal window builds its tree again from its root function once new code is in. `Iodine.CSUI` declares a `MetadataUpdateHandler`; the runtime calls it from whatever thread applied the edit, and it posts the rebuild to every UI thread's dispatcher, so each window rebuilds on its own thread at its next pass. The rebuild disposes what the root function made, as closing the window does (nodes, bindings, effects, timers and key bindings made inside it), frees the old tree, and runs the root function again. State the app keeps outside the root function, such as signals in its model, keeps its values; focus, hover, scroll offsets and what the root made start again. A screen reader is sent the whole new tree. Under Native AOT nothing is reloaded, and the handler is never called.

```csharp
var model = new BoardModel();                         // outside the root function: kept across edits
SignalWindow.Mount(host, () => Board(model));         // the root function: run again after each edit
```

Key bindings made while a component is built now belong to it: `keymap.Bind` inside an owner (a root function, a `Show` branch, a `For` row) removes the binding when that owner is disposed, so a rebuild doesn't bind them twice and a closed panel's shortcuts go with it. Bindings made outside any owner stay until removed.

**Idle trim.** [An explicit trim](#per-row-memory-smaller-records-less-headroom-explicit-trim) gives memory back when the app calls `UI.TrimExcess()`. A UI thread now also does it by itself once it has been quiet: no frames, no input and no windows opening or closing for `IdleTrim.Delay` (30 s by default).

- **Only when it is worth it.** It trims if the thread holds at least `IdleTrim.MinBytes` (4 MB) and its arrays are mostly empty: more than twice the live nodes or graph records, plus a margin. A thread showing a large window it still uses holds what it needs, and is left alone.
- **When it runs.** One timer, re-armed by activity rather than made anew: `Draw`, `Dispatch` and closing a window note the time, and the timer, when it fires, either sleeps again until the quiet period ends or trims. It trims after the dispatcher's batch has finished, never inside an effect or a build.
- **Watching.** `IdleTrim.Count` and the `IdleTrim.Trimmed` event (bytes before and after) report it. `IdleTrim.Delay = Timeout.InfiniteTimeSpan` turns it off.

**Continuous integration.** `.github/workflows/ci.yml` builds and tests on macOS, Linux and Windows, on .NET 10 and .NET 11, and publishes the demo with Native AOT on each, failing unless the warnings are exactly the six from Silk.NET's native library loader. Each OS restores only its own HarfBuzz native library; `-p:IodineAllNatives=true` restores all three, as a build for other machines needs. GPU tests skip without an adapter, and Linux gets Mesa's software Vulkan so they run there. A build that isn't published keeps wgpu's native library under `runtimes/<rid>/native`, which Silk.NET looks for through the dependency context; that failed on the Linux runner, so the GPU context also looks there directly. Windows runners have only WARP, Direct3D 12's software adapter, on which wgpu crashes creating a render pipeline, so CI turns the GPU tests off there (`IODINE_GPU_TESTS=off`). `bench gpu` prints the adapter wgpu chose. The accessibility adapter's tests skip on Linux, where its library isn't shipped yet. Pixel `verify` and the windowed smoke run need a real GPU and stay local steps. Tests run through the xunit executable, which prints each test's start and finish, so a crashed test process names the tests that never finished.

The first run built everything on all three. macOS passed. On Linux, Chinese text found no fallback font (the runner had none installed), one width differed from a fresh shaping by rounding, and wgpu's library did not load, so the GPU tests skipped. On Windows the test process crashed partway through. The workflow now installs a CJK font and prints the library loader's own error.

**What it costs**, measured by `bench tools` on one thread after warm-up (Apple M5 Pro, .NET 10), on a host with no GPU:

| operation | median µs | allocated | note |
|---|---:|---:|---|
| accessibility tree of the 1,000-row table | 22 | 166 KB | 1,012 accessible nodes of 7,030, as objects made from the kept records |
| which nodes changed after relabelling 100 rows | 9.7 | 2.2 KB | diff of two trees; 100 changed |
| adapter: the whole table sent as a screen reader connects | 171 | 0 B | every node walked, and 1,012 described and pushed |
| adapter: what changed sent, after a frame selecting a row | 0 | 0 B | nothing a screen reader sees changed |
| adapter: what changed sent, after a frame that repaints and moves nothing | 0 | 0 B | no position summed again; 7 µs before move marks |
| adapter: what changed sent, after a frame changing the header's count | 15 | 48 B | the header's label and the positions after it; 22 µs before |
| adapter: what changed sent, after a frame scrolling the rows | 105 | 0 B | every row moved |
| adapter: what changed sent, after a frame swapping two rows | 25 | 0 B | 3 nodes pushed; the frame itself takes 85 µs |
| accessibility tree of the services page | 0.5 | 5.3 KB | 28 accessible nodes of 61 |
| test step: find a button by role and name, click it, draw | 1.3 | 5.5 KB | the find makes the tree's objects |
| test step: click a node already found, draw | 0.9 | 0 B |  |
| idle trim, 30 s after closing a 10,000-row window | 3,583 | 0 B | once, cold; 28.2 MB held, 0.08 MB after |
| frame: pointer moves over the table, inspector closed | 0.17 | 0 B | 1 px a frame: a restyle when it crosses into a row |
| frame: pointer moves over the table, inspector picking | 87 | 3.8 KB | a repaint with the panel |
| 1,000 effects run again, DevTools closed | 14.5 | 0 B | nothing recorded |
| 1,000 effects run again, DevTools open (recording) | 17.2 | 0 B | each run counted: about 3 ns a run |
| frame relabelling 100 rows, DevTools closed | 97 | 0 B | |
| frame relabelling 100 rows, DevTools open (recording) | 91 | 0 B | the same, within noise |
| DevTools catching up with the table (Elements) | 81 | 48 KB | a row's label selected: the 1,000 rows above it open, flattened again, its style read again |
| DevTools catching up with the table (Graph) | 67 | 50 KB | the same label: 3 boxes, its binding found by a scan of the graph |

- **The tree a window keeps** is records, not objects. `Accessibility()` turns them into `AccessNode`s for a reader that asks now and then, such as a test after a step: about 0.02 µs and 0.17 KB per accessible node, its rarer fields (a description, a placeholder, a level, a range, an active descendant) in an object made only for a node that has one. The strings are the records' own, made when a name's text changes, so asking twice makes no new ones.
- **With a screen reader running**, a frame of the 1,000-row table that selects a row costs nothing more, since it changes nothing accessible. One that swaps two rows costs about 25 µs more and allocates nothing: the list's 1,000 children are gathered again (about 10 µs), the two rows' positions are summed again, and three nodes are described and pushed. Without one, a frame costs what it did.
- **Closing the inspector** puts frames back on the restyle path. While it picks, each move repaints the window and formats the panel's text, which a developer tool can afford.
- **DevTools while closed** costs a field test per computation run and a static test per signal made. The 1,000-row table benchmark measured the same with it as before it, at every row and allocation count: under the JIT, interleaved runs of create 1,000, update every 10th, swap and create 10,000 rows were equal, and under Native AOT, runs at three sizes of environment padding were within noise. Open, recording adds about 3 ns to each run and allocates nothing once a computation's count is kept. DevTools catches up at most every 100 ms, and then it allocates: about 80 µs and 50 KB for a tree of 1,000 open rows, which a tool a person reads can afford.

> **Decisions for the caret, accessible positions and buttons (phase 7)**
> - *Kept: a caret move moves its quad in place.* The quad takes its draw order when the field is painted, as if it covered the field's whole inside, so it can go anywhere there without being ordered again. Up or Down a line in the 200-paragraph area went from 46 to 0.30 µs under the JIT, and from 67 to 0.32 under Native AOT. A move that selects, composes or scrolls the field repaints, as before.
>   - *Not built: the field painted again into a range the scene keeps for it.* Only one quad changes, so a range would be machinery for nothing.
> - *Kept: move marks in the layout tree, kept only while something reads positions.* Each node's layout record had a spare byte of padding, so the marks cost no memory: one for a box that layout changed or a node that joined a new parent, one for a scroll offset that changed, and one for a mark below. The kept accessibility tree follows them. A frame that repaints and moves nothing went from 6.7–7.2 µs to 0 (7.6 to 0 under AOT), and one that changes the header's count from 22 to 15 (19.6 to 12.5).
>   - *Changed after measuring: "below" means strictly below.* With the mark also on the node itself, clearing a scrolled list's marks visited all 1,000 rows, 4–5% on the scroll row.
>   - *Changed after measuring: boxes compared, and new children marked, only while a tree is kept.* Comparing on every box write cost layout 2.5–4%, and marking in the layout tree's `AppendChild` cost 8–11% on mounting 100 boundaries, with no screen reader watching either. Both now wait for the first tree.
>   - *Measured, left: the scroll row is 2% slower under AOT* (120.5 against 118.7 µs, medians of eight pairs), as is the whole table sent on connecting, whose code did not change. A build without the test's counter of summed positions was no faster.
> - *Kept: a click handler makes a node a button that Tab reaches.* The accessibility tree already called it a button, and Enter and Space already clicked it once focused, but only `.Focusable()` let it be focused. `.Focusable(false)` opts out.
> - *Kept: ring quads only while a ring shows in the window.* With every clickable node focusable, each table row reserved a clear ring quad: the table's 61 quads became 118, creating 1,000 rows took 9% longer, removing one 18% and scrolling 11%. Now the table draws its 61 quads and takes its old times. The Tab that shows the first ring repaints, as does the click that hides the last; between them, Tab restyles in place as before.
>   - *Rejected: one window-wide flag in the store.* Two windows on one thread share a store, and a ring shown in one would put quads in the other.
>   - *Rejected: a ring quad for the focused node only.* A Tab restyle would then leave a scene a repaint would not make, which the scene-equality test catches.

> **Decisions for DevTools and hot reload (phase 6)**
> - *Kept: DevTools is a second window in the same store, on the same thread, made of the framework's own nodes.* It reads the app's records directly, with no protocol, copies or locks, and its tree is a `VirtualList`, its fields `TextField`s. Two windows sharing a store already worked, each with its own restyles, focus and hover; picking and the stats leave DevTools' own root out.
>   - *Rejected: a separate process talking to the app.* It would need a serialised copy of the tree and graph, sent on every change, to show what the app holds in memory already.
>   - *Rejected: the panel drawn into the app's own window.* The inspector does that, read-only. Text fields, scrolling and a graph view need their own nodes and focus, which would then be in the app's tree, its hit testing and its accessibility tree.
> - *Kept: recording per graph, as a field.* Each thread's graph has a `Records` field, tested in its update loop and its memo and effect factories; a static test filters signals made, which have no graph at hand. The JIT and AOT table runs measured the same as before.
>   - *Rejected: one process-wide switch.* Tests run windows on many threads at once, and one opening DevTools would have made every other thread record, breaking their allocation checks.
> - *Kept: sites from `[CallerFilePath]` and `[CallerLineNumber]`.* The compiler writes them in at each call, so a site costs two arguments and no stack walk, and works under Native AOT. Signals keep theirs in a `ConditionalWeakTable`, so a signal holds no field for them.
> - *Kept: values as text through constrained `ToString`.* A struct's `ToString` is called on it in place, never boxed; references are read as objects as they are. The boxing test checks the formatter.
> - *Kept: a list of 29 style properties, each read and written by a `switch`.* No reflection, so it works the same under Native AOT, and each property parses what a person would type (`8 12`, `#336699`, `space-between`) and writes the builder call that makes it.
> - *Kept: DevTools catches up with the app at most every 100 ms.* It reads the whole tree again when it does (about 80 µs for 1,000 open rows), so following an animation at 60 frames a second would cost the app's frame time for a view a person reads.
> - *Kept: hot reload rebuilds each window from its root function.* The runtime has replaced the methods; running the root function again is the one way every edited builder runs. State outside it is kept because the app holds it. Updating only the nodes an edit touched would need to know which builder made each node, which the framework doesn't record.
> - *Fixed while building it: rows a virtual list gives other items during a frame got their state styles a frame late.* The window resolved state styles before the lists made their rows, so a row whose bound colour changed with its item, and which had a hover style, showed its old colour for a frame and, with no other change, until the next event. The window now resolves again after the lists update, and a test scrolls a row with both into view and checks its colour after one draw.

## Behaviour: popups, groups, presence and placing

The framework holds the behaviour controls are made of, as it holds text fields and scroll views: something that opens beside a trigger or over the window, a group the arrow keys move through, a highlight moved through a list while focus stays in a field, a part that animates in and out, typeahead, matching typed text, and placing one box against another. An app or a library makes its own controls from them, and [the headless primitives](#headless-primitives-iodineheadlesscsui) are made of nothing else.

```csharp
var hint = new Popup(Signal(false))
{
    DefaultSide = Side.Top, OpensOnFocus = true, Instants = PopupInstants.Hint,
};
Node Help(Node node)
{
    hint.AddTrigger(node).OpensOnHover = true;          // after a 600 ms rest
    return node;
}
Div().Children(
    Help(Div().P(6).Label("Help").Focusable().Child(Text("?"))),
    hint.Portal(() => hint.Positioner(Div(), new PositionerOptions { SideOffset = 6 })
        .Child(hint.Surface(Div().P(6).Rounded(4).Child(Text("Opens the guide")), Role.Unknown))));
```

- **Popups.** A `Popup` keeps whether something is open and on which trigger, asking `OnChange` first, and does what opening and closing take: the rest before a hover opens it, the corridor that keeps it open while the pointer crosses to it, Escape, a press outside and focus leaving, focus moving in and given back, placing its positioner beside the trigger in the same frame as the trigger moves, and holding the window while modal. Its options say how, in five groups:
  - *placing:* `Anchored` (beside its trigger, or over the whole window as a dialog: an overlay holding backdrop, viewport and surface, nested in the one it was built in), `AnchorsToPoint`, `DefaultSide`, `DefaultAlign`, `DefaultCollisionAvoidance`, `Layer`, and `Placing`, a function that places the positioner itself when it gives a placement (a select's list laid over its trigger);
  - *hover:* `HoverDelay`, `HoverCloseDelay`, `HoverRest` (the delay starts again as the pointer moves), `Hoverable`, `HoverCloses`, `PatientClick` (a press soon after a hover opening keeps it), `CrossedTriggersWait` (triggers crossed on the way to the popup wait for the corridor), `OpensAtOnceWhileShown`;
  - *focus:* `OpensOnFocus`, `FocusOpenWaits`, `TakesFocus`, `InitialFocusTo`, `FinalFocusTo`, `FocusReturn` (which closings give focus back), `FocusBackToPrevious`, `FocusOutAlwaysCloses`, `Inside`;
  - *closing:* `ClosesOnClickOutside` (a click, down and up both outside, rather than a press), `PointerDismissal`, `IgnoreOutsidePress`, `Alert`, and `Instants`, the rule for which openings and closings skip their transition (`PopupInstants.Never`, `Hint`, `Press`, `Menu`, `MenuInBar`, or your own);
  - *holding the window:* `Modality`, `ModalLayer`, `Reach`.

  Its parts take nodes: `AddTrigger` (returning a `PopupTrigger` that says whether hover opens it, its delays, whether a press on it closes the popup), `Portal`, `Positioner`, `Surface`, `Popover` (a positioner and surface in one node, which is all a picker or a menu needs), `Arrow`, `Backdrop`, `Viewport`, `Title`, `Description`, `Close`. `KeepMounted()` builds the portal's content now and keeps it, hidden while closed, and `OpenMethod` says what opened it (the mouse, a touch, the keyboard). `PopupGroup` shows popups one after another without waiting, as tooltips do.
- **Change details.** A control's change asks `OnChange(value, ref details)` first and is refused by `details.Cancel()`. `ChangeDetails` is a struct passed by reference, so asking allocates nothing; it says what caused the change (`ChangeReason`, 36 reasons from `TriggerPress` to `EscapeKey`), with what (`PointerKind`: mouse, touch, pen or keyboard), with which modifiers, and from which part.
- **Composite groups.** `Composite` makes a toolbar, tab list, radio group or toggle group one Tab stop: the item focused last, or the item marked active (the selected tab), or the first that isn't disabled. The arrow keys of its orientation move focus through the items in tree order, passing over disabled and hidden ones, and wrap unless told not to; Home and End go to the ends where it is told to. In a right-to-left layout, provided with `UI.ReadingDirection`, Left and Right swap. A key held with a modifier the group doesn't allow (`AllowedModifiers`; a radio group allows Shift), or one the group can't act on (an arrow of the other axis, past the end without wrapping), goes on to the nodes around it, so a group never swallows keys it doesn't use.
- **Buttons in a group.** A node with a click handler presses on Enter key down and Space key up, as a native button does. `.PressOnKeyDown()` makes Space press as it goes down and its release do nothing, as native toolbar buttons do.
- **Enter and exit.** `Presence` keeps a part that opens and closes in the tree while it animates out. Opening mounts it with `NodeStates.Starting` for one drawn frame, so its style transitions run from the starting values; closing gives it `Ending` and unmounts it once its transitions have finished (a frame later if it has none). Reopening as it animates out keeps the same node and turns the animation back; a part open when made doesn't animate in. Durations are the styles': `Presence` only counts frames and asks `node.IsTransitioning()`.
- **Typeahead.** `Typeahead` jumps to the next item whose label starts with what was typed within 750 ms (menus use 500), case ignored, from after the current item. Typing one letter again cycles through the items that start with it, unless a label starts with a doubled letter. A space continues a prefix but doesn't start one, so a list keeps Space for selecting.
- **A highlight without focus.** `VirtualFocus` moves a highlight through a list's items while focus stays elsewhere, in a field that filters them say, so typing still goes to the field. `Control(field)` makes the field name the highlighted item as its active descendant (`node.ActiveDescendant(() => item)`, which AccessKit sends), so a screen reader reads the item as if focus were on it. The item holds `Highlighted` and scrolls into view. `Move` goes to the next or previous item in tree order, passing over hidden ones and those `Shows` turns down, and comes round past the ends, through no highlight between them unless `StopsBetweenEnds` is off. The pointer highlights the item it is over and lets go as it leaves the list (`KeepOnPointerLeave`). `Moved` hears each move and what made it.
- **Matching typed text.** `TextFilter` matches text as a search box should: `Contains`, `StartsWith` and `EndsWith` ignore case, accents, width, spaces and punctuation, so "cafe" finds "Café", "newyork" finds "New York" and "ｆｏｏ" finds "foo"; digits and symbols count. It reads katakana as hiragana, a ligature or numeral as its letters ("ﬁ" as "fi", "Ⅻ" as "xii"), and "ß" as "ss", "æ" as "ae" and "ł" as "l", as a collator does at base strength. Letters lower case by the culture's rules. The folding is the framework's own, from Unicode 17, so it reads the same under invariant globalization; matching allocates nothing, the query folded once while the same query is asked about.
- **Placing.** `Anchoring.Place` puts a box of a given size against a side of another, aligned to its start, centre or end, and keeps it in the window, flipping and shifting: a port of floating-ui's, as Base UI uses. The positioner calls it; anything else may.

> **Decisions for the behaviour layer (C3f)**
> - *Chosen: the behaviour in the framework, the families in the headless library.* An app, the native backends and later components get popups, groups and presence from the framework, as they get text editing and scrolling, without the headless package. The headless library keeps what makes a family Base UI's: its parts, roles and rules, now options set on the framework's objects. Moving it now, before Select, Combobox, Autocomplete and Toast, means those are written once, on it.
> - *Chosen: a popup's kind became options.* The store switched on its family (tooltip, popover, preview card, dialog, menu, navigation menu) in about forty places. Each switch is now a named option, set by the family: a tooltip is `DefaultSide = Top, OpensOnFocus, Instants = Hint`; a dialog `Anchored = false, TakesFocus, FocusBackToPrevious, Instants = Never`. An app's popup can take any mix, and no behaviour depends on a name. Where a family differed in a rule rather than a setting, the rule moved to the family: a modal popover's layer (the pointer held, focus only with a close part to leave by, nothing while hover opened it) is the popover's `ModalLayer`.
> - *Chosen: which openings skip their transition is a rule the popup is given.* Four families had four rules, mapping why it opened or closed to an instant, and a menubar's menu a fifth. A delegate taking the details by reference (`PopupInstantRule`) holds each, as a static lambda that allocates nothing; `PopupInstants` has the five.
> - *Chosen: Space pressing on key down is a node's flag, read by the window.* Each grouped button had added two key handlers, one of them a closure. Now `PressOnKeyDown` is a field in the node's input entry, and the window presses on Space down where it would hold the key. Every bit of the node record's flags was taken, so it lives with the handlers, which such a node has anyway. Handlers around the node now hear Space first, as they do every key the window presses on. Building and removing 100 grouped toggles allocates 125,048 B against 141,048 under JIT (115,456 against 129,856 under AOT), 160 B a toggle less; Space on one takes 0.29 µs against 0.28 (0.37 against 0.35–0.36 under AOT), the ancestors' handlers asked first.
> - *Found: every pressable part allocated a closure it rarely used.* The old helper's group key handler captured its node, and C# makes a method's closure as the method starts, whether the branch that uses it runs or not: 32 B for every button, check box, menu item and trigger built. A menu built on open allocates 160 B less for its five items, and a radio group 32 B less a radio under AOT (the JIT's escape analysis had kept that one on the stack).
> - *Chosen: a trigger opens nothing on hover unless it says so.* The store's triggers opened on hover by default, and the dialog's turned it off. A framework popup is pressed open unless told otherwise, so the tooltip, preview card and navigation menu set it.
> - *Chosen: `UI.ReadingDirection` for which way the layout reads.* A group, a slider, a row of slots and a popup's inline sides read it where they are made. It was `Primitives.Direction` in the headless library, which held nothing else.
> - *Kept: the layer's helpers that menus need* (`Composite.Move`, `Edge`, `Ordered`, `IsForward`), now public, as the families use only the framework's public API.

## Building blocks: platform conventions, collections, selection and forms

The framework holds what controls on every platform are made of, so a library builds its controls from them: the headless families do, and skins and native backends will. React Aria's split of collections, selection and the behaviour over them is the model; nothing is a copy of it. Each platform's conventions are followed where people notice them: which controls Tab reaches, what a press in a list does, the order of a dialog's buttons, when a context menu opens. Finer points are left to skins.

```csharp
var fruit = new ListCollection<Fruit, int>(() => fruits.Value, f => f.Id, f => f.Name, f => f.OutOfStock);
var chosen = new SelectionModel<int>(SelectionMode.Multiple) { OnChange = (keys, ref details) => { if (keys.IsEmpty) details.Cancel(); } };
var list = new SelectableList<int>(fruit, chosen) { OnAction = id => Open(id) };

list.Root(Div().FlexCol().Label("Fruit"))
    .For(() => fruits.Value, f => list.Row(Div().Child(Text(f.Name)), f.Id));
```

- **Platform conventions.** `PlatformConventions` is one record per platform (`MacOS`, `Windows`, `Linux`, `IOS`, `Android`): which controls Tab reaches (`KeyboardReach`), the order of a dialog's buttons, whether a context menu opens as the button goes down or comes up, access keys, the modifier that adds to a selection (⌘ or Ctrl), what a plain press in a list does, whether a double click acts, and the tooltip, submenu and typeahead delays. `Default` is the running platform's, read from the OS where it is cheap (macOS's Keyboard Navigation setting); `Current` is the calling thread's, which an app or a test may set. Controls read `Current` when they act, so a change takes effect at the next key or press. Tests run on one fixed set on every OS (`TestWindow.Conventions`), so a test means the same on every runner.
- **Collections.** `ListCollection<T, TKey>` keys the app's items, with each one's text (for typeahead and accessible names) and whether it is disabled; `IndexOf` is a memo of the items. `TreeCollection<T, TKey>` flattens a tree by its expanded keys, a `KeySet`, with each row's level and parent. Both implement `IKeyedCollection<TKey>`, which the behaviour below reads, so an app can key its own structure. `FilteredCollection<TKey>` narrows one to the items whose text matches a query (`TextFilter`, or a rule of your own), keeping their order; its `Keys` change as the query does, for a virtual list, and `Matches(key)` says whether one item shows, for a row that hides when it doesn't. A filter changes which rows show, not what they are, so a selectable list reads a row's disabled state, level and expansion from the filter's source, and a keystroke doesn't describe every row again.
- **Selection.** `SelectionModel<TKey>` holds selected keys: none, one or several (`SelectionMode`); a press that replaces or toggles (`SelectionBehavior`, by default the platform's); an anchor that Shift extends from, replacing the last range as it grows or shrinks; select all; `DisallowEmpty`; and `OnChange`, asked with the proposed keys as a span and able to cancel. `IsSelected(key)` subscribes to that key alone, so a change re-runs the bindings of the keys that came or went, as `SetSelector` does.
- **Selectable lists.** `SelectableList<TKey>` wires a collection and a selection to a container and its rows, under `For` or a `VirtualList` (rows bound by key). The arrows move (mirrored right to left), Home and End go to the ends, Page Up and Page Down move by what shows, using the virtual list's layout where there is one so a row that doesn't exist yet can be reached, and typing jumps by text. Space and Enter choose; Shift extends; the platform's modifier adds; it and A selects all; Escape clears. With `OnAction`, Enter acts, as does a double click where the platform does. The list is one Tab stop, on the focused row or the first selected; `UsesVirtualFocus` keeps focus in a field and moves a highlight, named as the field's active descendant. For pickers and menus, `OnChoose` hears an item chosen (a press as the pointer comes up, Enter, Space or assistive technology's press) in place of selecting it, `RootHoldsFocus` lets the container hold focus with nothing highlighted, `HandleText` takes typing a trigger passes on, and `FocusKey` moves to any key, scrolling a virtual list to it first. A tree's rows (the role `Tree`, over a `TreeCollection`) also say their level and whether they are expanded. A row costs the list one entry, which its bindings read; presses and focus reach the rows through the container they are in. A selected row also holds `Emphasized` while focus is in the list, or in the field it serves, and the window is active, for a skin that shows the selection a person is acting on differently from one left behind.
- **Dialogs and access keys.** `.DefaultButton()` and `.CancelButton()` mark the buttons Enter and Escape press in their dialog (a modal layer, or the window) when nothing else took the key. `UI.DialogButtons(confirm, cancel, alternative)` sets both and orders them as the platform does: OK first on Windows, last on macOS and Linux. `.AccessKey('s')` presses a node on Alt and that letter where the platform has access keys, or focuses it if it is a field; `window.AccessKeysShown` is a signal that holds while Alt is down, for a skin to underline the letters.
- **Forms.** `Form` is the host side of validation; it knows no validation library. `FormField(name)` joins the form around it and keeps its control's state: dirty, touched, filled, its messages and whether it is invalid, as component states for styles (`Dirty`, `Touched`, `Filled`, `Valid`, `Invalid`) and as signals. Its `Label`, `Description` and `ErrorText` parts name and describe the control for assistive technology. `Timing` says when messages show: on submit, once a field is left, or as it changes. `SubmitAsync` touches every field, asks every validator, focuses the first invalid field, and calls `OnSubmit` only when none is; `Reset` puts the fields back. A validator is anything that implements `IFormValidator`, added with `AddValidator`: a field's own `Validate` function and `Required` are two.

```csharp
var form = new Form { Timing = FormValidationTiming.OnBlur, OnSubmit = ct => Save(model, ct) };
using var rules = form.ValidateWith(() => model.Snapshot(), AccountValidator.Instance);   // Iodine.Validation.CSUI
var email = new FormField(nameof(Account.Email)) { Required = true };
form.Root(Div().FlexCol().Gap(12), () => Div().Children(
    email.Label(Text("Email")),
    email.Control(TextField(address), () => address.Value),
    email.ErrorText(Div()),
    form.SubmitButton(Div().Child(Text("Create account")))));
```

- **The validation adapter.** `Iodine.Validation.CSUI` makes a model's `Iodine.Validation` validator (generated at build time, sync or async) a form's validator: each error's path names a field, an error with no path is the form's, and its severity is kept. `FieldNameOf` maps paths that differ from field names, and `Formatter` localizes messages.

> **Decisions for the building blocks**
> - *Chosen: the building blocks in the framework, the families in the headless library.* Collections, selection and the list behaviour are what a list box, a tree, a table, a select's options and a menu's items share. In the framework they serve the headless families, skins, native backends and an app's own lists alike.
> - *Chosen: conventions as one record per platform, read when a control acts.* A record is plain data a test or an app can replace whole, and comparing it costs nothing. A control reads it at the key or the press rather than when it is built, so an app can switch platform for a preview, as the playground does.
> - *Chosen: Tab follows macOS's Keyboard Navigation setting.* With it off, which is macOS's default, Tab passes over buttons and reaches fields and lists, as in AppKit. With it on, it reaches every control. The setting is read once, at start.
> - *Chosen: tests on one fixed set of conventions.* Tests written for one platform's behaviour would fail on another's runner. The tests set Linux's conventions with every control reachable and Base UI's 600 ms tooltip, everywhere; those that test a platform's behaviour set it themselves.
> - *Chosen: selections keyed, not indexed.* A key survives sorting, filtering and a virtual list's reuse of rows, where an index doesn't. A key set's readers subscribe to one key each, so selecting among 100,000 items re-runs two bindings.
> - *Changed: a list's row costs its entry.* The first version allocated about 1.6 KB a row: expanding a tree row made its 20 children for 33 KB. Each row had a closure for its key and one for each binding (selected, disabled, its Tab stop, and a tree item's level and whether it is expanded, with a second key closure in the tree), and a delegate for each handler (focus, press, the accessibility action, its removal). Two candidates were built and timed with `bench components` under JIT and AOT. In the first, the row's entry holds its key, and every binding reads it through `Reactive.Bind(node, state, apply)`, a new overload whose static lambda is handed the entry, so no binding needs a closure. The list also says a tree row's level and whether it is expanded, in the binding that says whether the row is disabled, as all three follow the row's index, and the tree's own bindings went. A row then cost about 1 KB (20.4 KB for the 20 under JIT, 19.5 under AOT). The second also took the handlers off the rows: the container's one press handler finds the row under the pointer, one window focus handler finds the row that took focus, and the rows share one accessibility action, which asks the window which row it runs for. A row then cost about 830 B (16.6 KB for the 20 under both), in the same time (20.7 µs against 20.6 under JIT, 24.2 against 24.4 under AOT), so the second was kept. The rows must now be inside the container, where a list's accessibility tree has them anyway. The container keeps its own focus handler: heard through the window's, its moving focus on to a row would have reached the older window handlers with focus already gone from it.
> - *Chosen: the form a contract, the library an adapter.* The form knows fields, messages and timing, and asks validators through `IFormValidator`. Iodine.Validation plugs in through `Iodine.Validation.CSUI`, as the family's rule has a host define the contract and an adapter implement it. The adapter builds against Iodine.Validation as a submodule, until both are on NuGet.
> - *Chosen: the pickers and menus on the building blocks.* `Select`, `Combobox`, `Autocomplete` and `Menu` read their options from a keyed collection, so typing and filtering read the collection's text rather than the nodes, the options can be a virtual list's rows, and typing on a closed select's trigger needs no option built. Each keeps the keyboard, pointer and accessibility behaviour it had, but for disabled options, which the arrows, hover and typing now pass over, as in a list and in React Aria.
> - *Chosen: one positioned surface.* Base UI's portal, positioner and popup are three elements because a browser needs a box outside the page's flow, a placed box and the styled popup. Here the portal is a node taking no space, so the positioner and the popup can be one node, `Popover`, as React Aria Components' is. The framework's `Popup` behaviour is underneath, unchanged. The backdrop went with them: a modal menu or select keeps the pointer from the window without one.
> - *Found: a highlight bound on every item cost more than the old menu's whole item.* Ported as written, "a menu built on open" allocated 10,120 B against 5,456. A `Highlighted` binding on each item made a closure, a binding and, as the binding ran, the item's state-style record. The highlight is now set as focus moves, on the old row and the new, as the old menu did, so an item holds neither until it is first highlighted. The rest was the list's rows, which now cost their entry (see *Changed: a list's row costs its entry*): the menu allocates 3,864 B, less than before the port.
> - *Chosen: a table's cells take focus from the keys only.* A press on a cell still focuses and selects its row, as a list's does, and Tab leaves the table from a cell as from a row; only the arrows, Home and End move between cells.

## Headless primitives: `Iodine.Headless.CSUI`

Controls with behaviour and no look: keyboard, focus, pointer and assistive-technology behaviour, and the states a style reads, with no colour, size or shape of their own. A skin (Mac, Fluent, Adwaita; later) or the app styles them. The behaviour is a port of [Base UI](https://base-ui.com) v1.9.0's (MIT; its notice is in `THIRD-PARTY-NOTICES.md`), taken from the requirement documents of the sister project Iodine.Headless.Blazor; what only a browser needs (element substitution, render modes, server rendering) is left out. The library uses only the framework's public API: where it needed more, the framework gained it (below), so an app or another library can build controls the same way.

```csharp
enum Align { Left, Center, Right }

var align = new ToggleGroup<Align>(Align.Left)
{
    OnChange = (value, ref details) => { if (value.IsEmpty) details.Cancel(); },   // keep one pressed
};
Node Item(Align value, string label) => align.Toggle(value).Root(
    Div().P(6).Rounded(4).Label(label).Child(Text(label[..1]))
        .When(NodeStates.Checked, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent)));

align.Root(Div().FlexRow().Gap(2).Children(
    Item(Align.Left, "Left"), Item(Align.Center, "Center"), Item(Align.Right, "Right")));
```

- **Parts.** A family is a class: make one where it is built, set its options, and hand each part its node (`Root`, and later `Trigger`, `Panel`, `Thumb`…). The node is yours: style it, label it, add handlers. Options that change are `Func<bool>`, read as signals: `Disabled = () => saving.Value`.
- **Values.** A control's value lives in a signal: give it yours (`new Toggle(isBold)`), or it makes its own (`new Toggle()`, read through `Pressed`). Either way a change asks `OnChange(value, ref details)` first, with the framework's [change details](#behaviour-popups-groups-presence-and-placing), and is refused by `details.Cancel()`. A grouped toggle asks its own handler, then the group's, with the same details; a cancel in the first means the second isn't asked.
- **Made of the framework's behaviour.** Groups are the framework's `Composite`, popups its `Popup` with each family's options, parts that come and go its `Presence`, and menus type ahead with its `Typeahead` ([above](#behaviour-popups-groups-presence-and-placing)).
- **Buttons.** The framework's button already presses on Enter key down and Space key up, as a native button does. The primitives add `FocusableWhenDisabled`, which keeps a button that is busy for a moment in the Tab order with focus, but takes no press; and, inside a group the arrow keys move through, `PressOnKeyDown`, as native toolbar buttons do.
- **Buttons and toggles.** `Button`, `Toggle` and `ToggleGroup<T>`. A toggle reads to assistive technology as a button that is pressed or not, and its node holds `Checked` while pressed. A toggle group's value is an `ImmutableArray<T>` of the pressed values; one value at a time unless `Multiple`.
- **Selection controls.** `Switch` flips on Space and Enter; its `Thumb` part gets its states. `Checkbox` takes Space on key up and not Enter, which belongs to the form; `Indeterminate` shows it mixed. Both have `ReadOnly` (focus, no change) and `Required`, said to assistive technology and held as states. `CheckboxGroup<T>`'s value is the checked boxes' values in the order checked; with `AllValues`, a `Parent` box is checked when all are and mixed when some are, and pressing it checks all, then none, then the boxes as they were left by hand, with disabled boxes keeping their state. `RadioGroup<T>` is one Tab stop on the chosen radio; the arrows of either axis (or of its `Orientation`) choose as they move, Shift held or not; Space chooses, Enter doesn't; a value no radio has chooses none.
- **Labels and indicators.** Each control has a `Label` part: pressing it focuses and presses the control, and its text is the control's accessible name, kept up to date as the text changes. Indicators (a check mark, a radio's dot) are mounted while they show, with `Starting` and `Ending` for an animation, or kept with `keepMounted`; they hold the control's states.
- **Displays.** `Progress` and `Meter` take a value read as a signal. A progress bar's null (or NaN) value makes it indeterminate; its parts hold `Indeterminate` or `Complete`; its indicator's width is the share done, and its own styles' while indeterminate. The default text is the place in the range as a whole percentage, from a table each culture writes once, so a moving bar allocates nothing; `Format` and `ValueText` replace it. `Separator.Root(node, orientation)` is a separator that says its orientation. `Avatar` loads an image off the UI thread, shows a `Fallback` until it has (after an optional delay, so a quick load doesn't flash it) or if it fails, and drops a load a newer path overtook.
- **Disclosure.** `Collapsible` is a panel under a trigger, expanded or collapsed to assistive technology. A panel as high as its content slides open and shut: its first frame lays the content out under the `Starting` styles, the panel's height is then held at what the content measured while a height transition runs from 0, and it is auto again once it has moved. Closing holds the height it has and `Ending` takes it to 0. `Accordion<T>` is collapsibles under headings, one open at a time or several (`Multiple`); its value is the open items' values, in the order they opened; each trigger is its own Tab stop and the arrow keys do nothing, as screen reader users expect there; a press asks the item's handler, then the accordion's.
- **Tabs and toolbars.** `Tabs<T>` is a tab list (one Tab stop; the arrows and Home and End move, and select only with `ActivateOnFocus`), panels that show while their tab is selected, and an indicator that sits under the selected tab, moved by a translation and sized along the list's axis in the frame the selection changes. A disabled tab takes focus and is never selected. A tab list selects its first enabled tab when given no value, and again when its selected tab is disabled or taken away, telling `OnChange` afterwards (`Initial`, `Disabled`, `Missing`). `Toolbar` is controls under one Tab stop: buttons (a disabled one stays reachable unless told otherwise), links (Enter only), groups that disable their buttons together, a separator across its axis, a toggle group that joins it (`Toolbar = bar`), and a text field that gives up an arrow only at the end of its text the arrow points past.
- **Text input.** `Input` makes a text field's text a signal: typing sets the signal, and setting it rewrites the field. `OnChange` is asked before each edit is made, with the text the edit would leave and its cause (`InputChange`, `InputPaste`, `InputClear`); a cancel refuses the edit, so the field and its value never disagree.
- **Number fields.** `NumberField` is a text field for a `double?` (null when empty) with buttons, keys, an optional wheel and a scrub area. Its field takes only what could be part of a number in its `Format`: digits of any script, the locale's decimal and group separators, one sign, the percent or currency symbol; a paste that doesn't read as a number is refused. While it has focus, typed text stays as typed and the value follows it whenever it reads as a number; leaving rounds it (when the format rounds), clamps it and writes it formatted. Up and Down step by `Step` (Shift: `LargeStep`; Alt: `SmallStep`), Home and End go to `Min` and `Max` when they are set. The `Increment` and `Decrement` parts step once on a click; held, they step at once, again after 400 ms and then every 60 ms, pausing while the pointer is off the button. They don't take focus, and leave the caret at the end of the field. `AllowWheelScrub` steps with the wheel while the field has focus; a trackpad steps once per 16 px. `ScrubArea` moves the value a step for each pixel the pointer drags across it, once it has moved `pixelSensitivity` px, and holds `Dragging` while it does. `SnapOnStep` lands on multiples of the step counted from `Min`. `OnCommit` hears the value an interaction settled on: when the field is left, after a key's or a click's step, and when a hold or a scrub is let go; never while typing. `NumberFormat` (decimal, percent or currency, with the currency symbol to show; fraction digits; grouping; a culture, or `Symbols` where cultures can't be looked up) formats into a span and parses any script's digits, full-width and Arabic separators included.
- **One-time codes.** `OtpField` is a row of single-character slots that hold one code: `new OtpField(6)`, and an `Input` part per slot, each a text field. Typing fills a slot and moves to the next; typing the character a slot already holds moves on without a change; a pasted code fills the slots from the one pasted into; Backspace empties the slot, or the one before an empty slot, and steps back; Delete empties the slot and stays; Ctrl+Backspace (Cmd on a Mac) clears the code. The arrows move between slots (mirrored right to left), Home and Up go to the first, End and Down to the last filled one. The field is one Tab stop: Tab enters at the first empty slot, and a press or `Focus()` on a slot past it lands there instead. Every character entered, typed, composed by an input method, pasted or set by a screen reader, loses its whitespace and is kept only if `Validation` takes it (`Numeric` by default; `Alpha`, `Alphanumeric`, `None`), then goes through `Normalize` (say, to capitals); `OnInvalid` hears what was refused. `OnChange` can cancel a change, `OnComplete` hears the code when the last slot fills (and on every paste that fills it). A slot holds a character, not a UTF-16 unit, so an emoji fills one slot. The root holds `Complete` and `Filled`, each slot `Filled`.
- **Scroll areas.** `ScrollArea` is a scroll view with scrollbars of its own, styled as the app likes. The `Viewport` part is a framework scroll view, so the wheel, trackpad momentum, dragging content, keys and scroll into view work as in any; the window's overlay bars stay off it. It takes focus while its content overflows, so the keys reach it. A `Scrollbar` part for each axis shows while the content overflows that way (or always, with `keepMounted`); its `Thumb` is sized to how much of the content shows (16 px at least) and moved along the track by a translation. Dragging the thumb scrolls in proportion; a press on the track jumps so the thumb's middle is under the pointer, then drags on; the wheel over a scrollbar scrolls its way, and at an end goes on to what holds the area. A scrollbar takes no press focus and is hidden from assistive technology: the view is what scrolls. The parts hold `Scrolling` while the user scrolls and for 500 ms after (a scrollbar and its thumb for their own axis; letting a thumb go ends it at once), and the thumb `Dragging`. `IsHovering`, `HasOverflowX`/`Y`, `Overflow` (the distance to each edge, start and end following the reading direction) and `IsAwayFrom(edge)` against `EdgeThreshold` are signals, for scrollbars that show on hover or shadows that fade in as content goes under an edge. A `Corner` part fills where two scrollbars meet, sized from them.
- **Sliders.** `Slider` has one thumb or several (`new Slider(20, 80)`), each value its own signal; `OnChange` and `OnCommit` get the values as a span. Pressing the track moves the nearest thumb there and drags it; pressing a thumb drags it from where it was taken, so it doesn't jump. The arrows step by `Step` (Shift: `LargeStep`), Page Up and Page Down by `LargeStep`, Home and End to the ends, or in a range to a neighbour. A right-to-left layout mirrors a horizontal slider; a vertical one runs bottom to top. A range keeps its values `MinStepsBetweenValues` steps apart; a thumb dragged into another pushes it (`ThumbCollision.Push`), swaps with it, or stops. Thumbs are moved by a translation, centred on their value or kept inside the track (`ThumbAlignment.Edge`); the `Indicator` spans from the start, or between the thumbs of a range. Each thumb is a Tab stop and a slider to assistive technology, with its value and range; while one is dragged, the parts hold `Dragging`. `ValueText()` makes a text of the values in the format.
- **Popups beside a trigger.** `Tooltip`, `Popover` and `PreviewCard` share their parts: a `Trigger`; a `Portal`, a node taking no space placed just after the trigger, holding what it builds while the popup is open or closing (or always, with `keepMounted`); a `Positioner`, a fixed box placed beside the trigger and drawn above everything; the `Popup` surface, which holds `Starting` and `Ending` and leaves the tree once its transitions end; and an optional `Arrow`. The positioner follows its trigger as views scroll, in the same frame. `Placement` (the side and alignment it landed on, the space there, the arrow's offset, the transform origin, whether the trigger is out of sight) and `AnchorBounds` read as signals. `PositionerOptions` sets the side (`InlineStart` and `InlineEnd` follow the layout direction), alignment, offsets (or functions of the sizes), collision padding and avoidance, `Sticky` and the overlay layer. The placing is `Anchoring.Place`, a port of floating-ui's, as Base UI uses.
- **Tooltips.** A tooltip opens once the pointer rests on its trigger for the platform's delay (1,000 ms on macOS, 500 ms on Windows and Linux; moving restarts the wait; a jitter under 2 px doesn't), or at once when the trigger takes focus from the keyboard; a press doesn't open it and stops it opening until the pointer leaves, and touch never does. It closes as the pointer leaves, unless the pointer is crossing to the popup: a corridor from where it left toward the popup keeps it open while the pointer keeps moving (`HoverablePopup = false` turns that off). Escape, a press outside or on the trigger and focus leaving close it too. A `TooltipGroup` shows one at a time and the next with no wait, until 400 ms after the last closed. A tooltip never takes focus and adds nothing for assistive technology: the trigger is named with what it says.
- **Popovers.** A popover is a dialog beside the button that opens it: pressing the trigger opens and closes it, and a press on another of its triggers moves it there. Opened by a press it takes focus (its first Tab stop, else the popup) and gives it back to the trigger as it closes. It closes on Escape, a click outside (down and up both outside), focus moving out, or a `Close` part. Its `Title` names it and its `Description` describes it; the trigger is expanded while it is open on it. With `openOnHover`, resting on a trigger for 300 ms opens it, and a press within 500 ms of that keeps it open as pressed. A `Backdrop` covers the window beneath, passing the pointer through while hover opened it. Popovers nest: Escape closes the innermost, and a press in the inner one is inside the outer.
- **Preview cards.** A preview card shows what a link leads to after the pointer rests on the link for 600 ms or the link takes focus from the keyboard, and closes 300 ms after the pointer leaves link and card, on Escape or a press outside. Presses on the link stay the link's.
- **Modal layers.** `node.Modal(() => mode)` makes a node a layer that holds the window in up to three ways: `TrapFocus` keeps Tab and Shift+Tab going round its stops; `HideOthers` shows assistive technology the layer and nothing else of the window; `BlockPointer` lets the pointer hover, press and scroll nothing outside it, and a wheel that reaches the end of a view inside it goes no further, so the page behind doesn't scroll. Layers stack, and each of the three belongs to the newest layer that asks for it: a menu opened from a dialog holds the pointer while the dialog keeps focus. A press a layer kept from what is under it still reaches the window's pointer handlers, its `BlockedBy` naming the layer.
- **Dialogs.** `Dialog` is a window over the window: a `Trigger`, a `Portal`, a `Backdrop` and a `Viewport` over the whole window, the `Popup`, its `Title` and `Description`, and `Close` parts. Modal by default: opening moves focus to its first Tab stop (or `InitialFocus`) and keeps it there, and the rest of the window is hidden from assistive technology and takes no pointer input. Closing gives focus back to the trigger, or to whatever held it if code opened it (`FinalFocus` chooses otherwise). It closes on Escape, a click on its backdrop or viewport (unless `DisablePointerDismissal`), its trigger, or a `Close` part. `Modal = PopupModal.TrapFocus` keeps focus and leaves the pointer free; `None` is a plain window that closes on a press outside or focus leaving. A dialog opened from inside another's popup is nested: drawn above it, Escape and a press outside close the top one only, and the one under it counts those open above it (`NestedOpen`, and the `Nested` and `NestedOpen` states). A nested dialog's backdrop isn't drawn unless forced, as one shade is enough.
- **Alert dialogs.** `AlertDialog` asks for an answer: the `AlertDialog` role, always modal, and closed only by its buttons, Escape or code, never by a press outside.
- **Drawers.** `Drawer` is a dialog that slides in from an edge (`SwipeDirection`, down by default) and is swiped back out. The drawer moves its popup along its axis as a transform: off its edge while it opens and closes, under the pointer while it is swiped. A transition on `Transform` animates it, and while swiped its parts hold `Dragging` and `Instant`, so it follows the pointer at once. Let go, it closes if flicked toward its edge (0.5 px/ms or faster, unless the swipe turned back 10 px) or moved past half its size, and springs back otherwise; pulled the other way it moves by the square root of the distance. A mouse or pen swipes from what takes no presses of its own (not a button, a field, selectable text or the `Content` part); a finger swipes from anywhere once it has moved 6 px mostly along the axis, and the press then clicks nothing. `SnapPoints` (fractions of the window's height, or pixels) let it rest part open: a swipe ends at the nearest, carried on by a flick, or closes it when closed is nearer; `SnapToSequentialPoints` moves one point at a time. A `SwipeArea` pulls it open under the pointer. `Progress`, `SwipeMovement`, `SnapOffset` and `SwipeStrength` (how hard a closing flick was) are signals; a drawer opened from a drawer tells it its height and when it is swiped; a `DrawerProvider` lets the app step back behind an open drawer (`Indent`, `IndentBackground`).
- **Modal popovers.** `new Popover { Modal = PopupModal.Modal }` keeps the pointer from the rest of the window, its trigger still in reach to close it. With a `Close` part inside it also traps focus and hides the rest from assistive technology, as a keyboard user then has a way out. Opened by hover it is never modal.
- **Menus.** `Menu<TKey>` is a list of actions opened from a button. Its items come from an `IKeyedCollection<TKey>`, as a [selectable list](#building-blocks-platform-conventions-collections-selection-and-forms)'s rows do: an item's key, its text and whether it is disabled are the collection's, so typing matches text the collection holds and the items can be the rows of a virtual list (`Layout`). Its parts are one positioned surface, `Popover`, built as the menu opens (or once, with `keepMounted`); an `Arrow`; an optional `List`, the part that scrolls; and the items: `Item(node, key)`, `LinkItem`, `CheckboxItem`, `RadioGroup<T>` and its items, `Group`, `GroupLabel`, `Separator`, and an `Indicator` for a check mark. `OnAction` hears the key chosen. It opens as the button goes down on the trigger; held 200 ms and let go over an item, the pointer chooses that item in one gesture, and let go outside it closes the menu. Down on the trigger opens it on its first item, Up on its last. The highlighted item holds focus: the pointer and the arrow keys move it (passing over disabled items, wrapping unless `Loop` is off), Home and End go to the ends, and typing jumps to the next item whose text starts with what was typed within the platform's typeahead time. Enter or Space chooses; choosing closes the menu and every menu it was opened from, focus back on the trigger, unless the item says `closeOnClick: false` (checkbox, radio and link items stay open by default). Escape closes one level; a press outside, Tab and Shift+Tab close it. Opened by a press it keeps the pointer from the rest of the window (`Modal`), its trigger in reach; with `openOnHover` it opens after a 100 ms rest, holds nothing and leaves focus on the trigger, and a press within 500 ms keeps it open. The highlighted item holds `Highlighted`; the trigger says it has a menu and whether it is expanded.
- **Submenus.** `new Menu<TKey>(items) { Parent = menu }` is a submenu: its `Trigger` wraps an item of the parent (`menu.Item(node, key)`), opening it beside that item, at its start (flipping sides for room) after the pointer rests on it for the platform's submenu delay (focus stays on the item), or with Right (Left right to left), Enter or Space on its first item. Left closes it back to its item, which stays highlighted while it is open; Escape closes one level (`CloseParentOnEscape`: both). The pointer crossing toward it through the parent's corner keeps it open (the safe polygon); moving onto another item closes it. Choosing in it closes the whole tree.
- **Context menus.** `ContextMenu<TKey>`, keyed as a menu is, opens at the pointer when the secondary button is pressed over its area (its `Trigger`): as the button goes down on macOS and Linux, as it comes up on Windows (`PlatformConventions.ContextMenuOnRelease`), as each system's menus do. Opened as it goes down, letting go over an item chooses it; held 500 ms or more and let go outside, it closes. A finger still for 500 ms opens it under a 10×10 box (more than 10 px of movement is a scroll), and the lifting finger and a stray touch in the next 500 ms don't close it. Shift+F10 and the menu key open it under the focused node, on its first item. It holds the window (focus kept in it, the rest hidden from assistive technology, the pointer kept off) and gives focus back to what held it. An inner area takes the press from an outer one.
- **Menubars.** `Menubar` holds the menus made with `Bar = bar`: one Tab stop whose arrows move between the triggers (menu items to assistive technology, in a menubar). Down opens a menu on its first item, Up on its last. While one is open the pointer onto another trigger, or the keyboard moving focus to one, opens that menu at once, without transitions (`PopupInstant.Group`); the arrows along the bar that a menu's items don't use go on to the next menu, wrapping. A click on the open menu's trigger closes it. The open menu keeps the pointer from the rest of the window with the bar in reach (`Modal`); if it refuses to close, the next doesn't open.
- **Navigation menus.** `NavigationMenu` is a site's or an app's main navigation: a `Root` (a navigation landmark), a `List` of items, `Link`s, and one popup its triggers share (`Portal`, `Positioner`, `Popup`, `Viewport`, `Arrow`, `Backdrop`). `Item(content)` makes an item whose `Trigger` opens a panel built into the viewport while it shows (or once, hidden while it doesn't, with `keepMounted`); `Item()` holds a link. The value is the open item, a `Signal<NavigationMenuItem?>` that is null while closed: `OnChange` hears each change the user makes, with its reason, and can refuse it, and the app writing the signal opens, moves or closes the menu without being asked. The pointer resting on a trigger for 50 ms, a click, Enter, Space or Down (Right on a list down the side, Left right to left) open its panel; opening never moves focus. Once the popup shows, the pointer moving onto another trigger moves it there at once, but one crossed on the way to the popup waits for the corridor; `ActivationDirection` says which way the new trigger lies, for a panel that slides in from that side. The panel leaving lies over the one coming in, at the viewport's corner and inert, until its transitions end. Moving between panels, the popup is held at the size it had for a frame while the positioner takes the new one, then given the new size, so a transition on its width and height moves it; it is back to its content's size once that has run, and keeps the size it had while it closes. Each trigger and link is a Tab stop, the arrows along the list move between them (disabled triggers too), stopping at the ends, and a panel's links move with every arrow, round from the last. Tab goes from the open trigger into its panel, and from the panel's end on to what follows the trigger. It closes as focus leaves the menu, on Escape (giving focus back to the trigger from the panel), on a click outside, 50 ms after the pointer leaves a menu it opened, and on a link made with `closeOnClick`; a click on the open trigger closes it, unless the pointer opened it less than 500 ms before. A link given `active` is the current page to assistive technology.
- **Nested navigation menus.** A `NavigationMenu` made with `Parent` is nested in a panel of that one: its root is a plain container holding `Nested` rather than a landmark, its triggers open on the pointer, a click, Enter or Space (no arrow key), and the arrows along its list go on past its ends, to the panel's. Given a `Portal` of its own, it opens a popup beside its trigger, flipping to the other end where there is no room, that closes on Escape (the nested one first), a click outside, focus leaving or the pointer leaving, as the top menu's does, and also as its parent closes or moves, for the same reason. Without one, its `Viewport` sits in the parent's panel and its panels show there: the viewport hears the pointer for it, the pointer crossing its other triggers on the way doesn't move it, Tab reaches the open panel right after its trigger, and it has no closing of its own, keeping its value while the parent closes and showing it again with the parent's panel. A link made with `closeOnClick` closes its menu and every menu it is nested in.
- **Selects.** `Select<TKey>` is a button showing an option chosen from a list it opens. Its options come from an `IKeyedCollection<TKey>` and what is chosen is a `SelectionModel<TKey>`, one key unless made otherwise: a `Trigger` (a combo box to assistive technology, its value the chosen option's text), a `ValueText` part showing the chosen options' text (the collection's) or a placeholder, an `Icon`, one positioned surface, `Popover`, an optional `List` (the list box, the part that scrolls; given a virtual list as `Layout`, End, Page Down and typing reach options whose rows don't exist yet), `Item(node, key)`s with their `ItemText` and `ItemIndicator` parts, `Group`s named by `GroupLabel`s, `Separator`s, and `ScrollUpArrow` and `ScrollDownArrow`. Pressing the trigger opens the list as the button goes down, and a second press closes it. Held, the pointer can go to an option and choose it by letting go, once the press has lasted 400 ms or the pointer has moved 8 px (over the chosen option, only after the 400 ms), so the release of a quick click chooses nothing; let go outside the trigger and the list, it closes the list. Down, Up, Enter and Space on the trigger open it on the chosen option, else on the first (Up: the last). The highlighted option holds focus: the arrows move it and stop at the ends, passing over disabled options, Home and End go to the ends, the pointer highlights the option it is over (`HighlightOnHover`), and typing jumps to an option by its text within 750 ms, with Space going on a word being typed. Enter, Space or a click chooses: the selection is replaced, asking its `OnChange` first, and the list closes, chosen or refused, focus back on the trigger. Typing on the closed trigger chooses the option it matches without opening the list, by the collection's text, so no option need be built. Escape, a press outside, Tab and focus leaving close it, and Shift+Tab closes it back on the trigger. While open it keeps the pointer from the rest of the window (`Modal`), not focus. `ReadOnly` lets it open and be browsed while choosing nothing; a disabled option chooses nothing, and the keys and typing pass it by. Given a selection of `SelectionMode.Multiple`, it chooses several: an option chosen turns on or off, the list stays open, and the list box says it is multiselectable.
- **The list over its trigger.** With `AlignItemWithTrigger`, the default, the list opens over the trigger as a native select's does: placed so the chosen option's text lies on the value text (with nothing chosen, the first option's, and that option highlighted), cut 10 px from the window's top and bottom, and scrolled by what is cut above. Where the trigger is within 20 px of the window's top or bottom, where less than the list (or 100 px) would show, or for a touch, it opens below the trigger as a popover does, flipping to stay in the window, until it closes. Scrolling a list over its trigger moves its options, and the list grows to follow them toward the window's edges before it scrolls; the arrow keys reaching an option out of view grow it the same way. The scroll arrows show while the list can scroll their way (never after a touch opening), and the pointer resting on one scrolls an option at a time every 40 ms.
- **Combo boxes.** `Combobox<TKey>` is a text field with a list of options it narrows as the user types, remembering the option chosen. Its options come from an `IKeyedCollection<TKey>` and the choice is a `SelectionModel<TKey>`; `Filtered` is the collection narrowed by the text, a `FilteredCollection<TKey>` whose `Keys` a virtual list can show, so only the rows in view exist however many options match. Its parts are an `Input` (a text field made with `TextField()`, a combo box to assistive technology, editable), an optional `InputGroup` holding it and its buttons, a `Trigger`, a `Clear` button, an `Icon`, a `Label`, one positioned surface, `Popover`, an optional `List` (the list box, the part that scrolls), `Item(node, key)`s with their `ItemIndicator`, `Group`s named by `GroupLabel`s, `Separator`s, an `Empty` part shown while nothing matches, and a `Status` part. Focus stays in the field: the arrows move a highlight through the options that match ([virtual focus](#behaviour-popups-groups-presence-and-placing)), which the field names as its active descendant, and Enter or a press chooses. Typing opens the list and narrows it by the collection's text (`TextFilter`, or `Filter` for a rule of your own; `Filters = false` leaves the narrowing to the app), and with `AutoHighlight` highlights the first match. Down and Up on the closed field open it on the chosen option, else the first or last; past either end the highlight goes back to the field, then round (`Loop`). Choosing replaces the selection, asking its `OnChange` first, writes the option's text into the field and closes the list; the list keeps showing the options it showed while it closes. Reopened with the text only mirroring the choice, the list shows every option. Emptying the field chooses nothing. Escape closes the list, and the field shows the chosen option's text again; on a closed field it clears text and choice. Pressing the field opens the list (`OpenOnInputClick`), the trigger toggles it, and a press on the group's padding focuses the field. The trigger and the clear button are no Tab stops and leave focus in the field; Tab, focus leaving and a press outside close the list. `ReadOnly` lets it be browsed and changes nothing. A disabled option is passed over and chooses nothing.
- **Several values.** Given a selection of `SelectionMode.Multiple`, a combo box chooses several, in the order chosen: an option chosen turns on or off and the list stays open, but closes when the field outside it was filtering; the field clears once the list closes. `Chips` holds a `Chip` for each key chosen, no Tab stops: Left at the start of the field moves to the last chip, Left and Right move between them, Backspace or Delete takes a chip's value off, and Backspace in the empty field takes the last off. `ChipRemove` is a chip's button.
- **The field in the popup.** Built inside the popup, under a `Trigger`, the field takes focus as the list opens and gives it back to the trigger as it closes; the trigger is then the combo box, its value what is chosen (`ValueText` shows it), and the field opens empty each time.
- **Autocompletes.** `Autocomplete<TKey>` is the same field with suggestions from a keyed collection: its value is the text, whatever was typed, and nothing is remembered as chosen. Enter or a press on an option writes the option's text into the field and closes the list; closing never changes the text, and Escape on the closed field clears it. Pressing the field doesn't open the list (`OpenOnInputClick`), typing and the arrows do; emptying the field closes it. `Mode` says what the list does: `List` narrows it, `Both` narrows it and has the field show the text of the option the keyboard highlights, completing what was typed (typing on edits the completion; the pointer doesn't complete), `Inline` completes without narrowing, `None` neither. `AlwaysHighlight` keeps the first match highlighted whenever none is, and `KeepHighlight` keeps the highlight as the pointer leaves.
- **A menu's filter field.** `new Menu<TKey>(items) { Filter = new MenuFilter() }` makes a menu filterable: its `Input` part, a search box, takes focus as the menu opens (not for a touch, which would bring up the keyboard), typing narrows the items in its `List` to those whose text (the collection's) matches, `Shown` being the collection narrowed, for a virtual list, and groups hide while none of theirs match. Focus stays in the field: the arrows move a highlight the field names as its active descendant, Enter chooses the highlighted item, and the arrow toward a highlighted submenu's side opens it, focus coming back to the field as it closes. Typing no longer jumps to an item: the field takes it. A `Clear` part, shown while there is a query, empties it; an `Empty` part shows while nothing matches. The query is a signal; `OnChange` is asked before it changes, with why, and closing the menu empties it (`PopupClose`), while the closing menu keeps showing it. `AutoHighlight` highlights the first match as the user types, and `AlwaysHighlight` whenever none is, keeping a pointer's highlight as it leaves; `Match` replaces the matching rule, and `Filters = false` leaves the narrowing to the app.
- **Toasts.** `Toasts` holds short messages that show in a stack and close by themselves. Anything on the UI thread adds one with `Add(new ToastOptions { Title = "Saved", Description = "…" })`, which returns its id, changes it with `Update(id, changes)`, closes it with `Close(id)` (all of them with `Close()`), or shows one for a task with `Promise(task, options)`: loading while the task runs, then its result or its error. An update changes only what it sets, and leaves a toast that is closing or gone alone, so a closed toast stays closed; adding with the id of a toast shown updates it. The parts show them: a `Viewport`, a landmark named "Notifications" that builds a node for each toast, newest first; a `Root` per toast, a dialog named by its `Title` and described by its `Description`; `Content`; an `Action`, which doesn't close it; a `Close`; and, for a toast placed beside a node (`Anchor`), a `Positioner` and an `Arrow`. Each closes after `Timeout` (5 s) unless it is loading or its own timeout is zero. The time waits while the pointer is over the stack, while focus from the keyboard is in it, and while the window isn't the active one, then goes on with what was left. Past `Limit` (3), older toasts stay, limited and inert.
- **The stack.** The stack is `Expanded` while the pointer or focus is on it (its parts hold `Open`), and each toast says where it is, for styles that fan it out or fold it: `Index`, `Behind`, `OffsetY` (the heights in front of it) and `Height`, with the manager's `FrontmostHeight`. F6 takes focus to the stack from anywhere in the window; Tab then reaches the first toast and walks on through them, and Tab or Shift+Tab out of the stack gives focus back to where it was. Escape closes the toast focus is in, and focus goes to the next, or back. A drag of more than 40 px down or right (or the directions given to `Root`) closes a toast. One that turns back 10 px springs back, and so does one too short; a way it can't go moves it by the square root of the distance, and the drag locks to the axis it starts along. While swiped, the root holds `Dragging` and `Instant`, and `SwipeMovement` is the drag, for the app's transform; it stays where it was let go as the toast leaves. Each toast is read out as it shows and when its text changes. A high-priority one interrupts, and is an alert dialog hidden from assistive technology until focus is in the stack, so it isn't read twice. The close button is heard only while the stack is open or while it has focus.
- **List boxes.** `ListBox<TKey>` is a [selectable list](#building-blocks-platform-conventions-collections-selection-and-forms) with the list box role, a `Label` part that names it, `Item`s (made with `For`, or a virtual list's rows bound by key), `Section`s named by a header, and an `Empty` part shown while there are no items. Given the virtual list as its `Layout`, it pages by what shows and reaches items whose rows don't exist yet. `SelectionMode.Multiple` makes it multiselectable to assistive technology.
- **Trees.** `Tree<T, TKey>` shows a `TreeCollection`: the rows it flattens, each a tree item that says its level and whether it is expanded. Up and Down move through what shows; Right expands a row, then goes into it; Left collapses it, then goes to its parent (both mirrored right to left). The `Toggle` part expands and collapses on a press without taking focus, and is hidden on leaves. `Expand` and `Collapse` change the expanded keys from code.
- **Tables.** `Table<TKey>` is a grid of rows, selected as a list's are: a `Header` row of `Column`s, `Row`s of `Cell`s and a `RowHeader` that names its row. A sortable column cycles ascending, then descending, as it is pressed, asking `OnSortChange` first, and says its order to assistive technology; the table holds the descriptor (`Sort`, a column id and a direction) and the app sorts its data by it, so sorting stays the app's, on any data. Right (Left right to left) on a row moves into its first cell and on along the row, and Left from the row to its last; past either end of the row, focus goes back to the row. In a cell, Home and End go to the row's first and last cell, and Up, Down, Page Up and Page Down move the selection as from the row, keeping the column. A cell takes focus only from the keys, so a press still focuses and selects its row.

**What the framework gained.** Component states (above, under state styles); `.TabStop(false)` for a focusable node that Tab passes over (a composite item that isn't the stop) and `.FocusableWhenDisabled()`; `node.Click()`, pressing a node as a key does; `node.States`, `node.IsDisabled`, `node.CanFocus` and `node.Parent`, `FirstChild`, `NextSibling` for walking the tree; `node.IsTransitioning()`; `UI.FramesDrawn`; `FrameCallback.Pause()` and `Resume()`; `PointerKind` on pointer and click events (SDL's touch and pen ids, `Keyboard` for a key press); `UI.UntrackScope()`; `SetSelector<TKey>`; `node.ActivateOnEnter(false)`, for controls Enter doesn't press; `node.LabelledBy(label)`, naming a node by another's text and following it; `node.AccessOrientation(…)`; the `Meter`, `RadioGroup` and `SpinButton` roles; `NodeStates.Complete`; `node.State(mask, () => states)`, binding several component states with one computation; `Composite.AllowedModifiers`; a `Range` value of NaN for "no value now"; `node.MeasureContent()` and `node.ContentSize`, a node's content laid out unshrunk and measured (below); `node.BoundsIn(ancestor)`, a node's laid-out box read as a signal; `UI.FramesRun`; `field.PassKeys(…)`, a text field leaving chosen keys to the nodes around it; `node.OnMouseUp(…)`, heard by the nodes a press went down on wherever the pointer is let go, and `node.OnWheel(…)`, heard before scrolling and able to take the wheel; `field.FilterEdits(…)`, asked before each edit with the text, the range, what would be inserted and where the edit came from (`EditSource`: typing, erasing, cut, paste, composition, assistive technology, undo, redo), and `field.OnTextChange(…)`, told the text after each edit as a span; `.KeepsFocus()`, for a node a press on leaves focus where it is (a stepper button); `UI.Ticker(…)`, a timer started, stopped and started again without allocating, that runs under its owner and stops with it; `NodeStates.Dragging`; `ChangeDetails.Direction`; change and commit handlers whose value may be a span; `NodeStates.Scrolling`; `view.ScrollState()`, a scroll view's offset and sizes read as a signal, and who moved it; `.Scrollbars(false)`; keys that scroll the view holding focus; `OverflowScroll()`, scrolling both ways; a text field keeping the selection an input method composes over when its edit filter refuses to delete it (below); `Fixed()`, a box placed and laid out against the window whatever holds or scrolls it; `node.WindowBounds()`, where a node is drawn in its window after scrolling, the part of the window it can show in and the window's size, read as a signal and updated in the frame a layout or scroll moves it; `OnWindowPointer`, `OnWindowKeyDown` and `OnWindowFocus`, input heard from anywhere in the window, newest first; `node.Contains(other)`, `FocusFirst()`, `IsFocusVisible()`, `FocusedInWindow()` and `IsInWindow()`; `node.DescribedBy(description)`, describing a node by another's text and following it; `PointerPassThrough(…)`, letting the pointer through a node and the overlays in it; `NodeStates.Instant`, under which a transition jumps; `node.Modal(…)`, modal layers (above), and `WindowPointerEvent.BlockedBy`; `node.AccessibilityModal(…)` and the `AlertDialog` role; `NodeStates.Nested` and `NestedOpen`; `node.IsInteractive()` and `node.CancelClick()`, for a gesture that takes a press over; the `MenuBar`, `MenuItemCheckBox`, `MenuItemRadio` and `Navigation` roles; `node.HasPopup(AccessPopup.Menu)`, saying what a trigger opens (AccessKit's has-popup), and `node.Current(…)`, the current page or step; `node.TextContent()`, a node's text as assistive technology would read it, for typeahead, and `node.TextContentEquals(text)`, whether it is still a text kept from before, told without making a string; `node.TabOrderAfter(anchor)`, Tab reaching a subtree right after another node and what it holds, wherever the subtree sits; `node.Inert(…)`, a node still drawn and laid out that the pointer, Tab and assistive technology pass by; `Composite.OneTabStop`, a group whose items are each a Tab stop and still move with the arrows; the behaviour layer itself, moved in from this library ([above](#behaviour-popups-groups-presence-and-placing)), with `node.PressOnKeyDown()` and `UI.ReadingDirection`; the `ComboBox`, `ListBox` and `Option` roles and `node.Multiselectable()`; a popup's `Placing`, `KeepMounted()` and `OpenMethod`; a window reusing the records of scrollbars it dropped (below); `node.ActiveDescendant(…)`, the item a field's highlight is on, sent to AccessKit as the field's active descendant; `VirtualFocus` and `TextFilter`, in the behaviour layer; the `SearchBox` role, and a combo box that is a text field said to be editable (AccessKit's editable combo box); `node.NextTabStop(backward)`, where Tab would put focus from a node, as the window walks it; `node.OnWindowActive(…)` and `IsWindowActive()`, the window becoming the one the keyboard goes to or ceasing to be; `AccessibilityHidden(() => …)`, bound to a signal; `node.Announce(message, priority)`, read out through the node's window; and handlers that add up. A second `OnClick`, `OnKeyDown`, `OnFocus` or other handler on a node used to replace the first. Now both run, the last added first, and a key handler that returns true stops the earlier ones. So a primitive keeps its behaviour when the app adds a handler of its own, and the app's comes first, as it can take a key the primitive would use.

> **Decisions for the primitives**
> - *Chosen: a class per family whose methods take your nodes, over functions that return built parts.* The parts of a family share state (a group's value, its Tab stop), and a class holds it with no lookup. Taking the node keeps all of the framework's styling and layout API on it, with nothing to forward. Options are `init` properties of type `Func<bool>`: a struct option type that took a value or a function was tried, and C# can't turn a lambda into one (CS1660).
> - *Chosen: one value model, a signal plus `OnChange` that can cancel.* Base UI has controlled and uncontrolled modes, fixed at the first render, with rules for crossing between them. Here a signal does both jobs: yours if you want to read or set it elsewhere, the control's own if not; refusing a change is a cancel.
> - *Chosen: handlers add up, last added first.* Replacing meant a primitive's own handler and an app's couldn't both be on one node. Delegates combined at build time cost nothing per event that wasn't already paid: the same one call when there is one handler.
> - *Changed: no closures on the press path.* The allocation tests found 128 bytes per toggle press when the whole suite ran, and none when the test ran alone: the press read its state through `UI.Untrack(() => …)`, two delegates per press. Alone, .NET 10's escape analysis kept them on the stack once the method was optimized. Under load the optimized code came later than the warm-up. `UI.UntrackScope()`, a `using` scope like `BatchScope()`, reads untracked with no delegate, so pressing allocates nothing however the code is compiled.
> - *Changed: a toggle reads its own key, through a `SetSelector`.* Each toggle first read the group's whole value, so a press re-ran the pressed bindings of all 100 toggles of the benchmark's group to restyle two: 3.0 µs a press, against 0.23 µs for a toggle on its own. The framework's `Selector` notifies only the old and new key but holds one key, and a toggle group's value is a set; `SetSelector` does the same for a set, as a public framework type, since the primitives use only the public API. A press now takes 0.28–0.30 µs (JIT; 0.35–0.37 AOT). Building the group costs 46 → 48–50 µs for 100 toggles, a graph record per toggle, with the same allocation. Moving `Selector`'s per-key records into a helper both share left it as it was: 62–67 ns to move the selection among 1,000 keys, against 63–64.
> - *Chosen: a one-value group's value is each toggle's own one-value array, made with the toggle.* Pressing a toggle in a one-value group then allocates nothing; with `Multiple`, each change makes a new array, as a value that never changes in place must.
> - *Chosen: the families without popups in four steps.* C2a was the selection controls and displays; C2b was Collapsible, Accordion, Tabs and Toolbar, with the framework hooks they needed (laid-out sizes and boxes as values and signals); C2c was Input, Number Field and Slider, with the input hooks they needed (releases, the wheel, edit filters, timers); C2d is OTP Field and Scroll Area, with a scroll view's state as a signal, key scrolling, and an allocation check run under Native AOT.
> - *Chosen: a panel measures its content in the frame that lays it out, rather than in a measuring pass of its own.* `MeasureContent()` keeps the extent of a node's content after each layout, as layout already did for scroll containers, so measuring costs nothing extra. The first try measured 0: the panel was 0 high under `Starting`, and flex layout shrank its content to fit. A panel that slides shouldn't squeeze what it holds anyway; it should clip it, as a browser's block layout does. So a measured node lays its content out as a scroll container does along its main axis: at the size it asks for, never shrunk, overflowing. Laying the panel out again with an auto height would also have measured it, at a second layout of its subtree per open.
> - *Changed: the measured mark is a style flag, not a set of nodes.* The first version kept measured nodes in a set beside the content sizes, which each flex container asked. Against C2a it made grid layout 3–7% slower under JIT and AOT (1,000 square cards, columns to fill: 48.7–49.2 → 51.4 µs under JIT; packed densely: 65.9–67.4 → 70.9–71.8 under AOT), and no flex row. Taking out either of its two checks on the common path won most of it back, so the cost was a branch and a call where every container passes, not work per node. `Style.MeasureContent` is a `bool` in padding beside the overflow fields the same code already reads, so the style doesn't grow. Tested beside them as a second condition, it left the AOT build's grid rows still about 2% slower (1–1.5 µs on 52–66), where a build without the checks matched C2a. Since `Overflow.Scroll` is the only value with bit 2, "a scroll container, or measured" is one test, `((X | Y | (measured ? 2 : 0)) & 2) != 0`; with it every layout row overlaps the build without the checks under AOT, and C2a's under JIT (four runs a side, medians within 2.6%). `MeasureContent()` became a style builder, as `OverflowHidden()` is.
> - *Chosen: only a panel as high as its content has its height held.* A panel given a height moves between it and 0 by itself, so the held height would only replace the consumer's: the first version wrote auto over a panel's fixed height, and a test caught it.
> - *Changed: a node laid out in a drawn frame counts as shown, for transitions.* A transition started only for a node that had been painted, so that one made and changed before it ever appeared jumps. A 0-high panel paints nothing, so it never counted, and its height jumped from 0 to full. Now a node counts once a frame was drawn after its targets were first seen, unless it is hidden; one that is painted counts as before. This is CSS's rule: a box that has a computed style transitions, painted or not.
> - *Changed: `Presence` waits for a frame to run, not to draw.* A deferred `Ending` (a panel holds its open size for a frame before it slides) that changed nothing on screen drew no frame, and the panel waited for ever to unmount. A kept panel with no styles for `Ending` found it. `UI.FramesRun` counts frames that ran, drawn or not: once it has moved on, a change has been shown or had nothing to show.
> - *Chosen: laid-out boxes as signals, laid out again in the same frame.* A tab indicator follows its tab's box. Read after a frame, it would be a frame behind, and a selection would show the indicator under the old tab first. `node.BoundsIn(ancestor)` registers a watch the store writes after each layout that moves the node; the bindings that read it run then, and the window lays out again, up to three passes, before it paints. A watch is dropped with either node; with none, the frame doesn't look.
> - *Chosen: the indicator moves by a translation and sizes by layout.* Insets don't transition, and a transform does, in place, without layout. The width must lay out, as it changes what the indicator holds.
> - *Chosen: tabs choose for themselves at the start of the next frame.* Writes made while a tab list is built run its effects at once, one tab at a time, so choosing as each tab is made would choose among half the tabs (a list whose first tab is disabled chose none). A frame callback, started when the tabs, the value or a tab's disabled state change, chooses once all of them are made, before the frame lays out. Base UI does this only for a list that isn't controlled; here a signal-held value has no controlled mode, so every list does it, and `OnChange` is told afterwards.
> - *Chosen: an accordion's `Disabled` reaches the triggers only.* The window's disabled state stops a node and everything in it, which would disable links and fields in the panels. Base UI's disabled item only marks its parts; here `item.Disabled` reads it for styles.
> - *Chosen: an accordion item needs a value.* Base UI makes one up when it is left out, a string, which a typed value can't be.
> - *Chosen: a toolbar's field passes keys before the editor sees them.* The window gives a focused field its keys before any handler, so the toolbar never saw an arrow at the end of the text. A per-field filter, `PassKeys`, asked first with the field's selection and length, leaves the keys it picks to the handlers around it; `PassesUpDown`, which a stepper used, was the one-off of this.
> - *Chosen: a link takes Enter and not Space*, as native links do, for every node with the link role, not only a toolbar's.
> - *Changed: a label with no text names by its own label.* A panel named by its trigger read the trigger's text; a trigger labelled with `.Label(…)` and holding an icon gave an empty name. The accessible-name rules use the label node's own name then, and so does this.
> - *Chosen: labels name through a relation, not a copied string.* `LabelledBy` keeps both nodes: the label's text is read when the accessibility tree is built, and a change to the text refills the control's record, the same incremental update as any other change. A copied name would go stale when the label's text changes.
> - *Changed: the label links moved out of the access record.* They were first two `Node` fields on the record every node with a role or label has. The A/B against C1 caught it: building 100 toggles allocated 3,232 B more, 32 B a toggle, with no label in sight. The links now live in two tables the store makes with the first label, and building the group allocates what it did before C2a.
> - *Chosen: a radio group chooses as the arrows move, and allows Shift.* That is what native radio groups do and what Base UI does. The composite group lets only the modifiers a family names through, so Ctrl or Alt with an arrow still go to the app.
> - *Chosen: opacity fades bind opacity.* Opacity is in the effects table, drawn through a layer, not in the style a state style writes. A fading part binds `.Opacity(() => presence.Status is TransitionStatus.None ? 1 : 0)`, and `Presence` waits for that transition as for any other. C1's documentation set it in a state style; that line didn't compile, and the site's snippet build, which CI runs, failed on Windows and Linux. The snippet build is now part of the gates run before each commit.
> - *Chosen: "50%" under the invariant culture.* .NET writes the invariant culture's percentages as "50 %". This framework's own projects and many AOT apps run with invariant globalization, and a progress bar there would read oddly to everyone. With no language to follow, the default text reads as English does; any named culture writes its own.
> - *Changed: the parent box builds no arrays when no box is disabled.* "All" is then `AllValues` itself and "none" is empty. Building both for 100 boxes on every press allocated 685 B; now a press allocates nothing.
> - *Chosen: a refused edit never happens.* An `Input` or `NumberField` whose `OnChange` cancels refuses the edit before it is made, through the field's edit filter, rather than putting the text back after. The text then can't show a value the control doesn't hold, even for a frame, and the undo history has nothing to take back. The filter is asked about undo and redo too: a refused undo stays undoable.
> - *Chosen: one string per edit.* An `Input` asks with the text the edit would leave, which it has to make as a string for `OnChange`; once the edit is made, the signal takes that same string when it matches the field, so typing a character makes one string, not two. `OnTextChange` reports the field's text as a span, so a listener that doesn't need a string makes none.
> - *Chosen: a number field's text is left alone while typing.* Writing the value back on each keystroke would turn "1." into "1" and "1,0" into "10" as they are typed. The value follows the text whenever it reads as a number, and the text is written from the value when the field is left, when a step changes it, or when it is set elsewhere.
> - *Chosen: stepping with snap goes to the next multiple in the step's direction.* From 2.5 with a step of 1, up goes to 3 and down to 2, not to 3.5 and 1.5, as a stepper on a grid is expected to.
> - *Chosen: a scrub steps by the distance moved.* The pointer's movement along the area adds up, and once it reaches `pixelSensitivity` px the value moves a step for each pixel of it. Movement under the threshold is kept for the next event rather than dropped, so a slow drag scrubs as far as a fast one. Base UI also locks and hides the pointer and draws its own cursor, which wraps at the screen's edges. That needs relative pointer mode from the platform layer, and is left for later; the scrub works with the pointer where it is.
> - *Chosen: a held stepper is one `Ticker`, started again on each press.* `UI.After` makes a timer per call; a held button restarts its timer on every press and release, and the ticker makes none. It ticks under the field's owner, so a field removed while its button is held stops ticking.
> - *Chosen: a slider's values are one signal per thumb, not an array.* An array value would be a new array on every drag frame. `OnChange` gets the proposed values as a span over a buffer the slider keeps, and a range's two values are set in one batch, so each binding runs once.
> - *Chosen: thumbs move by a translation; the indicator by its width.* A transform is edited in place, without layout; a thumb dragged every frame then lays nothing out. The indicator's width must lay out, as a width changes what the node holds; moving it by a scale would distort a rounded or bordered indicator.
> - *Chosen: a thumb's centre is computed from its value, not read from layout.* The grab offset first used the thumb's laid-out box, which doesn't include its translation; a press on a moved thumb measured from the wrong place and the thumb jumped. Hit testing already follows transforms; the slider now places the press against where the value draws the thumb.
> - *Changed: a slider sorts its values itself.* The AOT run of the benchmark showed a range dragged with one thumb pushing the other allocating 576 bytes a frame, where the JIT run, and the allocation tests, which run under JIT, showed none. A probe split it down: under Native AOT, `Span<double>.Sort()` allocates 48 bytes a call, with two values or a thousand, and the slider sorted its values on each read, several times a frame. An insertion sort, the fastest for the few values a slider has, allocates nothing under either. The framework's other sorts run when memory is trimmed, which is allowed to allocate.
> - *Changed: the window's record of a press stays the size it was.* Remembering which button pressed, for its release, added a field to the window, and the benchmarks that mount a window per operation allocated 8 bytes more. The press's click count, an `int`, is now a `ushort` beside the button, in the same four bytes.
> - *Deferred: a slider's value text for screen readers.* A thumb says its value and range, which a screen reader reads as a number. Base UI also gives the formatted text ("25%", "$1,000"); here that would be a string made every drag frame. It waits for the accessibility tree to take formatted text from a span.
> - *Chosen: invariant globalization keeps working.* With `InvariantGlobalization`, which this repository sets and many AOT apps do, `CultureInfo` can't load a culture's data. `NumberFormat.Symbols` takes a `NumberFormatInfo` the app fills in, so a number field can still read and write "1.234,5" or "25 %".
> - *Changed: `NodeStates` from a byte to a uint.* Seven of its eight bits were used (six interaction states and Disabled), and the component states need fourteen more. Other options were a second state set per node, or a byte of component states beside it. The wider field keeps one test for "does any variant match" and one ranking (the highest bit set) for which style wins. The states live in the side record of a node that has state styles, not in every node's record.
> - *Chosen: an OTP field is a text field per slot.* Each slot then gets what any field has for free: an input method's text, the clipboard, a screen reader setting its value, the caret and selection. The field refuses every edit a slot would make to itself (through its edit filter) and makes its own change to the code, so the slots never show a character the code doesn't hold.
> - *Chosen: a slot holds a character, not a UTF-16 unit.* The code is counted in runes, so an emoji or a letter outside the Basic Multilingual Plane fills one slot rather than two halves.
> - *Chosen: one string per change.* The code is a string, made once per change and handed to `OnChange`, the signal and `OnComplete` alike: 32 to 40 B a keystroke. The slots' text is written from it in place.
> - *Changed: a field keeps a selection an input method composes over, when its filter refuses to delete it.* Typing over a selected slot with an input method (pinyin, kana, dead keys) first deletes the selection, as an edit, and the slot's filter refuses every edit. The deletion was refused but the caret collapsed, so the composed character landed beside the old one: "1" became "12". Now the editor holds the selected text aside while the composition shows, puts it back and selects it again if the composition is cancelled, and the filter is asked once, when the text is committed, with the selection as the range it replaces. A field's text and its accessible value include the held text meanwhile.
> - *Deferred: a masked OTP field and submitting the form when the code is complete.* The framework has no password field to mask a slot with, and a form to submit comes with C4's field and form parts, as does a read-only mode for text fields (a read-only OTP field now refuses edits but its slots still take a caret).
> - *Chosen: a scroll area's view is a framework scroll view.* Everything that scrolls a view (the wheel, a trackpad's momentum, dragging content, keys, Tab bringing a node into view) stays the window's, tested once for every view; the area only adds scrollbars that read the view's state. The window's own bars stay off it, through `.Scrollbars(false)`.
> - *Chosen: a view's state is a signal written as it scrolls and after layout.* A thumb follows the offset and is sized from the content; read after a frame, it would be a frame behind the content, and a resize would show the old thumb first. `view.ScrollState()` registers a watch that the window writes when the offset is set and after each layout, before the frame is drawn, as `BoundsIn` does.
> - *Chosen: who moved the view travels with its state.* The parts show `Scrolling` when the user scrolls, not when code does: a list that scrolls a new message into view shouldn't flash its scrollbars. The window already knew the source at each place it sets an offset; `ScrollState.ByUser` carries it.
> - *Chosen: keys scroll in the framework, for every scroll view.* A view had no keyboard scrolling at all, so a keyboard user could not read content that didn't fit unless something in it took focus. A key no node took now scrolls the innermost view around focus that can move, and the scroll area's view takes focus while it overflows, so Tab reaches it.
> - *Chosen: a thumb moves by a translation and sizes by layout*, as a slider's thumb and a tab indicator do: scrolling then lays nothing out.
> - *Chosen: `Scrolling` lingers through one `Ticker` per axis, started again on each move.* A timer per move would allocate as fast as a trackpad sends events.
> - *Changed: the window makes no scrollbar record for a view whose bars it doesn't draw.* The benchmark's allocation check caught the scroll area's view allocating 120 B per wheel event where the same view with the window's bars allocated nothing. A probe sampling the allocations named the window's scrollbar record: the wheel made one to show the bars, the next paint dropped it because no bar was drawn, and the next event made another. It skips views with bars of their own now, and windows with overlay bars turned off, which had the same churn.
> - *Changed: a part made before the part it follows looks again once that one is made.* Nested as it reads, `tabs.List(Div().Children(…, tabs.Indicator(…)))` makes the indicator first: C# builds the arguments before the call. The indicator found no list, read nothing that changes when one is named, and stayed hidden; a scroll area's scrollbar or corner made before its view did the same. The playground found it. Tabs and the scroll area now move a version signal as the list, a tab, the view or a scrollbar is named, and a part that found nothing reads it, so its binding runs again then. A part that found what it follows doesn't read it, so a steady frame pays nothing.
> - *Chosen: the components benchmark is also an allocation check, run under Native AOT.* The allocation tests run under JIT. In C2c, AOT turned out to allocate where JIT didn't (`Span.Sort`), and only a look at the AOT table found it. `bench components --alloc-check` fails when a row allocated more than its budget over all its timed calls (the totals, not the rounded figure per call); every row's budget is 0 but those that allocate by design (building nodes, a check-box group's new array, one string per typed character). The local gates publish the benchmark with Native AOT and run it; CI doesn't, as a publish takes minutes on every runner.
> - *Chosen: the popups in five steps.* C3a is Tooltip, Popover and Preview Card with the framework hooks every popup needs (fixed boxes, where a node is drawn as a signal, input from anywhere in the window); C3b the modal machinery with Dialog, Alert Dialog, Drawer and a modal popover; C3c the menus (Menu, Context Menu, Menubar, Navigation Menu); C3d Select, Combobox and Autocomplete; C3e Toast. Each builds on the one before, and each is a commit with its own benchmark.
> - *Chosen: a popup lives in the tree just after its trigger, in a portal that takes no space.* Base UI moves a popup's DOM to the end of the body and puts focus guards around it so that Tab still goes from the trigger into it. Here a popup needs no move to draw above everything: its positioner is a fixed box drawn as an overlay. Left in place, it is where Tab goes next from the trigger and where a screen reader reads it, it leaves through the next Tab stop after the trigger, and a press inside a nested popup is inside the outer one in the tree. There are no guards to keep in step.
> - *Chosen: fixed boxes in the framework, rather than a popup layer beside the root.* A second root would need its own tree order, focus order and accessibility parent, and the trigger's context (theme, direction, error boundary) would not reach it. A fixed box keeps all of that from where it sits; layout places it at its insets from the window, and paint and hit testing take its position from the window.
> - *Chosen: placing in a binding that reads where the trigger is drawn.* `node.WindowBounds()` is a layout watch, as `BoundsIn` is, also written when a view scrolls. The positioner's binding reads it and its own size, places, and writes its insets, and the window lays out again in the same frame, so a popup is never drawn a frame behind its trigger, opening or scrolling.
> - *Chosen: one window handler per popup, newest first.* A popup must hear presses outside it, Escape wherever focus is, and focus leaving it; none of these reach its nodes. A handler per popup on its portal, run newest first, makes Escape close the innermost of nested popups and stop there, with no tree of popups to keep. A handler goes with its node.
> - *Chosen: hover from the pointer's own moves.* `OnHover` says the pointer entered a trigger, but not where it is or what kind of pointer it is. The window pointer handler gets both with every move, so the rest timer, the jitter check, touch and the corridor are worked out there, from the hover state `OnHover` keeps.
> - *Chosen: floating-ui's safe polygon, ported.* The pointer leaving a trigger for its popup crosses ground that is neither. In the rectangle between trigger and popup it stays open. In the corridor, a shape from where the pointer left to the popup's far edge, it stays open while the pointer keeps moving faster than 0.1 px/ms; slowing below that, or stopping for 40 ms, closes it, as a person who stopped there has changed their mind. Anywhere else closes it.
> - *Chosen: a press outside closes on press for hints and on release for a popover.* A tooltip or preview card goes as soon as a press lands elsewhere. A popover holds work, so it closes on a click: down and up both outside. A drag that began inside, selecting text say, and ended outside keeps it.
> - *Chosen: `Instant` makes transitions jump, in the framework.* A popup closed with Escape, or the next tooltip of a group, should change at once. Base UI marks those with an attribute for the stylesheet to test. Here transitions are set on the node, not per state, so a style couldn't say "none while Instant"; a node holding `NodeStates.Instant` now jumps where a transition would have moved it, and `Presence` finishes a frame later.
> - *Changed: focus moves into a popover once it is laid out, not a frame later.* The first version moved focus from a frame callback after opening. A press on a nested popover's trigger found the inner popup built but not yet in the window, and focus stayed on the trigger. Now focus moves at once when the popup is in the window and showing, else from a binding that reads the popup's laid-out size, the first moment it can.
> - *Changed: the accessibility tree places a fixed box in the window when what holds it moves.* The incremental position pass (phase 7) summed a moved parent's position into its children, fixed ones included, so the inner popover of two read 120 px off where it was drawn, and a click through the accessibility tree missed it. The full pass already reset at a fixed box; the incremental pass now does too, and a test moves an outer fixed box and checks the inner one.
> - *Changed: a fixed box takes the paint path of a node with effects, so every other node tests nothing new.* The first version tested each node's position as it was painted, and the frame that culls 10,000 rows made with `For` (one call per row) ran 5–8% slower under JIT. Layout now notes each fixed box the first time it places one, and the window gives it effects (an opacity of 1, no layer), which already send a node down the longer path; that path places it in the window. The layout tree keeps the fixed boxes and each window's last size, and lays a window's fixed boxes out again only when that window's size changes, where it had laid out every fixed box whenever any window of the store differed from the last one laid out. It drops freed boxes once they outnumber the live ones, so a popover built on each of 100 opens leaves at most 18 behind (a test checks it), and nothing is done per node freed.
> - *Kept: the cull test for an untransformed node in plain numbers, and `Bounds.Offset`, `Scale` and `Intersects` always inlined.* Under JIT the slowdown remained after that change (35.0 µs against 32.9); under AOT, and under JIT with dynamic PGO off, this commit was already a little faster. The compiled code showed why both runtimes were slow: the clip and the node's ink went through the stack, as a struct passed by `in` must, and under AOT the three helpers were calls, a quarter of the frame. Writing out the test for the usual case (no transform, no live layer) and inlining the helpers took the frame to 33.3–33.7 µs under JIT, against 32.8–33.0 before this commit, and to 38.2–38.4 under AOT, from 71–73.
> - *Deferred:* the viewport that morphs between triggers' contents; payloads (`ActiveTrigger` says which trigger opened it); following the cursor along an axis; preview cards anchored to a line of wrapped text; `aria-haspopup` and `aria-controls`, which the accessibility tree has no properties for; a tooltip closing on Enter or Space on its trigger; Escape ignored while an input method composes; `initialFocus` and `finalFocus` options; and the modal popover, which comes with C3b's focus trap.
> - *Chosen: modal layers in the framework, as one stack per store.* A dialog needs focus kept in it, the rest of the window hidden from assistive technology and the pointer kept off it. Base UI does each in the page: focus guards around the popup, `aria-hidden` on everything else, `pointer-events` off on the body and the page's overflow locked. Here there is no page to mark, and the window already decides each of these in one place: where Tab goes next, what the accessibility tree holds, what the pointer hits. Each asks the stack for the newest layer holding its concern, a test of a count when no layer is open, so a window without a dialog pays nothing. A binding keeps the stack current, so it is right before the next event.
> - *Chosen: the rest of the window is left out of the accessibility tree, not marked.* AccessKit has no inert flag; a node marked hidden is still in the tree for a screen reader's reading mode to walk into. The tree built under a modal layer holds the path from the window to the layer and the layer's subtree, and is built again when the layer changes.
> - *Chosen: a press a layer blocks still reaches the window's pointer handlers, with `BlockedBy`.* A modal dialog with no backdrop must close on a press on its layer, and a dialog under a nested one must not close on a press on the nested one's layer. The hit test hits nothing then, and `BlockedBy` says whose layer stopped the press; a nested dialog's handler, newer, runs first and tells its parent the press was its own.
> - *Kept: an overlay inside an overlay is drawn after it.* A nested dialog is built inside its parent's popup and must be drawn above it. The window already draws overlays in waves, each wave the overlays met while drawing the last, so nesting decides the order with no z-index to manage; `Layer` orders the overlays of one wave.
> - *Chosen: a dialog is one overlay holding backdrop, viewport and popup*, drawn in tree order, so the backdrop is always under its own popup and over what was there before.
> - *Chosen: focus goes back when the dialog is asked to close, not after its exit animation.* Base UI returns it once the popup has left the page. Here a key pressed while it animates out goes to the trigger, not to a dialog on its way out.
> - *Chosen: a drawer is a dialog with a swipe added*, on the same popup store. The modal layer, nesting, focus and closing are the dialog's, tested once.
> - *Chosen: the drawer writes its popup's transform, and the app's transition moves it.* Base UI sets CSS variables (swipe movement, snap offset, heights) for a stylesheet to build a `transform` from. A style here doesn't compute, so the drawer composes the transform from its offset itself, and gives the same numbers as signals for everything else (a backdrop's opacity, the app stepping back). `Instant` while swiping makes the popup follow the pointer; let go, the transition runs from wherever it is.
> - *Chosen: a swipe takes the press over.* `node.CancelClick()` makes the press going on click nothing when let go: a finger that swipes from a button and comes back over it doesn't press it.
> - *Chosen: what a mouse can't swipe from is what takes presses of its own.* Base UI's list is HTML's interactive elements and its content part. Here a node says so itself: it takes focus, clicks or presses, or holds text to edit or select (`node.IsInteractive()`).
> - *Changed: a composite group takes arrow keys only from its own items.* A dialog opened from a toolbar button is built in the toolbar's subtree, and the arrow keys pressed in the dialog reached the toolbar, which moved focus out of the dialog to the next button. Base UI's portal moves the dialog's elements elsewhere in the page, so the keys never meet. Here the group checks that focus is on it or one of its items, which also keeps it from taking arrows from a field in a popover opened from it. Stopping the keys at the popup instead would also have stopped them scrolling a view in the dialog. The test runs only for a key the group moves by: made for every key, it showed in the A/B as Enter on a grouped toggle 6% slower under AOT.
> - *Changed: contexts of two types no longer share keys.* `Context<T>` numbered its keys with a static field, and C# keeps a static field of a generic class once per type argument: the first `Context<Drawer?>` and the first `Context<PopupStore?>` both got key 1, so a drawer hid the dialog it was from its nested dialogs. One counter numbers every context now, and a test provides three of different types at once.
> - *Kept: `BlockedBy` a node on the pointer event.* It makes the event 16 B larger, copied for each window handler. The A/B showed a pointer move 5% slower under AOT; a build with a one-byte flag in its place measured the same as this one, so the node stays, and with it a test as plain as `e.BlockedBy == host`.
> - *Changed: the window stays the size it was.* The A/B against C3a showed the two rows that mount a window per operation allocating 16 B more: the window had gained a field for the layer that blocked the last hit test and one for a cancelled click. The first is now worked out when a pointer event is sent (a hit test that hit nothing while a layer holds the pointer was stopped by that layer, as the window's root covers it), and a cancelled press's click count goes to 0, which no real press has.
> - *Changed: a press while a swipe is held ends that swipe.* A release the drawer didn't hear (another finger, a lost window) would have left it following the pointer.
> - *Deferred:* live regions kept from hiding (C3e's toasts) and toasts drawn above modal layers (C3e); a swipe starting in scrolled content only once it is scrolled to the end, which needs touch scrolling the framework doesn't have yet; the list of up to 20 earlier focus holders Base UI goes back through when the trigger is gone (here: the trigger, what held focus before, or nothing); a nested dialog closing with its parent; Android's back gesture (`CloseWatcher`); and the heights of drawers further back than the one in front.
> - *Chosen: C3c in two commits.* The menus (Menu, Context Menu, Menubar) first; the Navigation Menu, which shares only the popup store with them and brings a viewport that changes size between its menus, next.
> - *Changed: the OS's menus are `NativeMenu`, `NativeMenuItem` and `NativeMenuBar`.* Phase 3 named them `Menu`, `MenuItem` and `MenuBar` in `Iodine.CSUI`, and the headless primitives use Base UI's names, `Menu` and `Menubar`, as every other family does. A file using both namespaces, as any app with headless menus does, couldn't name either `Menu`. The native classes were renamed, as they are the narrower thing, and the bar no longer differs from `Menubar` by the case of one letter.
> - *Chosen: a menu is one class, a submenu a menu with a `Parent`, a menubar's menu one with a `Bar`.* Base UI has separate submenu, context-menu and menubar roots; here one store covers them, with the differences (where it opens, what holds the window, which keys open it) set by those two properties. A submenu's portal sits in its parent's popup, so the tree says it is inside the parent: a press or focus in it is inside the parent, with no tree of menus to keep.
> - *Chosen: the highlighted item holds focus.* Base UI's plain menu does the same; a screen reader then reads each item as the highlight reaches it, and Tab leaves from where the user is. The highlight follows focus, so the arrow keys, typing and the pointer move one thing.
> - *Chosen: a menu opens as the button goes down, and the pointer held and let go over an item chooses it, after 200 ms.* That is what a native menu does, and Base UI. Released sooner it was a click, and the menu stays open.
> - *Chosen: a menu or submenu opened by hover leaves focus where it is.* Moving the pointer is not asking to type into the menu; the arrow keys from the trigger reach into it.
> - *Chosen: Up on a menubar's trigger opens its menu on the last item.* Base UI's menubar ignores Up there. A plain menu's trigger, and the WAI-ARIA menubar pattern, open on the last item, and a key that does nothing on one trigger but works on another is a surprise.
> - *Chosen: Shift+Tab out of a menubar's menu leaves it closed, focus on its trigger.* Base UI closes it and then opens it again within a millisecond, as its focus guards hand focus back to the trigger; the menu ends up open with nothing highlighted. Here the key the user pressed to leave the menu leaves it.
> - *Chosen: a context menu opens as the secondary button goes down on macOS and Linux and as it comes up on Windows*, as each system's own context menus do (Base UI follows the browser's `contextmenu` event, which does the same). An app that wants one behaviour everywhere sets it in the platform conventions (it was a static, `ContextMenu.OpensOnRelease`, until the building blocks). Letting go over an item chooses it only when the menu opened on the press, and only once the pointer has moved off the point it opened at.
> - *Chosen: a context menu opened by the pointer plays its transitions.* Only the keyboard and a menubar's switching make a menu jump.
> - *Chosen: a menubar switches its menus at once, with `PopupInstant.Group`.* Moving along a bar with a menu open shows each menu as the pointer reaches its title, with no fade between them, as a native menubar does.
> - *Chosen: a menubar's menu that refuses to close keeps the next from opening.* The bar never shows two menus; the one that said no stays.
> - *Chosen: a menu inside a context menu keeps its own behaviour*: it opens from its trigger as any menu does; only the context menu's own items take the release that chooses.
> - *Chosen: typing reads the items' text once an open.* `node.TextContent()` walks an item's subtree the first time typing needs its label, kept until the menu closes: a menu nobody types in reads nothing, and the first letter typed makes the labels' strings. `label:` gives one instead, for an item whose text isn't what it is called.
> - *Changed: a menu item costs its entry and its click.* The first version allocated 11,160 B to build a menu of five items on open, 1,560 B an item: a binding per item for `Highlighted`, two key handlers per item for Space, closures in the composite group's focus and removal handlers, and a removal handler per item. Now the highlight writes the state of the item it leaves and the one it reaches; Space is the popup's key, for whichever item holds focus; the composite group's handlers are methods of its entry (every composite gains this); the menu drops the entries of removed items as it settles closed (a dictionary may lose entries as it is walked); a disabled binding is made only when something can disable the item; and the popup's handlers are made once per menu. The same menu allocates 5,621 B, 512 B an item; kept mounted, opening and closing it allocates nothing, as before.
> - *Changed: the placer keeps a popup against its anchor only when its side flips.* floating-ui's `limitShift`, which stops a popup sliding past its anchor's far edge, is left off when the side shifts rather than flips, as Base UI does for a context menu. It was always on here, and a context menu's anchor is a point: the 2 px align offset was clamped back onto it. The context menu's tests found it.
> - *Changed: a menubar's menu closes on the click, not on the press.* A press on the open menu's trigger on the way to an item must not close it; Base UI's menubar closes it on the click, with no grace for a menu that hover opened, and so does this.
> - *Deferred:* a menu's filter field (C3d, with the combobox); `aria-controls`, and has-popup on the other popups' triggers; the touch scroll lock that depends on the popup's width; and holding a menu open while a press inside it is held (Base UI's STA-11).
> - *Chosen: a navigation menu's value is the item `Item()` made.* Base UI's value is whatever the app gives each item, compared by equality, with a made-up id when it gives none. Here the items are objects the menu makes, so the value is a `Signal<NavigationMenuItem?>` of them: no type parameter to carry through every part, no equality to call (or box) to find the open item, and no two items that compare equal.
> - *Chosen: Tab order moved in the framework, with `TabOrderAfter`.* The popup lives in the menu's root, after the list, not after the trigger it is open on, which changes as it moves. Base UI keeps it at the end of the page and puts focus guards round the open trigger, which send focus into the popup and back out. Here the window's Tab walk takes a subtree put after another node right after that node and what it holds. A window that moves nothing walks as it did, in the same loop; the walk that takes moves into account runs only while something is moved, and only on a Tab key.
> - *Chosen: `Inert` in the framework.* A panel leaving lies over the one coming in while it fades, and must not take the pointer, Tab or a screen reader's attention. Base UI uses HTML's `inert`. The framework could already let the pointer through (`PointerPassThrough`); inert adds Tab passing it by and assistive technology not hearing it. It is kept with the node's effects, so a node without effects pays nothing, and the Tab walk reads it only from a node that has some.
> - *Chosen: a trigger the pointer crosses on its way to the popup waits for the corridor.* Base UI stops the other triggers hearing the pointer at all while it crosses (its pointer-events lock), and lets go once the safe polygon gives up on the popup. Here the trigger crossed is left waiting: if the pointer reaches the popup, the menu stays where it was; if the corridor gives up with the pointer on a trigger, the menu moves to that trigger as one change, rather than closing and opening again.
> - *Chosen: the popup's size moves through the app's transition.* Base UI writes the old and new sizes to CSS variables for a stylesheet to animate between. Here the popup's width and height are bound: in the frame the new panel is laid out, the popup is measured at its size and held at the old one, laid out again before paint; the next frame it is given the new size, which a width and height transition moves to; once nothing moves, both are auto again. The positioner takes the new size at once, so it is placed where the popup ends up, and the popup keeps to its edge nearest the trigger as it grows. A popup given a width or height of its own is left alone that way.
> - *Chosen: `OnChangeComplete` hears opening as well as closing.* Base UI calls it only once a close is done. Every other popup here calls it both ways, and a panel that slides in has finished something worth hearing.
> - *Chosen: focus let go to nothing doesn't close the menu.* Base UI treats a blur to nothing as focus leaving. Here a press on something that takes no focus lets focus go as the button goes down, and the menu should close as a click outside does, when it comes up; a press on a panel's text would otherwise close the menu.
> - *Changed: the popup doesn't shrink in its positioner.* The positioner lays the popup out in a column. Held at its old height in a positioner already given the new one, the popup shrank to fit it, so its height jumped while its width moved.
> - *Chosen: a nested menu is said with `Parent`, and its form by its parts.* As `Menu.Parent` says a submenu. Base UI finds the menu a root is nested in from where it is rendered; here a menu made outside its parent's panel, kept while the panel comes and goes, has nothing to find it from. A menu given a portal is nested with a popup of its own, one whose viewport is placed without a portal is nested in place, as Base UI tells them apart by whether there is a positioner.
> - *Changed: a nested popup closes with the menu it is nested in.* Base UI leaves a nested menu's value as it was when its parent closes; its popup goes because the panel holding it does, and a value the app keeps opens it again with the parent. Here a nested menu with a popup of its own closes as its parent closes or moves, for the parent's reason, as a submenu closes with its menu: a popup that comes back unasked when the parent opens is a surprise, and one kept open on a trigger that is gone has nothing to be placed against. One in place keeps its value, as in Base UI: it is the panel's state, like a tab chosen, and shows again with it.
> - *Chosen: in place, Tab reaches the open panel through `TabOrderAfter`.* Base UI puts focus guards round the open trigger in place too, and makes the viewport inert once focus leaves it for elsewhere, so Tab in page order doesn't walk into it a second time after the list. Moved after its trigger in Tab order, the viewport is walked only there, so nothing has to be made inert.
> - *Chosen: the corridor runs to a viewport in place.* The pointer heading from a trigger to the panel it opened beside the list may cross the other triggers, as on the way to a popup. The popup's machinery now runs its corridor to a target it is given where there is no positioner, on the side the target mostly lies (Base UI's rule, the larger distance between their centres); giving up, it moves the menu to the trigger the pointer is on, and closes nothing.
> - *Changed, in the framework: a focus move leaves alone the nodes holding both the old focus and the new.* The window took `FocusWithin` off every node holding the old focus, then put it back on every node holding the new one, so the nodes holding both were switched off and on again, and each of them with states was resolved twice for nothing: a Tab inside a menu's panel resolved the panel, the popup and the menu's root on every press. Now `FocusWithin` goes on up the new focus's path first, where the nodes holding both already have it, the path's nodes noted in a stack buffer of 64; then off up the old focus's path, stopping at the first node in that buffer (past a path deeper than 64, at the first one found holding the new focus by walking up from it). The states are all set before the window's focus handlers run, so one that moves focus on starts from states that match.
> - *Fixed, in the framework: cancelled timers no longer grow the timer heap.* A cancelled timer's entry stays in the heap until it comes to the top, and a live timer due sooner holds it off. A nested menu's hover timer, cancelled and made again every frame with a 500 ms delay, piled up behind the window's idle check for the last half second before it ran, 30 s in, and grew the heap from 4 entries to 32: 968 B, once, which the hover's allocation test saw only when its warm-up, timed by the clock, happened to end then. A full heap at least half of it cancelled entries is now rebuilt from the live timers rather than grown, so only live timers grow it; a rebuild keeps the heap's array.
> - *Fixed: a panel shown again while it was leaving is reachable at once.* Moving back to a trigger whose panel was still leaving, the panel keeps `Ending` for a frame (Presence takes it off a frame later); it was taken out of the layout and made inert on `Ending`, so for that frame it sat at the viewport's corner and the pointer passed through it. Now that is on `Ending` only while it is not the panel shown.
> - *Deferred:* the sizes following a panel whose content changes while it shows (Base UI's ANI-07); a window resize making the popup jump for 100 ms (ANI-14); assistive technology reading the popup after its trigger, as Tab does (it reads it where it sits, after the list); and the pointer's hover handlers hearing a node that comes under a pointer that hasn't moved (the window works hover out again as it repaints, without telling handlers, so a trigger built under a still pointer opens on its next move).
> - *Chosen: C3d in two commits.* Select first; Combobox, Autocomplete and a menu's filter field, which share a text field and a filtered list, next.
> - *Chosen: the list over its trigger is a placement the family gives the popup.* Every other popup is placed against its trigger by floating-ui's rules; a select's list is placed by where an option's text lies inside it, which those rules don't know. `Popup.Placing` is asked first, and a placement it gives replaces the popup's own; null leaves it to them, so the list falls back to sitting below the trigger with nothing else to change.
> - *Changed: scrolling the list over its trigger is state the placement is worked out from.* The first version took the wheel and wrote the positioner's place and the view's height itself; the placement, worked out again from the layout those writes caused, put them back, so the list never grew. Now how far the options have moved and how far the view has grown up and down is a signal the placement reads, and the wheel, the keys and the scroll arrows change it. One memo gives the list's place, its view's height and its offset; it allocates nothing.
> - *Chosen: the select takes the wheel while its list is over the trigger.* Base UI grows the list on the browser's scroll events, after the view has scrolled. Here a wheel notch glides, setting the offset over 120 ms, and growing between those steps would fight them. Taken, the wheel moves the options at once, so a mouse's notches don't glide there. Scrolls that come another way (the bars, a key) are read back from the view's state, by `ByUser`, as the options moving.
> - *Chosen: the text it aligns by is the one found as it opened.* Choosing a second value earlier in the list would otherwise move the list under the pointer. Base UI places it once as it opens too.
> - *Chosen: the options are built as the trigger first takes focus, and kept.* Typing on the closed trigger chooses an option by its text, which needs the options; Base UI mounts the list on the trigger's focus for the same reason, and keeps it from then on.
> - *Changed: closing keeps the options' text.* The first version read each option's text again after every closing, as menus do for typeahead, which made a string each time the chosen option's text was shown: 140 B a choice. `node.TextContentEquals` compares a node's text with the string kept from before, gathered in a builder the thread keeps, so an option reads its text again only when it changed, and choosing allocates nothing.
> - *Changed, in the framework: a window reuses the records of scrollbars it dropped.* A view's bars show as it scrolls, and a repaint that doesn't draw the view drops its record. A list scrolled to its chosen option each time it opens therefore made a new record every opening, 120 B, which the allocation sampler named. Up to eight dropped records are kept for the next view, by the thread and linked through the records themselves: kept in a list the window made, they cost every window mounted 40 B, which the A/B caught. A test hides, shows and scrolls a view and fails without them.
> - *Measured: opening over the trigger costs about 5 µs more than below it.* The list can be placed by its option's text only once that text has been laid out, so the frame lays out and paints a second time. With 20 options a kept list opens and closes in 27.7 µs over the trigger against 22.1 below it, and with 5 in 13.7 against 8.6 (a probe under JIT); the rest grows with the options, about 0.9 µs each, as it does for a menu.
> - *Deferred:* the field and form parts (a name, a hidden input for a form, the field's label and description), which come with C4; Base UI's `items` table and its value-to-text functions, beyond `ItemLabel`; and the touch scroll lock.
> - *Chosen: Combobox, Autocomplete and a menu's filter field in one commit,* the second of C3d: all three are a text field narrowing a list, and share the engine (`ComboboxBase<T>`), the highlight and the matching.
> - *Chosen: focus stays in the field, and the highlight is virtual.* A select's and a menu's highlight holds focus, so a screen reader reads each item as the highlight reaches it. A combo box's can't: typing goes to the field, whose caret the user still moves. The field names the highlighted option as its active descendant, which a screen reader reads as if focus were on it, as Base UI does with `aria-activedescendant`. In the framework that is a relation between two nodes, kept in a table the store makes with the first one, compared when the accessibility records are brought up to date, and sent to AccessKit with the field's node: a highlight that moves changes one record. A node with none pays nothing.
> - *Changed: the rarer fields of the accessibility tree's objects in an object of their own.* The active descendant first went in as a field of every `AccessNode` and every record the window keeps. The A/B against Select caught it: the 1,000-row table's tree allocated 226,608 B against 218,464, 8 B a node, and took 13% longer under JIT. A node's description, placeholder, heading level, range, current and multiselectable flags and active descendant now sit in one object, made only for a node with one of them, and compared in one test when both nodes have none; the record keeps no field for it, as the records make a table of active descendants with the first. The same tree allocates 169,936 B (5,400 B against 6,536 for the services page) and takes 22–23 µs against 22 under JIT and 27–29 against 29–30 under AOT. Reading the object once per node mattered: read field by field, the tree took 5% longer under AOT and the diff of two trees 9%.
> - *Chosen: the highlight a framework object, `VirtualFocus`,* beside `Composite`, which moves focus. Both families and the menu's filter use it; so may an app's list with a search box.
> - *Chosen: options that don't match are hidden, not removed.* Base UI takes them out of the page. Here they are built once, and a keystroke matches each option's text (kept from before) against the query and binds its hidden state: nothing is rebuilt, and an option's state stays with it. The highlight is moved by what the filter says matches, not by hidden states: those follow once the change that hides them has run its bindings, so a highlight moved in the same handler as the typing (the first match, with `AutoHighlight`) would read the old ones.
> - *Chosen: the framework's own text matching, from Unicode, over the platform's collation.* Base UI matches with `Intl.Collator` at base strength, ignoring punctuation. .NET's nearest is `CompareInfo.IndexOf` with case, accents, symbols, kana type and width ignored, from ICU. Measured on one thread (JIT, Apple M5 Pro, culture en-US, ICU present), both allocating nothing:
>
>   | a query in a label | folding table | ICU |
>   |---|---:|---:|
>   | ASCII, found | 30–35 ns | 636–645 ns |
>   | ASCII, not found | 31 ns | 515–531 ns |
>   | Latin with accents, found | 65 ns | 469–472 ns |
>   | Greek, found | 220–229 ns | 537–548 ns |
>
>   ICU isn't there at all under invariant globalization, which this repository and many AOT apps run with. A table, generated from Unicode 17's decompositions (`tools/unicode/gen_fold.py`), reads a character with accents as its base letter, a full-width or superscript one as the plain one, katakana as hiragana, a ligature or numeral as up to three letters, and by hand the letters a collator reads as others without a decomposition saying so (ß, æ, œ, and letters with a stroke). Its first version left those last four kinds out; compared on 27 pairs, it then disagreed with ICU on 12, and now on three, all symbols: ICU's `IgnoreSymbols` drops `+` and `<`, so "C" finds "c++", while Base UI's collator, ignoring punctuation only, keeps them, as the table does. 3,428 characters fold, 598 of them to several, in 15 KB of static data.
> - *Chosen: ASCII folded from a 128-entry table.* Folding ASCII labels by a switch over the ranges took 44–49 ns a label (one process, side by side); the table takes 16, and labels with accents 49 against 72–75.
> - *Chosen: one string per edit*, the text a signal holds, as `Input` makes. A combo box's text and a menu's query are strings an app reads; a keystroke makes the one it is asked about and keeps it.
> - *Changed: a menu reads its items' text again only if it changed.* It read every item's text again after each close, a string an item, for typeahead; now it keeps the text and checks it with `TextContentEquals` as a select does, so a filtered menu reopened makes no strings. Plain menus gain it too.
> - *Chosen: the menu's filter a `MenuFilter` given to the menu as it is made.* Base UI's `FilterProvider` is a part that renders nothing around the menu it makes filterable; a property says the same thing plainly. One filter serves one menu.
> - *Chosen: the menu's field a search box*, a new role sent as AccessKit's search input, as Base UI's is; and a combo box that is a text field is AccessKit's editable combo box, so a screen reader says it can be typed in.
> - *Deferred:* filterable submenus (Base UI hands focus from the parent's field to the submenu's); keys typed on a trigger a hover opened, relayed into the menu's field (the arrows are relayed); a limit on how many matches show, options in a virtual list, and Base UI's `items` table; the field and form parts, with C4; and `aria-controls`.
> - *Chosen: a manager object, not a provider.* Base UI makes the store in a `Toast.Provider` and hands it out through a hook, `useToastManager`, so code anywhere in the page can add a toast. Here `Toasts` is that store: an object the app makes and gives to whatever adds toasts, and to the viewport. Two stacks are two managers.
> - *Chosen: an update applies what it sets, noted as it is set.* `ToastOptions` keeps a mask of the properties given, so `Update(id, new() { Title = "Done" })` keeps the description and `Description = null` clears it. C# can't otherwise tell a property left out from one set to null.
> - *Chosen: one ticker for every toast's time.* Each toast keeps its delay, what is left of it and when it started; the manager's one `Ticker` is set for the soonest. Pausing takes what is left from each, and resuming sets the ticker again. A timer per toast would be made again at each resume, as `UI.After` makes a handle; the ticker makes none, which the allocation test checks across hovers.
> - *Chosen: F6 and Tab out of the stack through the window's own Tab walk.* Base UI puts focus guards around the viewport, which send focus into the first toast or back to where it was. Here the viewport hears F6 from anywhere (`OnWindowKeyDown`), and Tab in the stack asks the framework where Tab would go (`NextTabStop`, new): if that is outside the stack, focus goes back to where it was before F6. Nothing is added to the tree.
> - *Chosen: the window's activity in the framework.* `OnWindowActive` hears the window become the active one or stop being it, newest first, as the window's other handlers are. Base UI listens to the browser window's focus and blur.
> - *Chosen: read out through the window.* Base UI's viewport is a polite live region, and it copies high-priority toasts into a hidden alert region. The window can already say a message at either priority (`Announce`), which reaches AccessKit as a live label. So the viewport says each toast as it shows and when its text changes, and a high-priority root is hidden from assistive technology until focus is in the stack, as in Base UI, so it is said once. `node.Announce` and a bound `AccessibilityHidden` are new.
> - *Chosen: a leaving toast is inert.* Base UI's guards skip toasts animating out when Tab enters the stack, but the pointer still reaches them. Here a toast is inert from closing until its exit has run, so Tab, the pointer and assistive technology pass it by, as they pass toasts past the limit.
> - *Chosen: a swipe of its own, heard through the window's pointer events.* A toast's swipe has rules a drawer's doesn't: 40 px in one of an ordered list of directions, a lock to the axis it starts along, a change of mind measured from a baseline that follows the pointer back, and no speed. The manager has one window pointer handler for all its toasts.
> - *Chosen: the movement a signal, the transform the app's.* Base UI sets CSS variables for a stylesheet's transform. Here the app's own `.Transform(…)` binding reads `SwipeMovement`, and the transform is edited in place on a live layer, so a swipe lays nothing out. While swiped, the root holds `Instant`, so a transform transition follows the pointer at once and runs again once it lets go.
> - *Chosen: a title and a description are strings.* Base UI takes any node. Here `Title(t, node)` and the other parts take any node the app builds, and the strings are what a screen reader is told. `Data` carries anything else of the app's.
> - *Deferred:* a high-priority toast said again when focus leaves the stack while it shows (Base UI's alert region comes back then); Tab reaching the stack in page order, through the guard before the viewport (here only F6 reaches it); and a toast's height followed while its content changes size as it leaves.

**What it costs**, measured by `bench components` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT, two runs each), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes.

| operation | JIT µs | AOT µs | allocated per op (JIT / AOT) |
|---|---:|---:|---:|
| build and remove a group of 100 toggles (two frames) | 45.1–45.7 | 61.5–63.0 | 125,048 / 115,456 B |
| arrow key to the next of 100 toggles | 1.22–1.25 | 1.90–2.04 | 0 B |
| Enter presses a grouped toggle | 0.30–0.31 | 0.38–0.40 | 0 B |
| Space presses a grouped toggle (on key down) | 0.29–0.31 | 0.38–0.40 | 0 B |
| Space presses a toggle on its own (on key up) | 0.26 | 0.33–0.34 | 0 B |
| build and remove a group of 100 radios (two frames) | 63.7–65.3 | 80.2–80.8 | 153,848 / 142,656 B |
| arrow key to the next of 100 radios, choosing it | 1.53–1.57 | 2.26–2.34 | 0 B |
| Space checks a check box (on key up) | 0.25–0.26 | 0.33–0.34 | 0 B |
| Enter flips a switch | 0.24 | 0.31 | 0 B |
| Space checks one of 100 grouped check boxes | 0.35–0.36 | 0.45–0.46 | 28 B |
| the parent box checks all 100, then none | 10.6–15.1 | 18.1 | 0 B |
| a progress bar and a meter move | 1.68–1.69 | 1.94–2.01 | 0 B |
| a part opens, animates in, closes and animates out (12 frames) | 2.22–2.31 | 2.84–3.04 | 952 / 872 B |
| a collapsible slides open, then shut (kept panel; 18 frames) | 15.8–15.9 | 17.5–18.6 | 0 B |
| an accordion of 20 opens another item (9 frames) | 79.1–80.2 | 82.9–85.9 | 0 B |
| arrow key to the next of 20 tabs | 0.55–0.56 | 0.76–0.80 | 0 B |
| arrow and Enter select the next of 20 tabs (two frames) | 4.60–4.72 | 5.41–5.44 | 0 B |
| the same, 20 tabs of three widths (the indicator resized) | 4.58–4.59 | 5.41–5.55 | 0 B |
| arrow key to the next of 20 toolbar buttons | 0.46–0.47 | 0.65–0.67 | 0 B |
| a character typed into an input, or erased | 0.60–0.61 | 0.71–0.73 | 12 B |
| arrow key steps a number field | 0.96–0.98 | 1.18–1.20 | 0 B |
| a digit typed into a number field, or erased | 0.98–1.02 | 1.17–1.24 | 0 B |
| a held stepper repeats (one step and 4 frames, 60 ms) | 2.18–2.28 | 2.56 | 0 B |
| a slider's thumb dragged | 2.05–2.06 | 2.26–2.30 | 0 B |
| arrow key steps a slider | 2.01–2.04 | 2.30 | 0 B |
| a range slider's thumb dragged, pushing the other | 1.42–1.43 | 1.75–1.79 | 0 B |
| a digit typed into an OTP slot, or deleted | 2.54–2.64 | 2.97–3.00 | 36 B |
| arrow key to the next OTP slot | 2.11–2.14 | 2.48–2.49 | 0 B |
| the wheel scrolls a view of 200 rows (the window's bars) | 11.0–11.2 | 12.5–12.6 | 0 B |
| the wheel scrolls a scroll area of 200 rows (its own bars) | 11.4–11.5 | 13.1–13.2 | 0 B |
| a scroll area's thumb dragged | 11.8–12.3 | 13.4–13.6 | 0 B |
| the pointer moves on a tooltip's trigger | 0.10–0.11 | 0.13–0.14 | 0 B |
| a tooltip shown and hidden (kept mounted; two frames) | 2.35–2.43 | 2.78–2.79 | 0 B |
| a tooltip built on show, removed once hidden (three frames) | 4.77–4.85 | 5.53–5.74 | 2,440 / 2,200 B |
| the pointer crosses the corridor to an open tooltip | 0.14–0.15 | 0.17–0.19 | 0 B |
| a popover pressed open, then closed with Escape (kept mounted; two frames) | 3.18–3.20 | 3.81–3.88 | 0 B |
| a view scrolls under the open popover it holds | 1.74–1.76 | 1.98–2.07 | 0 B |
| a popover built on open, removed once closed (four frames) | 6.32–6.49 | 7.62–7.84 | 2,960 / 2,688 B |
| a modal dialog pressed open, then closed with Escape (kept mounted; two frames) | 7.21–7.39 | 8.72–8.73 | 0 B |
| Tab inside a modal dialog | 0.29 | 0.39–0.42 | 0 B |
| the pointer moves behind a modal dialog | 0.087–0.092 | 0.11 | 0 B |
| a modal dialog built on open, removed once closed (three frames) | 9.05–9.13 | 10.8–10.9 | 3,816 / 3,496 B |
| a drawer swiped 80 px and let spring back (35 frames) | 7.48–8.18 | 9.58–10.00 | 0 B |
| a drawer swiped between two snap points (45 frames) | 7.14–7.51 | 9.30–9.83 | 0 B |
| a menu pressed open, then closed with Escape (kept mounted; two frames) | 7.46–7.54 | 8.95–9.05 | 0 B |
| the arrow keys move a menu's highlight | 0.80–0.81 | 1.19 | 0 B |
| the pointer moves between a menu's items | 0.85–0.86 | 1.26–1.27 | 0 B |
| a submenu opened with Right, closed with Left (kept mounted; four frames) | 10.1–10.2 | 12.0 | 0 B |
| a letter typed in an open menu | 0.84–1.16 | 1.89–1.98 | 0 B |
| the pointer moves along a menubar, switching its menus | 4.10–4.11 | 4.92–4.96 | 0 B |
| a context menu opened by a right press, closed with Escape (kept mounted; two frames) | 7.86–7.97 | 9.44 (and once 12.3) | 0 B |
| a menu built on open, removed once closed (three frames) | 11.6–11.8 | 14.3–15.1 | 3,800 / 3,464 B |
| a navigation menu moved to another trigger's panel by a click (kept panels; three frames) | 12.9–13.0 | 15.2–15.4 | 0 B |
| Tab into and through an open navigation menu's panel | 0.48–0.49 | 0.74–0.77 | 0 B |
| a navigation menu built on open, removed once closed (three frames) | 14.4–14.5 | 16.7 | 7,576 / 6,856 B |
| an in-place nested navigation menu moved by the pointer to its other trigger (kept panels) | 9.98–10.15 | 11.3–11.4 | 0 B |
| a nested navigation menu's own popup moved the same way (kept panels) | 9.52–9.79 | 11.0–11.1 | 0 B |
| a select pressed open over its trigger, then closed with Escape (kept mounted; two frames) | 19.7–19.9 | 24.7 (and once 30.9) | 0 B |
| the arrow keys move a select's highlight | 0.61–0.63 | 0.87–0.90 | 0 B |
| the pointer moves between a select's options | 0.70–0.74 | 0.98–1.00 | 0 B |
| a select pressed open and an option clicked (two frames) | 22.3–22.5 | 27.7–27.8 | 0 B |
| a letter typed on a closed select's trigger, choosing | 1.49–1.51 | 2.44–2.49 | 0 B |
| the wheel over a select's list over its trigger (60 options) | 14.1–14.2 | 17.2–17.3 | 0 B |
| a digit typed into a combo box of 60 options, or erased | 17.0–17.2 | 19.7–19.8 | 12 B |
| the arrow keys move a combo box's highlight | 0.38 | 0.53 | 0 B |
| the pointer moves between a combo box's options | 0.38 | 0.51–0.53 | 0 B |
| a combo box opened by Down, an option chosen with Enter (three frames) | 18.7–19.0 | 22.8–23.2 | 0 B |
| the arrow keys complete an autocomplete's text with the highlighted option | 8.10–8.17 | 9.77–9.84 | 0 B |
| a letter typed into a menu's filter field (20 items), or erased | 9.35–9.43 | 11.5–11.6 | 12 B |
| the arrow keys move a filtered menu's highlight | 0.38 | 0.53 | 0 B |
| the pointer moves onto a stack of three toasts and off | 0.47 | 0.51–0.55 | 0 B |
| a toast swiped 30 px and let spring back (11 frames) | 3.04–3.10 | 3.91–4.17 | 0 B |
| F6 to a stack of three toasts, Tab to the first, through it and out (five frames) | 1.83–1.84 | 2.64–2.69 | 0 B |
| a toast's description changed | 3.21–3.23 | 3.68–3.74 | 88 B |
| a toast added, read out, timing out after a second and leaving (62 frames) | 6.03–6.06 | 7.74–8.22 | 4,536 / 4,104 B |
| arrow key moves a list box of 1,000 options, choosing | 0.62 | 0.86 | 0 B |
| Shift and an arrow extend a list box's selection | 0.59 | 0.79 | 0 B |
| Home and End across 1,000 options | 13.6 | 16.3 | 0 B |
| a letter typed in a list box jumps to an option (and 2 s of frames) | 18.2 | 23.3 | 0 B |
| Page Down in a virtual list box of 100,000 options | 7.9 | 8.4 | 0 B |
| End and Home across 100,000 options, rows made as they come | 12.3 | 13.5 | 0 B |
| Right expands a tree row of 20 children, Left collapses it | 20.9–21.0 | 24.4–24.7 | 8,288–8,303 B |
| a table of 1,000 rows sorted by a column, ascending then descending | 141–147 | 148–150 | 0 B |
| the arrow keys move up and down a table's column of cells | 20.0–20.4 | 21.1–21.5 | 0 B |
| typeahead: a letter matched in 1,000 labels (no frame) | 0.056 | 0.099–0.100 | 0 B |
| the text filter: a query matched in 1,000 options' text (no frame) | 49.1–49.8 | 61.5–65.1 | 0 B |

- **Presses and arrow keys** allocate nothing, as the allocation tests check. An arrow key walks the group's subtree to find the next item that can take focus, so it grows with the group: 1.2 µs for 100, and 1.5 for radios, which also set the value and restyle the two that changed.
- **A grouped check box** makes a new value array on each change, as a value that never changes in place must: 28 B on average, adding or removing one of a few values. The parent box's "all" is `AllValues` itself and its "none" is empty, so it allocates nothing; its time is restyling 100 boxes, and it moves between about 10 and 17 µs from run to run under both runtimes.
- **A moving progress bar** writes its text from a table of the culture's 101 percentages, so a value that changes every frame allocates nothing. The row is measured in a window of its own: next to two rows of 100 untouched boxes the same change cost 27 µs. That is paint, not layout. A change of size lays out in 0.13 µs there, as the clean rows hit their layout cache, but any frame that lays out repaints the whole window (see [Prototype B: signals](#prototype-b-signals)), about 56 ns per quad drawn: 11.4 µs for the 200 boxes. A bar's indicator could instead be resized in place, as the caret is moved, if the scene could tell that a grown quad changes no draw order. That is a change to how frames repaint, for a later phase. (The commit that added this row first gave layout's one-entry cache as the cause; a split of the frame by phase showed otherwise.)
- **Opening and closing** allocates what building and removing the part allocates; `Presence` itself allocates nothing per change.
- **Sliding panels** allocate nothing: the held size is a signal of a struct, the panel's height a bound style write, and each accordion item's one-value array is made once. Each family has a window of its own in the benchmark, as a frame that lays out repaints the whole window. A slide is a frame every 1/60 s: under 1 µs a frame for the collapsible. The accordion's frames are mostly layout and paint. Its column is laid out again each frame, as the items below the moving panels move, which costs about 160 ns an item: flex layout places a column's children again when one changes size. Split by phase (JIT), a change cost 28, 79 and 177 µs with 5, 20 and 80 items: layout 13, 30 and 104; paint 14, 47 and 72, growing with the quads on screen up to the window's height; the rest, the accordion's own work included, 1.3–1.6. Since the layout cache keeps a box's earlier answers (L1), the 20-item row takes 77–79 µs under JIT against 108, as an item's header and panel, boxes holding boxes, are no longer worked out again for each constraint the column asks them under.
- **Selecting a tab** is two frames, the arrow and then Enter. The kept panels swap by hiding, which lays out, and the indicator's box is read after layout and moved by a transform. With tabs of different widths the indicator is resized too, and the window lays out a second time in the frame: no more than 0.2 µs, as only the indicator and its parents are laid out again.
- **Typing into an input** makes one string per edit: the text the edit would leave, which `OnChange` is asked with and the signal then holds. Here every other step erases back to empty, which is the shared empty string, so a keystroke averages 12 B. A field that needs no string uses `OnTextChange` instead, and typing allocates nothing.
- **A number field** reads typed text as a number from the field's own characters and writes its value back into them through a span, so neither typing nor stepping makes a string. A held stepper is one `Ticker`, started again on each press.
- **Dragging a slider** moves its thumb by a translation, with no layout. Most of a frame's cost is the indicator, whose width changes and lays the window out. While one thumb of a range pushes the other, the indicator between them keeps its width (none), so those frames lay nothing out, and the range row is the cheaper one.
- **An OTP field** makes one string per change, the code (36 B on average here, a five- and a six-character code in turn). A change rewrites the one slot's text in place, moves focus or keeps it, and selects the slot's character; each slot's bindings read the code, so all six run. An arrow key moves focus and the field's one Tab stop between two slots.
- **Scrolling a scroll area** costs what scrolling any view does, plus its parts following: the wheel over a plain view of 200 rows and over a scroll area of 200 rows differ by 0.1–0.9 µs (run against run, JIT and AOT). Most of the 10–12 µs is the repaint a precise scroll makes of a view with 200 rows of text. The view's state reaches the thumb in the same frame and moves it by a translation, so scrolling lays nothing out, and `Scrolling` is held by one timer per axis started again, so a trackpad's stream of events allocates nothing.
- **Resting on a trigger** costs 0.09 µs a move under JIT and allocates nothing: the window pointer handler takes the pointer's kind and position, finds it moved more than the 2 px jitter, and starts the rest timer again, a `Ticker` made with the popup.
- **A kept tooltip shown and hidden** is two frames, 2.2–2.3 µs, and allocates nothing. Showing it, the positioner's binding reads where the trigger is drawn and its own size, places it, and writes its insets, and the window lays out again in the same frame; hiding it, `Presence` keeps it a frame for its exit and then hides it, not removes it.
- **A tooltip built on each show** allocates 2.2–2.4 KB, what building its positioner, popup and text and removing them once hidden allocates (three frames). Keeping a popup mounted costs its nodes while closed and nothing per show; building it costs nothing while closed. A tooltip shown now and then needs neither.
- **The corridor** costs 0.13 µs a move: the pointer tested against the rectangle between trigger and popup and the quad toward the popup, its speed worked out from the last move, and the 40 ms intent timer started again. Nothing is drawn while the tooltip stays open.
- **A kept popover pressed open and closed with Escape** is two frames, 3.1 µs, and allocates nothing: it is placed, focus moves to its first focusable node and back to the trigger, and Escape marks it `Instant`, so it hides with no exit transition.
- **A view scrolling under an open popover** costs 1.7 µs a wheel step. Scrolling writes the trigger's window bounds, the positioner's binding places the popup again, and the window lays it out before painting: the popup never trails its trigger by a frame.
- **A popover built on each open** allocates 2.7–3.0 KB, its positioner, popup, title and button, over four frames with focus in and back.
- **A kept modal dialog pressed open and closed with Escape** is two frames, 6.8–7.0 µs, and allocates nothing. Opening adds its layer to the window's modal stack, which the hover state is worked out again against, and moves focus to its first field; closing takes the layer off and gives focus back to the trigger. The accessibility tree, narrowed to the dialog while it is open, is built when assistive technology asks for it, so this row doesn't include it.
- **Tab inside a modal dialog** costs 0.27–0.28 µs: the next stop is looked for from the layer's root rather than the window's, and the dialog and what holds it, which hold the old focus and the new, keep `FocusWithin` untouched.
- **The pointer moving behind a modal dialog** costs 0.08 µs a move and allocates nothing: the hit test passes over what is outside the layer, finds nothing, and nothing is hovered or drawn.
- **A modal dialog built on each open** allocates 3.5–3.8 KB, its backdrop, viewport, popup, title and three buttons built and removed, with focus in and back (three frames).
- **Swiping a drawer** allocates nothing. Each move writes the popup's transform, edited in place on its live layer, and the backdrop's opacity follows `Progress`; letting go starts the transform's transition back. The row is ten moves and the frames between them, then the transition: 35 frames in 7.4 µs. Swiping between snap points also finds the nearest point (over offsets on the stack) and moves the snap point's signal, in 6.7 µs over 45 frames.
- **A kept menu pressed open and closed with Escape** is two frames, 7.5 µs, and allocates nothing. It costs more than a popover (3.1 µs) because it holds the window while open: its modal layer goes on the window's stack and comes off again, as a modal dialog's does, and focus moves to the popup and back to the trigger. A context menu opened by a right press is the same work, placed against a point: 7.9–8.0 µs.
- **Moving the highlight** costs 0.62–0.63 µs an arrow key and 0.58–0.59 µs a pointer move onto another item, and allocates nothing: focus moves to the item, and the old and new items are restyled, through `Highlighted` written on the two nodes rather than a binding per item.
- **A submenu opened with Right and closed with Left** is four frames, 10.1–10.2 µs: the submenu is placed beside its item, focus moves into it and back, and the parent's item keeps its highlight throughout.
- **A letter typed in an open menu** costs 0.84–1.2 µs under JIT: the items' text is the collection's, so a search is the prefix match over it and the move.
- **Switching a menubar's menus** by moving the pointer onto the next trigger costs 4.1 µs: one menu closes and the next opens in the same frame, both without transitions (`Group`), and the bar's Tab stop moves with focus.
- **A menu built on each open** allocates 3.9 KB under JIT (3.5 KB under AOT): the popover, five items with their row entries, the modal layer, and their removal. An item's highlight is set as focus moves rather than bound, so it holds no state styles until it is first highlighted (see the decisions). Each item costs about 300 B, where it cost about 520 B before the pickers and menus moved onto the building blocks.
- **Moving a navigation menu to another panel** by a click is three frames, 12.3–12.5 µs, and allocates nothing: which way the new trigger lies, the kept panels swapped by hiding, the popup measured at the new panel's size and held at the old one, laid out again before paint, with the positioner placed for the new size; then the new size given, and both back to auto. Most of it is layout: the popup and its positioner are laid out twice in the first frame and again in each of the others.
- **Tab through an open navigation menu** costs 0.47–0.55 µs a key and allocates nothing: with the popup moved after its trigger, the window walks its tree recursively, taking the popup in after the trigger, rather than in its loop. Tab inside a modal dialog, which moves nothing, still walks in the loop.
- **A navigation menu built on each open** allocates 7,576 B under JIT (6,856 B under AOT): the positioner, popup and viewport, a panel of four links with its own arrow-key group, and their removal, over three frames. A link that doesn't close the menu takes the app's click handler as it is: wrapping it in one that closes the menu cost 288 B more for the four. A leaving panel's position and inertness are one binding: two cost 64 B more under JIT, 48 B under AOT.
- **Moving a nested navigation menu to its other trigger** with the pointer, from a link in its open panel, is two pointer moves and a frame and allocates nothing: 9.4–9.5 µs in place, 9.1 µs in its own popup. In place costs more because its viewport is in the parent's panel, so hiding one panel and showing the other lays out the parent's popup again; its own popup is laid out alone.
- **A kept select pressed open over its trigger and closed with Escape** is two frames, 19.7–19.9 µs, and allocates nothing. It costs about three menus (7.5 µs) for two reasons: it has 20 options to the menu's five, each about 0.9 µs to lay out and paint, and the list is placed by its chosen option's text, which must be laid out first, so the frame lays out and paints twice, about 5 µs (see the decisions).
- **Moving a select's highlight** costs 0.61–0.63 µs an arrow key and 0.70–0.74 µs a pointer move onto another option, and allocates nothing, as a menu's does. An arrow key steps by index through the collection. The pointer's option is looked up by key, and the highlight follows the list's focused key through one effect.
- **Choosing by a click** is the list opening and the option clicked, two frames, 22.8–23.2 µs, and allocates nothing: the value shows the option's text, kept from before and checked without making a string, and the record of the bars the opening's scroll shows is one dropped before.
- **A letter typed on a closed select's trigger** chooses an option in 1.5 µs: the collection's text matched, the value set, and the trigger's text written in place, with no option built.
- **The wheel over a list over its trigger** costs 14.4–14.6 µs a step with 60 options, and allocates nothing: the options moved, the list's place, height and offset worked out again, laid out and painted in the frame.
- **Typing into a combo box** makes one string per edit, the text (12 B on average here, as every other step erases to empty), and costs 17.0–17.2 µs with 60 options. The filtered collection matches each option's text against the query, folded once, into a list kept from one query to the next, and each option's hidden state asks whether its key is among them (`Matches`). That is a small part of it (the text filter's row matches 1,000 longer labels in 49 µs). Most of it is the list laid out and painted again, 49 options hidden or shown.
- **Moving a combo box's highlight** costs 0.38 µs an arrow key and allocates nothing: the next key found by index in the filtered collection, two options restyled (each option's highlight follows its own key), the field's active descendant changed in the store's table, and the option scrolled into view, focus staying in the field. Before, the options were gathered in tree order on each key, 1.7 µs with 60. The pointer moving between options costs 0.38 µs: the combo box hears pointer moves itself, to say that the pointer moved the highlight and to clear it as the pointer leaves the list, and looks the option up by key.
- **Opening with Down and choosing with Enter** is three frames, 21.6–21.9 µs, and allocates nothing: the kept list shown, placed and highlighted on the chosen option, then the value set, the option's text (kept from before) written into the field, and the list closed.
- **An autocomplete completing** with the arrow keys costs 8.8–9.0 µs a key and allocates nothing: the field shows the highlighted option's text, kept from before, and lays out and paints again; the list stays narrowed by what was typed, so nothing is matched again.
- **A menu's filter field** costs 9.4 µs a letter, one string for the query, and its highlight 0.38 µs an arrow key, against 0.80 for a plain menu's, whose highlight moves focus instead.
- **Moving through a list box** costs what moving through a radio group does: 0.6 µs under JIT for an arrow key among 1,000 options, which replaces the selection and restyles the two options whose `Selected` changed, as the selection's readers subscribe one key each. Shift extends from the anchor at the same cost. Home and End scroll the far option into view, so their frame repaints the list. The list box rows are one run each, measured on this commit alone.
- **A virtual list box** pages by what shows: Page Down finds the option a page on from the list's layout, the rows are rebound, and the selection moves, in 8 µs with 100,000 options. End reaches an option whose row didn't exist, which the list then makes by rebinding a row.
- **Expanding a tree row** flattens the tree again and makes its 20 child rows: about 16.6 KB for the 20, 830 B a row, where the first version took 33 KB, 1.6 KB a row (see the decisions). Each row the list behaviour wires keeps one entry, which its bindings (selected; disabled, with a tree item's level and whether it is expanded; its Tab stop) are handed, so none needs a closure, and the list's container hears presses and focus for all of its rows. Collapsing frees them and allocates nothing.
- **Sorting a table** is the app's: the table changes its descriptor, the app's memo hands back its rows sorted, and `For` moves the 1,000 rows into their new order, allocating nothing, as the sorted arrays are made once here. Most of its 141–147 µs is that move and the repaint of what shows.
- **The text filter** matches a query in 1,000 labels of about 30 characters, accents included, in 48–49 µs, under 50 ns a label, and allocates nothing: the query is folded once and kept while the same query is asked, and each label is folded into a buffer on the stack as it is matched.
- **Hovering a stack of toasts** costs 0.47 µs a move onto it or off it, and allocates nothing: the stack opens or closes, which is one state on its parts, and the toasts' time is paused, each keeping what is left, or the one ticker is set again for the soonest.
- **Swiping a toast** 30 px and letting it spring back is 11 frames, 3.0–3.1 µs, and allocates nothing. Each move works out the drag and its direction and writes the movement; the toast's transform binding reads it, and its live layer takes it in place, so nothing is laid out. Letting go puts it back.
- **F6 and Tab through a stack** of three toasts and out is five frames, 1.8 µs: focus to the stack, which opens and waits, into the first toast and through its close button, then back to where it was, once the window says where Tab would go.
- **A toast's description changed** is written in place and read out, and the string a screen reader is given is the 88 B.
- **A toast added and gone** builds its root, title, description and close button, is read out, times out after a second and leaves: 4.5 KB under JIT (4.1 KB under AOT), and 6.0 µs over its 62 frames, most of which have nothing to do.
- **The first row needs a longer warm-up.** It first measured 327–366 µs under JIT, six times AOT's 63. With dynamic PGO off it took 57, and after three seconds of warm-up 46: under PGO a method passes through an instrumented stage before its optimized code is ready, and the first row of a process ran in that stage through half a second of warm-up. The bench now warms that row for three seconds. The other benchmarks' first rows may be affected the same way.

**Against the building blocks** (a list's row costing its entry, against the building blocks' last commit): `bench components` was run four times a side under JIT and AOT, the two sides alternating. Every row allocates what the base does except the tree row, 8,288–8,303 B against 16,439 under JIT and 14,681 under AOT, and the allocation check passes under AOT with that row's budget lowered from 17,500 B to 8,500. The tree row is faster in all four runs a side under each: 20.9–22.0 µs against 25.1–26.5 under JIT, and 24.4–24.7 against 29.1–29.9 under AOT (and one run of 40.3). In two of the new side's runs under JIT and two under AOT, rows this change doesn't reach, menus and dialogs among them, took from 10% to three times longer, so the timings below come from the two rounds a runtime in which neither side was disturbed. Under JIT no row is slower in both by more than 3%: an arrow key in a list box of 1,000 took 0.655–0.659 µs against 0.658–0.659, Shift and an arrow 0.587–0.607 against 0.611–0.619, Home and End 14.0–14.2 against 14.1–14.4, a letter typed 18.5–18.8 against 18.7–18.9, Page Down among 100,000 8.25–8.28 against 8.37–8.54, and sorting the table 141–147 against 151–155. Under AOT the arrow key took 0.862–0.886 µs against 0.864–0.876, Shift and an arrow 0.837–0.854 against 0.826–0.895, Home and End 16.3–16.6 against 16.2–16.3, Page Down 8.60 against 8.53–8.55, and sorting 148–150 against 155–156. Two rows are slower in both: a letter typed, 23.9–24.1 µs against 23.4–23.7, and above the base in all four runs, though its path through the list is Home and End's, a far focus move scrolled into view; and a submenu opened and closed, 12.9 µs (and once 38.0) against 12.1–12.2, and 12.1–12.7 against 12.0–12.1 in the other two rounds, whose code this change doesn't touch and which overlaps under JIT.

**Against the building blocks, for the pickers and menus** (`Select`, `Combobox`, `Autocomplete` and `Menu` on keyed collections, one positioned surface, a table's cells, and a list's row costing its entry, against the building blocks' merge into main): `bench components` was run six times a side under JIT and AOT, the two sides alternating. Every row allocates what the base does except three: a menu built on open, 3,864 B against 5,456 under JIT (3,512 against 4,912 under AOT), the tree row (above), and the new row for a table's cells, which allocates nothing. The allocation check passes under AOT in all six runs. In the first two rounds other work held the machine, and those timings are left out. The third and fourth found a digit typed into a combo box of 60 options 24% slower and the pointer moving between its options 69% slower. Each keystroke ran every option's description again, as a list read whether a row is disabled from the filtered collection, and a combo box's options kept a hover handler that did nothing. A list now reads a row's description from a filter's source, and a list that doesn't highlight on hover gives its rows no hover handler. The times below are from the last two rounds, after that, with the new side run first. Faster in both under each runtime: a combo box's arrow keys, 0.38 µs against 1.71–1.75 under JIT (0.53 against 3.19–3.31 under AOT), as the next option is found by index rather than by walking the options; a filtered menu's arrow keys, 0.38 against 0.73–0.75 (0.53 against 1.16–1.18); a select's arrow keys, 0.61–0.63 against 0.76–0.79 (0.87–0.90 against 1.24–1.25); a letter typed on a closed select's trigger, 1.49–1.51 against 2.24–2.25 (2.44–2.49 against 3.61–3.62), reading the collection's text with no option built; a combo box opened by Down and chosen with Enter, 18.7–19.0 against 22.1–22.2 (22.8–23.2 against 28.9–29.3); and the tree row, 21.6 against 25.3–25.4 (25.2–25.3 against 29.6–30.1). Slower in both under each runtime:
- a menu's arrow keys, 0.80–0.81 µs against 0.65–0.66 (1.19 against 0.97), and the pointer moving between its items, 0.85–0.86 against 0.62–0.63 (1.26–1.28 against 0.92–0.98). The highlight follows the list's focused key through an effect, which costs about 0.09 µs a move: with the effect switched off, a menu's arrow keys took what the base's do. It is an effect because a submenu's trigger keeps its highlight while focus is in the submenu, which focus alone wouldn't say. The rest of a pointer move is the item looked up by key, its index looked up to ask whether it is disabled, and focus reaching the list, which finds the row's key and moves its focused key; the base's menu found the item by its node in one window focus handler and lit it there.
- the pointer moving between a select's options, 0.70–0.74 against 0.53–0.54 (0.98–1.00 against 0.69–0.71), for the same reasons.
- the pointer moving between a combo box's options, 0.38 against 0.25–0.26 (0.51–0.53 against 0.32). The combo box hears pointer moves itself, to say that the pointer moved the highlight and to clear it as the pointer leaves the list, and looks the option up by key; the base's options each had a hover handler.
- a digit typed into a combo box of 60 options, 17.0–17.2 against 15.9–16.0 (19.7–19.8 against 18.6–18.7), and a letter typed into a menu's filter field, 9.35–9.43 against 7.77–7.84 (11.5–11.6 against 9.24–9.34). Each option's hidden state now asks the filtered collection whether its key matches, a lookup by key, where the base kept each option's match on the option. For the menu that isn't all of it, and what the rest is, sampling couldn't say: `dotnet-stack` stops a thread only where it may collect garbage, so every sample landed in the same place.

**Against main, for the building blocks** (platform conventions, collections, selection, forms, the collection families, the validation adapter, and the conventions of FAMILY.md, against the drag-and-drop page's commit): `bench run`, `text`, `layout`, `services`, `tools` and `components` were run twice a side under JIT and AOT, then `run`, `text`, `services` and `tools` twice more under JIT, and `services`, `components` and `tools` twice more under AOT at three environment sizes. The first runs found every row that mounts a window allocating 8 B more: the window had gained a field for the access-key signal, which now waits in a table beside the windows. After that, every row allocates what main's does. They also found Tab among 40 buttons 20% slower under AOT (0.75–0.85 µs against 0.60–0.66) and the same under JIT. A build with the keyboard reach fixed at every control matched main, and one that only moved the conventions' statics out of a class with a static constructor didn't, so the cost was the reach tested on the walk over every node. The walk now takes the reach as a type parameter: Tab takes 0.53–0.58 µs under AOT, faster than main, and 0.47–0.50 under JIT against 0.47–0.49. Two rows stay apart under JIT in all four runs and overlap under AOT: updating every 10th row, 0.14–0.15 ms against 0.13 (one step of the rounding), and shaping the mixed-script line, 21.8–22.7 µs against 19.0–21.0, which moves with what the JIT has compiled before it (see the text section). The components allocation check passes under AOT with the new rows.

**Against Toast** (fallback faces that can draw, marks taken from the face that has them, a bound colour kept by a state-styled node, and coverage kept inside its piece, against Toast's commit): `bench text`, `bench services` and `bench components` show the same allocation in every row, in two runs a side under JIT and under AOT. Most rows that differ are faster on the new side, by up to 7%, a colour on a selected word in the text area the most (71.0–71.6 µs against 74.6–78.5). Under JIT a handful were slower in the first two runs, and in two more runs a side, the new side running first, most component rows were 1–5% slower; in the first runs the base had run first and was the slower. No row is apart in both orders, except two under JIT whose code this commit changes only once a node is built: a card dragged over drop targets took 2.04–2.22 µs against 1.96–2.09, and a popover built on open 6.00–6.35 against 5.90–6.00; under AOT both overlap. A node whose colour is bound before it gains state styles now has its style worked out once more as it gains them, unless it is already waiting to be; the drag's targets set their colour as a value, and a popover's popup is waiting already as it mounts. Tabs and scroll areas, whose parts now look again for one made after them, were measured once more against the runs before that change, two a side: the same allocation, the AOT allocation check within budget on every row, and times within 2% either way, as rows the change doesn't reach also moved.

**Against Combobox** (Toast, against the commit of Combobox, Autocomplete and a menu's filter field): `bench run`, `bench services`, `bench tools` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap. The exceptions are DevTools catching up with the graph, whose text says how many times each computation ran (32 B apart, as before), and the inspector picking, which allocated a few dozen bytes more or less from run to run on both sides. The five toast rows are new. In the first two runs, rows whose code this commit doesn't touch were slower on the new side, most of all in its second run. Under JIT, the table's "update every 10th row" took 0.30 and 0.43 ms against 0.18–0.28, and its "scroll 2 rows" 0.17 against 0.07. Under AOT, the pointer resting on each button with a transition took 0.45–0.46 µs against 0.34–0.37, a hover 0.45–0.48 against 0.43, and the services page's accessibility tree 0.84–0.86 against 0.78. In two more runs a side, with AOT at three environment sizes, all of them overlap: 0.12–0.13 ms against 0.13, 0.05–0.06 against 0.05–0.06, 0.34–0.36 µs against 0.34–0.37, 0.40–0.42 against 0.39–0.41, and 0.75–0.79 against 0.72–0.81. Tab, whose walk this commit split in two so that `NextTabStop` can ask where it would go, overlaps in every row that presses it: among 40 buttons 0.48–0.51 µs against 0.47–0.51 under JIT and 0.61–0.87 against 0.60–0.68 under AOT, inside a modal dialog 0.29–0.30 against 0.29–0.30 (0.39–0.42 against 0.41), and through a navigation menu's panel 0.49 against 0.49–0.50 (0.74–0.77 against 0.74–0.78).

**Against Select** (Combobox, Autocomplete and a menu's filter field against Select's commit): `bench run`, `bench layout`, `bench drawing`, `bench tools` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap, except the accessibility tree's, which allocate less. The 1,000-row table's tree allocates 169,936 B against 218,464 (218,512 under AOT), the services page's 5,400 B against 6,536 (6,584), and a test step that finds a button 5,632 B against 6,768 (5,664 against 6,848). The first version allocated more, 226,608 B for the table's tree, as the active descendant was a field of every node (see the decisions). DevTools catching up with the graph allocates 50,944 B or 50,976 on either side: its boxes say how many times each computation ran, and how many digits that takes depends on how long the warm-up ran.

The first two runs put several rows apart that later runs didn't. Under JIT a select's arrow keys took 1.17–1.20 µs against 0.81, and 0.79–0.83 against 0.79–0.85 in two more runs a side. Under AOT replacing 1,000 rows took 1.47–1.52 ms against 1.30–1.32 and recolouring the grid 0.60–0.63 against 0.55–0.56; at three environment sizes in two more runs a side, 1.32–1.55 against 1.35–1.52 and 0.55–0.63 against 0.56–0.63. The accessibility tree's rows, whose code this commit changed, took longer until its objects read their rarer fields once. Now the table's tree takes 21.9–23.4 µs against 21.8–22.4 under JIT and 27.2–29.0 against 29.3–30.5 under AOT, the services page's 0.54–0.55 against 0.62–0.64 under JIT, and the diff of two trees 9.4–10.1 against 10.2–10.8 (21.2–28.2 against 22.0–24.2 under AOT); every other tools row overlaps. Three rows whose code didn't change stay apart. The drawer swiped and let spring back took 7.62–8.12 µs under JIT in six runs against 7.23–7.34 in three (and one of 10.3), while the drawer swiped between snap points, through the same code, overlaps (6.78–7.28 against 6.88–7.23), as both do under AOT. Under AOT a pointer move on a tooltip's trigger took 0.128–0.137 µs in four runs against 0.123–0.126 in two. Under JIT recolouring the grid took 0.50–0.52 ms against 0.47–0.48 in the first two runs. Elsewhere rows overlap or differ by 2–5% in code this commit didn't touch, more of them faster than slower.

**Against the behaviour layer** (Select, against the behaviour layer's commit): `bench run`, `bench layout`, `bench drawing`, `bench tools` and `bench components` show the same allocation in every row both commits have, in four runs a side under JIT and under AOT, and `run` the same retained heap. The first two runs found mounting a window allocating 40 B more, from the list of spare scrollbar records each window made; the records now wait in a list the thread keeps, linked through themselves, and the next two runs allocated what the base does. Timings overlap: no row lies apart from the other side in all four runs by more than 3%, either way. By any margin five do: four faster, and under JIT a test step that finds a button by role and name, 1.40–1.42 µs against 1.34–1.40, its tree's records now saying whether a list box is multiselectable. `run`'s first rows under JIT moved between two speeds on both sides: in eight runs a side, creating 1,000 rows took 0.99–2.35 ms against 1.02–1.98, and replacing them 1.16–2.52 against 1.13–1.67; with dynamic PGO off, four runs a side gave 1.10–1.14 against 1.10–1.17 and 1.31–1.36 against 1.28–1.35, and under AOT the new side was as fast or faster (replacing 1.34–1.45 against 1.39–1.47).

**Against the layout cache** (the behaviour layer moved into the framework, C3f, against L1's commit): `bench run`, `bench services` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap, except four rows that allocate less. Building and removing 100 grouped toggles allocates 125,048 B against 141,048 under JIT (115,456 against 129,856 under AOT): Space's key-down press is now a flag rather than two handlers a toggle. A menu built on open allocates 5,456 B against 5,616 (4,912 against 5,072), and under AOT a group of 100 radios 142,656 B against 145,856 and a modal dialog built on open 3,496 B against 3,528: the old button helper made a closure for every pressable part, used or not (see the decisions). Space on a grouped toggle, which now reaches the window's default after the handlers around the toggle, takes 0.29 µs against 0.28 under JIT and 0.37–0.39 against 0.35–0.38 under AOT. Other timings overlap. `run`'s "create 1,000 rows" under JIT took 1.83–2.16 ms in the first two runs against 1.00–1.02, and 1.05–1.12 against 1.03–1.08 in two more, the first row's two speeds; "append 1,000 rows" took 1.08–1.09 against 1.00 in the first two and 0.99–1.25 against 0.98–1.00 in two more, and with dynamic PGO off 1.13–1.23 against 1.13–1.26. Under AOT the arrow key between OTP slots took 2.35–2.37 µs against 2.23–2.29 in the first two runs and 2.27–2.43 against 2.32–2.49 in two more; its code didn't change.

**Against nested navigation menus** (the layout cache keeping earlier answers, L1, against nested navigation menus' commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap. The new layout row, 16 boxes nested in each other, rows and columns in turn, each sized by what it holds, took 4.6–5.0 µs under JIT against 4,972–5,040, and 4.9–5.4 under AOT against 6,020–6,091. Components whose boxes hold boxes are faster: an accordion of 20 opening another item 76.6–79.1 µs against 107.5–107.9 under JIT (79.3–82.0 against 116.2–117.2 under AOT), a navigation menu moved by a click 12.7–12.9 against 15.6–16.0 (14.8–15.0 against 18.4–18.7), one built on open 13.9–14.0 against 16.0–16.2, the nested navigation menu moved in place 9.6–10.0 against 14.7 and in its own popup 9.2–9.6 against 13.9 (10.7–11.1 against 16.5–16.6 and 10.6–10.8 against 15.2–15.7), and selecting a tab 4.52 against 5.17–5.20 (5.23–5.36 against 5.88–6.00). Flat layouts that ask each leaf once or twice pay about 1 ns a leaf's cache miss (see the layout decisions): under JIT the grid of fr columns took 40.5–41.6 µs against 38.7–38.9, the table grid 54.7–55.0 against 52.4–52.5, the label and value grid 52.3–52.9 against 50.0, its rows as grids of their own 162–164 against 157–158; under AOT the wrapping row 46.7–46.8 against 44.3–44.5 and the rows as grids 193–196 against 187–188. Under AOT five other grids and frames are 2–8% faster, the cards regridding 31.6–32.0 against 34.8–35.6. `run`'s "create 1,000 rows" under JIT, the first row it measures, took 2.2–2.8 ms in three runs against 1.0–1.2, all of it in the update phase. With dynamic PGO off, the two took 1.16 and 1.26 ms, and under AOT they overlap (1.19–1.29 against 1.13–1.27): it is the instrumented stage the first row of a process can run in (see the components' first row), which the change to the layout calls moved. Enter on a grouped toggle under AOT took 0.380–0.389 µs against 0.359–0.371, a row that has moved by as much before. "Clear 1,000 rows" under AOT took 0.14–0.15 ms against 0.12–0.13 in the first two runs, and 0.14 on both sides in two more.

**Against the Navigation Menu** (nested navigation menus, the focus walk and the timer heap against the Navigation Menu's commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap, except one row 64 B lighter under JIT and 48 B under AOT: a navigation menu built on each open (7,576 against 7,640 B, 6,856 against 6,904), whose leaving panel's position and inertness are now one binding. The two new rows allocate nothing. Focus moves are faster where the old walk switched `FocusWithin` off and on again on the nodes holding both ends: Tab inside a modal dialog took 0.28–0.29 µs against 0.34 under JIT and 0.39–0.40 against 0.44–0.48 under AOT, and a menu's highlight 0.64–0.66 against 0.72–0.73 an arrow key and 0.61 against 0.68–0.70 a pointer move under JIT (0.96–0.98 against 1.01–1.04 and 0.92–0.93 against 0.99–1.00 under AOT). Tab through an open navigation menu, whose root now holds `Open` as well as the panel, overlaps under JIT (0.47–0.55 against 0.51–0.52) and is 1% slower under AOT (0.75–0.77 against 0.72–0.74); before the walk changed it was 9% slower under AOT. A pointer move on a tooltip's trigger, which makes its rest timer again, took 0.098–0.103 µs against 0.093–0.095 under JIT, the 5 ns perhaps the heap's new check on a timer made; under AOT it overlaps. Other timings overlap or differ by 2% or less either way, more of them faster than slower, except Space on a grouped toggle under AOT (0.38–0.39 against 0.36 µs), a path this commit doesn't touch, and its neighbours overlap. The parent check box over 100 children runs in two modes on both commits, 10–12 µs and 15–18 µs, so its runs don't compare.

**Against the menus** (the Navigation Menu, `TabOrderAfter` and `Inert` against Menu, Context Menu and Menubar's commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap. Timings overlap or differ by 2% or less either way, as many rows faster as slower, except two faster that this commit doesn't touch: the collapsible sliding open and shut under JIT (16.0 µs against 17.0, back within the 16.4–16.7 of earlier runs) and Space on a lone toggle under AOT (0.30 against 0.32). The paths it does touch hold: Tab inside a modal dialog, whose walk now asks whether anything is moved and whether a node with effects is inert, took 0.33 µs under JIT on both and 0.44–0.47 against 0.43–0.44 under AOT; painting, which now also reads `Inert` where it reads `PointerPassThrough`, only for nodes with effects, mounted and drew 10,000 rows in 2.91–2.92 ms against 2.86–2.88 under JIT (1% apart) and 3.16 against 3.18–3.29 under AOT, and its frames in `layout` overlap. The largest slower difference, laying out a column of 1,000 rows of five under AOT, 208.5–209.0 µs against 202.6–205.2, is in layout, which this commit didn't change; under JIT the same row is 0.8% apart.

**Against C3b** (Menu, Context Menu and Menubar against Dialog, Alert Dialog and Drawer's commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap, with two exceptions, both lower: building and removing a group of 100 toggles allocates 141,048 B against 145,912 (129,856 against 134,704 under AOT), and a group of 100 radios 4,864 B less. The composite group's focus and removal handlers are now methods of its entry, which this phase did for the menus. Timings overlap, with two that first didn't. The typeahead row took 0.098–0.102 µs under JIT against 0.051–0.054: Typeahead was unchanged, but the row ran after the new menu rows, which call the same search with an availability test and other labels, and the JIT optimized it for the menus' calls. Run before them, as it now is, it takes 0.054. Under AOT, the drawer swiped between snap points took 9.56–9.82 µs against 9.08–9.74 in four runs a side; its code and the popup store's swipe path are unchanged, and the drawer swiped back, through the same code, took 9.53–10.21 against 9.47–10.39, so it is taken as the variation of AOT builds.

**Against C3a** (Dialog, Alert Dialog, Drawer and the modal popover against Tooltip, Popover and Preview Card's commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap. The first runs found two rows that didn't: mounting a window allocated 16 B more, from two fields this phase had added to it, both since taken out (below). Under AOT, `run` had stopped at writing its JSON on both commits, after measuring; its printed table was compared, and the writer no longer needs reflection. Timings overlap. `run`'s "replace all 1,000 rows" under JIT took 1.29–1.41 ms against 1.18 in two runs a side, and 1.31–1.33 against 1.35–1.41 in two more. Under AOT, a pointer move on a tooltip's trigger took 0.118–0.124 µs against 0.116–0.117 in four runs a side, and 0.121 in a build whose pointer events were 16 B smaller, so it isn't the events' size; under JIT it is 0.092–0.093 on both. Enter on a grouped toggle took 0.38 µs under AOT against 0.36 until the composite group's new test moved after its key test; then 0.364–0.373 against 0.355–0.359.

**Against C2d** (Tooltip, Popover and Preview Card against OTP Field and Scroll Area's commit): `bench run`, `bench layout` and `bench components` show the same allocation in every row both commits have, in two runs a side under JIT and under AOT, and `run` the same retained heap. Most timings overlap; the frames that repaint many nodes are faster, from the paint changes in this commit's decisions. Under AOT, scrolling 10,000 rows made with `For` took 38.0–38.2 µs against 71.6–72.6, a virtual list's scroll 6.9–7.0 against 7.4, the wheel over 200 rows 12.0 against 14.3, a collapsible's slide 18.1–18.2 against 19.6–19.8 and an accordion's 112–114 against 118–119. Under JIT, the wheel over 200 rows took 10.4–10.5 against 11.8–11.9 and the `For` scroll 33.8 against 32.7–33.8. Two rows moved between two speeds, as before: `run`'s "create 1,000 rows" under JIT, the first it measures, took 1.74–2.01 ms in both of the new side's runs against 1.01–1.03, and in two more runs a side 1.92 and 1.01 against 1.24 and 1.55, all of it in the update phase; and the parent check box's "all, then none" took 9.7–14.4 µs under JIT and 11.7–17.4 under AOT, on both sides.

**Against C2c** (OTP Field and Scroll Area against the input controls' commit): `bench run` shows the same allocation and retained heap in every row in two runs a side under JIT and under AOT, and its timings overlap (create 10,000 rows 9.12–9.31 ms against 9.07–9.21 under JIT, 10.43–10.49 against 10.44–10.46 under AOT). The text benchmark shows the same allocation and overlapping times; the input method's composition, which this commit changed, took 97.4–99.5 µs a step against 96.2–97.8 under JIT and 151.2–151.7 against 151.1–152.0 under AOT. The components rows both commits have allocate the same. Under AOT the first pair of builds put two rows apart in both runs (an arrow key through 100 toggles 1.92–1.96 µs against 1.81–1.84; building 100 radios 87 against 84), and JIT showed neither. A second build of this commit, and a build of it with the benchmark's new rows left out (so the trimmer drops the new primitives), overlapped the base in both: 1.78–1.90 and 1.82–1.98 against 1.74–1.82, and 82–83 against 84–87. As in C2c, that is where the compiler placed the code in one build. The `run` benchmark can't write its JSON under AOT (it uses reflection-based serialization), in both commits; its table on the console is what was compared.

**Against C2b** (Input, Number Field and Slider against the disclosure controls' commit): `bench run` shows the same allocation in every row in two runs a side, and its timings overlap (create 1,000 rows, the row with two speeds, took 1.06–1.07 ms against 1.80–2.32). The text benchmark shows the same allocation and overlapping times under JIT and AOT. So do the components rows both commits have, and the services rows under JIT, once the window was back to its size (above). Under AOT two services rows were slower in every run: a key press matched against 101 bindings took 0.29–0.31 µs against 0.26–0.28, and with context expressions 0.35–0.38 against 0.32–0.34. That path didn't change, so it was bisected over AOT builds, three runs a side. A build with all of this commit's framework changes but none of the new primitives (the benchmark's new rows left out, so the trimmer drops them) matched C2b; so did builds adding only the number format, only `Input`, only `Slider`, or only `NumberField`. Only the build holding all three is slower. That is where the compiler places a larger program's code, not more work on the path; it would move again with the next primitive.

**Against C2a** (the disclosure controls' commit against the selection controls'), `bench run` shows the same allocation in every row in three runs, and its timings overlap: create 10,000 rows 9.73–10.11 ms against 9.96–10.56 (medians 9.96 both), replace all 1.31–1.52 against 1.30–1.64; create 1,000 rows varied 1.11–2.18 on both sides. The component rows both commits have show the same allocation and overlapping times; the parent box's row varies between about 10 and 15 µs from run to run, on either side. The layout rows are as above (the measured mark).

**Against C1** (the selection controls' commit against the foundations'), `bench run` shows the same allocation in every row in four runs, and its timings overlap: create 1,000 rows 1.11–1.32 ms against 1.21–1.31, replace all 1.32–1.54 against 1.30–1.62, create 10,000 rows 9.88–10.13 against 9.90–10.31 (JIT, three runs a side, and a fourth on the final code). The components rows both commits have overlap in time under JIT and AOT, with the same allocation once the label links had moved (above). The radio group's build row varied 68–94 µs under JIT between runs and 88–90 under AOT.

**Against the commit before C1** (the rename), `bench run`, `services` and the AOT run show the same allocation in every row. Timings overlap in every row, CPU ms per operation:

| | JIT, five runs a side | Native AOT, four runs a side |
|---|---|---|
| create 1,000 rows | 1.02–1.99 (median 1.26) against 1.03–1.98 (1.06) | 1.10–1.27 against 1.15–1.26 |
| replace all 1,000 rows | 1.35–1.68 (1.41) against 1.17–1.52 (1.37) | 1.34–1.52 against 1.35–1.50 |
| append 1,000 rows to 1,000 | 1.02–1.16 (1.04) against 1.02–1.14 (1.06) | 1.14–1.32 against 1.21–1.26 |

"create 1,000 rows" is the first scenario `run` measures, and both sides switch between two speeds there: its update phase took 0.49–0.55 ms in eight runs and 0.71–0.73 in two of the new side's, and one run a side spent 1.4 ms in layout. That is the tiering stage the components bench's first row showed; the other rows are steady. The services page's GPU frame varied 1.8–3.3 ms on the base alone. These runs predate `SetSelector`; moving `Selector` onto the helper it shares was measured on its own, above.

## Skins: `Iodine.CSUI.Skins.Mac`

A skin draws the headless controls as one platform draws its own. Each platform's skin is a library of its own, with no skin API shared between them: a Mac push button and a Windows one differ in more than colour (sizes, which keys press them, where a dialog puts its default button), and a shared API would have to be the least they have in common. The Mac skin is the first.

```csharp
using Iodine.CSUI.Skins.Mac;

Mac.UseThemes();                                                   // the app's light and dark themes are AppKit's
SignalWindow.Mount(host, () => Mac.Root(Div().FlexCol().Gap(12).P(20).Children(
    Mac.TextField(name, "Name"),
    Mac.Checkbox("Remember me", remember),
    Mac.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
    Div().FlexRow().Gap(8).Children(
        Mac.Button("Cancel", MacButtonRole.Cancel).OnClick(_ => Close()),
        Mac.Button("Save", MacButtonRole.Default).OnClick(_ => Save())))));
```

![The Mac skin's push buttons, check boxes, radio buttons and switches, in light and dark](docs/mac-skin.png)

- **What it is made of.** Each method takes what the app holds (a signal, a title, a collection), makes the headless control, styles its parts, and returns the node, which the app styles further or chains handlers on as on any node. Behaviour, keys, roles and states are the headless family's; the skin adds only the look and what AppKit does differently.
- **The controls.** Push buttons (default, cancel, destructive, borderless, at AppKit's four sizes), check boxes, radio groups, switches, text fields and areas, search fields, number fields with a stepper, sliders with tick marks, progress bars and spinners, segmented controls, tab views, disclosures, lists and tables on the [building blocks](#building-blocks-platform-conventions-collections-selection-and-forms), tooltips, popovers and alerts. Pop-up buttons, pull-down buttons, context menus and combo boxes, on the keyed `Select`, `Menu`, `ContextMenu` and `Autocomplete`, with menu items that show their shortcuts in AppKit's glyphs, check boxes and radio groups in a menu, separators, sections and submenus.
- **Measured from AppKit.** Sizes, corner radii, paddings and colours come from AppKit's own controls, drawn off screen at 2× on macOS 27 and read pixel by pixel: a regular push button is 24 points high with a radius of 6, a check box 16, a switch 54 × 24 with a 32 × 20 knob; fills are black (white in dark mode) at 10, 8, 5 and 3 per cent. `Mac.Light` and `Mac.Dark` are themes of AppKit's system colours, and `Mac.UseThemes()` makes them the app's, so they follow the OS's mode like any theme.
- **As AppKit behaves.** Space presses a focused button and Return never does, so Return always reaches the default button; Escape in an alert is its cancel button, and an alert without one stays open. A list's selected rows, every one of them, are in the accent colour while the list has focus in the active window, and grey otherwise. The focus ring is AppKit's, 3 points against the control's edge, through the theme's ring size, so every control and every headless part gets it without a style of its own. A pop-up button's menu opens over the button, the chosen item's title on the button's, and a press held and let go over an item chooses it, as in AppKit.
- **Menus.** A menu is AppKit's: 13-point text, 24-point rows, 5 points above and below the items, a check mark 13 points in, titles at 30, shortcuts ending 18 points from the right with their modifiers before a column for the key (⌃⌥⇧⌘, then the key: `Mac.MenuItem(menu, "paste", "secondary-alt-shift-v")` shows ⌥⇧⌘V on a Mac), separators 11 points high, section headings in 11-point semibold, and a chevron for a submenu. The highlighted item is the accent colour with white text.
- **The accent.** `Mac.UseThemes()` follows the accent chosen in System Settings, read through `Platform.AccentColor` and followed through `Platform.AccentColorChanged`, and each accent brings AppKit's own shades of it: the focus ring, the selected row and the text selection, which AppKit doesn't derive by one rule. `Mac.UseThemes(MacAccent.Green)` fixes one, and `Mac.ThemeFor(accent, dark)` gives the theme for a part of the window, `ProvideTheme`'s way.

```csharp
var edit = new Menu<string>(new ListCollection<string, string>(() => ["Cut", "Copy", "Bold", "Share"], s => s, s => s));
var share = new Menu<string>(new ListCollection<string, string>(() => ["Mail", "Messages"], s => s, s => s)) { Parent = edit };
Div().FlexRow().Gap(8).Children(
    Mac.PullDownButton("Edit", edit, () => [
        Mac.MenuItem(edit, "Cut", "secondary-x"),                    // ⌘X
        Mac.MenuItem(edit, "Copy", "secondary-c"),
        Mac.MenuSeparator(edit),
        Mac.MenuCheckboxItem(edit, "Bold", bold, "secondary-b"),
        Mac.Submenu(edit, "Share", share, () => [Mac.MenuItem(share, "Mail"), Mac.MenuItem(share, "Messages")])]),
    Mac.PopUpButton(sizes, chosenSize),                              // a collection and a selection
    Mac.ComboBox(cities, city, "City"));                             // a collection and a Signal<string>
```

![A Mac pull-down menu with shortcuts, a check mark, a section and an open submenu, beside a pop-up button and a combo box, in light and dark](docs/mac-menus.png)

> **Decisions for the Mac skin**
> - *Chosen: a library per platform, a static class of methods.* `Mac.Button(…)` returns the headless button's node, styled. A shared skin interface would make every control take the options of every platform; methods named for AppKit's controls take AppKit's options and no others.
> - *Chosen: AppKit's look measured, not remembered.* A small Swift program drew each control in light and dark off screen, and the skin was compared with it by eye at the same scale, light and dark, until they matched.
> - *Changed, in the framework: the focus ring's size is the theme's.* The skin first gave each control a focus-visible style with an outline of its own. A node with an outline of its own repaints when it gains it, where the default ring is restyled in place, so each arrow key in a segmented control repainted the window: 3.07 µs against 0.56 for the bare radio group. With the size in the theme the skin draws the default ring: 0.69 µs. A theme switch to a ring of another size repaints the rings showing.
> - *Changed, in the framework: a state style that changes the text colour as well as box colours restyles in place.* It repainted, so each arrow key in a Mac list of 1,000 rows, whose selected row turns blue with white text, repainted the list: 17.2 µs against 0.56 for the bare list box. The window now restyles the row's quad and recolours the text under it where it lies, as it does for a bound text colour: 0.72 µs. A test checks the scene against a repaint.
> - *Chosen: each accent's shades measured, not worked out.* The Swift program drew a selected row, a focus ring and selected text under each of AppKit's eight accents, in light and dark, each process given its accent with `-AppleAccentColor`, which changes only that process's. AppKit darkens each accent by its own amount for a selected row (purple's is 7D2A7E against 953D96, green's 4DA033 against 62BA46), and graphite's focus ring is opaque where the others' are at half, so the skin keeps a table. An accent the OS reports that isn't in it, a future one, is read as the nearest.
> - *Chosen: the accent read from AppKit, through Core.* `NSColor.controlAccentColor`, converted to sRGB, and `NSSystemColorsDidChangeNotification`, heard by an observer class of our own with an `[UnmanagedCallersOnly]` method, as the menus' target is. On Windows and Linux `AccentColor` is null for now, and the skin keeps AppKit's blue.
> - *Chosen, in the framework: `NodeStates.Emphasized` for every selected row while its list holds focus.* AppKit draws all of a list's selected rows in the accent while the list is the window's focus, which needs both the selection and where focus is. The skin first styled `Selected` and `Focused` together, and only the row with focus turned blue. Now the list sets `Emphasized` on its selected rows while focus is in it, or in the field it serves, and the window is active, in the binding that already sets `Selected`, so a row that isn't selected reads nothing more. Bits 26 to 30 of `NodeStates` were free.
> - *Chosen: menus drawn flat, in the colours AppKit uses where it draws no glass.* A menu on macOS 27 is glass over what is behind it, which the renderer doesn't draw. The menu takes the background AppKit falls back to (#FBFBFB light, #1C1C1C dark), a 13-point radius and a hairline border.
> - *Chosen: the highlight 8 points round, 5 points in.* AppKit's highlight couldn't be photographed: drawing a menu's window off screen draws only its glass, and highlighting an item through AppKit's private call or a posted event didn't. Inset 5 points in a menu 13 points round, the highlight is concentric at 8.
> - *Chosen: the skin writes shortcuts in Mac glyphs itself, once per shortcut.* `Keystroke.ToString` writes the running platform's style, so a Mac skin tested on Linux would print Ctrl+C. The glyphs for a shortcut's text are kept per thread: a menu is built on each open, and parsing every shortcut again cost 640 B an open of five items.
> - *Fixed, in the headless library: an autocomplete whose mode doesn't narrow, made with text in its field, hid every option.* Its constructor started an effect that read the query, and C# runs a constructor before the object initializer that sets `Mode`, so the query was worked out as the default mode's, the text itself, and nothing told it to change. The effect now waits for the popup to be mounted before it reads anything an initializer sets. A Mac combo box with text in it found it, and a headless test makes one in each mode that doesn't narrow.
> - *Measured: a Mac pull-down of five built on open allocates 7,944 B, a plainly styled headless menu 4,336.* Each row has state styles, for its highlight and for being disabled, and a node with state styles keeps a copy of its style to apply them over, about 500 B; a row's shortcut adds four nodes. Push buttons pay the same for their state styles.
> - *Deferred:* a menu item's shortcut told to assistive technology (AccessKit has a keyboard-shortcut property, which would grow every kept record); menus fading in and out; glass.

**What it costs**, measured by `bench skins` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes, and each Mac row follows the same interaction on the bare headless control:

| operation | JIT µs | AOT µs | allocated per op (JIT / AOT) |
|---|---:|---:|---:|
| build and remove 20 headless buttons, plainly styled (two frames) | 5.17–5.27 | 6.42–7.42 | 1,273 B |
| build and remove 20 Mac push buttons (two frames) | 8.18–8.40 | 9.31–9.57 | 7,241 / 7,400 B |
| Space flips a headless check box | 0.13 | 0.16–0.17 | 0 B |
| Space flips a headless switch | 0.16–0.17 | 0.21 | 0 B |
| Space flips a Mac check box | 0.32–0.33 | 0.43 | 0 B |
| Space flips a Mac switch | 0.33–0.36 | 0.44–0.45 | 0 B |
| a Mac switch flipped and its knob moved (11 frames) | 2.66–2.71 | 3.29–3.33 | 0 B |
| arrow key through a headless radio group of 3 | 0.54–0.56 | 0.67–0.70 | 0 B |
| arrow key through a Mac segmented control of 3 | 0.68 | 0.87–0.88 | 0 B |
| arrow key steps a headless slider | 2.31–2.53 | 2.67–2.69 | 0 B |
| arrow key steps a Mac slider | 2.41–2.50 | 2.76–2.78 | 0 B |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.17 | 0.21 | 0 B |
| arrow key moves a headless list box of 1,000, plainly styled | 0.54–0.55 | 0.78 | 0 B |
| arrow key moves a Mac list of 1,000 | 0.70–0.71 | 0.94–0.95 | 0 B |
| a Mac popover built on open, closed with Escape and removed (four frames) | 9.23–9.25 | 10.8 | 4,152 / 3,752 B |
| a Mac alert built on show, answered with Return and removed (four frames) | 15.6–16.6 | 17.8 | 5,856 / 5,424 B |
| a headless select of 5 pressed open and closed with Escape (four frames) | 10.5–10.6 | 13.0–13.3 | 0 B |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 11.6–12.1 | 14.0–14.1 | 0 B |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 13.0 | 16.0–16.4 | 4,336 / 4,000 B |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 21.4–21.6 | 26.1–26.9 | 7,944 / 7,464 B |
| arrow key moves a headless menu's highlight | 0.63–0.65 | 0.83–0.89 | 0 B |
| arrow key moves a Mac menu's highlight | 0.95 | 1.18–1.20 | 0 B |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 17.2–17.8 | 20.6–21.1 | 7,176 / 6,712 B |
| a letter typed into a headless autocomplete of 8, or erased | 4.63–4.64 | 5.63–5.68 | 12 B |
| a letter typed into a Mac combo box of 8, or erased | 7.08–7.13 | 8.70–9.24 | 12 B |

- **The look costs little per interaction.** A Mac control's key press costs 0.1–0.2 µs more than the bare control's under JIT, and 0.15–0.35 under AOT: its state styles worked out, its quads restyled in place, and for a check box its mark's layer faded in or out. A slider steps within 0.2 µs of the bare one, as its indicator lays out either way.
- **Building costs what styling costs.** A Mac push button allocates about 300 B more than a plainly styled headless one: three theme bindings and its state styles. A popover and an alert, built on each open, allocate what their headless parts do and the Mac buttons in them.
- **Animation stays off the main path.** The switch's knob and the progress bar's sweep move their layers in place, and the spinner turns on a timer every 125 ms rather than every frame.
- **Menus cost their rows' state styles.** A Mac pull-down of five built on open allocates 7.9 KB against 4.3 KB for a plainly styled headless menu, and takes 8.5 µs longer under JIT: each row has state styles, and a node with state styles keeps a copy of its style (see the decisions), and each shortcut is four nodes. Moving the highlight costs 0.3 µs more: two rows restyled to and from the accent, their text recoloured in place. A pop-up button opens over its trigger in 1.1–1.5 µs more than a plainly styled select, and a combo box takes 2.5 µs more a keystroke than a plain autocomplete, as its list opens and its rows are drawn.

**Against the Mac skin** (the pickers, menus, accent and emphasized rows, against the Mac skin's merge): `bench run`, `services`, `tools`, `components` and `skins` were run twice a side under JIT and AOT, then `components`, `skins` and `tools` twice more after the change below. The first runs found three costs in the list's new emphasis. Registering its two window handlers made their delegates on every list built, so a menu built on open allocated 64 B more (48 under AOT); every focus move walked up from the focused node to ask whether it was in the list; and a selected row set `Emphasized` apart from `Selected`, looking its state record up twice. The delegates are now made once a list, a row the list already knows is in it without a walk, and the two states are set in one write. After that every row allocates what the base does, except the menu built on open, now 64 B less (3,800 B against 3,864 under JIT, 3,464 against 3,512 under AOT): its focus handler's delegate is made once too. An arrow key in a list box of 1,000 takes 0.65–0.67 µs against 0.63–0.64 under JIT and 0.86 against 0.83–0.85 under AOT, its selected rows now asking whether the list holds focus; a Mac list 0.94–0.95 against 0.90 under AOT, which also restyles the row by it. Other rows overlap, or are faster in code this branch didn't change. In the first runs the 1,000-row table's accessibility tree took 23.6–25.5 µs against 20.2–21.5 under JIT; in the two after, 22.0–25.0 against 21.3–23.6.

**Against main** (the skin and its two framework changes, against the building blocks' merge): `bench services` and `bench components` allocate the same in every row, in two runs a side under JIT, and `services` in two runs a side under AOT. Under JIT one services row lay apart in the first two runs, mounting and closing 40 buttons whose hover colour jumps (23.6–23.7 µs against 22.2–22.7); in two more, this branch run first, it took 21.7–22.0 against 21.5–21.9. A theme switch under 1,000 rows binding a background token was faster (45.5–46.1 against 48.3–50.0), and so were five component rows by 5–8%, in code this branch didn't change. Under AOT a key press matched against 101 bindings took 0.276–0.278 µs against 0.289–0.292. Every other row overlaps or differs by under 3%.

## Text: shaping, fonts and paragraphs

**Styling.** Text styles inherit down the tree, and the nearest setting wins, including the text node's own:
- `.TextSize(px)`, `.TextColor(c)`
- `.FontMono()`, `.FontSerif()`, `.Font(FontFamily.Named("…"))`
- `.Weight(w)`, `.Medium()`, `.SemiBold()`, `.Bold()`, `.Italic()`
- `.Leading(1.5f)` (line height as a multiple of the size)
- `.TextAlign(…)`, `.TextCenter()`, `.TextEnd()`
- `.NoWrap()`, `.LineClamp(n)` (n lines, then "…"), `.Truncate()` (one line ending in "…")

A change to a box's size, line height, family, weight, italics, wrapping or line clamp, set directly, bound or from a state style, shapes and measures the texts under it again. Colour and alignment are applied when painting, so changing them reshapes nothing.

**Shaping.** HarfBuzz 15, called through `LibraryImport`; its calls are blittable, so Native AOT needs nothing generated at run time.
- **Words.** Text is cut into words at line-break opportunities and wherever the font, script or direction changes. Each word is shaped once, at the font's design size, and cached by its characters, font, script and direction. A paragraph of known words costs a hash lookup and a copy per word.
- **The cache lives in native memory.** It is a hash table of a few large blocks. Growing it frees the old blocks at once, so it leaves the GC nothing to collect and an interaction frame that meets a new number allocates nothing.
- **Fonts are scaled per use.** San Francisco is variable: weights come from its `wght` axis, and optical size follows the font size (`opsz`, clamped to 17–96).

**Fonts and fallback.**
- **Families.** The system UI font, monospace and serif (SF, SF Mono and New York on macOS), or any installed family by name.
- **Fallback.** A grapheme cluster the font cannot draw goes, whole, to the font the system picks for it (CoreText on macOS), so an emoji sequence or a base letter with its marks stays in one font. Windows and Linux try a fixed list of common fonts.
  - The system is asked about the first character the font lacks, so a letter it has with marks it hasn't finds a font with the marks. A font with the marks but not the letter leaves the cluster with the primary, which draws the letter.
  - A mark no font has draws nothing, rather than a missing-glyph box over its letter.
  - A face whose outlines HarfBuzz can't read is drawn by the platform. On macOS 26 CoreText's choice for Chinese is PingFang UI, which keeps its outlines only in Apple's `hvgl` table; HarfBuzz 15 reads glyf, CFF and CFF2. CoreText draws its glyphs from the font it picked, as grey coverage into the atlas, in the sub-pixel atlas too. A face neither can draw is passed over for the next in the system's cascade.
- **Colour glyphs.** Emoji and other colour glyphs come, in this order, from PNG bitmaps (Apple Color Emoji's `sbix`), from COLR version 1 paint graphs, from COLR version 0 layers, then on macOS from CoreText (the composite family sequences, for one), and last from the plain outline. They are drawn from a second, RGBA atlas.
- **COLR version 1** is painted on the CPU, on every platform, by HarfBuzz's paint callbacks: solid fills, linear, radial and sweep gradients with their pad, repeat and reflect modes, transforms, clips by glyph outline and by box, and groups composited in all of the format's blend modes. Layers are kept as premultiplied floats until the tile is written. It matches Chrome's drawing of the same test font within one or two levels per channel. A glyph is painted once per size and colour, then drawn from the atlas like any other.
- **Glyphs in the text colour.** A colour glyph can paint parts of itself in the text colour (palette entry 0xFFFF): an outlined emoji, or a layer of a colour icon font. Those parts take the text's own colour, where they used to be black. Such a glyph gets a tile for each opaque text colour it is drawn in; the colour's alpha is applied when it is drawn, so fading text makes no new tiles. Text holding such glyphs repaints on a colour change instead of being recoloured in place.

**Unicode 17.**
- **Conformance.** Line breaking (UAX #14), grapheme clusters (UAX #29) and bidi (UAX #9, through reordering) run from generated property tables. They pass every case in Unicode's own test files: 19,338 line-break cases, 766 grapheme cases and 91,707 bidi cases.
- **Plain-text shortcut.** Text of only ASCII letters, digits, spaces and `. , : ;`, which is most interface text, breaks by a shortcut. A test checks it against the full rules on 200,000 random strings.
- **Plain text in one pass.** In a font that has every printable ASCII character, such text also skips itemizing, the bidi check and the line breaker: one pass cuts its words by the shortcut's rule and looks each up in the word cache. A test checks the glyphs and paragraph it gives against the full path on 310 strings at two sizes.

**Paragraphs.**
- **Breaking.** Lines break at word boundaries, and spaces at a line's end hang past the edge. Hard breaks are kept, and `LineClamp` and `Truncate` cut to a line limit with an ellipsis.
- **Long words.** A word longer than the line breaks between grapheme clusters. CSS would let it overflow instead.
- **Overflow.** A line still too wide for its box starts at the box's start edge and overflows the end.
- **Bidi.** Each line is reordered on its own: mixed Arabic, Hebrew and Latin read correctly, and carets and hit tests follow the visual order.
- **Re-wrapping.** Narrowing a box towards its widest line keeps the lines it has, so dragging a window's edge re-breaks a paragraph only when a line's last word stops fitting.
- **A trailing line break** ends the text on an empty line, as in native text views and editors, so text that ends in `\n` is a line taller than it was.
- **Measuring.** A wrapped text is as wide as its widest line.

**Rendering.**
- **Rasterizing.** HarfBuzz walks each glyph's outline with the font's variations applied, and a rasterizer accumulates exact area coverage.
- **Sub-pixel positions.** Each glyph is rasterized at 4 horizontal sub-pixel positions as it is first drawn, so glyphs sit where shaping put them, not on whole pixels.
- **Gamma.** Coverage gets a gamma of 1.6 in proportion to the text colour's luminance. Light text on a dark background thickens, as it does on macOS, and dark text is left as it is.
- **A line takes one draw order.** A line's glyphs go into the scene together, ordered once from what lies under the whole line, where each glyph used to look under itself. Glyphs of a line keep their order among themselves, and anything added later over the text still draws above it. A colour glyph, drawn from the other atlas, ends the run before it.
- **Tile lookups.** The last tile found in each of 1,024 slots sits in front of the tile dictionary, so a glyph drawn again costs a hash and a compare.
- **LCD sub-pixel antialiasing.** Where the system smooths text for an LCD's stripes, glyphs are rasterized at three times their width and filtered (FreeType's five-tap filter), giving each of a pixel's red, green and blue stripes its own coverage. That follows Windows' ClearType setting and its stripe order. macOS has drawn greyscale text since 10.14, and Linux has no one setting to read, so both stay grey; `IODINE_SUBPIXEL=rgb`, `bgr` or `none` overrides the choice anywhere, and `new TextSystem(subpixel: …)` sets it in code. Text under a turn or a skew, and text over a window that clears to a translucent colour, falls back to grey, since the stripes no longer line up or have nothing to blend against.

**Selectable text.**
- **Selecting.** `.Selectable()` lets the user drag a selection across a text's lines. A double click selects a word and a triple click the paragraph.
- **Keys.** ⌘C (Ctrl+C elsewhere) copies and ⌘A selects all.
- **State.** The selection is read and set with `node.Selection` and `node.Select(anchor, caret)`, as for text fields, and clears when the node loses focus.

**What it costs**, measured by `bench text` on one thread after warm-up (Apple M5 Pro, .NET 10). Medians, with the managed bytes each operation allocates:

| operation | median µs | per unit | allocated |
|---|---:|---:|---:|
| shape 100-word paragraph, words cached | 2.53 | 0.021 µs/word | 0 B |
| shape 100-word paragraph, every word new | 98.48 | 0.985 µs/word | 0 B |
| shape "Clicks: N", N new each time | 0.06 |  | 0 B |
| shape mixed-script line, words cached | 6.98–23.12 | 0.036 µs/char | 0 B |
| wrap 100-word paragraph at 300 px (15 lines) | 1.02 | 0.009 µs/word | 0 B |
| wrap at a new width each time (150–450 px) | 1.17 |  | 0 B |
| caret x of an index on a line | 0.03 |  | 0 B |
| hit test a point on a line | 0.05–0.06 |  | 0 B |
| paint the paragraph wrapped at 300 px (641 glyphs, @2x) | 8.64 | 0.013 µs/glyph | 0 B |
| paint a COLR version 1 glyph at 32 px, first sight (9 kinds in turn) | 6.5–7.7 | | 0 B |
| &nbsp;&nbsp;rasterize an outline glyph at 32 px, for comparison | 1.7–1.8 | | 0 B |

Under the JIT, shaping the mixed-script line now measures 7–19 µs from run to run, mostly 7–9, against about 7 before. Plain text no longer runs through itemizing and the line breaker, so those methods are compiled with a different profile by the time the mixed line is timed. Shaped alone, or with tiered compilation off, the line takes the same time as before, and Native AOT does not tier.

The table benchmark's rows exercise the same paths. Creating 10,000 rows shapes 30,000 labels: layout, shaping included, takes 4.9 ms in signals and 4.8–5.2 ms in GPUI, which share the shaper. The two ranges in the table are two runs: those operations take tens of nanoseconds, and the median moves by a step of the timer.

> **Decisions for colour fonts, LCD text and rich text (phase 5e)**
> - *Kept: COLR version 1 painted on the CPU into the colour atlas.* A glyph is painted once per size and colour, as a PNG emoji is decoded once, so the GPU path stays one sprite per glyph. Painting one of the test font's glyphs at 32 px takes 6.5–7.7 µs (7.2 under Native AOT), against 1.7–1.8 (1.9) to rasterize an outline glyph, and nothing is allocated. Painting on the GPU would have meant a gradient and clip pipeline for text alone, for a cost met once per glyph.
> - *Kept: a glyph that paints in the text colour has a tile per opaque text colour.* Keying by the colour with its alpha would make a tile for every step of a fade; the alpha is applied when the sprite is drawn instead.
> - *Kept: three passes for LCD text, each writing one colour channel.* The usual way blends each channel with its own coverage in one pass, through dual-source blending, but the wgpu-native that Silk.NET 2.23 ships has no such feature to request: it ignores the request, and its shader compiler rejects the second output. Two passes (alpha, then colour) were rejected: where glyphs overlap, as joined scripts' do, the second pass brightens what the first already covered. Each pass is a plain blend, and batching is unchanged, so a page of 3,349 glyphs draws in 4 calls instead of 2 and its frame costs the same within noise (2,035 against 2,010 µs, GPU 1.55 against 1.54 ms; under AOT 2,149 against 2,139).
> - *Kept: LCD text only where the system asks for it.* macOS has drawn greyscale text since 10.14, so it stays grey there. Windows follows ClearType's setting and stripe order. Linux has no single setting to read, so it is grey unless `IODINE_SUBPIXEL` says otherwise.
> - *Kept: rich text as runs beside the characters, not spans of objects.* An edit shifts the run starts after it and merges runs that meet in one format; nothing is made per edit. A keystroke in 1,200 runs costs 17 µs more than in plain text under the JIT, and 19 µs more under AOT.
> - *Kept: a run boundary inside a word is no break opportunity.* The shaper starts a new word where a run starts, so a bold letter mid-word first opened a break there. The second part now joins the first, except in right-to-left text, where parts are reordered as words and must stay separate.
> - *Changed after measuring: itemizing stores a one-character cluster directly.* Itemizing works out each character's font and script. Shaping by runs made it work on a range of the text, and an A/B against phase 5d found plain shaping of the editor's 98,599 characters about 10% slower under the JIT: itemizing alone went from 449 to 609 µs. The range had cost the JIT its proof that reads stay inside the text, and every character also went through two `Span.Fill` calls to store one byte each. Now the range is a slice of the text, a one-character cluster is stored directly, and an ASCII letter takes the Latin script without a table lookup. Itemizing takes 257 µs, and shaping the text 1,420–1,449 µs against 5d's 1,610–1,640 under the JIT, and 2,063–2,078 against 2,319 under AOT. A keystroke in the area and in the field, and a caret move, are within about 1% of 5d's, measured across 8 memory layouts under the JIT and 12 under AOT.

## Tests

```bash
dotnet test tests/Iodine.CSUI.Tests -c Release
```

```bash
dotnet test tests/Iodine.CSUI.Policy.Tests -c Release
```

- **Policy tests.** The repository's rules, as tests that read its files and its built assemblies, adapted from Iodine.Validation's: no comments in code under `src`, `tests` and `bench`; no `#pragma`, `[SuppressMessage]`, `NoWarn` or lowered severity outside the reviewed allow-list in `eng/policy`; every public member documented in the family's wording (a summary that is a sentence, every parameter, return value and property value, "Gets or initializes" for an init property, "Initializes a new instance" for a constructor, `<inheritdoc />` on overrides, no references to internal documents); each project referencing only what it may; the approved test libraries and central package versions; and exception messages starting with `Iodine: `. The build adds the rest: warnings are errors, a public member without documentation or a broken `cref` fails it, and the public API analyzers fail a build whose API differs from `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` until `eng/update-public-api.sh` records the change.
- **Building blocks.** Selection: replacing, toggling, extending from the anchor and shrinking back, select all, a veto, and an empty selection refused. Lists: arrows, ends, paging by a virtual list's layout to rows that don't exist yet, typeahead, Shift and the platform's modifier with the pointer and the keys, Escape, action on Enter and on a double click, one Tab stop, and a highlight that leaves focus in a field; moving, extending and highlighting allocate nothing. Trees expand, enter, collapse and climb. Tables sort by their columns. Tab reaches every control or only fields and lists by the conventions. Enter and Escape press a dialog's default and cancel buttons, `DialogButtons` orders them per platform, and Alt with a letter presses or focuses its node. Forms show messages by their timing, focus the first invalid field on submit and submit only when valid, reset, and take a model's `Iodine.Validation` validator through the adapter, its paths naming fields.
- **Zero-allocation gate.** Mounts the signals table (1,000 rows) and the 100×100 grid, warms up, then drives 240 frames of each interaction and fails if a single byte is allocated:
  - The interactions: an idle frame, hover, click to select, select, scroll, changing the counter text, relabelling ten rows back and forth between short and long labels, re-wrapping a paragraph as its box changes width, drag-selecting selectable text, recolouring 1 cell, 1% of cells or every cell, and in a text field whose line scrolls, typing and erasing, word and character caret moves with selection, drag-selecting and a blinking caret. A hundred rows whose backgrounds tween and whose widths spring, a repeating timer that rewrites a counter text, and a frame callback that does. In a text area of several wrapped paragraphs: typing and erasing mid-paragraph, undo and redo, an input method composing then committing, line moves with and without selection, and wheel scrolling. In a rich text area of formatted paragraphs: typing and erasing, undo and redo, bold toggled on a selected word, and a colour set and taken off. And drawing: a hundred cards fading through their layers, twenty boxes turning, a list scrolled precisely while its scrollbar fades, one eased by wheel notches, one dragged and flung, a grid of round avatars, a grid of SVG icons (a gradient stroke and clipped text in each), colour font glyphs repainted in alternating text colours and alphas, LCD sub-pixel text recoloured beside a line turning by a live transform, and twenty GIFs playing, their frames kept as layers or each uploaded. And layout: a virtual list of 100,000 rows scrolled (with uniform and with mixed heights), a horizontal list of cards keeping a value per item scrolled both ways, a grid relaid out at a new width, a page of named areas holding subgrid rows and densely packed subgrid cards likewise, and a wrapping row likewise. And services: the pointer sweeping forty buttons with hover and press styles, key bindings (one in a context, a two-key sequence, and one whose context expression reads a bound value that changes) dispatching an action, a card dragged with a preview over drop targets that restyle, the theme switching under a hundred token-bound rows, a focused button clicked by Enter and pressed and released by Space, and a provided theme switching under rows with a hovered state style reading it, a text field and a virtual list, forty buttons whose hover and press colours transition, and Tab walking forty buttons with their focus rings.
  - It runs twice, once on a CPU-only host and once rendering on the GPU.
  - With a screen reader reading the 1,000-row table, bringing the kept tree up to date (and the adapter's write, where AccessKit's library is shipped) after a frame that selects a row, hovers, scrolls or swaps two rows. Only the update is measured, on the CPU-only host.
  - Warm-up lasts at least 120 frames and at least 400 ms. Restyle frames take microseconds, and 120 of them used to finish before tiered compilation had started counting calls (it waits for 100 ms without new tier-0 code). The later move to optimized code allocated about 4.6 KB once inside the measured frames. With tiering off, or that delay set to 0, the bytes did not appear; Native AOT has no JIT at all.
  - A measurement over its budget is taken again, up to twice, and the least kept; the headless primitives' allocation tests measure the same way. The runtime's count for a thread (`GC.GetAllocatedBytesForCurrentThread`) is exact for a thread working alone, but while other threads make large arrays, as the tests beside these do, it now and then counts a step up to the 8 KB the GC hands a thread at a time. A combo box typing "a" in the full suite was counted 2 to 8 KB over on about one step in 300,000, at any time, with sizes that never repeated, and failed its test once in about ten runs. A probe outside Iodine, one thread making 24-byte strings while sixteen others made arrays, found steps counted over, with no collection during them, only while the others made large ones (up to 2 MB): by 40 B, and in some runs by over 7 KB. With the sixteen making only small arrays, none of 60 million steps was off. A step that allocates goes over in every window; the miscount doesn't come back in the next.
  - The whole suite runs on .NET 10 and .NET 11, with dynamic code switched off as under Native AOT. That switch changes some BCL paths. On .NET 11 without dynamic code, `Array.Sort` allocates a comparison delegate on every call, 56 bytes per frame in the scene's draw-order sort. A JIT-mode test on .NET 10 cannot see that, but an AOT app would. The scene now uses a counting sort that never allocates. With `Array.Sort` put back, 9 tests fail on .NET 11.
- **Budgets for structural changes.**
  - Reordering a keyed list may allocate only the app's new list (about 8 KB for 1,000 rows); the diff itself allocates nothing.
  - The same holds for a new window's first swap and first removal, which find the thread's diff buffers already grown.
  - The reorder budget also asserts that more than zero bytes are seen, so the gate cannot pass because measurement is broken.
- **Leak checks.** Graph records, UI nodes, styles and text runs are array slots the GC cannot reclaim, so the tests check the books balance:
  - After create, select, update, swap, remove, append, replace and clear, the live counts of graph nodes, links, cleanups, UI nodes, styles, text runs and bound-background slots return to where they started.
  - The same holds after disposing a window.
  - Each row costs exactly 5 graph records (owner, 2 effects, selector key, label signal), 2 links, 7 UI nodes and 3 text runs, and adds no styles. It takes a bound-background slot only once its colour differs from its style's, that is, once it is selected.
  - Selecting 100 rows one after another, or recolouring all 10,000 grid cells, adds no styles.
- **Node store.** Covers style sharing, copy-on-write and rejoining, node-level backgrounds, freed handles and slot reuse, a binding that outlives its node, `Show` freeing the branch it replaces, and static children keeping their place around a `For` list.
- **Retained scene.** After each of 13 table operations (create, select, hover, click, update, swap, scroll, remove, counter, clear and more) and after grid recolours, the kept scene is compared with a fresh repaint of the same state, primitive by primitive and batch by batch. Further tests check that:
  - colour changes start no new scene, while text changes and scrolling do;
  - a box that drew nothing repaints when it gains a colour;
  - text and absolutely placed children that reach into view from a box outside it still draw;
  - rows scrolled out of view are skipped, and a click never reaches a row through bounds left over from an earlier frame;
  - a click needs its row under the pointer at press and at release, also when the list scrolls in between (the test fails if a click fires on release alone, or if a repaint keeps the previous one's hitboxes);
  - a node that gains a click handler while on screen can be clicked (the test fails without the repaint that gives it a hitbox), and a row removed before the next frame cannot;
  - two windows on one thread keep their restyles apart;
  - a restyle frame uploads one quad's 96 bytes, and a repaint uploads the whole scene.
- **Text.** The arena sizes runs in two classes per power of two, none more than a third empty, hands a freed run to the next text of its size, keeps runs in place as it grows and starts over once empty. A text node measures as wide as a freshly shaped line, to rounding, through a series of changes, including kerning, a surrogate pair, empty text and runs reused at a smaller length (the test fails if a reused run keeps its old shaping). A text shapes and measures again when a box above it changes its font, by a hover style or directly, and when it was moved under another box while detached (the test fails without the fix). Formatted values land in the node as text. A builder text follows its signals, and a re-run that writes the same characters leaves layout clean (the test fails without the compare). Two builder texts written one inside the other both come out right, and so do two lists of one item type when one's map function reorders the other.
- **Layout tree slots.** Freed slots are reused lowest first, an emptied tree starts again from slot 1 with old ids still stale, and the free map stays in step as the arrays grow.
- **Trimming.** Each test runs on a thread of its own, so it starts from an empty store and graph.
  - Closing a 10,000-row window keeps every array; `UI.TrimExcess()` then brings the thread back to no more than a fresh one holds, and a new window grows again from there.
  - A trim leaves a live window working. A handle to a slot it gave back stays stale even after a later window makes that slot again, for UI nodes and for graph records (the tests fail without the generation floors in the layout tree and in the graph).
  - A trim inside an effect is refused.
  - **Idle trim.** A thread whose 10,000-row window closed trims once, after the quiet period and not before, to under a quarter of what it held; activity puts it off; a live window keeps working after it. It can be turned off, and a thread holding less than `MinBytes` is left alone.
- **Reactive core.** Covers diamonds, memos that recompute to the same value, laziness, dynamic dependencies, ownership and cleanup, batching, the selector, stale handles after slot reuse, and a throwing effect.
- **Input events.** Every case matches by pattern with its fields, only its own `TryGetValue` succeeds, composition text compares by value, matching and comparing 1,000 events allocates nothing, and the union contract is the runtime's on .NET 11 and the internal polyfill on .NET 10.
- **Platform input.** SDL scancodes map to keys by position (the digit row and keypad run 1–9 then 0); either side of a modifier counts; typed UTF-8 decodes to whole characters, dropping control characters and malformed bytes; composition offsets convert from code points to UTF-16. None of these open a window.
- **Native shell.** The SDL library shipped has the notification, tray and dialog functions; a notification's response is read from SDL's event layout, with "default" for the notification itself; a filter with dots and the reserved action id are refused as the call is made.
- **Window host.** With a host that records what it is asked: a drag that leaves the window passes to the host with what `DragOut` gives, ending the app's drag, its preview and its press, and stays the app's own when `DragOut` gives null, when there is none, or when the host can't take it (asked once each time it leaves); the cursor comes from the innermost node that sets one, a field shows an I-beam, and a held press keeps its cursor; text input is on only while a field or a text handler has focus, and a field focused before the first frame gets it once laid out; the pointer leaving ends hover; losing window focus ends a drag.
- **Unicode conformance.** Every case in Unicode 17's `LineBreakTest.txt`, `GraphemeBreakTest.txt` and `BidiCharacterTest.txt`, kept gzipped in the repository, and the plain-text line-break shortcut against the full rules on 200,000 random strings.
- **Typography.**
  - **Shaping.** Kerning and cache hits; pen positions that never go backwards; plain text shaped in one pass giving the same glyphs and paragraph as the full path, on 310 strings at two sizes.
  - **Styles.** Every optional text and box property reads back unset by default and exactly as set, including edge values (transparent, −0, NaN, zero lines, the largest count), and a style cleared again is the default to the byte and shares its entry; an inherited text style keeps what a style leaves unset; gradient stops made from hex colours come back exactly.
  - **Draw order of a line.** A line's glyphs draw after the row under them and before a caret over them, and a glyph clipped away is dropped.
  - **Fonts.** Fallback for a script the primary font lacks, and an emoji font for emoji; right-to-left levels. Chinese drawn a tile a character, from a face that can draw it (it drew nothing: PingFang UI's outlines are `hvgl`); marks the primary lacks taken from a face that has them, never its missing-glyph box (they were boxes over their letter); a missing glyph with no advance kept as no glyph.
  - **Wrapping.** Lines that fit; hard breaks and line limits; a long word split between graphemes; carets and hit tests that agree, also right to left.
  - **Text nodes.** Wrapping and height; `NoWrap` and `LineClamp`; inherited weight and size; colour emoji drawn as colour sprites; truncation.
  - **Colour fonts.** On a font the tests write byte by byte, with COLR version 1 and 0 glyphs over a palette, each painted into a tile and checked pixel by pixel: a solid fill covering its glyph and nothing else; linear gradients from start to end, padded or repeated past them; radial gradients from the inner circle to the outer; sweep gradients turning counter-clockwise from the x axis; layers in order with the text colour filling its entries; composites by their formulas (and only those modes); transforms and clip boxes. A glyph in the text colour gets a tile per colour but not per alpha.
  - **LCD sub-pixel text.** The setting read from `IODINE_SUBPIXEL`; tiles holding three coverages that keep a stroke's weight; BGR order swapping red and blue; text drawn per channel, and turned text in grey; everything but text drawing the same as with greyscale text.
  - **Selectable text.** Drag, double click, copy and select all, and a drag across lines.
- **Text boundaries.** Grapheme steps over combining marks, surrogate pairs and a joined emoji family; word starts and ends; what a double click selects.
- **Focus.** Tab order through nested and hidden nodes, wrapping, Shift+Tab, and Tab with another modifier left alone; pressing to focus the innermost focusable node and pressing elsewhere to blur, with focus handlers told in order; keys bubbling until a handler takes them; focus requested before mount; a key handler that removes the focused node; Enter clicking a focused node once the handlers pass, and Space clicking it when let go, pressed while held, once however long held, cancelled by focus moving or the node being disabled; a node's own handler giving Enter another meaning; no click with a modifier, with no click handler or in a text field; a click handler making a node a Tab stop that Enter clicks, unless it says `.Focusable(false)`.
- **Timing.** Each test runs on a thread of its own, on manual time.
  - **Timers.** Timers run in order at their times; a cancelled one never runs; a late repeating timer runs once and keeps its phase; work made while running waits for the next pass; a timer may cancel itself; ten thousand cancel-and-remake cycles leave one timer; timers made in an owner end with it; a timer that sets two signals runs their effect once.
  - **Threads.** A post from another thread wakes the loop and runs on the dispatcher's thread, as does `InvokeAsync`; scheduling from another thread is refused; an `await` resumes on the UI thread through the synchronization context.
  - **Easing.** Curves match CSS (`ease` at half time is 0.802), rise monotonically, and an overshooting curve passes 1. `steps()` jumps where CSS's does at each position, and refuses a count it cannot take.
  - **Animated values.** A curve retargeted mid-way starts from where it is and ends exactly on its target; colours fade through premultiplied alpha; a firm spring settles without overshooting, a wobbly one overshoots, and a retargeted spring keeps its speed.
  - **Frames.** A tweened background restyles each frame with no repaint, asks for frames while it moves, then lets the window sleep; a frame callback runs every frame with the time between, and stops with its owner.
  - **Resources.** Loading, following the source, keeping the last value while refreshing, dropping overtaken loads (with their token cancelled), errors (`Value` throws, `Latest` keeps the last value), refetch, mutate, a null source, cancelling with the owner, and results that are ready at once.
- **Text input.**
  - **Undo.** A run of typing with corrections is one step; a caret move starts a new one and undo puts the caret back; undo reselects replaced text; runs of erasing join; cut and paste are steps of their own; setting the text from outside clears the history; the history keeps its newest steps, and one edit larger than the cap alone.
  - **Input methods.** The text in progress shows in place but is not the text, the bound signal hears nothing, the input method's keys stay its own, and the result commits as one undo step; composing replaces the selection; an empty composition cancels; losing focus keeps it; it is drawn underlined.
  - **Text areas.** Enter and wrapping; pasted line breaks normalized; Up and Down keeping their column across a short line; Home and End on a wrapped line, with the caret's affinity at the break; a click on the line under the pointer and a triple click on a paragraph; wheel scrolling, which typing undoes by scrolling back to the caret, and which passes on at the top; a trailing line break's empty line.
  - **Caret.** A move moves its quad in place, leaving the scene's tables equal to a repaint's, across lines of different heights; one that scrolls its field repaints. It blinks by restyling one quad with no repaint, shows again after a key, stays solid at a zero interval, and is not drawn in an inactive window. The input method is told the caret's line and x, and a blinking caret asks the host to wake the loop.
  - **Rich text.** Commands on the selection and on what is typed next, typed text taking the format before it, and a toolbar button formatting the selection and giving focus back; undo bringing formats back with deleted text and stepping through format changes; copy and paste keeping formats within the app, and text from elsewhere coming in plain; setting text with runs; each run shaped in its own font and size, and shaping in one run matching shaping in one font; no line break where a format changes inside a word; lines as tall as their largest text, with the caret, clicks and an empty last line following; runs painted in their own colours with lines under and through them.
  - **Incremental reshaping.** 3,000 random edits compared with shaping and breaking the whole text afresh, glyph by glyph and line by line (see [Editing long text](#keyboard-focus-text-fields-and-text-areas)).
- **Drawing.** Each CPU test runs on a thread of its own, on manual time.
  - **Opacity and transforms.** A bound opacity fades by rewriting its layer with no repaint, and a repaint draws the same; a fixed opacity repaints once to add its layer. A scaled, moved or turned node is hit where it is drawn, not where layout put it.
  - **Live layers.** A transform changed after drawing moves its layer in place, and the layer, clip, quad and sprite tables and the batches come out equal, entry by entry, to those of a repaint where it now lies, through a turn, a move off screen and back, and a scale; on the GPU the pixels are identical. Hits follow the moved layer, and a row scrolled out of its clipping box inside it is not hit. Hover follows a layer moved under a still pointer, and what is drawn after a live layer stays above it when it moves over.
  - **What is on top.** A click goes to the topmost node and its ancestors, not to a node it covers, and so does hover.
  - **Overlays.** An overlay draws last, unfaded and unclipped by its parent, and takes the press over the page beneath; one past the window's edge is moved inside.
  - **Clips.** A rounded container pushes a clip with its corner radii, and its child draws through it.
  - **Scrolling.** A scrollbar appears when its view scrolls, fades by restyling and lets the window sleep; dragging its thumb scrolls in proportion and pressing its track pages; wheel notches glide and add up; a drag-scroll view follows the pointer, coasts about as far as its speed predicts, is not clicked by a drag, and stops on a press; `ScrollIntoView` aligns nearest, start, centre and end, clamps, and animates; Tab scrolls what it focuses into view; a view hidden and shown again, scrolled each time, reuses its bars' record (the test fails without it).
  - **Images.** Natural size, pixel scale and narrowing keep the shape; a file loads off the thread and lays out when it arrives; `Cover` clips; pages let go of the images drawn longest ago when over budget, and place an image once however often it is drawn.
  - **Colour profiles.** On PNGs and JPEGs written byte by byte. A PNG in Display P3 (an ICC profile with a parametric curve) converts to sRGB as a reference matrix says, grey staying grey and colours past sRGB clipped. A JPEG's profile is put together from its chunks in sequence order, and is not used if one is missing. A PNG's gamma 1 brightens its mid-greys as it should. `sRGB`, or gamma 1/2.2 alone, changes nothing. Primaries given as `cHRM` convert as the profile with the same ones does. A profile wins over `sRGB`. A grey profile applies its curve. Profiles of lookup tables, Lab, CMYK, damaged ones, and an `iCCP` that will not inflate are left alone. Four pixels at a time give the bytes one at a time does.
  - **Animated GIFs.** On GIFs written byte by byte. Every frame is decoded as it shows, a square drawn over the frame before it, with its delay (none counts as 100 ms). The loop count gives the plays: none gives one, and 0 is for ever. A frame shows until the next is due, and a GIF that has played out stays on its last frame and is never due. Frames are kept as layers when they fit, uploaded one at a time when they do not or number more than 256, and a page that has let go of its GIF is never due. A window plays a GIF by presenting its kept scene again, with no repaint, and one culled away is never due. On the GPU, kept or uploaded, the frame due is the frame drawn.
  - **Paths and SVG.** Parsing, arcs, one rasterization per transform and equal paths sharing it; a large path cut into pieces that cover it exactly; coverage filled in pieces matching coverage filled whole (it fails without splitting lines at a piece's sides); 3,000 waves filled in pieces, their lines running down to the pieces' sides without stepping past them through rounding (it failed, reading before the buffer, until each row's position was kept inside the piece); a full atlas emptied, with every window drawn from it repainting. SVG shapes with their paint, `currentColor`, style attributes, transforms and entities, with comments, a DOCTYPE, CDATA, `defs` and namespace prefixes skipped. SVG gradients found wherever they are defined, through `href` and `xlink:href` templates, with units, spread, stops given in `style`, offsets made monotonic, focal points kept inside, and fallbacks. Clips and masks found wherever defined and placed in the space of what they clip, by box or user units, on shapes and groups. Text laid out in its fonts: spans one after another, anchors, `em` sizes, white space collapsed or kept, and a font list falling back.
  - **Pixels, on the GPU.** Linear and radial gradients, a rounded clip cutting a corner, opacity over the background, a turned bar, an image's four texels stretched, a canvas filling and stroking, an SVG icon in its text colour, and an overlay outside its parent's clip. SVG gradients (a turned linear one reflecting, a focal radial one repeating, an ellipse in box units) checked at each pixel against a CPU reference; clip paths in user and box units, by `clip-rule` and on a group; a luminance mask fading with a gradient; and SVG text drawn where it is laid out, clipped to half and filled with a gradient.
- **Layout.** Each on a bare layout tree with a fake text measurer.
  - **Wrapping.** Items break onto lines at the container's width with both gaps; each line grows and justifies its own items; lines stretch to fill the container and stretch their items; every `AlignContent` value places the lines; `WrapReverse` stacks lines upwards; a column wraps at its height; wrapped text items shrink to fit a line before breaking it.
  - **Aspect ratio.** A known width gives the height and a known height the width; a stretched item takes its other size from its ratio; a box with neither takes its content's width.
  - **Grids.** Equal columns with gaps; stretched and centred items; px, auto and fr columns together; auto columns squeezed to their items' narrowest; spans and fixed places, with auto-placed items flowing round them; a spanning item widening the auto columns it crosses; auto-fill columns; a grid sized by its content; `JustifyContent` and `AlignContent` placing tracks; auto rows stretching; percent tracks and hidden items; a scroll view's content size from its grid; items spanning named lines (a line may carry two names) and an area's edge lines; items in named areas, which make the grid; areas that are not rectangles or rows of different lengths rejected; dense packing filling holes, and matching a search from the top on random spans; subgrid rows whose labels size one column; nested subgrids; cards sharing rows, their padding pushing their parts in.
- **Virtual lists.** A list of 100,000 makes 25 rows; scrolling reuses rows and keeps those still in view; a click reaches the row under the pointer; rows taller than assumed keep the top row still; mixed heights stack; `ScrollToIndex` with each alignment, and gliding; a shorter list pulls the view back, and an empty one has no rows; new items rebind in place; rows are built with their item already set; closing the window frees every row, spare ones included. A horizontal list makes items for its width, reuses them sideways, measures their widths and scrolls to an index along x. Row state follows its item through reuse, a reorder and `Clear`, is read and written for items not shown, and is saved when the list closes.
- **Services.** Each on a thread of its own.
  - **Context.** The nearest provided value, and the default with none; a value reached from a `Show` branch, a `For` row and a binding that runs later.
  - **Error boundaries.** A build that throws shows the fallback and frees everything it made; a binding that throws later, then retry; a click handler that throws; a timer and a frame callback that throw; a failed load read through `Value`, while one read through `State` stays where it is; with no boundary the exception comes out; a fallback that throws goes to the boundary outside.
  - **Loading boundaries.** The fallback shows until every first load lands, the content built at once and its bindings running while it waits; refreshing keeps the content, and a resource with no source holds nothing up; a failed load lets the content show and throws to the error boundary around it; the nearest boundary waits, and a read in a fallback holds up the next one out; closing a waiting boundary frees its content.
  - **Transitions.** A hover colour moves in place and settles; leaving half way turns back in half the time; a binding moves, and a value given before the first draw does not; a value given on the frame one ends starts the next; leaving during the delay never moves; a style write equal to what shows is a new target while the others keep going; an unlisted property jumps and a listed one moves after its delay; opacity and a turn move their layers in place, the turn keeping its size and going the short way round; size, padding and gaps lay out each frame; a theme switch moves token colours; a node freed while moving stops.
  - **Focus rings.** A window draws no ring quads until Tab shows a ring; that Tab repaints, later ones restyle in place, a click repaints to drop them all, and a click that moves focus while none show stays in place; a Tab to a node that opts out shows no ring but holds the others' clear ring quads ready; `.FocusRing(false)`, a node's own focus-visible outline and a text field draw no default ring; the ring draws over the children, clipped by the parent and not by its own box; a shown ring takes a new theme, and a provided theme's colour; an outline on any box takes no room and restyles in place on hover.
  - **State styles.** A colour bound before a component state that starts off still draws (it was moved into the state styles' base and drawn by nothing until a state changed: a slider's track showed no colour); hover and press restyle and relayout; a hover restyle keeps its quad; a bound background is the base a hover style overrides; focus from the keyboard is visible and from a click is not, and `FocusWithin` holds for ancestors; a disabled node takes no events, loses focus and is skipped by Tab.
  - **Actions.** A binding dispatches to the nearest handler on the focus path, a binding's context must be on the path, `DispatchAction` from code; a nearer context's binding with no handler lets the next binding try; a sequence waits for its second key and lapses after a second; keystrokes parse and print. Context expressions with names, bound values, `!`, `&&`, `||` and `>`, the deepest match winning, one written the wrong way round never matching, and parse errors. A keymap file binding actions with arguments, taking keys away, reporting each mistake with its line and column, keeping what it bound when the next load is not JSON, and giving the code's bindings back when emptied; a watched file loading again when it changes.
  - **Drag and drop.** A drag starts only past the slop, marks the target that takes it as `DragOver` (not one whose filter refuses), drops its payload there and fires no click; Escape cancels and frees the preview; a system file drop reaches the node under it; closing the window frees everything. Something held over the window from another app lights the innermost node taking files or text, and an ancestor where nothing below takes it, never a disabled one, until it leaves; dropped, a file goes to the node whose filter accepts it and text to a text taker.
  - **Menus.** An item shows the keymap's binding for an equal action, one valid everywhere first, else the newest; a hand-set shortcut wins, and Windows shows it after a tab. An item is enabled while its action finds a handler from focus, and reads its enabled, checked and label functions as the menu opens; choosing one dispatches from focus, presses its keys, or runs its function. A bar lists submenus' items and leaves out what the platform lacks; keystrokes become AppKit key equivalents.
  - **Themes.** Tokens follow the OS mode and the chosen mode; a provided theme wins in its subtree; a hover style reading a token follows a switch; a new light theme rebinds at once; a state style reads the theme provided to its node, `Themes.Current` included, and follows it while hovered; a text field takes its colours from the app's or a provided theme and follows them, its focus border too, keeping colours it was given and a background the app set; token, colour and hidden bindings on a `VirtualList`.
- **Behaviour.** Popups made from the framework alone, with no headless package: a hint opening after its rest above its trigger, closing as the pointer leaves, and opening at once on keyboard focus and closing on Escape without its transition; a panel pressed open taking focus to its first stop, named by its title, giving focus back on Escape, closing on a click outside (as the button comes up) and on its close part, and a change it cancels never happening; a modal popup over the window keeping Tab inside it, hiding the rest from assistive technology, and closing on its backdrop with focus back on its trigger; Space pressing a node as it goes down only when it says so (this test and a grouped toggle's fail without the flag); a group made in a right-to-left layout swapping its arrows; text matched with case, accents, width, kana type, spaces and punctuation ignored, ligatures and ß read as their letters and symbols kept, ASCII as its table reads it, with nothing allocated. Combo boxes, autocompletes and filtered menus, driven by typing, the arrows, the pointer and Enter: the highlight moving past the options a query hides while focus stays in the field, which names it as its active descendant, the text a choice writes, several values with chips, the field in the popup, an autocomplete's completion, the query a closing menu empties while still showing it, and typing, arrows, the pointer and choosing allocating nothing but the text's one string per edit. Toasts, shown, read out and closing by themselves: their own timeouts and none; the time waiting while the pointer is on the stack, and while the app is in the background, then going on with what was left, a toast shown meanwhile starting afresh; the limit, older toasts inert until room is made; an update changing only what it sets and none reaching a closed toast; the same id updating a toast shown; a promise's loading, result and error; F6 into the stack, Tab through it and out, and Shift+Tab out of it; Escape closing the focused toast with focus moving on; the close button heard only once the stack opens, and an action not closing its toast; a high-priority toast interrupting, as an alert dialog heard in the stack only once focus is there; swipes that close, spring back, lock to an axis, resist the wrong way and change their mind; a press on a button in a toast, which is no swipe; a finger on the stack keeping it open; an anchored toast above its node, kept in the window and never swiped; and hovering, the time going on and a swipe allocating nothing. In the framework: where Tab would go, round the ends and past nodes Tab skips; the window becoming active and not, heard once each way; and a bound hidden flag taking a node out of the accessibility tree and back.
- **Accessibility and the testing package.** Each on a thread of its own, through `TestWindow`.
  - **The platform adapter**, through AccessKit's own library with no OS in the loop: the whole tree on connecting (roles, names, actions, a checkbox's toggled state, a heading's level, a placeholder, and the window's scale as its transform); then only the node a keystroke changed, a toggled state turning off, and nothing at all for a focus move or an unchanged frame. Requests click, focus, set a value and increment; a stale node's id and a disabled button are refused, and a disabled node offers no actions. An announcement arrives as a live node under the window, polite or assertive. These skip where the library isn't shipped.
  - **The tree.** Roles and names from node kinds, with plain boxes left out and their children kept; a heading, a placeholder, a button named by its text or its label, a checkbox; hidden decoration; the focused node; a labelled list item whose text is not repeated, one keeping its button as a child, a cell and a heading named by their text; `Run` returning a value.
  - **Actions.** Click, focus and set a value as a screen reader asks, the value an undo step like any edit; a slider's increment through its handler; a disabled node refusing.
  - **Live regions and diffs.** A live status announced when its text changes, and only the nodes that changed listed as changed.
  - **The kept tree.** After each kind of change, the tree brought up to date matches one made by walking every node, with the same nodes, the same records and the same last change: text, a name going blank and coming back, a bound label, `Show` and hidden toggles, disabling a box with a button inside, a checked state, a list reordered, shortened and grown, wheel scrolling, typing and an input method's composition, Tab, and a click handler, label, role, hidden flag or description added after mount. The same holds through each of the table's operations. Positions follow what moved: a box growing and the boxes after it, a row's sibling, an absolute box, a grid's auto column, a scroll offset set, the wheel, a virtual list scrolled far and cut short, an offset held at the end, and a box scrolled while it was built before it joined; a repaint that moves nothing sums no position, and a box in a row growing sums under half of what the first box does.
  - **Queries.** An error that lists what is there when nothing or more than one node matches; substring matches.
  - **The services page** read as headed lists of cards and buttons; a card dragged by role into the next column; shortcuts, a theme switch, an error boundary broken and retried, and Tab, all driven as a user would.
  - **Time.** `Advance` runs animations and timers frame by frame.
  - **The inspector.** It picks plain boxes and text, walks the tree by arrow keys, takes the click that picks so the app never sees it, gives input back once a node is kept, and leaves the scene and the accessibility tree as they were once closed.
  - **A virtual list's rows** given other items during a frame paint with their state styles in that frame.
  - **DevTools**, driven as a person would, in a second test window: the tree following the app as it changes, rows opened and walked by arrow keys, a node picked in the app by click and by shortcut, and a row's hover outlining its node. Style edits typed, stepped with ↑ and Shift+↑ and written to the live node, a colour and CSS-style padding among them, a value that doesn't parse refused with a reason, Revert putting all back, and Copy as code giving the edited properties, or with none edited, every one not at its default. Values stepping and writing out as builder calls. The graph keeping sites and run counts only while recording and names always; a node's bindings found with what they read and who reads that; the graph view's boxes and paths for a text bound to a memo of a signal, a re-run flashing and going out; closing DevTools stopping the recording, and closing the app closing DevTools.
  - **Hot reload.** The assembly names its handler where the runtime looks for it; a rebuild runs the root function again on the window's thread, keeps the app's signals and frees the old tree to the node; key bindings made in a component go with it. Checked by hand too: under `dotnet watch`, an edit to the services page's root function ran in the open window.
- **The Mac skin.** Each control found by its role and name and driven as a person would: push buttons at their four heights, Return pressing the default one wherever focus is and Space the focused one, Escape the cancel one, a disabled one refusing; check boxes by their box, their title and Space, mixed and disabled; radio groups and segmented controls by click and the arrows; switches; text, search and number fields, the search field emptied by Escape and its clear button, the number field kept in its range; sliders by the arrows, their knob inside the track; a progress bar's value and its sweep while it has none; tab views, disclosures, lists whose selected rows, all of them, are in the accent only while the list has focus in the active window, and tables sorted by their headers and rows named by their first cell; a popover opened by its trigger and by its signal; an alert answered by Return and Escape, staying open on Escape when it has no cancel button. A pop-up button keeping its width, listing its items with a check by the chosen one, and closing as one is chosen; a pull-down whose items act, with a separator, a check box that stays checked and a submenu opened by resting on it; a shortcut drawn in Mac glyphs; a context menu opened by a right press; a combo box opened by its button, listing every suggestion whatever its text, and filled by one; themes for every accent with AppKit's shades, a green list row in light and dark, and the OS's accent read and its change heard. Pressing, stepping, moving through a list and the frames of a sweep and a spinner allocate nothing.
- **Text fields.** Typing into a bound field and setting its signal; span reports from an unbound one; grapheme-wise caret moves and deletion; word and line keys with and without Shift; select all, copy, cut and paste through a clipboard; keys a field leaves to its handlers and ancestors; placing the caret, double and triple clicks, Shift-click and dragging past the field's edge; a long line scrolling with the caret; removing a focused field; and freeing every field's records with its window.
- **Boxing watchlist.** Boxing a struct allocates, and the allocation gate sees only the paths it drives. This test reads the IL of every method in `Iodine.CSUI.Core` and `Iodine.CSUI` and lists each `box` instruction, leaving out those the JIT removes (a box followed by a null test, or by `isinst` and a null test or `unbox.any`). It fails if the list differs from `tests/Iodine.CSUI.Tests/BoxingAllowlist.txt` in either direction: a new box must be removed or listed with the reason it is fine, and one that went away must be struck off. Today the list has three reasons: `IUnion.Value` (boxing is its contract), a box of a type constrained to `class` (a no-op: binding targets, and actions as they are stored and dispatched), and the non-generic enumerator of `Node.ChildNodes`, a helper for tools and tests.
- **Equatable structs.** `EqualityComparer<T>.Default` on a struct without `IEquatable<T>` boxes both sides of every comparison, and every `Signal<T>` compares what it is set to. Every public struct in the framework must implement it; `Style`, `LayoutBox`, the scene primitives and the frame statistics became record structs to do so. The batch scope handle and the `TextBuilder` became `ref struct`s, which also stops them escaping the scope they belong to.

## Benchmark

**Workload.** The table from js-framework-benchmark: rows with an id and a random three-word label, select on click, and a remove button. Three further UI scenarios run on that table: a header counter, hover and scroll. Finally, a 100×100 grid of coloured cells.

**Three implementations** of the same app:
- **gpui**: idiomatic GPUI. One `TableView` entity holds the rows as plain data and renders them in a loop.
- **gpui-cached**: each row is an entity embedded with `.Cached(...)`. Selecting or updating notifies only the affected rows. The counter is its own cached view.
- **signals**.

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
>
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

**Managed memory a window keeps**: the bytes a full, compacting collection finds live with the table mounted, less those just before. Each window is built on a thread of its own, so the signals model's per-thread arrays are counted ([Retained memory, measured again](#retained-memory-measured-again) explains why that matters). The same reading is taken again after the window closes and, for signals, after `UI.TrimExcess()`:

| retained managed heap | gpui | gpui-cached | signals |
|---|---:|---:|---:|
| 1,000 rows | 5.2 MB | 6.1 MB | 3.5 MB |
| 1,000 rows, after closing | 0.1 MB | 0.0 MB | 2.8 MB |
| 1,000 rows, after closing and `UI.TrimExcess` | — | — | 0.2 MB |
| 10,000 rows | 58.5 MB | 53.3 MB | 32.4 MB |
| 10,000 rows, after closing | 0.5 MB | 0.0 MB | 28.1 MB |
| 10,000 rows, after closing and `UI.TrimExcess` | — | — | 1.2 MB |

Shaped glyphs grew from 8 to 16 bytes, to hold a glyph's character, offsets, font and bidi level. That added about 4 MB to the signals table at 10,000 rows, and 3–4 MB to GPUI's shaped lines. In later runs GPUI's 10,000-row table kept another 9 MB, most of it from `Style`, of which GPUI keeps one per element: it grew from 276 to 464 bytes in phases 5–7. Back down to 372 bytes, it gives back 5.7–5.8 MB, which is 92 bytes for each of the table's 70,000 elements.

GPUI's grid frames allocate about 12 MB partly because GPUI keeps two scenes and alternates between them. The timed frame is the first one drawn into its second scene, so it includes that scene's one-time growth. Scene buffers grow to a power of two (see [the scene section](#scene-from-repainting-to-restyling)), which adds about 0.7 MB for the 10,000-quad grid. Later frames allocate less.

[`bench-results/results.md`](bench-results/results.md) has the full breakdown: update, render, layout and paint, GPU time, total, and CPU p90. The GPU column is not used for ranking. Every model submits the same frame, and the measured GPU time comes out at one of two levels per frame regardless of model: about 1.3–1.6 ms or 2.6–3.2 ms, varying from run to run. That split comes from the GPU's clock and power state, not from the models.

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
   - [Scene: from repainting to restyling](#scene-from-repainting-to-restyling) has the details.
5. **The real cost of the per-frame tree is allocation.** Uncached GPUI allocates 3.8 MB per table frame and about 12 MB per grid frame.
   - No GC ran during these single-frame measurements.
   - At 120 fps, though, that is about 0.5–1.4 GB/s of gen-0 churn.
   - Signals allocates nothing for changes that only restyle or repaint, nor for text changes: the counter's text is written straight into its node.
6. **Signals keeps a little over half of GPUI's memory while a window is open, and more after it closes.** For 10,000 rows it keeps 32.4 MB, about 3.2 KB per row, against 53–59 MB for GPUI; for 1,000 rows 3.5 MB against 5.2–6.1 MB.
   - Signals' rows allocate no objects, but every node is a set of fixed-size records: 132 bytes across the layout tree, the UI record, ink and click arrays, seven nodes a row. Each row also holds five 72-byte graph records, two links and three text runs.
   - The arrays grow by half, so up to a third of each can be empty. The table's 70,000 nodes sit in 102,272 slots.
   - GPUI uses the same 92-byte layout records, builds them every frame, and gives each node a private 372-byte style.
   - GPUI's arrays belong to the window, so closing it gives them back. Signals' belong to the thread and stay for the next window: 28.1 MB after closing the 10,000-row table, 1.2 MB after `UI.TrimExcess()`. [Per-row memory](#per-row-memory-smaller-records-less-headroom-explicit-trim) has the details.
   - Earlier versions of this README reported signals keeping a tenth of GPUI's memory. That measurement left out the per-thread arrays; [Retained memory, measured again](#retained-memory-measured-again) has the details.

## Signals core: from objects to handles

The signals graph started as one GC object per effect, memo and owner, each with its own growable arrays of sources and observers. It now lives in per-thread arrays: one record per graph node, one per dependency link, and typed value stores, all addressed by index-and-generation handles (see [Prototype B](#prototype-b-signals)). The app code and the machine are the same; each column is one full benchmark run. Paint and layout vary by about 15% between separate runs, so the table compares the update phase and allocation, which the graph controls.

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
- **The zero-allocation gate caught a measurement problem.** Restyle frames are fast enough that its warm-up ended before the JIT had finished optimizing. [Tests](#tests) has the details.

## Text and lists: from objects to arenas

After restyling, what signals still allocated came from text and lists:
- Each text node held a string and a shaped-line object with two arrays. A changed label cost about 280 bytes beyond the app's new string, and building 1,000 rows made 3,000 of these objects.
- A formatted text such as the counter made a new string on every change.
- Each `For` list kept a second copy of its diff buffers, grown on its first reorder. A new window's first swap allocated 67 KB.

Text now lives in a per-thread arena and is written by a builder, and lists share one set of diff buffers per thread ([Prototype B](#prototype-b-signals) describes both). Before is the step-4 run behind the scene section; after is the run behind the [benchmark tables](#benchmark).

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

Of the 42.2 MB a 10,000-row table kept, 36.8 MB was the signals thread's arrays. Three things made them that large: records bigger than they needed to be, arrays up to half empty after doubling, and capacity that was never given back. Before is the run behind the previous section; after is the run behind the [benchmark tables](#benchmark).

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
- **Breaking the code on purpose** checked the new tests. Removing the generation floor from the layout tree or from the graph lets a handle to a trimmed slot come back to life when the slot is made again, and a trim test fails. A click fired on release alone, a repaint that keeps the previous hitboxes, and a handler added on screen without a repaint each fail a test.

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
  - **Font files.** Fonts come from the system: there is no public way yet to add a font file by path. The tests add one through an internal call.
  - **Fonts.** Font tracking tables (`trak`) are not applied.
  - **Windows and Linux** font lookup and fallback are written but untried.
  - **Faces drawn by the platform** (PingFang UI on macOS 26) are grey coverage only, and bold through CoreText's bold trait rather than the exact weight asked for. Elsewhere such a face is passed over.
  - **Wrapping.** A long word in right-to-left text overflows rather than splitting.
  - **Line height** comes from the primary font, so a line of taller fallback glyphs is not made taller.
  - **Selection.** A selection across a direction change highlights one span per line, from its leftmost to its rightmost edge.
  - **LCD antialiasing** takes three draws where one would do with dual-source blending, which the bundled wgpu lacks. It is off on Linux unless `IODINE_SUBPIXEL` turns it on, and it has been checked on Windows only through its tests, not by eye yet.
- **Text input:**
  - **Rich text** has character formats only: no paragraph formats (alignment, lists, indents), links or images. Copy and paste with other apps is plain text. A format change inside a right-to-left word allows a line break there. `RichTextArea` takes no bound signal: read formats from `Formatting.Runs`. Page Up and Page Down move by rows of the area's own text size, whatever sizes the lines hold.
  - **Input methods.** A real input method has not been tried by hand, only through composition events. The caret's affinity is not kept through the input method's own cursor moves.
  - **Selection.** A selection across a direction change in a text area highlights one span per line, as in selectable text.
  - **Caret moves** repaint the visible lines (about 110 µs at 30 lines) where moving the caret's quad would do.
  - **Undo.** Undo is per editor, with no window-wide history.
- **Services:**
  - **State styles** set style properties only: not opacity or transforms, which are node effects. Their functions are not bindings (see above): a signal one reads does not restyle the node, though a theme switch, the app's or a provided one, works them out again.
  - **Keymaps** are one per window, set by the app. A keymap file can only name actions registered in code.
  - **Drag and drop.** A drag held over the window from another app lights a node that takes files or text whatever its filter says, since the OS says what it holds only as it drops. Dragging out works on macOS and Windows, not on Linux, and has been tried on macOS only by its parts (see the decisions above); the dragged image is the system's icon, not the app's preview.
- **Timing:**
  - **Frame time.** Animations read the time `Draw` starts, not the display's predicted present time, so motion can show up to a frame of jitter when frames are uneven.
  - **Transitions** move between matrices, so a full turn is the same as none: spin with an `Animated<float>` or a frame callback. Sizes move only between two lengths of one kind. State styles cannot set opacity or transforms, so those move only when a binding or setter changes them.
  - **Loading boundaries** wait only for `Resource`s: a task awaited in a handler holds none up.
  - **Frame callbacks** are per thread, not per window: one keeps every window on that thread drawing.
- **Drawing:**
  - **Transforms.** The first change after a node is drawn repaints once, to give it a live layer. Nothing inside a live layer is culled, so a large subtree that turns draws all of it every frame, in view or not.
  - **Paths** are rasterized on the CPU into the shared atlas. One covering more than half the atlas (about 1,450 px square at 2048²) is not drawn, and a large path under a turn or scale can show faint seams between its pieces. A path whose size changes every frame rasterizes every frame and fills the atlas, which is then emptied.
  - **SVG** is a subset: no patterns, markers, images, `use`, `textPath`, filters or CSS selectors, and no clip or mask inside a clip path or mask. A group's opacity, clip or mask applies to each shape in it rather than to the group composited as one; they differ only where its shapes overlap. Text takes the first of a list of positions, not one per character, and lays out left to right (right-to-left runs are ordered within themselves). A colour glyph (an emoji) draws only the outline its font has, often none.
  - **Images.** Colour profiles made of lookup tables are not read, and their pixels are taken as sRGB. Wide-gamut colour is clipped to sRGB, the space everything is drawn in. An animated GIF decodes all its frames when it is loaded, so a long, large one takes their memory (width × height × 4 bytes a frame). Animated PNG and WebP are not read.
  - **Scrollbars** under a transformed node draw but cannot be dragged.
  - **Overlays** report their layout position from `WindowPosition`, not where snapping moved them.
- **Layout:**
  - **Grid** is a subset: no `grid-auto-columns` (columns past the list are auto), no column-major flow, and no negative line numbers, `span name` or `name n`. Auto tracks share spare space equally rather than by how far each is from its limit, and `JustifyContent: Stretch` does not stretch auto columns. A subgrid uses its parent's gaps and does not see its parent's line names; a subgrid that shares rows but has its own fill columns sizes them as if one fits; a subgrid nested in a subgrid's own (unshared) axis is sized approximately.
  - **Flex.** An item's automatic minimum is its content's narrowest size only in the simple cases; `min-content` of nested flex rows is approximated by laying them out with no room.
  - **Virtual lists.** Rows are reused, so state a row keeps of its own (a text field's text, a hover) travels to the next item it shows: keep it in the items or a `RowState`. Tab reaches only rows that exist. A list of a new length forgets measured heights. The list needs a bounded height (or width, sideways), and its gap is ignored. `RowState` keeps a value for every item set away from the initial one until it is reset, including items no longer in the list.
- **Accessibility:**
  - **Tried with AppKit, not with a voice.** The macOS adapter is checked through AppKit's accessibility API in process (`--access-check`), but VoiceOver itself hasn't been run against it by hand.
  - **Windows and Linux.** The UI Automation and AT-SPI adapters are written but untried. Linux's `libaccesskit.so` isn't shipped: the release's is a 23.6 MB debug build that needs stripping on Linux first, and without it a window runs with no adapter.
  - **A value read only by accessibility.** A value an accessibility function reads that changes without anything being drawn (a checked state whose box looks the same) is sent with the next frame that draws.
  - **A scroll container reads as a plain group** until it is first scrolled: the store marks a node as one only when it keeps a scroll offset for it.
  - **Text** is named per node, not exposed as text runs a screen reader can move a caret through character by character.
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
  - **Not every control yet.** There is no secure text field, as the framework has none, nor a menu bar drawn in the window, which a Mac app gets from the OS (`NativeMenuBar`).
  - **Glass and materials.** Menus are drawn flat in AppKit's fallback colours, without the glass macOS 27 draws them with, and the sidebar's translucent materials aren't drawn. Menus open and close at once, without AppKit's fade.
  - **The accent** is read on macOS only; elsewhere it is AppKit's blue unless the app picks one.
  - **A menu's highlight** wasn't compared with AppKit's, which couldn't be photographed (see the decisions).
  - **Shortcuts** show in a menu but aren't told to assistive technology.
  - **Compared by eye.** The skin was matched against AppKit's renders side by side, at the same scale, in both modes; no test compares their pixels.
- **Native shell:**
  - **Windows and Linux are untried.** The Windows menu bar, dialogs, tray, notifications and drag out are written but haven't run; nor has anything on Linux, where tray icons need a StatusNotifier host and dialogs a portal or zenity.
  - **Linux has no menu bar,** which waits for an in-window one among the components.
  - **Notifications on macOS** need an app bundle, so they don't show under `dotnet run`. Pressing a notification's action has been checked through SDL's event layout, not yet by hand.
  - **Menus** are per window and built whole when set: a changed list of items means setting the bar again. Only a single keystroke can be a macOS key equivalent; a sequence shows no shortcut there.
- **Hot reload:** a rebuild starts the root function's own state again, so what an app wants kept goes outside it. An edit to code that ran only before the window was built (the app's startup, a model's constructor) takes effect at the next start, not at the rebuild. Edits the runtime can't apply in place (a new field on an existing class, a changed signature) need a restart, as for any .NET app.
- **Platform:** every window runs on one thread (on macOS, the main thread, which opening a window elsewhere now says). Only macOS has run: the Windows (HWND) and Linux (X11, Wayland) surface paths are written but untried. A CI workflow builds and tests on all three, with GPU tests off on Windows runners (see [Continuous integration](#tools-accessibility-testing-the-inspector-and-idle-memory)). Live resize, a real input method and trackpad scrolling haven't been tried by hand. Per SDL's source, trackpad deltas arrive at the scale GLFW used, so scrolling should feel unchanged. Keys are named by position (`Key.Z` is the key there on a US layout), as before, so shortcuts on other layouts follow position, not label.
- **Memory:** the signals store's arrays shrink when the app calls `UI.TrimExcess()` or the thread has been idle for a while, and only down to the highest live slot. A small window still open after a large one closes can hold more than it needs: graph records and text runs are reused last-freed-first, so its records sit in high slots. In the idle-trim test, a small window kept 4.1 MB of a 27.5 MB thread.
- **Testing:** benchmarked only on macOS/Metal. Unit tests cover the signals model; the GPUI model is checked end to end by `verify`.
