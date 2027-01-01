# Layout: lengths, wrapping, grids, aspect ratios and virtual lists

**Lengths.** A width, a height, a limit or a flex basis is a `Length`:

| | Is |
|---|---|
| `240` or `Length.Px(240)` | logical pixels |
| `Length.Fraction(0.5f)` | a part of the parent's inner size, 1 for all of it; `Length.Full` |
| `Length.Text(104)` | logical pixels at the usual text size, longer by as much as the person asks for larger text |
| `Length.Auto` | as large as the content or the container makes it |

- **Text lengths** are for boxes that hold text of a known length: a column of dates, a label beside a field. At 150 % `Length.Text(104)` is 156 px, which is what the same words of up to 20 px then take. `GridTrack.Text(104)` is a track of that size. `FixedTextSize()` doesn't stop one growing: give a box whose text stays the same size a length in pixels.
- **Padding, gaps, margins and insets** are numbers of pixels, not lengths.
- **What a text length costs.** Nothing where there is none: layout reads the text size only when it meets one. When the person changes the setting, everything is laid out again in the next frame, rows kept aside by a list too. All text changes size then anyway.

- **Bound lengths.** Every size, limit, flex basis, padding, margin, gap and inset takes a function as well as a value, and follows what the function reads: `.W(() => width.Value)`, `.Top(() => line.Value * 20)`. A later call takes only what it sets from an earlier one.
- **What a bound inset costs.** A box out of the flow that moves has its container placed again, 0.2 µs beside 1,000 rows, and neither what it holds nor what is beside it is laid out. The window repaints, though: 80 µs for 420 texts. A bound `Transform` moves the same box in 0.15 µs, as it is drawn already, so it is for what moves every frame.

> **Decisions for lengths**
> - *Chosen: layout works out text lengths.* A binding to the setting for each cell of a table is a subscription and a closure a cell, and it runs before each layout that follows a change. The tree knows the text size once.
> - *Chosen: `Fraction` rather than `Percent`.* It takes 0.5 for a half, and a name that says percent had people write 50.
> - *Rejected: a way of its own to place a moved box.* One that kept the sizes of the boxes around it, which it is no part of, took 0.05 µs off the 0.2, in a frame that repaints.

**Wrapping.** `.FlexWrap()` lets a flex container break its items onto several lines; `.FlexWrapReverse()` stacks the lines the other way.
- **Breaking.** Items go on a line until the next would pass the container's inner size (its own if set, else the most it may be). Each line then grows and shrinks its own items, and aligns them with `JustifyContent`.
- **Lines across.** A line is as tall as its tallest item. A single line fills the container. Several share whatever space is left by `AlignContent`: `Stretch` (the default, as in CSS), `Start`, `Center`, `End`, `SpaceBetween`, `SpaceAround`. `AlignItems` and `AlignSelf` then place items within their line.
- **Gaps.** `.Gap(n)` sets both gaps. `.GapX(n)` is the gap between columns and `.GapY(n)` the gap between rows, so in a wrapping row `GapX` separates items and `GapY` separates lines.

**Baselines.** `.ItemsBaseline()` puts the items of a row with their first lines of text on one baseline, so a label lines up with the larger text beside it. `.SelfBaseline()` puts one item there, with any others that ask, while the rest follow the row.
- **Where an item's baseline is.** A text's is its first line's, where it is drawn, so its font, its line height and its padding count. A box's is that of the first thing in it: in a column the first child, in a row the items on that row's own baseline or else the first. A box with no text, an image, a canvas and a grid stand on their bottom edge, as an image does in a line of text.
- **How tall the line is.** A line is as tall as the most any item reaches above the baseline plus the most any reaches below it, so it can be taller than its tallest item. Each line of a wrapped row has a baseline of its own.
- **Columns and grids** take it as `Start`.
- **What it costs.** Only a row that asks looks for baselines. A box in it that holds others is laid out once more to find its first line, moving nothing, and keeps no record of it.

**Text with a most width.** A text that comes out wider than its `MaxW` is measured again at it, so it is as tall as the lines it wraps to. It takes the limit after its own width, as in a browser, so two texts of at most half a row each start from what they would like to be. A box with a `MaxW` gives that width to what is in it from the start, and comes out as wide as the longest line. It is laid out once, however deep such boxes stand in each other; only a grid whose columns come out wider than its limit sizes them twice.

