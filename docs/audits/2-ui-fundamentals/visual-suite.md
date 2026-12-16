# A visual benchmark suite

[Audit 2](README.md) · [Authoring](authoring.md) · [Capabilities](capabilities.md) · [Measurements](measurements.md) · [Hosts](hosts.md) · **Visual suite**

Harbor's five situations exist and run, and so do Bridge and Charter, two of the seven examples below. The other five are a plan.

Each example has one job: fail when two features stop working together. Every defect this audit found in a shipped feature was in such a pair, so each example names the pairs it holds.

## The examples

| Example | What is in it | Pairs it would catch | Starts from |
|---|---|---|---|
| **Logbook**, a document editor | Rich text, a floating toolbar, comments in the margin, an outline that follows the scroll | Input method × accessibility value; popup × scrolled text; anchoring × edits above | `booking.ime.*` |
| **Bridge**, a dense workspace | Three resizable panes, 10,000-row table, inspector, command palette | Container breakpoint × focus; virtual rows × theme; grid tracks × drag | **Built:** [the sample](../../../samples/Iodine.CSUI.Bridge), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/BridgeTests.cs) |
| **Chandlery**, a photo catalogue | 5,000 cards, filters, a full-screen photo | Recycling × names and images; virtual grid × two-way arrows; first paint of a photo | People |
| **Channel 16**, a chat | Bubbles of different heights, history loading above, pictures, typing notice | Anchoring × virtual heights; announcements × recycling; right-to-left × rows | new |
| **Tide board**, a dashboard | Live charts, number tiles, thresholds, a wall-display treatment | Frequent signals × 0 B; canvas × theme switch; reduced motion | WindPad |
| **Charter**, a long form | Sections, dependent fields, a summary of errors, save and resume | Validation × focus; composite fields × states; popups × small windows | **Built:** [the sample](../../../samples/Iodine.CSUI.Charter), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/CharterTests.cs) |
| **Galley**, touch first | Swipes, sliders inside a scrolling page, a drawer, large text | Gesture ownership; sliders × scaled parents; target size | Deck |

All use one design system in two treatments, made from public APIs. Each is an ordinary app project with no `InternalsVisibleTo`, so it doubles as the consumer build.

## How each is checked

| What | How, automatically | Exists today |
|---|---|---|
| **Appearance** | `HeadlessHost` at 1×, 1.25× and 2×, light, dark and touch, compared with a committed picture. Compare on one machine type and font set, allow a small difference on edges, and save both pictures and their difference on failure | Yes, since the audit: `TestWindow.Picture().ShouldMatch(path)` |
| **Interaction** | `TestWindow`: pointer, keys, wheel, drag, composition. Assert on signals, focus and the access tree | Yes |
| **Resizing** | Sweep the width from 320 to 1,600 and back, one frame a step. Invariants hold; focus, selection and scroll survive; both directions agree at each width | Yes, with `TestWindow.Resize` |
| **Theme switching** | Switch while hovered, mid-transition and while scrolled. Then check that no pixel keeps a colour only the old treatment has | Yes. This one would have caught the virtual rows |
| **Accessibility** | The tree as text, compared with a committed file. Every control has a name; no name appears twice in a row; text contrast is at least 4.5:1; targets are at least 24 px, with [WCAG's exceptions](https://www.w3.org/TR/WCAG22/#target-size-minimum) listed | `Snapshot()`, and since the audit `CheckContrast()`. Rules for names and target sizes are in [the examples' tests](../../../tests/Iodine.CSUI.Tests/Samples/SampleChecks.cs), not in the package |
| **Allocation** | The scripted interaction, 0 B a steady frame | Yes |
| **Pace** | Reported, never gated, on one machine: CPU and GPU per frame, worst of 600 | Yes |

## What it needs first

