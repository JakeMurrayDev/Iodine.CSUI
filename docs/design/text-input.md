# Input

## Input events: a union that does not box

C# 15 (.NET 11) adds unions. A `union Pet(Cat, Dog);` declaration lowers to a struct with one `object` field, so a struct case is boxed every time a union value is made: 24 bytes per event, measured. An event stream that must not allocate cannot use that form.

The language also accepts a hand-written union, and `InputEvent` is one:
- It is a struct marked `[Union]` that implements `IUnion`. It has a constructor per case and a `TryGetValue(out T)` per case.
- The cases' fields share one flat layout (positions, key, button, modifiers, a click count or a code point, a kind byte, and one string for the two cases that carry text: an input method's composition and a dropped file's path), so an `InputEvent` is 40 bytes. The string is a reference, not a box: no case is boxed to store it.
- The compiler's union patterns call `TryGetValue`. `switch (e) { case KeyDownEvent { Key: Key.Enter }: … }` matches without boxing and is checked for exhaustiveness like any union. `IUnion.Value` exists for the interface and does box; nothing in the framework calls it.
- On .NET 11 it implements the runtime's own `IUnion`. On .NET 10, where the language feature works but the types are missing, `src/Shared/UnionPolyfill.cs` supplies internal copies, so both builds compile the same patterns.
- It implements `IEquatable<InputEvent>`, so comparisons and collections never fall back to `object.Equals`.