**Equal shares.** `.Flex1()` starts an item from nothing and gives it an equal share of what the fixed items leave. A box as long as its content has nothing to leave, so it counts what such an item holds too, as a browser does, and then shares that out.

**Growing and shrinking within limits.** A line's items share its room as CSS says ([Resolving Flexible Lengths](https://www.w3.org/TR/css-flexbox-1/#resolve-flexible-lengths)). Each starts from its basis, not from its smallest size, and takes its part of the room. One that comes out past its `MinW` or `MaxW` is held there, and the others share what is left again, until none is past a limit.
- **Factors under 1** share out only that part of the room: one item with `FlexGrow(0.5f)` fills half of it.
- **What it costs.** A line where nobody reaches a limit is shared in one pass. Each time some do, its items are gone through again: about 13 ns more for a line of five items, two of them limited. Nothing is allocated. 3,000 random lines agree with Chrome to 0.06 px, but for items with padding, whose padding is part of their basis here (see [the limitations](../limitations.md)).

**What runs out of a box.** A box whose content is larger than it is, as a line that doesn't wrap is, draws it past its edge, and a scroll view around it can be scrolled there, however deep the box is. What is counted is what a browser counts (its scrollable overflow).
- **What a child hides or scrolls itself** doesn't count, nor does text that ends in "…". The spaces that a wrapped line ends in hang past the edge without counting. Less than half a pixel is nothing to scroll to.
- **Which way.** A view that reads from the left can be scrolled to what runs out at the right and at the bottom, and one that reads from the right to what runs out at the left. Only the axes it scrolls count. The view's padding follows its children's boxes, not what runs out of them.
- **How.** A box that something runs out of has a flag and, in a side table, how far it reaches, and it marks its parent. A container looks at its children for this only when it is marked or its own children don't fit. Text knows how wide its lines came out, so nothing is shaped or wrapped for it.
- **What it costs.** Nothing is allocated. A row whose content fits pays about 8 ns, on the 200 ns a row of five takes, and one that its content runs out of about 20. Laying out 1,000 cards in a grid takes 2 to 9% longer than without it, and a list's scroll frame 0.1 to 0.2 µs at most.

**Aspect ratio.** `.Aspect(w / h)`, `.AspectSquare()`, `.AspectVideo()` (16:9). The ratio is of the border box. When one side is known, from the style, a stretch or a grid cell, it gives the other, within its limits: a picture as wide as its column but at most 320 px is as tall as 320 px makes it. When neither is known, the box takes its content's width and its height follows. A flex item with a ratio may shrink below its content, so a row of square cards narrows rather than overflows.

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

- **Tracks.** `Px`, `Text`, `Fraction`, `Fr`, `Auto`, and `MinMax(min, max)` of those. `Fr(n)` is `minmax(0, n fr)`, as Tailwind's `grid-cols-*` uses: columns stay equal however wide their content, which wraps or overflows instead. `MinMax(Auto, Fr())` is CSS's plain `1fr`, which content can widen.
- **Sizing.** Auto tracks take what their items need: at least their narrowest (laid out with no room, so text wraps at every chance), at most their natural width. Items that span several tracks widen the auto tracks they cross. Fixed tracks grow towards their maximum while there is room, and fr tracks share what is left. When the grid's own size is unknown, an fr track takes its items' natural size per share. A list of tracks is stored once per process and the style holds a number naming it, so styles stay free of references and are still shared by content.
- **Placement.** `ColStart`, `ColSpan`, `RowStart` and `RowSpan` fix an item's lines. The rest are placed in reading order into the first free cells that fit them after the last one placed (CSS's sparse `grid-auto-flow: row`), after the items whose row is fixed. `.GridDense()` places each from the top instead, filling holes that wider items left (`row dense`). Rows past those listed take `.AutoRows(track)` (auto by default).
- **Track lists** (`GridTrackLists`). A style holds a number naming its list, so styles stay free of references and grids with equal tracks share a style. The list is found by hashing the tracks, so nothing is built to look one up.
  - A list made as a `GridTracks` value is kept for the life of the process: nothing says when the app is done with it.
  - One given to a node or a state style as tracks, `n.GridCols(GridTrack.Px(width), GridTrack.Fr(1))`, belongs to the node's store. After 64 new ones, the next frame looks for those no style of the store uses, and their places and arrays go to the next new lists with as many tracks. So a track that follows a drag allocates nothing a frame, also while other grids take and give up lists of other lengths.
  - A list that a second store or a value asks for too stops belonging to anyone, and stays.
  - A number also holds its place's generation, so a style copied out of a node and kept past the list's end reads no tracks rather than another list's.