1. A stable text form of the tree. This was already there when the audit said it wasn't: `TestWindow.Snapshot()`.
2. A picture comparison in `Iodine.CSUI.Testing`. **Built:** `TestWindow.Picture()`.
3. A contrast rule that reads painted pixels, since a bound background isn't in `node.Style`. **Built:** `TestWindow.CheckContrast()`.

## What Bridge found

It was built first, since it holds three of the pairs that failed. Six more defects turned up in the framework, each in a pair again, and each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| Screen reader × right to left, and × field widths | Reading the tree made the next layout put mirrored rows back, and shrank empty fields to 18 px |
| Virtual rows × text size | Rows put aside came back with their old letters and height |
| Popup × accessible name | The box around a menu's filter and list could hold focus and had no name |
| Label × popup | A picker kept its old name when its label changed after its list had opened |
| Dragged track × other grids | A frame now and then allocated, when grids with other numbers of tracks changed too |
| Contrast check × popups | Covered text was credited with the letters over it, and text under a popup's shadow failed |

## What Charter found

A booking form in five sections that open and close. Seven more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| A field's check × other fields | What a check found stayed on the field after another field had put it right |
| Error link × closed section | It focused nothing, since the field wasn't there yet |
| Scrolling into view × a section sliding open | It stopped at what there was to scroll before the section had opened |
| One-sided border × position | A box between two pixels showed a faint line of the border's colour on its other sides too |
| Screen reader × a field made of several | A box named or described by another node was passed over, with its name, hint and error |
| Library's name × app's | A number field's buttons were "Increase" and "Decrease" whatever the app called them, and the toasts' region "Notifications" |
| Submit × server | What a server refused had no way into the form: no message, no focus, and the submit had succeeded |

## A pass/fail list for "the fundamentals are done"

A new design system passes when all of these are true. Each is automatic. Bridge and Charter are held to them by [their](../../../tests/Iodine.CSUI.Tests/Samples/BridgeTests.cs) [tests](../../../tests/Iodine.CSUI.Tests/Samples/CharterTests.cs).

| | Bridge | Charter |
|---|---|---|
| It builds outside the repository, from the packages, with no `InternalsVisibleTo`, no reference to the Mac skin and no reflection | Yes, in [the consumer check](../../../eng/consumer/run.sh) | Yes, there too |
| Its tokens are its own type. No table keyed by `Theme`, no parallel context | Yes | Yes |
| Two treatments render from the same recipes. Switching leaves no pixel in the old treatment, in virtual rows, popups and drag previews too | Yes, for three looks, all six switches, with the commands open. It has no drag preview | Yes, both ways between two looks, with fields in error and a list open |
| Text with no colour set has a contrast of at least 4.5:1 in both modes | Yes, at two widths, with the commands open and closed | Yes, at two widths, with fields in error and a list open |
| Each property gives one answer for plain against bound, with and without a hover style | Not here: [the framework's tests](../../design/tests.md) | Not here |
| Every pointer control gives the right value under a scale and a turn | Not here: the framework's tests | Not here |
| A sweep across every breakpoint keeps focus, selection and scroll, with invariants checked each frame | Yes, from 1,600 px to 320 px and back, 8 px a frame | Yes, from 1,400 px, with what is wrong kept too |
| Every control has a name that stays right after recycling | Yes | Yes. It recycles nothing, but its crew are renumbered as one leaves |
| The same app mirrors in a right-to-left part, by the rule chosen | Yes, box for box | Yes, box for box |
| With reduced motion on, nothing moves, the framework's own motion included | Yes | Yes |
| A slider in a scrolling view moves alone under a finger | Not here: the framework's tests | Not here |
| Steady interaction allocates 0 B, breakpoint crossings and dragged tracks included | Yes. Picking a ship builds its form anew, for about 21 KB | Yes: pointing, scrolling, resizing, switching looks and going from field to field |

Harbor passed none of these in full when the audit ended. It came close on the first (no internals, but by project reference, where [the consumer check](../../../eng/consumer) uses packages) and the seventh (it held when restyling, not when swapping).
