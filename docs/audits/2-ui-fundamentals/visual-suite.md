# A visual benchmark suite

[Audit 2](README.md) · [Authoring](authoring.md) · [Capabilities](capabilities.md) · [Measurements](measurements.md) · [Hosts](hosts.md) · **Visual suite**

Harbor's five situations exist and run, and so do all seven examples below.

Each example has one job: fail when two features stop working together. Every defect this audit found in a shipped feature was in such a pair, so each example names the pairs it holds.

## The examples

| Example | What is in it | Pairs it would catch | Starts from |
|---|---|---|---|
| **Logbook**, a document editor | Rich text, a floating toolbar, comments in the margin, an outline that follows the scroll | Input method × accessibility value; popup × scrolled text; anchoring × edits above | **Built:** [the sample](../../../samples/Iodine.CSUI.Logbook), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/LogbookTests.cs) |
| **Bridge**, a dense workspace | Three resizable panes, 10,000-row table, inspector, command palette | Container breakpoint × focus; virtual rows × theme; grid tracks × drag | **Built:** [the sample](../../../samples/Iodine.CSUI.Bridge), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/BridgeTests.cs) |
| **Chandlery**, a photo catalogue | 5,000 cards, filters, a full-screen photo | Recycling × names and images; virtual grid × two-way arrows; first paint of a photo | **Built:** [the sample](../../../samples/Iodine.CSUI.Chandlery), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/ChandleryTests.cs) |
| **Channel 16**, a chat | Bubbles of different heights, history loading above, pictures, typing notice | Anchoring × virtual heights; announcements × recycling; right-to-left × rows | **Built:** [the sample](../../../samples/Iodine.CSUI.Channel16), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/Channel16Tests.cs) |
| **Tide board**, a dashboard | Live charts, number tiles, thresholds, a wall-display treatment | Frequent signals × 0 B; canvas × theme switch; reduced motion | **Built:** [the sample](../../../samples/Iodine.CSUI.TideBoard), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/TideBoardTests.cs) |
| **Charter**, a long form | Sections, dependent fields, a summary of errors, save and resume | Validation × focus; composite fields × states; popups × small windows | **Built:** [the sample](../../../samples/Iodine.CSUI.Charter), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/CharterTests.cs) |
| **Galley**, touch first | Swipes, sliders inside a scrolling page, a drawer, large text | Gesture ownership; sliders × scaled parents; target size | **Built:** [the sample](../../../samples/Iodine.CSUI.Galley), [its tests](../../../tests/Iodine.CSUI.Tests/Samples/GalleyTests.cs) |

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

A seventh turned up later, once the examples switched looks by the thousand: a transition whose duration comes from the theme was kept beside all those before it, 1.4 KB a switch in Bridge.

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

## What Channel 16 found

A chat with messages of every height, whose earlier messages and pictures arrive while it is read. Five more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| Scrolling up × rows never laid out | What was on screen jumped by as much as the new rows differed from the assumed height |
| Going to an item × rows never laid out | It stopped near the item, not on it |
| A row cut by the top of the view × a picture arriving in it | The picture pushed down what was being read |
| A maximum width in percent × a flex row | The percentage was taken twice, so a bubble of at most 80% came out at 64% |
| An aspect ratio × a maximum width | A picture held to its maximum width was as tall as the wider one would be |

Two things were missing. Nothing kept a list at its end, which is now `StayAtEnd()`. And going to the end from the handler that had just added an item stopped one short, so there is now `ScrollToEnd()`.

## What Tide board found

A harbour's gauges, where every plot and number changes ten times a second. Two more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| A stroked path × its own bends | Pieces of a line overlapped where they met, so its edges were up to 149 of 255 too dark there |
| An equal share × a box as tall as its content | A `Flex1()` row in a card came out with no height, and lay over the plot below it |

Three things were missing:
- **A line that changes.** Each change of a path is rasterized anew, which emptied the glyph atlas more than once a frame. `StrokeLine` and `FillArea` on a canvas leave it to the GPU.
- **Figures of one width.** Numbers moved about as they changed. `TabularNums()` keeps them in place, with six more font features beside it.
- **A spoken value that costs nothing.** `AccessValue` made a string at each change even with no screen reader running. Given a function that writes, it makes one only when asked.

## What Chandlery found

Five thousand photos, of which only the cards in view exist, each used again for other wares. Cards never showed another ware's name or photo, and the arrows went where they point. Five more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| Virtual grid × pictures as wide as their cards | As the window narrowed, the line at the top went out of view, a line at a time, and didn't come back |
| Virtual grid × a look with other columns × the arrows | Once the arrows had scrolled on, every switch of the look moved the grid a line or more further down |
| Rows that wrap × a garbage collection | The next frame allocated 344 bytes, its buffer having gone back to a pool that lets go of them |
| A `Resource` × rows used again | With nothing to fetch, it still allocated 504 bytes each time its source changed |
| A photo made from pixels × its first draw | Its smaller versions were made on the UI thread, even when the photo had been made off it |

Two descriptions were wrong too: what `Dialog.FinalFocus` does when it is given no node, and that `FocusKey` brings focus into a list from outside.

## What Galley found

A finger put down anywhere moved one thing, and knobs stayed under it on a stove that is scaled and leans. Three more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| Words × a scaled or turned parent | Specks of other letters showed beside them |
| A finger × a scrollbar still shown | Put down at the page's edge, it jumped by a page where it should have scrolled |
| A drawer's swipe area × a screen reader | Everything standing in it was hidden, the button that opens the drawer too |

One rule was only half written down: in an event handler, `Themes.Current` gives the app's theme, not one provided around the node, as any context gives its default there. It says so now.