- **Names.** `GridTracks.Named(…)` mixes line names (strings, several to a line separated by spaces) between the tracks. `.GridAreas("head head", "side main")` draws areas as rows of cells, `.` for an empty one; each area must be a rectangle and each row the same length, or it throws. An area's edges are lines named `name-start` and `name-end`, and the areas make the grid at least as many columns and rows as they draw. An item names its lines with `.GridColumn("a", "b")` and `.GridRow(…)`, or its area with `.GridArea("main")`. A name `x` looks first for `x-start` (or `x-end`, for the end), then for `x`, so `.GridColumn("content")` spans `content-start` to `content-end`. Names are interned to numbers once per process when the style is set, so layout compares numbers, never strings. A name the grid has no line for leaves that end to automatic placement.
- **Subgrids.** A grid item that is a grid with `GridTracks.Subgrid` columns or rows takes those tracks from its parent. Its items are placed in its own cells and then size the parent's tracks they land in, as the parent's own items do, so the labels of every row decide one label column. The subgrid's margin, border and padding push in the items at its edges. Each axis is shared or not on its own: cards with `GridRows(GridTracks.Subgrid).RowSpan(3)` line up their titles, bodies and footers across a row of cards while keeping their own columns. Subgrids nest. A subgrid uses its parent's gaps.
- **Alignment.** Items stretch to their cells unless `JustifyItems`/`JustifySelf` (across) or `AlignItems`/`AlignSelf` (down) say otherwise. `JustifyContent` places the columns in spare width, and `AlignContent` the rows in spare height, where `Stretch` grows auto rows to fill it.

**Right to left.** A part of the tree built under `Provide(ReadingDirection, TextDirection.RightToLeft, …)` is laid out as the mirror image of itself.
- **What mirrors.** Rows and wrapped lines, grid columns, `ItemsStart` and `JustifyItems` across a column, and where an absolute box with no insets would sit. Children keep their order, so Tab and reading order don't change.
- **Edges.** `Ps`, `Pe`, `Ms`, `Me`, `Start`, `End`, `BorderS` and `BorderE` set the edge where reading starts or ends. `Pl`, `Pr`, `Left`, `Right`, `BorderL` and `BorderR` stay left and right. Don't mix the two for one pair of edges on one node: the last one set says which kind the pair is.
- **Scrolling sideways.** A view starts at its right edge and its offset goes from 0 down, as on the web, so a position in the content less the offset is still the position in the view. `ScrollState.RightToLeft` says which way a view reads. A sideways virtual list starts at the right.
- **What doesn't.** Text lines up by its own paragraph's direction, and a drawing, an image or a transform is as the app made it: mirror an arrow with `Transform.Scale(-1, 1)`. A part that starts in a row and is moved by a translation, such as a switch's knob, starts at the right, so it has to move left: turn the translation's sign round where `ReadingDirection.Value` is right to left.

> **Decisions for right to left**
> - *Chosen: a bit on the node, not in the style.* Equal styles are then shared whichever way they read, and layout reads the bit it has beside it. A child without a direction of its own always has its parent's, which the tree's checks confirm.
> - *Chosen: styles keep left and right.* Thirty readers of edges need no direction. Where an edge is set by start, the style marks the pair, and the node's direction picks the side there and then.
> - *Chosen: a node takes its direction when it is made.* It is looked up in what is provided around it, once any direction has been provided. Content built outside and put in turns round as it is linked: its marked pairs swap, in the style under its state styles and in the bindings that set them too.
> - *Chosen: grids work from where reading starts.* Their tracks, spans and subgrids are worked out that way, and only the boxes placed at the end turn round.
> - *Rejected: `FlexDirection.RowReverse`.* It would mirror one row and leave every edge, column and nested row to be mirrored by hand.

**Virtual lists.** `UI.VirtualList(items, itemSize, row => …)` scrolls through any number of items and makes rows only for those in view, plus `overscan` (4) either side:

```csharp
UI.VirtualList<Message>(() => inbox.Value, 56, row =>
    Div().Px(12).Py(8).Children(
        Text(() => row.Item.From).SemiBold(),
        Text(() => row.Item.Body)))
  .Flex1()
```

