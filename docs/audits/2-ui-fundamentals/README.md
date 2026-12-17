# Audit 2: UI fundamentals, styling and design systems

**Summary** · [Authoring](authoring.md) · [Capabilities](capabilities.md) · [Measurements](measurements.md) · [Hosts](hosts.md) · [Visual suite](visual-suite.md) · [Probes](../../../eng/audit-2/README.md)

*Can a developer or coding agent build a distinctive, responsive, accessible application and its own design system entirely through public, strongly typed C# APIs, while preserving CSUI's performance?*

**Nearly.** A small design system with two clearly different treatments, a resizable workspace, a shared-selection collection, a form and an invented control took 545 lines of plain C#, with no internals and no DSL. Steady interaction stays at 0 bytes a frame. But **features that work alone fail together**, and several failures are silent: a virtual list ignores the theme around it, focus can rest on a freed node, a slider inside a scaled parent gives the wrong value, and default text in a light window can't be read. Fix those before adding controls.

The styling *model* needs little: one rule for what wins, and one typed place for an app's tokens. It doesn't need a parser, selectors or a new DSL. The allocation work needs no profiles.

| Audited | |
|---|---|
| Revision | `e071c07e765590d3957bfa775c32c61673953a0c`, level with `origin/main` on 2026-12-15 |
| Local changes | None to product code, public API, versions, gates or policies. This audit adds `docs/audits`, `eng/audit-2` and four pictures |
| Baseline | Build: 0 warnings. Tests: 1,438 pass on .NET 10. On .NET 11, 1,437 pass and one failed once, then passed in three reruns (`ShellTests`, notification layout) |
| CI at that revision | Windows, Linux and macOS tests pass. The macOS AOT job was cancelled: GitHub found no Mac runner for it. Nightly is red: [issue 27](https://github.com/JakeMurrayDev/Iodine.CSUI/issues/27) |
| Probes | 92: 46 claims hold, 46 fail, the same on .NET 10 and 11. Since items 1 to 18, the silent mistakes and the missing styling were built: 83 hold, 10 fail, with `type.details` split in two |

## Roadmap

Effort: **S** one file and its test; **M** several files in one subsystem; **L** crosses subsystems or changes a public concept. Every item is done when its probes change to `holds`, its guard is in the test suite, and no other probe changes.

### P0: correctness, or costly to reverse

| # | What a user sees | Smallest fix | Alternatives now | Owner, effort | Runtime cost | Proof → done |
|---|---|---|---|---|---|---|
| 1 | Virtual rows and drag previews ignore the theme, contexts and error boundary around them | **Built:** they are made as the owner of the list or the source | None needed | nodes, S | none: one owner either way | [defect 1](authoring.md#1-nodes-built-during-a-frame-lose-their-place-in-the-tree) |
| 2 | Focus rests on a freed node after a container swap; Debug throws | **Built:** focus settles again after layout | None needed | windows, S | one check a frame that lays out | [defect 2](authoring.md#2-focus-can-rest-on-a-freed-node) |
| 3 | Unstyled text and fields are 1.2:1 in light mode | **Built:** default text and the window's background follow the theme | None needed | text, S–M | one binding a window and a provided theme | [defect 3](authoring.md#3-default-text-is-unreadable-in-a-light-window) |
| 4 | Sliders, popups and custom pads go wrong under a scale or turn | **Built:** a local position on pointer events, `ToLocal` and `ToWindow`; every control uses them | None needed | input, M | a walk to the root for each handler that runs | [defect 4](authoring.md#4-pointer-positions-ignore-transforms) |
| 5 | Adding a hover style changes which background wins | **Built:** [the last declaration replaces the earlier one](#decided-the-last-declaration-wins) | None needed | styling, S | [measured](../../archive/ab-runs.md#framework) | [defect 5](authoring.md#5-who-wins-depends-on-an-unrelated-hover-style) |
| 6 | A screen reader keeps an old value after a composing field is set | **Built:** the value is marked changed | None needed | text, S | none | [defect 6](authoring.md#6-accessibility-keeps-an-old-value-after-a-composing-field-is-set-issue-27) |

**Looked into since:** the `ShellTests` notification test that failed once on .NET 11. The test raised a static event that a window in another test was listening to. It now tests the reading of the event alone.

### P1: the smallest additions that unlock the most

| # | Problem | Recommendation | Alternative, and why not | Owner, effort | Done when |
|---|---|---|---|---|---|
| 7 | Every design system writes the same token bridge | **Built:** one typed slot, `theme.With(tokens)` and `theme.Get<Tokens>()`. Like [Flutter's `ThemeExtension`](https://api.flutter.dev/flutter/material/ThemeExtension-class.html) without the interpolation | Unseal `Theme`: ties tokens to its 17 colours. A context: state styles can't read one today | styling, S | Harbor deletes its table; `tokens.typed` |
| 8 | 100 avatars over ten files decode 100 times; opening a file blocks the UI | **Built:** one load a file, by path, time and length, opened on the pool | Each app writes 73 lines, and `Avatar` can't use them | images, M | At most 10 decodes and 1 MB; `image.load.open` |
| 9 | A 4K photo stalls the UI thread for 32 ms | **Built:** smaller levels are made as an image is decoded, so it holds the UI thread for 5.5 ms, the upload | GPU levels: a new pass. Integer averages: still 8 ms | images, S–M | A 4K first frame under 8.3 ms on the same machine |
| 10 | `Avatar` takes only a path, and recycled ones misname people | **Built:** it takes an image or a loader, and its alternative text is a function | `alt: null` and rely on the row | headless, S | `people.image.source`, `people.alt.recycled` |
| 11 | A big card grid builds everything; arrows know one axis | **Built:** a `VirtualList` with grid columns makes only the cards in view, and the arrows go where they point | None needed | collections, M–L | `people.grid.virtual`, at 306 nodes for 5,000 cards (the aim was 300: six lines show and one is spare, at seven nodes a card); `people.keys.grid` |
| 12 | The app can't know about reduced motion, contrast, transparency or text size | **Built:** four signals in `Preferences`, read from the OS. The framework's own motion obeys the first | App-made settings, which the person has already set elsewhere | platform, M | `motion.reduced`, on macOS first, then Windows and Linux |
| 13 | Right-to-left rows don't mirror. **Built since** | Rows mirror ([decided](#decided-rows-mirror-right-to-left)), with `start` and `end` edges | Build children in reverse: breaks Tab and reading order | layout, M | `layout.rtl.*` |
| 14 | Two controls fight over one drag; no long press | **Built:** `OnPan` takes a drag after 4 px, `OnLongPress` a press held, and everything else the press went through is told it ended | Ad hoc flags between controls that don't know each other | input, M | `pad.touch-scroll`, `gesture.long-press` |
| 15 | `GridCols(int)` allocates; a dragged track leaks | **Built:** looked up by the tracks themselves, and a list only nodes use goes when the last one stops | Bind `W`; works, if you know | layout, M | [The first two budgets](measurements.md#proposed-enforcement) |
| 16 | A label can't share a baseline with larger text | **Built:** `ItemsBaseline()` and `SelfBaseline()` in flex rows | Margins by hand, for each font | layout, S–M | `layout.baseline` |
| 17 | Content jumps when items arrive above | **Built** for `VirtualList`: what shows stays, in the rows that showed it, and a glide goes on. A plain scrolled list still jumps | The app adjusts the offset, a frame late | scrolling, M | `scroll.anchor.virtual` |
| 18 | Fields are 240 or 320 px whatever their column | **Built:** they fill their column or cell, and are 240 or 320 px where nothing gives a width | `WFull()` on each | text, S, changes looks | `layout.field.width` |

### P2 to P4

| | What | Why here |
|---|---|---|
| **P2** | **Built:** picture comparison and a contrast rule in `Iodine.CSUI.Testing`. The text dump was there already, as `Snapshot()`. So is the [Bridge example](visual-suite.md#what-bridge-found), which found seven more defects, the [Charter example](visual-suite.md#what-charter-found), which found seven, the [Channel 16 example](visual-suite.md#what-channel-16-found), which found five, the [Tide board example](visual-suite.md#what-tide-board-found), which found two, the [Chandlery example](visual-suite.md#what-chandlery-found), which found five, the [Galley example](visual-suite.md#what-galley-found), which found three, and the [Logbook example](visual-suite.md#what-logbook-found), which found five. That is all seven | It would have caught three of the six P0s: 1, 2 and 3 |
| **P2** | **Built:** a layout rule that never settles is reported, and fails a `TestWindow` test. A signal or context read in a state style now works, so it needs no message | Three silent mistakes |
| **P2** | **Built:** [the guide](../../../site/content/nodes.html) says which style wins, `When(NodeStates.None, …)` included | Already true, only unwritten |
| **P2** | **Built:** letter spacing, underline and mixed runs in static text; side colours; several and inset shadows; a form's error summary and field groups; OpenType features | Each is common and has a workaround |
| **P2** | **Built:** `TestWindow.CheckAllocations`, `TestWindow.Resize` in place of a resizable host, and cursor and caret reports on `HeadlessHost` | Small, additive |
| **P3** | Masks, blend modes, levels built on the GPU, narrower restyling on a theme change | Narrow demand, or no measured cost |
| **P4** | Analyzer for allocations, execution profiles, host ports, GPU texture sharing, wide gamut | Nothing measured calls for them |

## Six questions, answered

**1. What is ready, and where does a consumer still fight?** Ready: signals and bindings, recipes, scoped themes, state styles, transitions with interruption, container adaptation by restyling, focus, popups, forms, selection, virtual lists, shaped text, and 0 B steady frames. A consumer fights when features meet ([the pairs](capabilities.md#features-that-work-alone-and-fail-together)), with large or repeated images, under touch, and on what wins.

**2. What to adopt, what C# already has, what to leave out?**

| Adopt | Already natural in C# | Leave out |
|---|---|---|
| Baselines, start and end edges, scroll anchoring, user preferences (CSS) | Variants: arguments. Group and peer styles: a shared signal. Utility classes: methods. Design tokens: a record. Slots and `asChild`: parts are your own nodes | A CSS parser, selectors, specificity, layers, `!important` |
| Press cancelled by a scroll, grid keyboards (React Aria) | Parts and states without data attributes (Base UI, Radix, Ark) | A markup language or required DSL |
| Local pointer position, typed theme extension (Flutter) | Container queries: a memo over `BoundsIn` | `em`, `rem` and viewport units: multiply a token |
| Claiming a gesture, since built as `OnPan` ([Compose's consumption](https://developer.android.com/develop/ui/compose/touch-input/pointer-input/understand-gestures)) | Scoped values: `Context` | A skin API shared by all looks |

**3. The three changes worth most before more controls?** (a) *The tree holds everywhere*: 1, 2 and 4. (b) *Styling has one rule and one home for tokens*: 3, 5 and 7. (c) *Images load once and off the UI thread*: 8 to 10. I would decline a styling DSL, execution profiles, the analyzer and a universal backend, for the reasons above. I would defer negated states, keyframe lists and grid column flow until a second example needs them.

**4. What to decide before the API is stable?** Whether rows mirror right to left ([they do](#decided-rows-mirror-right-to-left)), whether default text follows the theme (it does, [since](authoring.md#3-default-text-is-unreadable-in-a-light-window)), and what wins when a property is declared twice ([decided](#decided-the-last-declaration-wins)). Each changes the meaning of code already written. [The host boundary can wait](hosts.md#decide-now-or-wait): nobody outside can implement it yet, so changing it later breaks nobody.

**5. What would prove the fundamentals complete?** [A twelve-line pass/fail list](visual-suite.md#a-passfail-list-for-the-fundamentals-are-done), all automatic.

**6. Which zero-allocation guarantees can we defend?** "Once warm, the framework allocates 0 bytes in the steady interactions its tests list, under the JIT, and under AOT for those its AOT check runs." Not "no GC pauses", and not loading, construction or the first frame after a trim. No alternative implementation earns its place: [the current ones won or tied](measurements.md#two-workloads-three-ways), and the bounded ones lose work at their limit. The default stays the only choice. The first contract to add: **crossing a breakpoint with `GridCols(int)` allocates 0 B**, as one more scenario in `AllocationTests`. It failed at 344 B, and holds since item 15 was built (`layout grid columns`).

## Recommended sequence

1. Items 1, 2 and 6. Small, independent, no decision needed. Nightly turns green.
2. Items 5, 3 and 7 together, since they share the same files.
3. Item 4, with a theory over every pointer control.
4. The three testing helpers and Bridge, before anything else in P1, so the rest lands with pair tests.
5. Images (8 to 10), then 15. After that, P1 in order of what the next app needs.

## Decided: the last declaration wins

Settled on 15 December 2026. When one property is declared twice on a node, **the later declaration replaces the earlier one**, whether either is a plain value or a binding. The replaced binding is gone: it doesn't run again.

```csharp
static Node CardLook(this Node n) => n.Border().BorderColor(() => selected.Value ? Green : Blue);

Div().CardLook().BorderColor(Red);   // red, and stays red when selected changes
```

This report first recommended "the last *write* wins". That was wrong: the earlier binding writes again when its signal changes, so the override above turns green. All four forms tried did this at the audited revision (`cascade.replaced`).

| Framework | One property given twice |
|---|---|
| Solid | [The last source with a value wins](https://raw.githubusercontent.com/solidjs/solid-docs/main/src/routes/reference/reactive-utilities/merge-props.mdx) in `mergeProps`, and stays reactive |
| Svelte | [Order matters](https://svelte.dev/docs/svelte/basic-markup) between spreads and attributes; a plain duplicate is a [compile error](https://svelte.dev/docs/svelte/compiler-errors) |
| Blazor | [The later position wins](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/splat-attributes-and-arbitrary-parameters) between `@attributes` and an explicit attribute |

What the rule leaves alone:

- **State styles are a layer, not a second declaration.** `.Bg(Blue).Hover(s => s.Bg(Red))` keeps both.
- **Bindings stay one-way.** A field given a signal is the only two-way form, and is a separate question.

What it needs:

- **A way from a node to its binding for a property.** A binding belongs to the scope that made it ([`Graph.Ownership.cs:154`](../../../src/Iodine.CSUI/Reactivity/Graph.Ownership.cs#L154)), so a later declaration can't find it today.
- **Bound forms for the properties that lack one**, such as `W(() => …)` (proposed). The general `Bind(compute, apply)` hides which property it writes, so the rule can't cover it.

Options turned down: a binding always wins (an override would need its own layer), and keeping both rules (the answer depends on an unrelated `.Hover(…)`).

**Built since,** first for `Bg` alone, then for every property that can be bound. It costs about 5 ns a bound property, when a node is built, and allocates nothing more. How it works: [architecture](../../design/architecture.md); what it measured: [A/B runs](../../archive/ab-runs.md#framework).

## Decided: rows mirror right to left

Settled on 15 December 2026. In a part of the tree that reads right to left (`ReadingDirection`), **a row starts at the right**, as in CSS, Flutter, SwiftUI and Compose. Children keep their order, so Tab and reading order don't change. `start` and `end` edges follow the direction; left and right stay where they are.

**Built since,** for rows, wrapped lines, columns, grids, absolute boxes, sideways scrolling and sideways lists: [how it works](../../design/layout.md).

## What is still unknown

- No real screen reader, input method, Windows or Linux window, phone, engine or browser was used.
- Timings come from one fast Mac, offscreen. Nothing was measured on a slow GPU or a display's own refresh.
- Fractional scales were checked by eye.
- SwiftUI's pages couldn't be read by the tool used, so nothing here cites them.
- WCAG's numbers were read through a summary of the specification.
- Whether .NET's browser build can host these native libraries, and its payload, wasn't tested.