## What Logbook found

One long text, with tools beside what is selected, comments level with their words and an outline that follows the scroll. Composing through an input method never moved a comment off its words. Five more defects, each now fixed with a test of its own:

| Pair | What went wrong |
|---|---|
| A text area as tall as its text × the page around it | The caret went out of view as one typed or moved it |
| A selection, or its formats × a binding | A toolbar that read them was not told when they changed |
| Text being composed × a selection | `Selection` and the formats' places counted it, where `Text` didn't, so offsets were off by its length |
| A button that leaves focus alone × Tab | One that Tab reaches took the caret from the text when pressed, and so did the edge of a combo box's list |
| A box read once × rules that read the layout | It was looked at after every layout from then on, and could be reported as a rule that never settles |

One thing was missing: where a stretch of text is. `node.TextBounds(start, length, ancestor)` says, as a signal, so a mark, a comment or a toolbar stays with its words through edits, wrapping and looks.

## A pass/fail list for "the fundamentals are done"

A new design system passes when all of these are true. Each is automatic. The examples are held to them by [their tests](../../../tests/Iodine.CSUI.Tests/Samples).

| | Bridge | Charter | Channel 16 | Tide board | Chandlery | Galley | Logbook |
|---|---|---|---|---|---|---|---|
| It builds outside the repository, from the packages, with no `InternalsVisibleTo`, no reference to the Mac skin and no reflection | Yes, in [the consumer check](../../../eng/consumer/run.sh) | Yes, there too | Yes, there too | Yes, there too | Yes, there too | Yes, there too | Yes, there too |
| Its tokens are its own type. No table keyed by `Theme`, no parallel context | Yes | Yes | Yes | Yes | Yes | Yes | Yes |
| Two treatments render from the same recipes. Switching leaves no pixel in the old treatment, in virtual rows, popups and drag previews too | Yes, for three looks, all six switches, with the commands open. It has no drag preview | Yes, both ways between two looks, with fields in error and a list open | Yes, both ways between two looks, at the end of a conversation with pictures | Yes, both ways between two looks, as time passes, with a plot pointed at | Yes, both ways between two looks, after scrolling, with a photo open and closed | Yes, both ways between two looks, with the stove leaning and the recipe up and down | Yes, both ways between two looks, with the tools out and a comment being written |
| Text with no colour set has a contrast of at least 4.5:1 in both modes | Yes, at two widths, with the commands open and closed | Yes, at two widths, with fields in error and a list open | Yes, in both looks at two widths | Yes, in both looks at two widths, with the plots and the table | Yes, in both looks at two widths, with a photo open and closed | Yes, in both looks at two widths, with the recipe up and down | Yes, in both looks at two widths, with the tools out, a comment being written and each popup open |
| Each property gives one answer for plain against bound, with and without a hover style | Not here: [the framework's tests](../../design/tests.md) | Not here | Not here | Not here | Not here | Not here | Not here |
| Every pointer control gives the right value under a scale and a turn | Not here: the framework's tests | Not here | Not here | Not here | Not here | Yes: its four knobs, at five widths and leans, in both directions | Not here |
| A sweep across every breakpoint keeps focus, selection and scroll, with invariants checked each frame | Yes, from 1,600 px to 320 px and back, 8 px a frame | Yes, from 1,400 px, with what is wrong kept too | Yes, from 1,400 px to 380 and back, 12 px a frame, reading far from the end with part of a draft selected | Yes, from 1,400 px to 340, with what is read of a plot kept | Yes, from 1,400 px to 332 and back, with the first card in view kept | It has one breakpoint, and words that grow: from 1,200 px to 320, at three sizes, nothing is cut | Yes, from 1,240 px to 340 and back, with the words selected kept and every comment level with its own |
| Every control has a name that stays right after recycling | Yes | Yes. It recycles nothing, but its crew are renumbered as one leaves | Yes. Rows used again say their own message, and keep its mark | Yes. It recycles nothing | Yes. Cards used again say their own ware, and show its photo or none | Yes. It recycles nothing | Yes. It recycles nothing |
| The same app mirrors in a right-to-left part, by the rule chosen | Yes, box for box | Yes, box for box | Yes, box for box | Yes, box for box, with the plots and the table | Yes, box for box, with a photo open too | Yes, box for box, with the recipe up too | Yes, box for box. Marks stay with their words, which are English either way |
| With reduced motion on, nothing moves, the framework's own motion included | Yes | Yes | Yes | The plots move once a minute, not ten times a second | Yes | Yes | Yes |
| A slider in a scrolling view moves alone under a finger | Not here: the framework's tests | Not here | Not here | Not here | Not here | Yes: a finger from anywhere on the page, every knob included | Not here |
| Steady interaction allocates 0 B, breakpoint crossings and dragged tracks included | Yes. Picking a ship builds its form anew, for about 21 KB | Yes: pointing, scrolling, resizing, switching looks and going from field to field | Yes: scrolling, the notice that someone writes, the width where the channels leave, and switching looks | Yes: time passing and a plot read with the pointer. An announcement makes its words | Yes: scrolling through photos that are kept, the arrows, the width where the filters leave, switching looks and going from photo to photo. Fetching a photo allocates | Yes: knobs, the strip, rows, the page and the drawer under a finger, the stove leaning, words growing, switching looks and the breakpoint | Yes: typing, composing, the arrows, selecting, scrolling with the tools out, bold, switching looks and the width where the outline leaves |

Harbor passed none of these in full when the audit ended. It came close on the first (no internals, but by project reference, where [the consumer check](../../../eng/consumer) uses packages) and the seventh (it held when restyling, not when swapping).