- **Rows are reused.** A row leaving one end of the view is given the item coming in at the other: its `Index` and `Item` signals change, and the bindings that read them run. A scroll frame makes no nodes and allocates nothing. Rows are built with their item already set, so a binding never sees an empty row. Rows put aside for reuse are out of the tree, so a change of text size, weight or font around the list drops their shaped text too, and they come back in the new one.
- **Heights.** Every row is assumed `itemSize` tall until it has been laid out; from then its own height is kept. Heights live in a Fenwick tree made only once a row measures differently from the estimate, so a list whose rows all match keeps none, and finding the row at an offset or the offset of a row is a logarithmic walk. Spacers above and below the rows keep the scroll range the list's full height.
- **Rows wider than the view.** A list given `.OverflowScroll()` scrolls across its rows too, as one of code that doesn't wrap does. Its content is as wide as the widest row laid out so far, and each row that stretches is that wide, so the background of a chosen row covers the whole line. It grows in the frame that lays out a wider row, and scrolling never makes it narrower.
  - Items that come leave the width as it is. When some go and the rest stay, the rows in view say again how much they need, and the content stays wide enough to leave the view where it is. A list given other items starts over.
  - A row that always needs more than it is given, as one holding a box of 110 % does, makes the list wider once.
  - The width isn't known before a row is laid out, so the scrollbar can shrink as wider lines come into view. An app that knows its longest line can give the rows a `MinW`, as Fathom's diff does.
  - *Rejected: a public way to measure a string.* Its width depends on the style around the node, the person's text size and the fonts loaded, which all change later. A number asked for once would go stale unseen, where a layout is made again.
- **Hidden lists wait.** A list that is hidden, or inside something hidden, makes no rows and scrolls nowhere until it shows, whatever happens to its items: layout gives its rows no height, so no number of them would fill its view.
- **Anchoring.** When rows above the view turn out taller or shorter than assumed, the view moves by the difference, so what shows stays where it was. The list follows the first row in view that had its height before, so scrolling up over rows never laid out doesn't move what is on screen. In a row that the view's top cuts through, it follows what shows first in it: a picture that arrives above those words goes up out of view. A scroll gliding at the time goes on to the same place in the content. A window lays out again (up to five times a frame, and once as a list scrolls) until the rows in view have their heights.
- **Jumping.** `list.ScrollToIndex(i, ScrollAlign.Start | Center | End | Nearest, animate)` scrolls to an item that may not exist yet, gliding if asked, and lands exactly on it whatever heights its rows turn out to have. `list.ScrollToEnd(animate)` goes to the end as the next frame has it, with what was just added. `OffsetOf(i)`, `Count` and `Rendered` report where things are.
- **Staying at the end.** `.StayAtEnd()` is for a chat or a log. The list opens at its end and stays there as items come, rows grow and the view is resized. Once a person scrolls away, what shows stays instead, until they are back at the end. Items added at the start go above what shows, also when the view is at the very start.
- **When items change.** What is on screen stays where it is when items come or go elsewhere in the list. The view follows the first item it shows that the new list still has beside its neighbour, and the rows go on showing their items, so a field being typed in keeps its focus. It looks for that item where it was, then as far along as items came or went, however many, and then up to 10,000 places either way. A list of a million other items has nothing to find, and reading all of it three times took 44 ms.
  - A list at its start stays at its start, so an item arriving at the top shows. A list sorted another way, or of other items, stays at its offset and rebinds its rows in place. A shorter list pulls the view back within range.
  - Items are told apart by equality, read from the rows rather than the old list, which the app may have changed in place. An item that is replaced by one that isn't equal to it counts as another item.
  - Finding where the items went looks first at the same place and at the same distance from the end, then outwards from there. Items added or removed at either end cost a few comparisons. Sorting a scrolled list compares three items with the whole list: 2 to 3 ms for 100,000.
  - The heights measured go with the items that come or go at either end, so a chat that gets a message, or loads earlier ones, has every other row where it was. Adding to the end takes a few steps for each item; adding to the start goes through the whole list once, 2.6 ms for a million lines. Where it can't tell where the items went, the list measures them again.
