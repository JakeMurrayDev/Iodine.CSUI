# A visual benchmark suite

[Audit 2](README.md) · [Authoring](authoring.md) · [Capabilities](capabilities.md) · [Measurements](measurements.md) · [Hosts](hosts.md) · **Visual suite**

A plan. Harbor's five situations exist and run; the seven examples below don't yet.

Each example has one job: fail when two features stop working together. Every defect this audit found in a shipped feature was in such a pair, so each example names the pairs it holds.

## The examples

| Example | What is in it | Pairs it would catch | Starts from |
|---|---|---|---|
| **Logbook**, a document editor | Rich text, a floating toolbar, comments in the margin, an outline that follows the scroll | Input method × accessibility value; popup × scrolled text; anchoring × edits above | `booking.ime.*` |
| **Bridge**, a dense workspace | Three resizable panes, 10,000-row table, inspector, command palette | Container breakpoint × focus; virtual rows × theme; grid tracks × drag | Workspace |
| **Chandlery**, a photo catalogue | 5,000 cards, filters, a full-screen photo | Recycling × names and images; virtual grid × two-way arrows; first paint of a photo | People |
| **Channel 16**, a chat | Bubbles of different heights, history loading above, pictures, typing notice | Anchoring × virtual heights; announcements × recycling; right-to-left × rows | new |
| **Tide board**, a dashboard | Live charts, number tiles, thresholds, a wall-display treatment | Frequent signals × 0 B; canvas × theme switch; reduced motion | WindPad |
| **Charter**, a long form | Sections, dependent fields, a summary of errors, save and resume | Validation × focus; composite fields × states; popups × small windows | Booking |
| **Galley**, touch first | Swipes, sliders inside a scrolling page, a drawer, large text | Gesture ownership; sliders × scaled parents; target size | Deck |

All use one design system in two treatments, made from public APIs. Each is an ordinary app project with no `InternalsVisibleTo`, so it doubles as the consumer build.

## How each is checked

| What | How, automatically | Exists today |
|---|---|---|
| **Appearance** | `HeadlessHost` at 1×, 1.25× and 2×, light, dark and touch, compared with a committed picture. Compare on one machine type and font set, allow a small difference on edges, and save both pictures and their difference on failure | Yes, since the audit: `TestWindow.Picture().ShouldMatch(path)` |
| **Interaction** | `TestWindow`: pointer, keys, wheel, drag, composition. Assert on signals, focus and the access tree | Yes |
| **Resizing** | Sweep the width from 320 to 1,600 and back, one frame a step. Invariants hold; focus, selection and scroll survive; both directions agree at each width | Yes |
| **Theme switching** | Switch while hovered, mid-transition and while scrolled. Then check that no pixel keeps a colour only the old treatment has | Yes. This one would have caught the virtual rows |
| **Accessibility** | The tree as text, compared with a committed file. Every control has a name; no name appears twice in a row; text contrast is at least 4.5:1; targets are at least 24 px, with [WCAG's exceptions](https://www.w3.org/TR/WCAG22/#target-size-minimum) listed | `Snapshot()`, and since the audit `CheckContrast()`. Rules for names and target sizes: no |
| **Allocation** | The scripted interaction, 0 B a steady frame | Yes |
| **Pace** | Reported, never gated, on one machine: CPU and GPU per frame, worst of 600 | Yes |

## What it needs first

1. A stable text form of the tree. This was already there when the audit said it wasn't: `TestWindow.Snapshot()`.
2. A picture comparison in `Iodine.CSUI.Testing`. **Built:** `TestWindow.Picture()`.
3. A contrast rule that reads painted pixels, since a bound background isn't in `node.Style`. **Built:** `TestWindow.CheckContrast()`.

Start with **Bridge**: it holds three of the pairs that failed, and the probes for them are written.

## A pass/fail list for "the fundamentals are done"

A new design system passes when all of these are true. Each is automatic.

- [ ] It builds outside the repository, from the packages, with no `InternalsVisibleTo`, no reference to the Mac skin and no reflection.
- [ ] Its tokens are its own type. No table keyed by `Theme`, no parallel context.
- [ ] Two treatments render from the same recipes. Switching leaves no pixel in the old treatment, in virtual rows, popups and drag previews too.
- [ ] Text with no colour set has a contrast of at least 4.5:1 in both modes.
- [ ] Each property gives one answer for plain against bound, with and without a hover style.
- [ ] Every pointer control gives the right value under a scale and a turn.
- [ ] A sweep across every breakpoint keeps focus, selection and scroll, with invariants checked each frame.
- [ ] Every control has a name that stays right after recycling.
- [ ] The same app mirrors in a right-to-left part, by the rule chosen.
- [ ] With reduced motion on, nothing moves, the framework's own motion included.
- [ ] A slider in a scrolling view moves alone under a finger.
- [ ] Steady interaction allocates 0 B, breakpoint crossings and dragged tracks included.

Harbor passes none of these in full today. It comes close on the first (no internals, but by project reference, where [the consumer check](../../../eng/consumer) uses packages) and the seventh (it holds when restyling, not when swapping).