The cases are the pointer (move, down, up, wheel, and a trackpad's pinch), keys (down, up), text (typed, and `CompositionEvent` while an input method composes), and the window (`PointerLeaveEvent`, `WindowFocusEvent`, `FileDropEvent`). `SignalWindow.Dispatch(InputEvent)` is one such switch over them. It returns whether anything took the event, so an app can give keys nobody took to its own shortcuts.

## Keyboard, focus, text fields and text areas

**Focus.** A window has at most one focused node.
- `.Focusable()` makes a node a Tab stop that takes focus when pressed. So does a click handler: a node with `.OnClick` is a button, which Tab reaches and Enter and Space click. `.Focusable(false)` takes that back, for a surface only the pointer uses, such as the backdrop behind a dialog. Pressing focuses the innermost focusable node under the pointer; pressing anywhere else clears focus.
- **Tab** and **Shift+Tab** walk focusable nodes in tree order, skip hidden subtrees and wrap at either end. They move focus only when no handler took the key. Which nodes they reach follows the [platform's conventions](building-blocks.md#building-blocks-platform-conventions-collections-selection-and-forms): every control on Windows and Linux, and on macOS only text fields and lists unless Keyboard Navigation is on in System Settings.
- `.KeepsFocus()` leaves focus where it is when the node is pressed. On a button it leaves Tab and the keys as they were, so a toolbar's commands act on the text one is in, and are still reached without a pointer.
- `node.Focus()` focuses a node. Called on a node that isn't in a window yet, it takes effect in the frame that first shows it, whether the whole window is new or only a part of it, such as a field that appears to rename something.
- `.OnFocus(focused => …)` hears gaining and losing it. A handler that throws stops nothing: focus is where it was sent, every other node has heard, and then the error goes to the boundary around the node, or to whoever moved focus.
- **Focus leaves what no one sees.** A focused node that is hidden, or in something hidden, that is removed, or that is inside a list row put aside, hears once that it lost focus. Focus goes to the nearest node around it that shows and can hold it, or to none, and Tab goes on from where it was.
  - A node that is removed hears of it just before anything it holds is disposed, so a field that saves as it loses focus still can: what an input method was composing is typed into it first. An error its handler throws goes to the boundary around what is removed, or else out of the next frame or input; the removal is finished first.
  - A hidden node hears of it, and focus moves on, at the next frame or input, so nothing typed reaches it. What is shown again by then keeps focus, and so does a node given focus while it was hidden, which is about to show.
  - Until then the app can move focus itself, and where it puts it is where it stays. The handler that hears of it can too, but not back into what is going.
  - Nothing is checked on frames that hide and remove nothing. Hiding a node asks each window whether focus is within it, a search of at most 64 numbers.
- **Where Tab goes on from.** What is hidden keeps its place in the tree, and what is removed leaves a place after the node before it. Tab goes to the next stop after that place, and Shift+Tab to the one before it, whatever came or went around it since. Focus moving anywhere else, or a press on nothing, ends it. A control that is disabled while it has focus leaves its place too.
- **The focus manager.** A window's focus lives in `FocusManager`, apart from the rest of `SignalWindow`. It holds:
  - the focused node and the nodes it is within, which carry the focus states;
  - the last 16 nodes that lost focus, where a popup gives focus back when its own target is gone;
  - letting go of nodes that are hidden, removed or freed and of rows put aside, and the place Tab goes on from then;
  - Tab order.

  The window tells it where input came from. It tells the window when focus moves, so that a held Space lets go, the caret blinks from the start, and text input and the accessibility tree follow.

> **Focus in what goes away: how it was decided.**
> - *Found: a hidden field went on taking keys.* Hiding changed only what is laid out and drawn, and a removed node was let go of without hearing it, so typing changed a field no one saw, and what it was to save as it lost focus was lost.
> - *Chosen: what hides or removes a node says so,* over looking at the focused node each frame. Only a change that can hide a node costs anything.
> - *Chosen: a removed node hears of it before its owner is disposed, and the rest waits for the frame.* Its handler needs its signals and its text. Where focus goes waits, as the code that removed it often moves focus next.
> - *Chosen: focus goes to what is around it, not to the next stop.* Moving to a neighbour would read out something the person didn't ask for, and a field that appears would open the on-screen keyboard. Tab goes on from the place instead, as browsers have it.

**Key routing.** A key goes to the focused node's `.OnKeyDown` first, then to each ancestor's, until a handler returns true. With nothing focused, only the root is asked. Text typed (`.OnTextInput`) follows the same path; when no handler takes it and one of them moved focus into a text field, that field types it, so a menu trigger that opens a search box on a letter loses nothing. A text field handles its own keys before its handlers see them, and passes on the ones it does not use: **Enter**, **Escape**, **Tab** and unknown shortcuts. A text area keeps **Enter** for a new line.

**Activation.** A focused node with a click handler is clicked by **Enter** and **Space** that no binding or key handler took, as a native button is: Enter clicks it, and Space clicks it when let go, in its `Active` style while held. A held key clicks once. Focus moving away, or the node being disabled, while Space is down cancels the click. Like Tab, this is the window's default for a key nobody wanted, so a node's own `.OnKeyDown` can give Enter another meaning (a row that selects on click and opens on Enter). Neither key clicks with a modifier, in a text field, or on a disabled node. A button needs only `.OnClick(…)`.

**Pinches.** `.OnPinch(p => …)` hears two fingers pinching or spreading, on a trackpad or [on the screen](#fingers). The innermost node under the pointer whose handler takes the pinch as it begins hears the rest of it, wherever the pointer goes, until the fingers lift; each event's `Scale` is the factor since the last, so their product is the zoom. A pinch's `PinchEvent` and a scroll's `Phase` (fingers, or the momentum after they lift, where the platform says) ride in fields the union already has, so it is still 40 bytes.

**Hover under a still pointer.** `.OnHover(on => …)` hears the pointer come and go, and also a node built, moved or freed under a pointer that hasn't moved: the window works out what is under the pointer as it paints, and tells the handlers at the end of that frame. A trigger built under the pointer then hears it at once.

**Pointer capture.** A mouse's press on a text field, or any on a node with `.OnMouseMove`, captures the pointer until release, so a drag keeps reaching it outside its bounds. `.OnMouseMove` only follows the pointer: it doesn't own the drag, and a view around the node may scroll under it. The framework's own libraries may not use it (a banned API); they take drags with `.OnPan`.

**A press ends once.** Every node a press goes through hears `.OnMouseDown`, and then `.OnMouseUp` once: as the button comes up, or earlier, with `IsCanceled`, when the press became something that isn't the node's. That is a view scrolling, another node's pan or long press, a pinch, something picked up, a second button of the same pointer going down, the platform taking a touch back, or the window losing focus. A handler that started something on the press stops it there, and does what letting go would do only when the press wasn't canceled. A press that was canceled is no click, and only the primary button clicks.

**Drags have one owner.** Three things can want a drag: a node with `.OnPan`, one that can be picked up (`.Draggable`), and a view that scrolls, for a finger or with `.DragScroll()`. A press notes the ones it went through, up to a text field or selectable text, which keeps a mouse's drags for selecting. Nobody has the drag until the pointer has moved 4 px. It then goes to the innermost that is dragged the way the pointer mostly went, judged in the node's own turned space:
- `.OnPan(handler, along)` is asked with `PanPhase.Began` and returns true to take it, as `.OnPinch` does. One that returns false is asked again with each move while nothing else takes it. `along` limits it to one axis, so a page scrolls under a finger that started on a slider. `PanEvent` has how far the pointer moved and how fast, in the node's own pixels.
- A view already at its end that way is passed over while something else goes that way, so a list at its top hands the drag to the drawer around it. The choice is made once: a drag isn't handed over midway.
- Where one pan alone wants the drag, and nothing the press went through wants a click or a long press, it begins with the first move, with no 4 px to make up.

The owner hears every move until the button comes up, wherever the pointer is, then `Ended`, or `Canceled` if the press was cut short.

**Long presses.** `.OnLongPress(handler)` is called when the button has been down for 500 ms within 10 px of where it went down. The innermost whose handler returns true has the press: no drag, no click. A `.Draggable` node inside a view that scrolls by dragging is picked up by a finger this way, since dragging it scrolls; a mouse picks it up by dragging, as ever.

> **Drags: how they were decided.**
> - *Chosen: the window decides, from what the press went through.* Each control used to hear the press and the moves and decide for itself, and a view that scrolls didn't know of any of them. A finger that scrolled a page from a slider changed its value (50 to 75) and left it following a mouse with no button held; from a number field's stepper, it left it stepping after the finger lifted (7 to 41 in two seconds). Flags between controls would need each to know the others.
> - *Chosen: a handler returns true to take the drag*, as a pinch's does, over an object with `Claim()` and `Reject()`. A control that can't say yet refuses, and is asked again.
> - *Chosen: `OnMouseUp` with `IsCanceled`, over a new event.* A handler that forgets to look still stops what the press began. Forgetting a second event would leave a button stepping for good, which is the mistake above.
> - *Rejected: handing a drag over midway,* as nested scrolling does in browsers. Each owner would have to give back a drag it has acted on.

**Text fields.** `TextField(signal, placeholder)` is a single-line field bound both ways to a `Signal<string>`. `TextField(text, placeholder, changed: span => …)` reports each edit as a span of the field's own characters, so typing makes no string. The span is good until the handler returns, whatever text the handler makes: memory outgrown meanwhile is freed after it (`NativeBuffer.Hold`).
- The caret moves by grapheme cluster, so an accent and its letter, a surrogate pair or a joined emoji family is one step and one deletion (`TextBoundaries`, from the runtime's grapheme data).
- Word moves and deletes: **⌥** on macOS and iOS, **Ctrl** elsewhere. Line moves: **⌘←/⌘→** on macOS and iOS, **Home/End** everywhere.
- Selection by **Shift** with any move, by dragging, a double click (word) or a triple click (line). `node.Selection` reads it, `node.Select(anchor, caret)` sets it. A binding that reads it runs again in each frame in which it changed.
- Cut, copy, paste and select all with **⌘** on macOS and iOS, **Ctrl** elsewhere, through the host's clipboard (or the window's own, `SignalWindow.Clipboard`). Pasted line breaks and tabs become spaces.
- Undo with **⌘Z**, redo with **⌘⇧Z** (**Ctrl+Z**, **Ctrl+Shift+Z** and **Ctrl+Y** elsewhere).
- **Its width** is its column's or its grid cell's, as a box's is. Where nothing gives it one, as in a row, it is 240 px wide (an area 320), or narrower where there is less room. What it holds never changes that, so a field doesn't grow as it is typed in.
- The field is a focusable box holding a text node, so it is styled like any node: `TextField(name).W(280).Bg(…)`. Its colours come from its theme (`TextFieldColors.FromTheme`) and follow it when the theme changes, a theme provided to its subtree included; a background or border the app sets on the field stays. Focus shows on the border, which gets the colour it had back as focus leaves. Pass `colors:` to fix them instead.
- Its characters live in the text arena like any text node's. An edit composes the new line in the store's scratch buffer and copies it into the node's run. The caret and selection are drawn as two quads during the field's paint, under and over its glyphs. A line wider than the field scrolls to keep the caret in view.

Typing, moving the caret and drag-selecting allocate nothing, enforced by the zero-allocation gate. A field bound to a `Signal<string>` makes one string per edit for its signal, by design.

**Read-only fields and a limit.** `.ReadOnly()` or `.ReadOnly(() => …)` on a field or area keeps its caret, selection and copy, and refuses every edit; it holds the `ReadOnly` state and says so to assistive technology, and while it is read-only no input method opens over it. `.MaxLength(n)` counts graphemes of the text an edit would make: typing past it is refused, a paste is cut to fit, and a joiner typed at the limit, which makes no new grapheme, is let in.

**A field that commits.** `.Commits(value, commit)` makes a field or area edit something the app keeps elsewhere, such as a property of an immutable record. The field shows the value and holds the draft; `commit` gets the finished text.

```csharp
TextArea(placeholder: "Add a note", rows: 4).Commits(() => payment.Value.Notes, text => payment.Value = payment.Value with { Notes = text })
```

- **When.** As focus leaves, on **Enter** in a field of one line, when the form around it is submitted, and when the field is removed or its window closes. Only a text other than the value is committed. Enter goes on to the nodes around the field afterwards, so a form can submit. A window that stops being the active one commits nothing.
- **Escape** takes an edited field back to the value. With nothing to take back it goes on, so a dialog closes.
- **What was kept shows.** After a commit the field shows the value again, so an app that trims the text, or refuses it, shows what it kept. If `commit` throws, the draft stays. Where the field is going, there is nothing left to hold it: the error goes to the boundary around the field, or else out of the next frame, and everything else that goes with it still does.
- **A value that changes elsewhere** shows, unless the field holds a draft. Then what the person types stays and is committed over the new value, and Escape shows the new one.
- **In a form's field** a draft with an error isn't committed: it stays with its error, and Enter goes no further. A check that takes time isn't waited for: the draft is committed on what is known as focus leaves. To check the draft, bind the field to a signal, which then holds it, and read that signal in `Validate`.
- **A check of the value refuses no draft.** Where `Validate` reads what the app keeps and not the draft, what it finds is about the value there was before, which the draft may put right. The draft is committed, and the new value checked. What a server said of a field (`Form.Report`) is over in the same way once the person edits it.
- **In a virtual list's row** a draft goes to the item it was typed for, as the row is given another. A draft that is refused is dropped then, as the item it is for has no field any more.
- **Cost.** The draft is the field's own text, compared only when it is finished, so typing allocates nothing. A commit makes the one string it hands over.
- **Not for** a dialog that can be cancelled, as the field commits when the dialog goes, nor for a number field or a combo box, which finish their text themselves. Outside a virtual list, build the field anew for another record, so that a draft goes to the record it was typed for.

> **Decisions for a field that commits**
> - *Chosen: something a field does, not another field.* Every skin's field can do it, with the options it has already.
> - *Chosen: what the person types wins over a value that changes meanwhile.* Taking the text away loses work the person can see; the other value can still be had with Escape.
> - *Chosen: a draft is committed as its field goes.* Choosing another record often removes the field before focus leaves it, and the draft would be lost. It is handed over while what the app's functions read is still there.
> - *Chosen: the check runs before the commit.* Focus leaving is also when a form validates a field. The field is validated first, and once.
> - *Changed: only an error about the draft refuses it.* Any error the field had did, so a field whose value was wrong, or that a server had refused, took no other text for good. What `Validate` read says which it is about: the signal that holds the draft, or not. A field whose app hears each edit through `OnTextChange` is taken to check what it heard.
> - *Chosen: a submit commits the drafts in its form.* A click and Enter did so already, by moving focus or through the field. A submit from code, as by a menu or a timer, sent the value from before. A word an input method is in the middle of stays with it.

**Password fields.** `SecureField(signal, placeholder)` and `SecureField(text, placeholder, changed: span => …)` are fields whose text is never drawn:

```csharp
var password = Signal("");
var shown = Signal(false);
Div().FlexRow().Gap(6).Children(
    SecureField(password, "Password").W(220).Revealed(() => shown.Value),
    Div().OnClick(_ => shown.Value = !shown.Value).Child(Text(() => shown.Value ? "Hide" : "Show")))
```

- **A mask a grapheme.** The field shows the platform's mask character (`PlatformConventions.MaskCharacter`: • on macOS, ● elsewhere) for each grapheme, and its own characters are never shaped. `.Revealed(…)` shows them while it holds, for a show-password button, with the caret where it was; shaped then, they are kept out of the word cache, and cleared where they lay once hidden, as are the field's characters when it is freed.
- **Nothing leaves it.** Copy and cut are refused, and no undo history is kept. Its listeners and its signal hear the text, as a plain field's do.
- **The OS's password input.** It asks the host for password input (`TextInputKind.Password`): no input method or suggestions, and on macOS secure keyboard entry while it has focus, so other apps can't read the keys.
- **To assistive technology** it is a password field whose value is the mask, never the text.

**Edit commands as actions.** `Edit.Cut`, `Copy`, `Paste`, `SelectAll`, `Undo`, `Redo` and `Delete` are [actions](services.md#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes) that the focused field, area or selectable text handles itself, and a selectable list handles select all and copy. So `window.CanDispatch<Edit.Undo>()` says whether undo applies where focus is, and `NativeMenuBar.Edit()` enables each item by it. The keys still do what they did; a keymap file names them `edit::Cut`, `edit::SelectAll` and so on.

**Text areas.** `TextArea(signal, placeholder, rows)` and `TextArea(text, placeholder, rows, changed: span => …)` work like the fields but hold many lines. Text wraps at the area's width, and the area scrolls: with the wheel, and to keep the caret in view after a key or an edit. `rows` sets the height in lines, and `.H(…)` overrides it. With `.H(Length.Auto).MaxH(160)` the area grows with its text, up to 160 px here, and then scrolls. To have **Enter** send rather than start a line, give it to the handlers with `.PassKeys(…)`.
- **Enter** starts a new line. Pasted line breaks of any kind become line feeds, and tabs stay.
- **Up** and **Down** move by visual line and keep the caret's column across shorter lines. **Page Up** and **Page Down** move by the visible height.
- **Home** and **End** go to the ends of the visual line, **⌘↑/⌘↓** (Ctrl+Home/End elsewhere) to the ends of the text. **⌥↑/⌥↓** move by paragraph.
- **Caret affinity.** Where a line wraps, the end of one line and the start of the next are the same index. The caret remembers which one it is at, so **End** leaves it at the end of the line it was on and a click past a line's end puts it there.
- A triple click selects a paragraph. Text that ends in a line break ends on an empty line, where the caret goes after it.

**Undo.** Each field and area keeps its own history, made at its first edit.
- **Grouping.** A run of typing is one step, as on macOS. Backspacing over what was just typed shrinks the step instead of starting another. Consecutive Backspaces join, and so do consecutive Deletes. Moving the caret, clicking, cut, paste and focus changes end a step.
- **Undoing** puts back the text and the selection as they were before the step. Redo is lost at the next edit.
- **Limits.** The newest 200 steps and 64K characters are kept, oldest dropped first. Steady typing allocates nothing. A run of typing or erasing that reaches the limit drops older steps and keeps growing: it once wrote the next character into the step the limit had just moved, so undoing lost it.
- Setting the text from outside (code or the bound signal) starts the history over.
- **Around a field.** While it has steps, undone ones too, the field keeps the undo and redo keys and actions. With none it lets them go on, to [the app's own history](services.md) if there is one.

**Completing what is typed.** `field.Completes(typed => …)` gives a text field of one line the whole text for what was typed at its end, or null. The field shows it with what was added selected and the caret where the person types.
- **One edit.** The function is asked before the edit is made, so the filter, the listeners and the bound signal hear the completed text once. If the filter refuses it, the field asks about the typed text alone.
- **Not asked** as text is erased, pasted, composed or typed before the end. Backspace therefore takes the added part off, and it stays off until more is typed.
- **Undo.** Typing over the added part goes on with the same step, so undoing takes back a run of typing with its completions.
- **Cost.** What is typed is read as a span and the text shown is the function's own string, so a field that completes from a list allocates nothing.

**Input methods.** While an input method composes (Japanese, Chinese, Korean, or an accent from a dead key), its text in progress shows in place of the selection, underlined thinly, with the part it is converting underlined thickly. This is the desktop's way. [On Android](android.md#typing) every word is typed through one, so there it is the field's text at once.
- **Not text yet.** The text in progress is not the editor's text: `node.Text`, the bound signal and `changed` don't see it, and undo skips it. The keys are the input method's while it composes.
- **Committing.** The result arrives as typed text, which replaces the text in progress and is one undo step. Losing focus while composing keeps what was composed. An empty composition cancels.
- **A value set from outside cancels it.** A screen reader, Voice Control or an autofill tool setting the value through accessibility ends the composition first, as typed text does, so the new value replaces the text without it. Before, the editor kept offsets into the longer text, and reading the text, the next accessibility update and blurring all threw. Code that sets the text or the rich text ends it too, even with the text the field already has. An effect or a binding that writes back what was typed is the one exception: it does so after every key, and nobody could compose in its field.
- **A field that is disabled while something is composed in it** keeps that as typed, and takes no more, also if it keeps the focus.
- **Offsets.** `Text`, `Selection` and `Formatting` all leave the text in progress out, so an offset means the same in each: `Selection` is where the result will go.
- **Placement.** The input method's candidate window opens under the caret's line, at the caret, and follows it across lines.

**What goes with words.** `node.TextBounds(start, length, ancestor)` is the box around a stretch of a field's, an area's or a text node's characters, read as a signal: for a toolbar over the selection, a comment in the margin, a mark behind a match. It moves with edits, formats, wrapping and the field's own scrolling, in the same frame as the text.
- An offset is a number, so the app moves its own: `FilterEdits` hears each edit, undoing and redoing too, before it is made. Text an input method is composing moves what comes after it without counting in the offsets.
- *Rejected: marks the framework keeps.* Where a mark goes when its words are cut, when text is put in at its edge, and when that is undone are the app's decisions, and few apps make the same ones.

**A long text in a scrolling page.** An area with a height of `Length.Auto` is as tall as its text, and the view around it scrolls. Moving the caret, typing, undoing and composing scroll that view to the caret's line, as they do the area's own. Before, the caret went on out of sight. An app that calls `Select` says itself what to show. Tab into a text taller than its view shows the line the caret is on, not the text's start.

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
doc.Formatting.Change(static f => f with { Size = 24, Flags = f.Flags | FormatFlags.Bold });   // both, as one undo
foreach (var run in doc.Formatting.Runs) Save(run.Start, run.Length, run.Format);
```
- **Formats are differences.** A `TextFormat` holds only what a stretch changes from the area's text style: flags, and a size, colour and family that are unset by default. Text with none follows the area's style and theme as plain text does.
- **Typing** takes the format of the character before the caret; at the start of a paragraph, of the paragraph's first. A command with nothing selected sets the format of what is typed next, until the caret moves. Typing over a selection takes its first character's format.
- **Commands.** `Toggle`, `Set`, `SetSize`, `SetColor`, `SetFamily` and `Clear` act on the selection, and `Change` gives each stretch of it the format a function makes of its own, for a command that sets several things; **Primary+B**, **I** and **U** toggle bold, italic and underline. `Has(flags)` says whether all of the selection has them, for a toolbar's state. Pressing a toolbar button takes focus from the area, but the area keeps its selection, so the button applies its command and calls `Focus()` on the area to give focus back.
- **Bindings.** `Has`, `At`, `Typing` and `Runs` are read as signals, like `Selection`: a toolbar's button bound to `Has(FormatFlags.Bold)` is pressed while the caret is in bold text. They are told once a frame, before the layout, and only when a binding reads them: an editor nobody watches pays for a lookup an edit.
- **Undo.** A command is one step, `Change` included, however many things it sets. An edit's step keeps the formats of what it removed, so undoing a deletion puts the text back as it was.
- **Copy and paste** within the app keep formats. A copy also puts HTML on the clipboard, each run a styled `span` and each paragraph a `p`, so a word processor, mail or a browser pastes it formatted, as much of it as that app's own paste setting keeps. Text from other apps comes in plain, in the format typing would take.
- **Lines** are as tall as their largest text needs above and below the baseline, and the caret, clicks, selections and scrolling follow each line's own height. A word whose format changes partway is shaped in parts in each part's font, but a line still breaks only where the text allows.
- **Storage.** The formats are two arrays beside the characters: where each run starts, and its format's number in a table the area keeps. An edit rewrites a few numbers and makes no objects. Shaping goes run by run, and an edit or a command that changes the font or size reshapes only the paragraphs it touches, as in a plain area; one that changes only colours or lines repaints.

`bench text` measures the same 200 paragraphs with each opening in bold, every fifth at a larger size, and an italic and a coloured stretch in most (1,200 runs):

| operation | JIT µs | AOT µs | allocated |
|---|---:|---:|---:|
| keystroke in the plain text area, frame included, for comparison | 97 | 119 | 0 B |
| keystroke in the same text with formats, frame included | 114 | 138 | 0 B |
| bold on a selected word, then off, frame included | 90 | 114 | 0 B |
| a colour on a selected word, then none, frame included | 70 | 93 | 0 B |
| copy all of the formatted text, as text and HTML | 157–163 | 289–301 | 420 KB |
| &nbsp;&nbsp;shaping all of the formatted text in its runs, for comparison | 1,480 | 2,122 | 0 B |

## On-screen keyboards

`Traits` says what a field holds, for a system that helps with typing it. On an iPhone or iPad it chooses the keyboard, what the return key says, capitals and correction, and has the system offer a saved address, a password or the code from a message. On Android it does the first four. A desktop has no use for most of it.

```csharp
TextField(email).Traits(TextContent.Email, returnKey: ReturnKey.Next)   // the keyboard with @, no capitals, no correction
TextField(amount).Traits(keyboard: TextKeyboard.Decimal)
TextField(query).Traits(returnKey: ReturnKey.Search).OnKeyDown(e => e.Key == Key.Enter && Search())
```

- **What it holds is usually enough.** The rest follows from it, and each other value overrides what follows. A headless number field asks for a number pad, or for digits with punctuation if it can be negative, as a pad has no minus; a one-time code field for the code.
- **Return is Enter.** If nothing takes it, `ReturnKey.Next` goes to the next field, and any other ends typing in a field of one line.
- **Only typing brings the keyboard up.** `OnTextInput(handler, keyboard: false)` is for a list that finds an item by its first letters: it hears a hardware keyboard and leaves the one on the screen away. Lists, menus and selects do so.
- **The caret's line stays clear of the keyboard,** with 20 px under it where the system puts a handle there.

`PasteButton` makes any node a button that pastes. A press reads the clipboard; on iOS the system's own button does, as [only that isn't asked about](ios.md#pasting).

```csharp
Div().Px(14).H(40).Rounded(10).Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
    .PasteButton(item => address.Value = item.GetString()).Child(Text("Paste"))
```

> **On-screen keyboards: how they were decided.**
> - *Chosen: traits as one value that a field holds,* over a method for each. The keyboard, capitals and correction belong together, and a field that only says "an email address" gets them right.
> - *Chosen: names of our own for what a field holds.* UIKit's, Android's and HTML's lists differ; ours has what a form on any of them asks for.
> - *Chosen: `PasteButton` on a node the app styles,* over a component. The core has no looks, and iOS takes a background, a text color and corners from any.

## Fingers

Where a platform tracks each finger itself, every pointer event says which one it is of: `PointerId` counts them from 1, the lowest number that is free. 0 is the mouse, a pen, or the one touch a desktop reports as its pointer. SDL sends that touch as a finger too, which is passed over there, or a tap would click twice. Each has a press of its own (`PointerPress`: the nodes it went through, its click count, the contest for its drag, its long press), so two buttons can be held at once and a list scrolled while one is. A window makes a pointer's record at its first press and keeps it, so fingers allocate nothing once warm. No finger is the main one. What a window has one of is guarded where it is: a scrollbar being dragged, something carried, text being selected with the mouse, a pinch.
- **Together on one node.** A finger that lands in a node another finger is dragging joins that drag and presses nothing; one that was down already joins as it begins to drag the same node, or something in it. A view follows the middle of the fingers on it. As one joins or leaves, the middle jumps, and the drag is counted from as far away, so neither the view nor its speed jumps. It coasts when the last lifts. A node that pans follows its first finger alone. Two pointers of different kinds, such as a finger and a pen, don't drag one node together.
- **A pinch.** Two fingers down on the same node with an `.OnPinch` hold off their drags and long presses until it is known what they do. Their distance changing by 8 px (16 while only one has moved) is a pinch, their middle moving 4 px leaves them to drag, whichever comes first. The pinch is offered innermost first, at their middle; the node that takes it ends both presses, even one that was scrolling, without coasting. A third finger that scrolled with them goes on. Either finger lifting ends it. The one left can scroll or pan from where it is, and clicks nothing. Only fingers pinch.
- **What a finger does otherwise than a mouse** (`PointerKind.Touch`, on any platform). It hovers nothing, and what the mouse had left hovered isn't as a finger lands. Focus moves, a caret is put and a double tap selects a word as the finger lifts from a tap, not as it lands: a scroll that begins on a field neither focuses it nor brings up a keyboard. A tap elsewhere clears focus. It doesn't select by moving, so a field or selectable text leaves the drag to what is around it, and a text area taller than its box scrolls its own text first.
- **When it happened.** Events wait for a frame, some longer than others. `InputTime` holds when the one being delivered happened, where the platform says, and speeds are measured by it. `TapCounter` counts a finger's taps for a platform that doesn't: the next within 350 ms and 40 px of the last.

### A trackpad's fingers

Where the platform says when a trackpad's fingers are laid down and lifted, and leaves the momentum to the app, as iOS does, they have a drag of their own (`SignalWindow.Trackpad.cs`). A scroll's `Phase` is then `Began`, which may come before they move, `Changed` and `Ended`, which has the fingers' `Velocity`.
- **Only scroll views want it.** The first that can go that way has it until the fingers lift. It follows them, stretches at its end, coasts and springs back with the code a finger's drag uses.
- **`.OnScrollWheel` comes first where it is further in.** A node that takes the wheel, such as a map that zooms, is asked before the view around it and after a view inside it. If it had the last scroll, it hears the fingers lift.
- **On macOS** the system scrolls on for the fingers, and views only follow, as before.

### Pens

A move, a press, a release and a pan have a `Pen` (`PenInput`) when a pen made them, and `null` when a mouse or a finger did.
- **A sample** (`PenSample`) is the tip's place, the pressure from 0 to 1, how the pen leans (`Altitude`, `Azimuth`), how it is turned (`Roll`), how far away it hovers, and when. What a pen can't tell stays at a pen held upright that presses with 0.5.
- **`Samples`** are all since the event before, so a stroke through them is as smooth as the hand drew it. **`Predicted`** are where iOS expects the tip next: draw them after the stroke and leave them out with the next event.
- **`.OnPenGesture`** hears a double tap on the pen's side, or a squeeze, with what the person chose for it to do (`PenAction`). The hand makes them away from the screen, so they belong to no node under the pen: the newest handler in the window has them first, as with `.OnWindowKeyDown`.
- **A hand that rests on the screen** leaves the pen alone. The pen neither pinches with a finger nor joins what one drags. While a finger pans a node, a pen's pan on the same node waits until the finger lifts.
- **Tablets on a desktop** come from SDL, which tells place, pressure and lean one after another. `PenTracker` puts what belongs to one moment into one sample, and the moves between two frames into one event. A button on the pen's side is the mouse's, and the other end is an eraser (`IsEraser`).
- **Whether a pen is like a finger or a mouse** is the platform's: `PlatformConventions.Touches(pointer)` says so for a press. On iOS and Android a pen scrolls what it drags; on a desktop it selects and drags. Hovering, it is always like the mouse.

A window fills the same `PenInput` for every event, so a pen that draws allocates nothing, and a mouse's event has one more reference that is null.

> **Pens: how they were decided.**
> - *Chosen: a reference in the events, over fields for pressure and lean.* Six numbers for each of up to a dozen samples don't fit an event that has to stay small, and every mouse move would carry them. The cost is that a handler copies what it wants to keep.
> - *Rejected: SDL's own mouse events for a pen.* They have no pressure, and come beside the pen's, so each press would be heard twice.
> - *Rejected: reporting a tablet's pen as `PointerKind.Touch`.* Everything written for fingers would have worked at once, but an app couldn't let only the pen draw while fingers scroll, which is what iOS's own setting asks for.

> **Fingers: how they were decided.**
> - *Chosen: one record per pointer, over one press that passes from finger to finger.* With one, a second finger ended what the first was doing, which is what the window did before: holding a button stopped a scroll beside it.
> - *Chosen: a second finger joins a drag and presses nothing.* As a press of its own it would click a row in the list it helps to scroll, or drag a view nested in it the other way.
> - *Chosen: pinches from the window's own fingers, over the platform's recognizer.* A recognizer beside the window decides by itself, so a pinch and the scroll under it would both have the fingers.
> - *Chosen: every scroll view scrolls under a finger,* without `.DragScroll()`, which adds the mouse. A finger has no wheel: with the view asking for it, a long menu or select couldn't be scrolled on a phone unless its skin had thought of that. What can be picked up in a view that scrolls then waits for a long press, as on a phone.
> - *Chosen: focus as a tap lifts, on desktops with a touch screen too.* It is a finger's nature, not a phone's: moving focus as it lands left every scroll from a form with a field focused.