- **Its view.** The list's own node is the scroll view: give it a height or let flex size it. Rows are made only once the view has a size, so the first frame makes just what fits. A view that grows is filled in the frame that grows it. Its gap spaces the rows, and rows show in its padding as they scroll through it.
- **Grids of cards.** Give the list columns and it is a grid that makes only the cards in view: `.GridColsFill(160).Gap(12)`, or any other columns. The list then counts in lines, and everything here holds for lines as it does for rows. 5,000 cards of seven nodes keep 306 nodes, where a grid made with `For` keeps 35,009.
  - A line is as tall as its tallest card, which `itemSize` estimates. `Columns` says how many fit the list's width now. `overscan` still counts items, made up to whole lines.
  - When the number of columns changes, the first card in view stays in the top line. The list remembers that card for as long as it is in the top line, so a window made narrow and wide again shows what it did. Once the arrows or a jump have moved on, it starts from what is at the top then: measured from a card no longer there, every change moved the view further down.
  - As a list gets narrower, or its columns or the space between lines change, the same share of its top line stays above the view, not the same number of pixels: a line of pictures gets lower, and could otherwise end up above the view altogether, for good. A list of one column keeps what is read first where it is instead, if its top row holds anything below the cut.
  - Each item takes one cell, in reading order. Row tracks (`GridRows`, `GridAutoRows`) and dense placement are set aside, a card can't span, and a sideways list with columns throws.
  - *Chosen: the style a grid already has, not a second factory.* A `VirtualGrid` would have repeated every column method as an argument. Reading the columns from the style means they can be bound, themed and changed like any grid's.
- **Where rows belong.** A row reads the contexts and the theme around its list, and an error in building one goes to the error boundary around it, as `For` does. With no boundary the list shows the rows before the one that failed, and the error leaves the frame.
- **Any length.** Offsets are 32-bit floats, exact to a sixteenth of a pixel up to a million pixels and to half a pixel at eight million, so a million rows would stand unevenly far down. Once a view is more than two blocks of 2^20 px from the top, the list lays its rows out from an origin that follows it, a whole number of blocks away, and `ScrollOffset`, `ScrollTo` and `OffsetOf` still speak of the whole list. A sideways list keeps one origin.
- **A frame ends with its rows made.** Showing the caret of a field being typed in, or a scroll asked for as the frame is laid out, moves the view after its rows were made; the list then fills it again in the same frame. An offset below 0 is taken as 0.
- **Sideways.** `orientation: Orientation.Horizontal` runs items left to right and scrolls sideways: a strip of cards or a timeline. Everything above holds with widths for heights, `ScrollToIndex` included.
- **Sticky boxes.** `.Sticky(top: 0)` keeps a box the given distance from the edges of the view that scrolls it while the box holding it is in view, as CSS's `position: sticky` does: a table's header row, a list's section headings, a column of row names. It never leaves the box holding it, so a section's heading is pushed away by the end of its section, and it is drawn after the boxes beside it, so the rows it sits over stay under it. Without a view that scrolls it, the window's edges count. It is worked out as the window paints, so a scroll lays nothing out.
  ```csharp
  UI.Div().H(600).OverflowYScroll().For(() => sections, s => Div().FlexNone().Children(
      Div().H(28).Bg(t => t.Surface).Sticky(top: 0).Child(Text(s.Title)),
      Rows(s)))
  ```
