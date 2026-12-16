# Capability matrix

[Audit 2](README.md) · [Authoring](authoring.md) · **Capabilities** · [Measurements](measurements.md) · [Hosts](hosts.md) · [Visual suite](visual-suite.md)

**Ratings.** *Complete*: works, with no finding. *Composable*: no dedicated member, but ordinary public code does it. *Partial*: some of it. *Awkward*: possible, with a trap or too much ceremony. *Missing*. *Excluded*: left out on purpose. *Unverified*: not enough evidence.

**Evidence.** A name like `layout.clamp` is a [probe](../../../eng/audit-2/Probes) run for this audit. A name like `LayoutTests` is an existing test file under [tests](../../../tests/Iodine.CSUI.Tests); those passed in the baseline run but weren't re-derived. *Limits* means [limitations.md](../../limitations.md) already says so.

**Confidence.** High: a probe or test shows it. Medium: existing tests or docs, read but not re-probed. Low: source only.

Priorities match the [roadmap](README.md#roadmap). "–" means nothing to do.

## Styling, composition and tokens

| Use case | Rating | How | Evidence | Limit | Conf. | Layer | Pri. |
|---|---|---|---|---|---|---|---|
| Recipes, variants, compound variants | Complete | Extension methods and arguments | `cascade.recipe-twice`, [Recipes.cs](../../../eng/audit-2/Harbor/Recipes.cs) | A second recipe overrides; both run | High | app | – |
| Base, binding and state precedence | Complete | `Bg`, `Bind`, `When` | `cascade.*` | One rule since the audit. `node.Style` doesn't read back a bound background | High | styling | P2 |
| Local overrides over any recipe | Complete | `When(NodeStates.None, …)` | `cascade.override-by-none` | In the guide since the audit | High | docs | – |
| Combined states | Complete | `When(A \| B, …)` | `cascade.combined` | | High | styling | – |
| Negated states | Awkward | Off style as the base | `cascade.negated` | No "not"; matters when three states meet | High | styling | defer |
| Reset a state style | Missing | A later style merges | `cascade.same-state` | | High | styling | defer |
| Signal inside a state style | Complete | Read it there | `state.signal-read` | Built since the audit: the style follows what it read while the state holds | High | styling | – |
| Scoped, nested, switching themes | Complete | `ProvideTheme` | `tokens.by-theme`, `theme.trace.input` | | High | styling | – |
| …inside a virtual list or drag preview | Complete | | `context.virtual-rows`, `context.drag-preview` | Built since the audit | High | nodes | – |
| App-defined typed tokens | Complete | `theme.With(tokens)`, `t.Get<Tokens>()` | `tokens.typed`, [Tokens.cs](../../../eng/audit-2/Harbor/Tokens.cs) | Built since the audit; Harbor's table is gone | High | styling | – |
| Context inside a state style | Complete | Read it there | `tokens.context-in-state` | Built since the audit: the style runs in its node's place in the tree | High | styling | – |
| Spacing, type, motion, density, breakpoint tokens | Composable | App tokens | [Tokens.cs](../../../eng/audit-2/Harbor/Tokens.cs) | Framework `Theme` has colour, radius and focus ring only | High | app | – |
| Runtime switch leaves others untouched | Complete | | `theme.trace` | State styles too, since the audit | High | styling | – |
| High contrast | Composable | Another token set, chosen by `Preferences.IncreaseContrast` | `tokens.by-theme`, `motion.reduced` | The setting is read since the audit, on macOS; no built-in high-contrast theme | High | platform | P3 |
| Named parts, style isolation | Complete | Parts are nodes the app makes | [component decisions](../../decisions/components.md) | | Medium | headless | – |
| Readable default text | Complete | | `theme.default-text` | Built since the audit | High | text | – |
| One behaviour, several looks | Complete | Headless classes take your nodes | Desk and Deck, plus the Mac skin | Fields start at a fixed 240 or 320 px | High | headless | P1 |

Compared with [Tailwind's variants](https://tailwindcss.com/docs/hover-focus-and-other-states) (`group-*`, `peer-*`, `has-*`, `not-*`) and [Base UI's data attributes](https://base-ui.com/react/handbook/styling): those exist because CSS selects from outside. In C# the code that builds the group already holds the signal, so a relation is a variable. Only "has focus within" needed the framework, and it exists.

## Layout, responsive design and scrolling

| Use case | Rating | How | Evidence | Limit | Conf. | Layer | Pri. |
|---|---|---|---|---|---|---|---|
| Min, max, clamp, percent sizes | Complete | `W`, `MinW`, `MaxW` | `layout.clamp`, `LayoutTests` | Padding, margin, gap and inset are pixels only | High | layout | – |
| Content-based and font-relative lengths | Missing | | `layout.lengths` | | High | layout | decline |
| Aspect ratio | Complete | `Aspect` | `LayoutTests` | | Medium | layout | – |
| Baseline alignment | Complete | `ItemsBaseline`, `SelfBaseline` | `layout.baseline` | Built since the audit, in rows; a grid's rows don't have baselines | High | layout | P1 |
| Logical edges, mirrored rows | Complete (built since) | | `layout.rtl.mirror`, `layout.rtl.composed` | Text lines up by its own paragraph | High | layout | – |
| Nested flex, wrapping, automatic minimums | Partial | | `LayoutTests`, `LayoutTreeTests` | Nested `min-content` is approximated (limits) | Medium | layout | – |
| Grid: fractions, auto-fill, areas, subgrid | Partial | `GridCols`, `GridColsFill`, `GridAreas` | `layout.subgrid`, `LayoutTests` | No column flow, auto columns or negative lines (limits) | High | layout | defer |
| Grid tracks that move | Complete | `n.GridCols(GridTrack.Px(width), …)` in a binding | `layout.tracks.animated` | Built since the audit: 0 B a frame | High | layout | – |
| Fields that fit their column | Complete | | `layout.field.width` | Built since the audit | High | text | P1 |
| Sticky, fixed, overlays | Partial | `Relative`, `Fixed`, popups | `StickyTests`, `PopupTests` | Access tree gives a sticky box's layout place (limits) | Medium | layout | – |
| Container adaptation by restyling | Complete | `BoundsIn` and a memo | `workspace.adapt.style`, `.same-frame` | 0 B, across the breakpoint too since track lists were fixed | High | layout | – |
| Container adaptation by swapping | Complete | `Show` | `workspace.adapt.freed-focus` | Focus moves on since the audit | High | windows | – |
| Cycles | Complete | Stops after 3 passes and says which box | `workspace.adapt.oscillates` | Built since the audit: `LayoutProblem`, `Diagnostics.Message`, and a failing `TestWindow` | High | layout | – |
| Transformed coordinates | Complete | `LocalPosition`, `ToLocal`, `ToWindow` | `slider.scaled`, `pad.scaled`, `booking.popup.scaled` | Built since the audit; bounds sent to assistive technology don't follow yet | High | input | – |
| Insets, orientation, pointer precision | Missing | | [hosts](hosts.md) | No public member | High | platform | P1 |
| Nested scrolling | Complete | | `scroll.nested` | | High | scrolling | – |
| Gesture ownership | Complete | `OnPan` | `pad.touch-scroll`, `DragTests` | Built since the audit: one node has a drag. Both the view and the pad moved | High | input | – |
| Scroll anchoring | Partial | `VirtualList` | `scroll.anchor.list`, `.virtual` | Built for virtual lists since the audit; a plain scrolled list jumps by what arrives above. [Browsers hold it by default](https://developer.mozilla.org/en-US/docs/Web/CSS/Guides/Scroll_anchoring/Overview) | High | scrolling | P1 |
| Virtual lists, variable heights, scroll to index | Complete | `VirtualList`, `IListLayout` | `people.keys.list`, `VirtualListTests`, `VirtualListPropertyTests` | Except the theme | High | collections | – |
| Virtual grid | Complete | `VirtualList` with `GridColsFill` or other columns | `people.grid.virtual`, `VirtualGridTests` | Built since the audit: 306 nodes for 5,000 cards, from 35,009. A card takes one cell | High | collections | – |

Avalonia's [container queries](https://docs.avaloniaui.net/docs/basics/user-interface/styling/container-queries) can't style the container or its ancestors, which rules cycles out by construction. CSS gets the same from [containment](https://www.w3.org/TR/css-conditional-5/). CSUI allows the cycle and stops counting, which is more flexible. It should say when it gives up.

## Painting, typography and motion

| Use case | Rating | How | Evidence | Limit | Conf. | Layer | Pri. |
|---|---|---|---|---|---|---|---|
| Solid, linear gradient | Complete | `Bg` | `DrawingTests`, `ColorTests` | One background a box | Medium | drawing | – |
| Several or inset shadows | Complete | `Shadow(a, b)`, `Inset: true` | `style.shadows`, `BoxPaintTests` | Built since the audit: up to four a box | High | drawing | – |
| Layered backgrounds | Partial | Wrapper boxes | `style.shadows.composed` | One background a box | High | drawing | P3 |
| Independent side widths | Complete | `BorderT`… | API | | High | drawing | – |
| Independent side colours, corner radii | Complete | `BorderBColor`…; corners through `StyleRef` | `style.border-colors`, `BoxPaintTests` | Colours built since the audit | High | drawing | – |
| Outline, focus ring | Complete | `Outline`, `FocusRing` | `FocusRingTests` | | Medium | styling | – |
| Rounded clips, opacity groups, transforms, backdrop blur | Complete | | `DrawingTests`, `BackdropTests` | A backdrop costs 0.07–0.09 ms of GPU time (limits) | Medium | drawing | – |
| Masks, blend modes | Missing | | API | New GPU passes | High | renderer | P3 |
| Image fit, corners, crop | Complete | `Image`, `ImageFit` | `DrawingTests` | | Medium | drawing | – |
| Sharing one file between images | Complete | `ImageData.LoadAsync` | `measure avatars` | Built since the audit | High | images | – |
| Large photos | Complete | `ImageData.LoadAsync` | `measure large` | Built since the audit: smaller levels are made as the image is decoded | High | images | – |
| Colour profiles, wide gamut | Partial | Read on load | `ColorTests` | Output is sRGB (limits) | Medium | renderer | P4 |
| SVG and paths | Partial | `Svg`, `Canvas` | `DrawingTests` | A subset (limits). `currentColor` tints | Medium | drawing | – |
| Fonts from files or bytes, fallback, weights | Complete | `Fonts.Register` | `FontRegistryTests`, `TextTests` | Windows and Linux discovery untried (limits) | Medium | text | – |
| Letter spacing, underline, mixed runs and links in static text | Complete | `Tracking`, `Underline`, `Text("…", Text("…"))` | `type.details`, `TextPartsTests` | Built since the audit. Only text goes inside text | High | text | – |
| OpenType features | Partial | `TabularNums`, `FontFeatures` | `type.features`, `TextDetailsTests` | Built since the audit: figures, slashed zero, small capitals and ligatures. No stylistic sets or fractions | High | text | – |
| Wrapping, truncation, line clamp, selection | Complete | `Truncate`, `LineClamp` | `TextTests` | | Medium | text | – |
| Bidirectional text, mixed scripts | Complete | | `UnicodeConformanceTests`, `TextTests` | A long right-to-left word overflows (limits) | Medium | text | – |
| Enlarged system text | Composable | `TextSize(() => 14 * Preferences.TextScale)` | `motion.reduced` | The signal is there since the audit; macOS has no such setting for every app, and Windows and Linux aren't read yet | High | platform | P3 |
| Transitions, interruption, reversal | Complete | `Transition` | `motion.interrupt`, `motion.token-change`, `TransitionTests` | | High | styling | – |
| Springs, per-frame values | Complete | `Spring`, `Animated`, `EveryFrame` | `TimingTests` | | Medium | reactivity | – |
| Keyframes | Composable | `Tween` or `Animated` steps | API | No keyframe list; no second use seen | Low | reactivity | defer |
| Enter, exit, measured height | Complete | `Presence`, `MeasureContent` | `HeadlessDisclosureTests` | | Medium | headless | – |
| Reduced motion | Complete | `Preferences.ReduceMotion` | `motion.reduced`, `PreferencesTests` | Built since the audit: the framework's transitions and glides obey it. Read on macOS only for now | High | platform | – |

## Behaviour, accessibility and composition

| Use case | Rating | How | Evidence | Limit | Conf. | Layer | Pri. |
|---|---|---|---|---|---|---|---|
| Press, hover, focus visible, focus within | Complete | | `cascade.disabled`, `booking.focus-within`, `FocusTests` | | High | input | – |
| Focus restoration, traps, modality, outside press | Complete | `Popover`, `Dialog` | `booking.popup.*`, `HeadlessDialogTests` | | High | headless | – |
| Roving focus, typeahead | Complete | `Composite`, `SelectableList` | `pad.presets`, `people.keys.list` | One axis | High | headless | P1 with the grid |
| Selection shared by views | Complete | `Selection`, `ListCollection` | `people.selection.shared` | | High | collections | – |
| Several behaviours on one node | Complete | Handlers add up | `pad.*`, [component decisions](../../decisions/components.md) | | High | headless | – |
| Controlled, uncontrolled, refusable changes | Complete | A signal and `OnChange` | `HeadlessControlsTests` | | Medium | headless | – |
| Long press, pan with a threshold, cancellation | Complete | `OnPan`, `OnLongPress`, `MouseUpEvent.IsCanceled` | `gesture.long-press`, `DragTests` | [React Aria cancels a press on scroll](https://react-aria.adobe.com/usePress) | High | input | P1 |
| Relations across ancestors, siblings, groups | Composable | A signal read by both | `booking.focus-within` | | High | app | – |
| Forms, validation, first bad field | Complete | `Form`, `FormField` | `booking.invalid`, `FormTests` | | High | forms | – |
| Error summary, field groups | Complete | `Form.ErrorSummary`, `FormGroup` | `booking.field.error-summary`, `ErrorSummaryTests`, `CharterTests` | Built since the audit | High | forms | – |
| Input methods | Partial | | `booking.ime.*`, `TextEditingFuzzTests` | Issue 27 is fixed. No real input method tried (limits) | High | text | audit |
| Names, roles, values, relations | Partial | | `people.alt.recycled`, `pad.keys` | A range holds one number | High | accessibility | P1 |
| A real screen reader | Unverified | | limits | VoiceOver hasn't been run by hand; UI Automation and AT-SPI are untried | – | accessibility | audit |
| Target size, dragging alternatives | Unverified | Deck uses 48 and 64 px | screenshots | Nothing checks [WCAG 2.5.7 and 2.5.8](https://www.w3.org/TR/WCAG22/) | Low | testing | P2 |
| Localization | Partial | Cultures in `NumberField` | `HeadlessInputTests` | Rows mirror since; nothing else was tried | Medium | layout | – |

## Developer and agent experience

| Use case | Rating | Evidence | Limit | Pri. |
|---|---|---|---|---|
| Finding members by guessing | Partial | [Working as an agent](authoring.md#working-as-an-agent) | Eight guesses failed, all at compile time | P2, docs |
| Driving a window from a test | Complete | Every probe | | – |
| Reading computed style | Partial | `cascade.style-reads` | A bound background reads as transparent | Open: the rule was built without it |
| Access tree as a snapshot | Composable | `TestWindow.Get`, `AccessNode` | No text dump to compare | P2 |
| Comparing pixels | Composable | `HeadlessHost.ReadPixels`, `SavePng` | No reference comparison in the testing package | P2 |
| Inspecting layout and signals | Complete | [tools.md](../../design/tools.md), read, not re-tested | | – |
| Silent failures | Complete | `workspace.adapt.oscillates`, `state.signal-read`, `tokens.context-in-state` | Of the three, two now work and the first is reported | – |

## Features that work alone and fail together

| A | B | Together |
|---|---|---|
| `ProvideTheme` | `VirtualList` | Rows used the app's theme, until fixed |
| `ErrorBoundary` | `VirtualList` | The exception left the window's frame, until fixed |
| `Avatar` | Recycling | The wrong person's name, until it was [fixed](authoring.md#7-a-recycled-avatar-keeps-the-last-persons-name) |
| `Slider` | A scaled parent | The wrong value |
| `DragScroll` | A control that drags | Both move |
| A bound `Bg` | `Hover` | Who won changed, until fixed |
| `Show` | A container breakpoint | Focus on a freed node, until fixed |
| `GridCols` | A drag | Memory kept for good |

Each half has good tests. None of these pairs had one. That is the most useful pattern in this audit: the next tests to write are for pairs.
