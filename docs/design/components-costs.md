# Headless primitives: what they cost

**What it costs**, measured by `bench components` on one thread after warm-up (Apple M5 Pro, .NET 10; JIT / Native AOT, two runs each, or four for the rows the A/B *Against main, for the list's highlight and Tab stop* found faster), on the test host, which lays out and builds the scene but draws no pixels. Every row includes the frame it causes. The ranges are from the runs named, and what a row allocates, which each run repeats, from the latest; the latest run's own output is committed beside the main benchmark's, [under JIT](../performance/components.md) and [under Native AOT](../performance/components-aot.md), to compare row by row.

| operation | JIT µs | AOT µs | allocated per op (JIT / AOT) |
|---|---:|---:|---:|
| build and remove a group of 100 toggles (two frames) | 45.1–45.7 | 61.5–63.0 | 118,632 / 109,040 B |
| arrow key to the next of 100 toggles | 1.22–1.25 | 1.90–2.04 | 0 B |
| Enter presses a grouped toggle | 0.30–0.31 | 0.38–0.40 | 0 B |
| Space presses a grouped toggle (on key down) | 0.29–0.31 | 0.38–0.40 | 0 B |
| Space presses a toggle on its own (on key up) | 0.26 | 0.33–0.34 | 0 B |
| build and remove a group of 100 radios (two frames) | 63.7–65.3 | 80.2–80.8 | 147,432 / 131,440 B |
| arrow key to the next of 100 radios, choosing it | 1.53–1.57 | 2.26–2.34 | 0 B |
| Space checks a check box (on key up) | 0.25–0.26 | 0.33–0.34 | 0 B |
| Enter flips a switch | 0.24 | 0.31 | 0 B |
| Space checks one of 100 grouped check boxes | 0.35–0.36 | 0.45–0.46 | 28 B |
| the parent box checks all 100, then none | 10.6–15.1 | 18.1 | 0 B |
| a progress bar and a meter move | 1.68–1.69 | 1.94–2.01 | 0 B |
| a part opens, animates in, closes and animates out (12 frames) | 2.22–2.31 | 2.84–3.04 | 904 / 824 B |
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
| a tooltip built on show, removed once hidden (three frames) | 4.77–4.85 | 5.53–5.74 | 2,368 / 2,128 B |
| the pointer crosses the corridor to an open tooltip | 0.14–0.15 | 0.17–0.19 | 0 B |
| a popover pressed open, then closed with Escape (kept mounted; two frames) | 3.18–3.20 | 3.81–3.88 | 0 B |
| a view scrolls under the open popover it holds | 1.74–1.76 | 1.98–2.07 | 0 B |
| a popover built on open, removed once closed (four frames) | 6.32–6.49 | 7.62–7.84 | 2,848 / 2,576 B |
| a modal dialog pressed open, then closed with Escape (kept mounted; two frames) | 7.21–7.39 | 8.72–8.73 | 0 B |
| Tab inside a modal dialog | 0.29 | 0.39–0.42 | 0 B |
| the pointer moves behind a modal dialog | 0.087–0.092 | 0.11 | 0 B |
| a modal dialog built on open, removed once closed (three frames) | 9.05–9.13 | 10.8–10.9 | 3,600 / 3,280 B |
| a drawer swiped 80 px and let spring back (35 frames) | 7.48–8.18 | 9.58–10.00 | 0 B |
| a drawer swiped between two snap points (45 frames) | 7.14–7.51 | 9.30–9.83 | 0 B |
| a menu pressed open, then closed with Escape (kept mounted; two frames) | 7.46–7.54 | 8.95–9.05 | 0 B |
| the arrow keys move a menu's highlight | 0.54–0.55 (and once 0.79) | 0.75–0.80 | 0 B |
| the pointer moves between a menu's items | 0.61–0.67 | 0.83–0.91 | 0 B |
| a submenu opened with Right, closed with Left (kept mounted; four frames) | 10.1–10.2 | 12.0 | 0 B |
| a letter typed in an open menu | 0.84–1.16 | 1.89–1.98 | 0 B |
| the pointer moves along a menubar, switching its menus | 3.82–3.94 | 4.52–4.64 | 0 B |
| a context menu opened by a right press, closed with Escape (kept mounted; two frames) | 7.86–7.97 | 9.44 (and once 12.3) | 0 B |
| a menu built on open, removed once closed (three frames) | 11.6–11.8 | 14.3–15.1 | 3,784 / 3,432 B |
| a navigation menu moved to another trigger's panel by a click (kept panels; three frames) | 12.9–13.0 | 15.2–15.4 | 0 B |
| Tab into and through an open navigation menu's panel | 0.46–0.48 | 0.73–0.76 | 0 B |
| a navigation menu built on open, removed once closed (three frames) | 14.4–14.5 | 16.7 | 7,496 / 6,760 B |
| an in-place nested navigation menu moved by the pointer to its other trigger (kept panels) | 9.98–10.15 | 11.3–11.4 | 0 B |
| a nested navigation menu's own popup moved the same way (kept panels) | 9.52–9.79 | 11.0–11.1 | 0 B |
| a select pressed open over its trigger, then closed with Escape (kept mounted; two frames) | 19.7–19.9 | 24.7 (and once 30.9) | 0 B |
| the arrow keys move a select's highlight | 0.43–0.45 | 0.61–0.69 | 0 B |
| the pointer moves between a select's options | 0.51–0.54 | 0.74–0.78 | 0 B |
| a select pressed open and an option clicked (two frames) | 22.3–22.5 | 27.7–27.8 | 0 B |
| a letter typed on a closed select's trigger, choosing | 1.49–1.51 | 2.44–2.49 | 0 B |
| the wheel over a select's list over its trigger (60 options) | 14.1–14.2 | 17.2–17.3 | 0 B |
| the pointer moves over a calendar with a range half picked | 3.18 | 4.17 | 0 B |
| arrow key to the next day of a calendar | 0.57 | 1.03 | 0 B |
| Page Down turns a calendar to the next month | 29.8 | 37.1 | 0 B |
| a date picker built on open, a day picked with Enter and removed (five frames) | 127 | 152 | 28,544 / 23,056 B |
| a digit typed into a combo box of 60 options, or erased | 17.0–17.2 | 19.7–19.8 | 12 B |
| the arrow keys move a combo box's highlight | 0.29 | 0.42–0.45 | 0 B |
| the pointer moves between a combo box's options | 0.32 | 0.42–0.51 | 0 B |
| a combo box opened by Down, an option chosen with Enter (three frames) | 18.7–19.0 | 22.8–23.2 | 0 B |
| the arrow keys complete an autocomplete's text with the highlighted option | 7.11–7.25 | 8.74–9.03 | 0 B |
| a letter typed into a menu's filter field (20 items), or erased | 7.68–7.80 | 9.54–10.1 | 12 B |
| the arrow keys move a filtered menu's highlight | 0.30–0.32 | 0.43–0.46 | 0 B |
| the pointer moves onto a stack of three toasts and off | 0.47 | 0.51–0.55 | 0 B |
| a toast swiped 30 px and let spring back (11 frames) | 3.04–3.10 | 3.91–4.17 | 0 B |
| F6 to a stack of three toasts, Tab to the first, through it and out (five frames) | 1.83–1.84 | 2.64–2.69 | 0 B |
| a toast's description changed | 3.21–3.23 | 3.68–3.74 | 88 B |
| a toast added, read out, timing out after a second and leaving (62 frames) | 6.03–6.06 | 7.74–8.22 | 4,840 / 4,376 B |
| arrow key moves a list box of 1,000 options, choosing | 0.51–0.53 | 0.69–0.74 | 0 B |
| Shift and an arrow extend a list box's selection | 0.46 | 0.68–0.76 | 0 B |
| Home and End across 1,000 options | 13.6 | 16.3 | 0 B |
| a letter typed in a list box jumps to an option (and 2 s of frames) | 18.2 | 23.3 | 0 B |
| Page Down in a virtual list box of 100,000 options | 7.9 | 8.4 | 0 B |
| End and Home across 100,000 options, rows made as they come | 10.8–11.8 | 13.3–14.7 | 0 B |
| Right expands a tree row of 20 children, Left collapses it | 20.9–21.0 | 24.4–24.7 | 7,728 B |
| a table of 1,000 rows sorted by a column, ascending then descending | 141–147 | 148–150 | 0 B |
| the arrow keys move up and down a table's column of cells | 20.0–20.4 | 21.1–21.5 | 0 B |
| typeahead: a letter matched in 1,000 labels (no frame) | 0.056 | 0.099–0.100 | 0 B |
| the text filter: a query matched in 1,000 options' text (no frame) | 49.1–49.8 | 61.5–65.1 | 0 B |

- **Presses and arrow keys** allocate nothing, as the allocation tests check. An arrow key walks the group's subtree to find the next item that can take focus, so it grows with the group: 1.2 µs for 100, and 1.5 for radios, which also set the value and restyle the two that changed.
- **A grouped check box** makes a new value array on each change, as a value that never changes in place must: 28 B on average, adding or removing one of a few values. The parent box's "all" is `AllValues` itself and its "none" is empty, so it allocates nothing; its time is restyling 100 boxes, and it moves between about 10 and 17 µs from run to run under both runtimes.
- **A moving progress bar** writes its text from a table of the culture's 101 percentages, so a value that changes every frame allocates nothing. The row is measured in a window of its own: next to two rows of 100 untouched boxes the same change cost 27 µs. That is paint, not layout. A change of size lays out in 0.13 µs there, as the clean rows hit their layout cache, but any frame that lays out repaints the whole window (see [Signals](architecture.md#signals)), about 56 ns per quad drawn: 11.4 µs for the 200 boxes. A bar's indicator could instead be resized in place, as the caret is moved, if the scene could tell that a grown quad changes no draw order. That is a change to how frames repaint, for a later phase. (The commit that added this row first gave layout's one-entry cache as the cause; a split of the frame by phase showed otherwise.)
- **Opening and closing** allocates what building and removing the part allocates; `Presence` itself allocates nothing per change.
- **Sliding panels** allocate nothing: the held size is a signal of a struct, the panel's height a bound style write, and each accordion item's one-value array is made once. Each family has a window of its own in the benchmark, as a frame that lays out repaints the whole window. A slide is a frame every 1/60 s: under 1 µs a frame for the collapsible. The accordion's frames are mostly layout and paint. Its column is laid out again each frame, as the items below the moving panels move, which costs about 160 ns an item: flex layout places a column's children again when one changes size. Split by phase (JIT), a change cost 28, 79 and 177 µs with 5, 20 and 80 items: layout 13, 30 and 104; paint 14, 47 and 72, growing with the quads on screen up to the window's height; the rest, the accordion's own work included, 1.3–1.6. Since the layout cache keeps a box's earlier answers (L1), the 20-item row takes 77–79 µs under JIT against 108, as an item's header and panel, boxes holding boxes, are no longer worked out again for each constraint the column asks them under.
- **Selecting a tab** is two frames, the arrow and then Enter. The kept panels swap by hiding, which lays out, and the indicator's box is read after layout and moved by a transform. With tabs of different widths the indicator is resized too, and the window lays out a second time in the frame: no more than 0.2 µs, as only the indicator and its parents are laid out again.
- **Typing into an input** makes one string per edit: the text the edit would leave, which `OnChange` is asked with and the signal then holds. Here every other step erases back to empty, which is the shared empty string, so a keystroke averages 12 B. A field that needs no string uses `OnTextChange` instead, and typing allocates nothing.
- **A calendar** allocates nothing once it is built. Turning the month tells each of the 42 days its date and writes its number into the text it has; its name for assistive technology is written as characters and made into a string only when it is read. Moving the pointer with a range half picked restyles the days that came in or went out. Building 42 days on each open of a date picker allocates about 680 B a day under JIT. The calendar's rows are one run each, made while other work ran on the machine.
- **A number field**, of doubles or of decimals, reads typed text as a number from the field's own characters and writes its value back into them through a span, so neither typing nor stepping makes a string. A held stepper is one `Ticker`, started again on each press.
- **Dragging a slider** moves its thumb by a translation, with no layout. Most of a frame's cost is the indicator, whose width changes and lays the window out. While one thumb of a range pushes the other, the indicator between them keeps its width (none), so those frames lay nothing out, and the range row is the cheaper one.
- **Dragging a splitter's divider** costs 1.8 µs a move with a line of text in each pane, and a step of an arrow key 1.9 (JIT, one run), and neither allocates. The two panes are laid out at their new sizes, so the cost follows what they hold.
- **An OTP field** makes one string per change, the code (36 B on average here, a five- and a six-character code in turn). A change rewrites the one slot's text in place, moves focus or keeps it, and selects the slot's character; each slot's bindings read the code, so all six run. An arrow key moves focus and the field's one Tab stop between two slots.
- **Scrolling a scroll area** costs what scrolling any view does, plus its parts following: the wheel over a plain view of 200 rows and over a scroll area of 200 rows differ by 0.1–0.9 µs (run against run, JIT and AOT). Most of the 10–12 µs is the repaint a precise scroll makes of a view with 200 rows of text. The view's state reaches the thumb in the same frame and moves it by a translation, so scrolling lays nothing out, and `Scrolling` is held by one timer per axis started again, so a trackpad's stream of events allocates nothing.
- **Resting on a trigger** costs 0.09 µs a move under JIT and allocates nothing: the window pointer handler takes the pointer's kind and position, finds it moved more than the 2 px jitter, and starts the rest timer again, a `Ticker` made with the popup.
- **A kept tooltip shown and hidden** is two frames, 2.2–2.3 µs, and allocates nothing. Showing it, the positioner's binding reads where the trigger is drawn and its own size, places it, and writes its insets, and the window lays out again in the same frame; hiding it, `Presence` keeps it a frame for its exit and then hides it, not removes it.
- **A tooltip built on each show** allocates 2.1–2.4 KB, what building its positioner, popup and text and removing them once hidden allocates (three frames). Keeping a popup mounted costs its nodes while closed and nothing per show; building it costs nothing while closed. A tooltip shown now and then needs neither.
- **The corridor** costs 0.13 µs a move: the pointer tested against the rectangle between trigger and popup and the quad toward the popup, its speed worked out from the last move, and the 40 ms intent timer started again. Nothing is drawn while the tooltip stays open.
- **A kept popover pressed open and closed with Escape** is two frames, 3.1 µs, and allocates nothing: it is placed, focus moves to its first focusable node and back to the trigger, and Escape marks it `Instant`, so it hides with no exit transition.
- **A view scrolling under an open popover** costs 1.7 µs a wheel step. Scrolling writes the trigger's window bounds, the positioner's binding places the popup again, and the window lays it out before painting: the popup never trails its trigger by a frame.
- **A popover built on each open** allocates 2.6–2.8 KB, its positioner, popup, title and button, over four frames with focus in and back.
- **A kept modal dialog pressed open and closed with Escape** is two frames, 6.8–7.0 µs, and allocates nothing. Opening adds its layer to the window's modal stack, which the hover state is worked out again against, and moves focus to its first field; closing takes the layer off and gives focus back to the trigger. The accessibility tree, narrowed to the dialog while it is open, is built when assistive technology asks for it, so this row doesn't include it.
- **Tab inside a modal dialog** costs 0.27–0.28 µs: the next stop is looked for from the layer's root rather than the window's, and the dialog and what holds it, which hold the old focus and the new, keep `FocusWithin` untouched.
- **The pointer moving behind a modal dialog** costs 0.08 µs a move and allocates nothing: the hit test passes over what is outside the layer, finds nothing, and nothing is hovered or drawn.
- **A modal dialog built on each open** allocates 3.3–3.6 KB, its backdrop, viewport, popup, title and three buttons built and removed, with focus in and back (three frames).
- **Swiping a drawer** allocates nothing. Each move writes the popup's transform, edited in place on its live layer, and the backdrop's opacity follows `Progress`; letting go starts the transform's transition back. The row is ten moves and the frames between them, then the transition: 35 frames in 7.4 µs. Swiping between snap points also finds the nearest point (over offsets on the stack) and moves the snap point's signal, in 6.7 µs over 45 frames.
- **A kept menu pressed open and closed with Escape** is two frames, 7.5 µs, and allocates nothing. It costs more than a popover (3.1 µs) because it holds the window while open: its modal layer goes on the window's stack and comes off again, as a modal dialog's does, and focus moves to the popup and back to the trigger. A context menu opened by a right press is the same work, placed against a point: 7.9–8.0 µs.
- **Moving the highlight** costs 0.54–0.55 µs an arrow key under JIT (once 0.79) and 0.61–0.67 µs a pointer move onto another item, and allocates nothing: focus moves to the item, and the list moves `Highlighted` and its Tab stop from the old item to the new one as it moves focus, rather than through a binding per item or an effect.
- **A submenu opened with Right and closed with Left** is four frames, 10.1–10.2 µs: the submenu is placed beside its item, focus moves into it and back, and the parent's item keeps its highlight throughout.
- **A letter typed in an open menu** costs 0.84–1.2 µs under JIT: the items' text is the collection's, so a search is the prefix match over it and the move.
- **Switching a menubar's menus** by moving the pointer onto the next trigger costs 3.8–3.9 µs: one menu closes and the next opens in the same frame, both without transitions (`Group`), and the bar's Tab stop moves with focus.
- **A menu built on each open** allocates 3.8 KB under JIT (3.4 KB under AOT): the popover, five items with their row entries, the modal layer, and their removal. An item's highlight is set as focus moves rather than bound, so it holds no state styles until it is first highlighted (see [the decisions](../decisions/components.md)). Each item costs about 300 B, where it cost about 520 B before the pickers and menus moved onto the building blocks.
- **Items from actions, and from a `NativeMenu`,** cost more as the menu is built and nothing after: the arrow keys allocate 0 B in each. The Mac skin's context menu of four, under JIT on .NET 10, allocates 1,912 B an opening with its shortcuts typed by hand, 2,240 with `MenuActionItem`, 2,760 over a `NativeMenu` kept by the app and 3,512 over one that a function makes each time, 752 of that the menu itself. A submenu made as it opens costs 32 B more than one made before. What an opening of a menu that uses none of it allocates is as it was, to the byte, and a test counts the bytes of an item. A menu that is built costs 80 B less than before, as the table of what its items do is made with the first item that needs it.
- **An alert opened by the value it is about** allocates 904 B from opening to gone in the Mac skin, as one opened by a flag does. What follows the value and what keeps the words are made once for the alert, not at each opening, and a test holds an alert whose message is a function to what one with plain words costs.
- **Moving a navigation menu to another panel** by a click is three frames, 12.3–12.5 µs, and allocates nothing: which way the new trigger lies, the kept panels swapped by hiding, the popup measured at the new panel's size and held at the old one, laid out again before paint, with the positioner placed for the new size; then the new size given, and both back to auto. Most of it is layout: the popup and its positioner are laid out twice in the first frame and again in each of the others.
- **Tab through an open navigation menu** costs 0.47–0.55 µs a key and allocates nothing: with the popup moved after its trigger, the window walks its tree recursively, taking the popup in after the trigger, rather than in its loop. Tab inside a modal dialog, which moves nothing, still walks in the loop.
- **A navigation menu built on each open** allocates 7,496 B under JIT (6,760 B under AOT): the positioner, popup and viewport, a panel of four links with its own arrow-key group, and their removal, over three frames. A link that doesn't close the menu takes the app's click handler as it is: wrapping it in one that closes the menu cost 288 B more for the four. A leaving panel's position and inertness are one binding: two cost 64 B more under JIT, 48 B under AOT.
- **Moving a nested navigation menu to its other trigger** with the pointer, from a link in its open panel, is two pointer moves and a frame and allocates nothing: 9.4–9.5 µs in place, 9.1 µs in its own popup. In place costs more because its viewport is in the parent's panel, so hiding one panel and showing the other lays out the parent's popup again; its own popup is laid out alone.
- **A kept select pressed open over its trigger and closed with Escape** is two frames, 19.7–19.9 µs, and allocates nothing. It costs about three menus (7.5 µs) for two reasons: it has 20 options to the menu's five, each about 0.9 µs to lay out and paint, and the list is placed by its chosen option's text, which must be laid out first, so the frame lays out and paints twice, about 5 µs (see [the decisions](../decisions/components.md)).
- **Moving a select's highlight** costs 0.43–0.45 µs an arrow key and 0.51–0.54 µs a pointer move onto another option, and allocates nothing, as a menu's does. An arrow key steps by index through the collection. The pointer's option is looked up by key, and the list moves the highlight and its Tab stop to it as it moves focus.
- **Choosing by a click** is the list opening and the option clicked, two frames, 22.8–23.2 µs, and allocates nothing: the value shows the option's text, kept from before and checked without making a string, and the record of the bars the opening's scroll shows is one dropped before.
- **A letter typed on a closed select's trigger** chooses an option in 1.5 µs: the collection's text matched, the value set, and the trigger's text written in place, with no option built.
- **The wheel over a list over its trigger** costs 14.4–14.6 µs a step with 60 options, and allocates nothing: the options moved, the list's place, height and offset worked out again, laid out and painted in the frame.
- **Typing into a combo box** makes one string per edit, the text (12 B on average here, as every other step erases to empty), and costs 17.0–17.2 µs with 60 options. The filtered collection matches each option's text against the query, folded once, into a list kept from one query to the next, and each option's hidden state asks whether its key is among them (`Matches`). That is a small part of it (the text filter's row matches 1,000 longer labels in 49 µs). Most of it is the list laid out and painted again, 49 options hidden or shown.
- **Moving a combo box's highlight** costs 0.29 µs an arrow key and allocates nothing: the next key found by index in the filtered collection, two options restyled (the list moves `Highlighted` from one to the other), the field's active descendant changed in the store's table, and the option scrolled into view, focus staying in the field. Before, the options were gathered in tree order on each key, 1.7 µs with 60. The pointer moving between options costs 0.32 µs: the combo box hears pointer moves itself, to say that the pointer moved the highlight and to clear it as the pointer leaves the list, and looks the option up by key.
- **Opening with Down and choosing with Enter** is three frames, 21.6–21.9 µs, and allocates nothing: the kept list shown, placed and highlighted on the chosen option, then the value set, the option's text (kept from before) written into the field, and the list closed.
- **An autocomplete completing** with the arrow keys costs 7.1–7.3 µs a key and allocates nothing: the field shows the highlighted option's text, kept from before, and lays out and paints again; the list stays narrowed by what was typed, so nothing is matched again.
- **Completing as you type** allocates nothing in `Inline`, as the text shown is the option's own string. In `Both` it makes one string, what was typed, to narrow by. Finding the option looks at one character of most options and reads each title in place, so it grows with their number. The list moves its highlight to the option found.
- **A picker of many options** costs what it shows. Each skin's list is a virtual one: a Windows combo box of 10,000 opens and closes again in 1.6 times the time one of five takes (24 µs against 15, JIT), and allocates nothing.
- **A menu's filter field** costs 7.7–7.8 µs a letter, one string for the query, and its highlight 0.30–0.32 µs an arrow key, against 0.54–0.55 for a plain menu's, whose highlight moves focus instead.
- **Moving through a list box** costs less than moving through a radio group does: 0.5 µs under JIT for an arrow key among 1,000 options, which replaces the selection and restyles the two options whose `Selected` changed, as the selection's readers subscribe one key each. Shift extends from the anchor at the same cost. Home and End scroll the far option into view, so their frame repaints the list. The Tab stop moves with focus, set on the old row and the new by the list as it moves focus.
- **A virtual list box** pages by what shows: Page Down finds the option a page on from the list's layout, the rows are rebound, and the selection moves, in 8 µs with 100,000 options. End reaches an option whose row didn't exist, which the list then makes by rebinding a row.
- **Expanding a tree row** flattens the tree again and makes its 20 child rows: about 15.5 KB for the 20, 770 B a row, where the first version took 33 KB, 1.6 KB a row (see [the decisions](../decisions/components.md)). Each row the list behaviour wires keeps one entry, which its bindings (selected; disabled, with a tree item's level and whether it is expanded) are handed, so none needs a closure, and the list's container hears presses and focus for all of its rows. Collapsing frees them and allocates nothing.
- **Sorting a table** is the app's: the table changes its descriptor, the app's memo hands back its rows sorted, and `For` moves the 1,000 rows into their new order, allocating nothing, as the sorted arrays are made once here. Most of its 141–147 µs is that move and the repaint of what shows.
- **The text filter** matches a query in 1,000 labels of about 30 characters, accents included, in 48–49 µs, under 50 ns a label, and allocates nothing: the query is folded once and kept while the same query is asked, and each label is folded into a buffer on the stack as it is matched.
- **Hovering a stack of toasts** costs 0.47 µs a move onto it or off it, and allocates nothing: the stack opens or closes, which is one state on its parts, and the toasts' time is paused, each keeping what is left, or the one ticker is set again for the soonest.
- **Swiping a toast** 30 px and letting it spring back is 11 frames, 3.0–3.1 µs, and allocates nothing. Each move works out the drag and its direction and writes the movement; the toast's transform binding reads it, and its live layer takes it in place, so nothing is laid out. Letting go puts it back.
- **F6 and Tab through a stack** of three toasts and out is five frames, 1.8 µs: focus to the stack, which opens and waits, into the first toast and through its close button, then back to where it was, once the window says where Tab would go.
- **A toast's description changed** is written in place and read out, and the string a screen reader is given is the 88 B.
- **A toast added and gone** builds its root, title, description and close button, with the handler that keeps a swipe its own, is read out, times out after a second and leaves: 4.8 KB under JIT (4.4 KB under AOT), and 6.0 µs over its 62 frames, most of which have nothing to do.
- **The first row needs a longer warm-up.** It first measured 327–366 µs under JIT, six times AOT's 63. With dynamic PGO off it took 57, and after three seconds of warm-up 46: under PGO a method passes through an instrumented stage before its optimized code is ready, and the first row of a process ran in that stage through half a second of warm-up. The bench now warms that row for three seconds. The other benchmarks' first rows may be affected the same way.