- **On top, but first.** Of two boxes in one place the last is drawn on top. `.OverSiblings()` draws a node over the ones that follow it too, and changes nothing else: a bar over a page that scrolls under it comes first in the tree, so Tab and a screen reader come to it before the page. The pointer goes by what is drawn. AccessKit takes the last in the tree for the uppermost, so on iOS the window itself answers what VoiceOver finds under a finger there; on other platforms exploring by pointer still finds what lies beneath.
- **Keeping clear of what the system covers.** `.SafeArea()` adds the [window's insets](shell.md#what-the-system-covers) to a node's padding: its box and background still reach the edge, and its content stays clear of the bars and the keyboard. The window's root does it from the start, so an app written for a desktop is right on a phone, and a root that scrolls shows its content under the bars on the way but can bring both ends clear.
  ```csharp
  Div().SizeFull().SafeArea(SafeAreaEdges.None).FlexCol().Children(        // the root leaves it to the nodes at its edges
      Div().P(12).Bg(t => t.Surface).SafeArea(SafeAreaEdges.Top | SafeAreaEdges.Horizontal).Child(Text("Inbox")),
      Div().Flex1().MinH(0).OverflowYScroll().SafeArea(SafeAreaEdges.Bottom | SafeAreaEdges.Horizontal | SafeAreaEdges.Keyboard).Child(Rows()))
  ```
  - **It adds to the padding the node has,** declared before or after it, bound or not, from either reading direction. A state style that sets padding sets the node's own, and the insets are added to that too. A transition moves the node's own padding; the insets show at once, since the keyboard brings its own motion. `node.Style` gives the two together.
  - **`Bottom` and `Keyboard` together** are the larger of the two.
  - **`RowCorners` and `ColumnCorners`** add what the screen's [round corners](ios.md#what-the-system-covers) need on top: the first for a bar along the top or bottom, the second for what runs down a side. The root asks for the second.
  - **`.MoreSafeArea(() => new Edges(bar.Value, 0, 0, 0))`** is for bars of the app's own that lie over a node, a skin's navigation bar over the page that scrolls under it. It adds to what `SafeArea` adds, and works the same where the system covers nothing. A keyboard isn't added to a bar at the bottom: it lies over it.
  - **A bar that is drawn as something keeps the presses on it, a clear one lets them through.** Nobody expects a row to open under a filled bar. A clear strip is only there to place what it holds, as the row an iPad's tabs stand in, and what it lies over takes the press. "Something" is a fill, a gradient, a border, glass or a blur. The rule is for nodes that keep clear, by `SafeArea` or `MoreSafeArea`, and holds where the insets are 0 too, so a desktop window answers as a phone's does. Any other box without a handler is decoration and lets presses through, filled or not. A clear bar that should keep presses says `.KeepsFocus()`. A filled one keeps nothing else: the wheel scrolls the list under it, what is dropped on it goes to that list, and in a title bar it drags the window. At an opacity of 0, its own or that of something around it, it lets presses through as well.
  - **`SafeAreaMode.Offset`** adds to the distances a fixed node is placed at instead: a floating button, a stack of toasts.
  - **It adds the window's insets wherever the node is.** It doesn't work out whether the node touches the edge, so call it on the ones that do.
  - **Scroll views.** What sticks does so below the bar, and the scrollbars stay between the bars. Page keys move by what shows, and scrolling a node into view brings it clear, also where the app has left a view's end under the keyboard: along each axis the outermost view makes up for what is covered.
  - **The caret.** When more of the window is covered, or focus moves while the keyboard is up, the views around the focused field scroll its caret clear, no further than that takes. While a finger or the mouse drags one of them, or it still coasts, they are left alone. When less is covered they only keep to their content.
  - *Chosen: added where a node's state styles are worked out, not in layout.* Layout reads one padding, as before, so its hot path has nothing new to look at. A node with nothing to add takes no part, and a desktop window never adds its root to the table.
- **State that follows items.** A row's own signals stay with the row as it moves from item to item. A value that should stay with the item, such as whether it is expanded or checked, goes in a `RowState`:
  ```csharp
  var expanded = UI.RowState(false, (Message m) => m.Id);
  UI.VirtualList<Message>(() => inbox.Value, 56, row =>
  {
      var open = expanded.For(row);   // the value for whichever message the row shows
      return Div().OnClick(_ => open.Value = !open.Value).Children(…);
  })
  ```
  When a row stops showing an item, its value is saved under the item's key, and the value for the next item it shows is loaded. A new list of items moves the values with their keys, so a reordered or filtered list keeps them. Only values other than the initial one are kept. A row holding focus that scrolls out of view is kept, as React Aria keeps a focused item it would otherwise unmount. It stays in the tree where its item lies, between the top spacer and a third spacer before the rows (or after them, below), so it is laid out at its own offset, clipped by the view and drawn nowhere. Typing goes on reaching its item, assistive technology still finds it, and Down steps on from it. Once focus has left it, the next scroll reuses it; if its item leaves the list, it lets go of focus first. A row given another item by a reorder lets go of focus before the next key, so a field focused in it never edits the next item it shows; a list that follows its focused item to the row now showing it, as a listbox does, keeps focus on that item. When the items change, a kept row that focus has left is given back before any row takes its item, and a kept row that still holds focus takes its item's place if the change brings that item into view, so no item shows in two rows with two drafts. Only one row is kept per list, which costs one row's layout. A row put aside is no item's row: `RowOf` never returns it. `expanded[item]` reads or writes any item's value, shown or not; `Clear()` resets them all. The state outlives the list, and one state can serve several lists of the same items.
- **What was begun for an item.** `row.OnLeave(…)` runs code as a row is about to stop showing its item, while `row.Item` still is that one. An iPhone's row that was swiped to delete it slides out first, and if a message arrives or the list scrolls meanwhile, the right message is deleted then, and its button doesn't stay on the row for the next.
- **An item shown in two lists at once.** Rows in two lists that show the same item share its value: a write in one shows in the other, and a row arriving at an item another list shows takes the value shown, not the one last saved.
  - The second row's value is bound to the first's. Only a state that serves more than one list looks for another row showing the same item, and only rows that have shared an item keep the binding, so a state serving one list costs what it did.
  - Before, each row kept its own copy while it showed the item, and the last one to move on saved over the other's.

**Rules that read the layout.** A binding can read where a node was laid out (`node.BoundsIn(ancestor)`), where it is drawn (`node.WindowBounds()`), where a stretch of its text is (`node.TextBounds(start, length, ancestor)`), whether any of it shows (`node.IsShowing()`) or how far a view has scrolled (`view.ScrollState()`), and write styles for it. After each layout the window tells those bindings what changed, all of it at once, so one that reads two boxes runs once and sees both as the same layout left them. Then it lays out again for what they wrote, up to five more times in the frame. A popup by an edge can need four: it is measured, then takes the height each side leaves it until one has room, and then its place.

- **A rule that never settles.** One that narrows a box for being wide and widens it for being narrow would go on for ever. The window stops, shows the last layout, and stays idle. `window.LayoutProblem` says which box and what the rule was last told, `Diagnostics.Message` gets it once until the rule settles, and `TestWindow` throws it.
- **Only what is read is kept up.** A box read from an event handler is worked out there and then. One whose last binding has gone costs a layout nothing, and no rule can fail to settle over it.
- **It found one in the framework.** Select's list over its trigger sized itself from a layout in which its scroll arrows were still to show or hide, which they did in answer to that size. Each of the two waited for a layout to learn of the other. The arrows now read the size the list is about to have.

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
| frame: virtual grid of 100,000 cards scrolls 7 px | 8.8–11.4 | – | 0 B | 4 cards a line; run on a busy machine, where the list above took 6.6–7.7 |
| frame: the same, its width crossing a column | 18.5–19.6 | – | 0 B | from 4 columns to 3 and back, on the same busy machine |
| frame: 10,000 rows made with `For` scroll 7 px | 34–35 | 38–39 | 0 B | a repaint, no layout |
| frame: 1,000 rows in 50 sections scroll 7 px | 4.7–5.0 | 5.4 | 0 B | for comparison |
| frame: the same, each section's heading sticky | 5.2–5.3 | 5.9 | 0 B | the heading in view moved as it paints |
| frame: a list pulled past its top stretches further and back | 4.0 | 4.4 | 0 B | a repaint, no layout |
| frame: a pinch scales a map of 100 boxes | 0.13 | 0.17 | 0 B | its layer moved in place |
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
> - *Kept: an item whose size along its row or column is known is laid out against that size, and against the container's only if it has a minimum or maximum in percent there.* Given the container's always, as it was for a while so that such limits came out right, each item missed its cache whenever the container's size changed and its own didn't: 200 tags rewrapped 26% slower under AOT, and 16 nested boxes were laid out 28% slower.
> - *Rejected: Taffy's looser matching.* Taffy takes a cached answer when a known size equals the answer's, and ignores the available space on an axis whose size is known. That isn't exact here for percent sizes, which resolve as auto when the size is unknown, for stretched children with an aspect ratio, and for custom measurers.
> - *Kept: the layout call checks only the latest answer for the mode asked, inlined into its callers, and hands every miss to one method.* With the known-size answer, the earlier lookup and the keep in the layout call itself, flat layouts that never reach them, such as a wrapping row of 1,000 leaf tags, were 5–12% slower under AOT. Bisected over AOT builds with a harness of three trees: moving the three into methods of their own changed nothing, and removing any one of them changed little, but a build with none of them matched the base. The calls written into the function every query goes through cost on every query, even on branches not taken. With the miss path in a method of its own, each miss made one call more and the column of rows was 7% slower; with the hit check inlined into its callers, the column matched the base. What is left is about 1 ns a leaf's cache miss: under AOT the wrapping row took 47 µs against 44, and under JIT the grids 2–4% longer (fr columns 41–42 against 39). Several grids and frames are 3–8% faster, as fewer queries reach work: under AOT, cards regridding as their width changes took 32 µs against 35–36.
