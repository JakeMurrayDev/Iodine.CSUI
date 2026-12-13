# Contributing

## Setup

- **SDKs:** .NET 10 and .NET 11, as CI installs. Every library builds for both, and the tests run on both.
- **A Mac** for anything that opens a window or needs the GPU: the samples, pixel verification and the native shell checks. CI builds and tests on macOS, Linux and Windows.
- **The validation library** is a submodule. Clone with it:

```bash
git clone --recurse-submodules https://github.com/JakeMurrayDev/Iodine.CSUI.git
```

In a clone made without it, run `git submodule update --init`.

## Commands

| Task | Command |
|---|---|
| Build | `dotnet build Iodine.CSUI.slnx -c Release` |
| Test (Release: the allocation gate needs it) | `dotnet test tests/Iodine.CSUI.Tests -c Release` |
| Policy checks (comments, suppressions, docs, boundaries, packages, README examples) | `dotnet test tests/Iodine.CSUI.Policy.Tests -c Release` |
| Record public API added or removed in a project's `PublicAPI.Unshipped.txt` | `bash eng/update-public-api.sh src/Iodine.CSUI` (the project's folder) |
| Native AOT check (exactly six Silk.NET warnings) | `dotnet publish samples/Iodine.CSUI.Demo -c Release -r osx-arm64 -p:PublishAot=true -o out/demo` |
| Pack every library, with every OS's native libraries, and the `dotnet new` template into a folder | `bash eng/pack.sh out/feed` (`--this-os` packs this machine's natives alone, for a quick local check) |
| An app made from the packages alone: Native AOT for a RID, run | `bash eng/consumer/run.sh out/feed osx-arm64` |
| Apps made from the template package: built, tested, published with Native AOT | `bash eng/template/run.sh out/feed osx-arm64` (a third argument replaces nuget.org as the source of everything else) |
| Pixel check across the models | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- verify` |
| Every playground page, by pointer and Tab (exits 1 on any error; `--check-fails` must) | `dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --check` |
| Benchmarks | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- run` (and `text`, `layout`, `services`, `tools`, `components`, …) |
| The guide | `python3 -I site/build.py`, into `site/public` |

[docs/running.md](docs/running.md) has every sample flag and benchmark mode.

## Rules

The build and the policy tests enforce the conventions of the Iodine projects ([FAMILY.md](https://github.com/JakeMurrayDev/Iodine/blob/main/FAMILY.md)):

- **Warnings are errors**, and suppressions are allowed only where [eng/policy](eng/policy) lists them with a reason.
- **No comments** in C# under `src`, `tests` and `bench`. Every public member has XML documentation in the family's wording.
- **Exception messages** start with `Iodine: `.
- **Public API changes** are recorded in `PublicAPI.Unshipped.txt` against the baseline in `PublicAPI.Shipped.txt`, removals with `*REMOVED*`; the build fails on one that isn't. No public signature names a Silk.NET type, no public field holds an array, and the engine (the scene, the layout tree, the atlases, the shaper and the renderer) stays internal: the framework, the tests, the testing package and the benchmarks reach it through `InternalsVisibleTo`.
- **Tests** use xUnit and AwesomeAssertions, and packages are pinned centrally.
- **Steady interaction frames allocate nothing.** The allocation gate measures it in Release, and the components and skins benchmarks check it under Native AOT with `--alloc-check`.
- **A defect gets a guard.** Whatever went wrong gets a test, an analyzer rule or a banned API that would have caught it.
- **README examples are compiled code.** Each C# block in the README quotes a `#region` in `site/snippets` or [ReadmeTests.cs](tests/Iodine.CSUI.Tests/ReadmeTests.cs) exactly, named by the `<!-- region: … -->` line above it.

## Repository layout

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
| `samples/Iodine.CSUI.Tracker` | The reference app: an issue tracker over 100,000 issues kept in a local journal, with drafts, a board, a second window and a form that checks titles against the store |
| `.github/workflows` | CI: build, tests and Native AOT on macOS, Linux and Windows; the policy tests and the guide on Linux; windows closing and quitting, in real windows, on macOS |
| `external/Iodine.Validation` | Iodine.Validation, a git submodule on its `master` branch, which the adapter builds against until it is on NuGet |
| `eng` | `update-public-api.sh`, `pack.sh`, the consumer app CI builds from the packages (`consumer`), the check that makes apps from the template (`template`), and the allow-list of suppressions with their reasons |
| `templates/Iodine.CSUI.Templates` | The `dotnet new` template package: `iodine-app`, a window with the counter and a test project. Its content is built outside the repository by `eng/template/run.sh`, so the repository's build files and policies skip it; a policy test keeps its versions and its counter the same as the libraries' and the guide's |
| `tests/Iodine.CSUI.Policy.Tests` | The repository's rules as tests: no comments, no suppressions, the documentation wording, project boundaries, packages, and exception messages |
| `tests/Iodine.CSUI.Tests` | Unicode conformance, typography, reactive-core, node store, text, retained-scene, trim, focus, text-field, rich text, colour font, sub-pixel text, drawing, layout, virtual-list, services, accessibility, testing-package and headless-primitive tests, the zero-allocation gate, leak checks, and the boxing watchlist |
| `bench/Iodine.CSUI.Gpui` | Frozen: the GPUI port (`App`, `Entity<T>`, `Context<T>`, the `Window` frame pipeline, elements, view caching), kept as the benchmark baseline |
| `bench/Iodine.CSUI.Bench` | Benchmark, pixel verification and screenshots |

**Packages and namespaces.** An app references `Iodine.CSUI`, which brings `Iodine.CSUI.Core`, and writes `using Iodine.CSUI;` and `using static Iodine.CSUI.UI;`. Tests add `Iodine.CSUI.Testing`. The names follow the pattern of the other Iodine projects: this framework's own packages are `Iodine.CSUI.*`, and another Iodine product adapted to it is `Iodine.<Product>.CSUI`. The headless primitives are `Iodine.Headless.CSUI` ([Headless primitives](docs/design/components.md#headless-primitives-iodineheadlesscsui)), beside `Iodine.Headless.Blazor`; the validation adapter is `Iodine.Validation.CSUI`; and each platform's look is a library of its own, `Iodine.CSUI.Skins.Mac` first ([Skins](docs/design/skins.md#skins-iodinecsuiskinsmac)).

> **Decisions for the names**
> - *Kept: one namespace, `Iodine.CSUI`, for the core and the framework.* No type names clash between the two assemblies, and an app needs one `using`.
> - *Changed: nothing stays in the bare `Iodine` namespace.* C# looks in a namespace's parents before a file's `using`s, so types in `Iodine` would come before the imports of any code under `Iodine.*`, another Iodine project's included. The rename showed it within this repository: under `Iodine.CSUI`, the samples' constants class `Theme` lost to the framework's `Theme`, and GPUI's `Context<T>` to the framework's context type. The samples' class became `AppTheme`, and the GPUI sample imports GPUI inside its namespace, where imports come first.
