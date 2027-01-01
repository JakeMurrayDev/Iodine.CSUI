using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Layout;

static class Flex
{
    static readonly Rgba Panel = Rgba.Hex(0x1F2228), Line = Rgba.Hex(0x2C3038), Muted = Rgba.Hex(0x8B93A1), Accent = Rgba.Hex(0x4C8DFF);

    static Node Header()
    {
        #region flex-row
        return Div().Flex().ItemsCenter().JustifyBetween().H(52).Px(16).BorderB().BorderColor(Line)
            .Child(Text("Inbox").SemiBold())
            .Child(Div().Flex().ItemsCenter().Gap(8).Children(
                Text("12 unread").TextColor(Muted),
                Div().Size(28).RoundedFull().Bg(Accent)));
        #endregion
    }

    static Node Shell(Node sidebar, Node content)
    {
        #region flex-shell
        return Div().SizeFull().Flex()
            .Child(sidebar.W(240).FlexNone())       // fixed: never grows or shrinks
            .Child(content.Flex1().MinW(0));       // takes the rest, and may shrink below its content
        #endregion
    }

    static Node Grow()
    {
        #region flex-grow
        Div().Flex1();                // grow and shrink from a basis of 0: share the space equally
        Div().FlexGrow(2);            // take twice the share of a FlexGrow(1) sibling
        Div().FlexShrink(0);          // never shrink below its basis
        Div().FlexBasis(200);         // start from 200 px before growing or shrinking
        Div().FlexNone();             // neither grow nor shrink
        #endregion
        return Div();
    }

    static Node Align()
    {
        #region align
        Div().Flex().ItemsCenter();    // across: ItemsStart, ItemsCenter, ItemsEnd, ItemsStretch
        Div().Flex().JustifyEnd();     // along: JustifyStart, …Center, …End, …Between, …Around
        Div().SelfEnd();               // one item, across: SelfStart, SelfCenter, SelfEnd, SelfStretch
        Div().Flex().ItemsBaseline();  // a row's texts on one line, whatever their sizes; SelfBaseline
        Div().Flex().Gap(8);           // between items; GapX and GapY set one direction
        #endregion
        return Div();
    }

    static Node Tags(string[] tags, Signal<int> selected)
    {
        #region wrap
        var row = Div().Flex().FlexWrap().GapX(6).GapY(8);
        for (int i = 0; i < tags.Length; i++)
        {
            int bit = 1 << i;
            row.Child(Div().Px(10).Py(4).Rounded(12).Border().Cursor(CursorStyle.Pointer)
                .Bg(() => (selected.Value & bit) != 0 ? Accent : Panel)
                .OnClick(_ => selected.Value ^= bit)
                .Child(Text(tags[i])));
        }
        #endregion
        return row;
    }

    static Node Lines()
    {
        #region wrap-content
        Div().Flex().FlexWrap().H(300).ContentStart();    // lines packed at the top, not stretched
        Div().Flex().FlexWrapReverse();                    // new lines stack upwards
        #endregion
        return Div();
    }
}

static class Grids
{
    static readonly Rgba Panel = Rgba.Hex(0x1F2228), Line = Rgba.Hex(0x2C3038), Muted = Rgba.Hex(0x8B93A1), Accent = Rgba.Hex(0x4C8DFF);

    static Node Equal(Node[] items)
    {
        #region grid-cols
        return Div().GridCols(3).Gap(12).Children(items);    // three equal columns; rows as needed
        #endregion
    }

    static Node Cards(int count)
    {
        #region grid-fill
        var grid = Div().GridColsFill(200).Gap(12);    // as many columns at least 200 px wide as fit
        for (int i = 0; i < count; i++)
        {
            float hue = i * 0.07f % 1;
            var from = Rgba.Hsl(hue, 0.55f, 0.45f);
            var to = Rgba.Hsl((hue + 0.12f) % 1, 0.6f, 0.3f);
            grid.Child(Div().Bg(Panel).Rounded(10).OverflowHidden().Children(
                Div().AspectVideo().Bg(Gradient.Linear(135, from, to)),
                Div().P(10).Child(Text($"Card {i + 1}").SemiBold())));
        }
        #endregion
        return grid;
    }

    static Node Specs((string Key, string Value)[] rows)
    {
        #region grid-tracks
        var grid = Div().GridCols(GridTrack.Auto, GridTrack.Fr()).GapX(16).GapY(4);
        foreach (var (key, value) in rows)
        {
            grid.Children(Text(key).TextColor(Muted), Text(value));
        }
        #endregion
        return grid;
    }

    static Node Tracks()
    {
        #region grid-track-kinds
        Div().GridCols(GridTrack.Px(80), GridTrack.Fraction(0.25f), GridTrack.Fr(2), GridTrack.Auto);
        // A share of the width, never under 120 px.
        Div().GridCols(GridTrack.MinMax(GridTrack.Px(120), GridTrack.Fr()));
        Div().GridRows(GridTrack.Px(48), GridTrack.Fr()).AutoRows(GridTrack.Px(32));
        #endregion
        return Div();
    }

    static Node Placement()
    {
        #region grid-place
        return Div().GridCols(4).Gap(8).Children(
            Div().ColSpan(2).RowSpan(2).Bg(Panel),   // a 2 × 2 tile, placed in the first free cells
            Div().ColStart(4).Bg(Panel),             // always in the fourth column
            Div().Bg(Panel),
            Div().Bg(Panel));
        #endregion
    }

    static Node Center()
    {
        #region grid-align
        Div().GridCols(3).PlaceItemsCenter();                 // each item centred in its cell
        Div().GridCols(3).JustifyItems(Align.Start);   // or across only; JustifySelf for one item
        #endregion
        return Div();
    }

    static Node Shell(Node nav, Node page)
    {
        #region grid-areas
        return Div().SizeFull()
            .GridAreas(
                "head head",
                "side main",
                "side foot")
            .GridCols(220, GridTrack.Fr())
            .GridRows(52, GridTrack.Fr(), 40)
            .Children(
                Div().GridArea("head").BorderB().BorderColor(Line).Child(Text("Inbox").SemiBold()),
                nav.GridArea("side"),
                page.GridArea("main"),
                Div().GridArea("foot").Child(Text("Synced just now").TextColor(Muted)));
        #endregion
    }

    static Node Article(Node title, Node body, Node figure)
    {
        #region grid-lines
        // Full-width rows bleed to the edges; everything else keeps to the content column.
        var margin = GridTrack.Fr();
        var content = GridTrack.MinMax(GridTrack.Auto, GridTrack.Px(640));
        return Div().GridCols(GridTracks.Named(
                "full-start", margin, "content-start", content, "content-end", margin, "full-end"))
            .Children(
                title.GridColumn("content"),            // content-start to content-end
                figure.GridColumn("full"),
                body.GridColumn("content-start", "content-end"));
        #endregion
    }

    static Node Gallery(Node[] photos)
    {
        #region grid-dense
        var grid = Div().GridCols(4).AutoRows(120).Gap(8).GridDense();
        for (int i = 0; i < photos.Length; i++)
        {
            grid.Child(photos[i].ColSpan(i % 5 == 0 ? 2 : 1));   // small fill the holes wide leave
        }
        #endregion
        return grid;
    }

    static Node Form(Node name, Node email, Node notes)
    {
        #region grid-subgrid
        // Each row is a grid of its own (it can be styled, hovered, clicked), and its two cells still
        // line up with every other row's: the label column is as wide as the widest label in any row.
        static Node Row(string label, Node field) =>
            Div().GridCols(GridTracks.Subgrid).ColSpan(2).Py(6).BorderB().BorderColor(Line)
                .Children(Text(label).TextColor(Muted), field);

        return Div().GridCols(GridTrack.Auto, GridTrack.Fr()).GapX(16).Children(
            Row("Name", name),
            Row("Email address", email),
            Row("Notes", notes));
        #endregion
    }

    static Node Cards((string Title, string Body)[] cards)
    {
        #region grid-subgrid-rows
        // Cards share the grid's rows: every title, body and footer in a row of cards lines up, whatever
        // their text, and each card's padding still pushes its parts in.
        var grid = Div().GridColsFill(200).Gap(12);
        foreach (var (title, body) in cards)
        {
            grid.Child(Div().GridRows(GridTracks.Subgrid).RowSpan(3).P(12).Bg(Panel).Rounded(10).Children(
                Text(title).SemiBold(),
                Text(body).TextColor(Muted),
                Text("Read more").TextColor(Accent)));
        }
        #endregion
        return grid;
    }
}

static class Boxes
{
    static readonly Rgba Panel = Rgba.Hex(0x1F2228), Accent = Rgba.Hex(0x4C8DFF);

    static Node Ratios()
    {
        #region aspect
        Div().W(320).AspectVideo();        // 320 × 180
        Div().H(64).AspectSquare();        // 64 × 64
        Div().WFull().Aspect(4f / 3f);     // as wide as the parent, three quarters as tall
        #endregion
        return Div();
    }

    static Node Badge()
    {
        #region absolute
        return Div().Relative().Size(40).RoundedFull().Bg(Panel)
            .Child(Div().Absolute().Top(-2).Right(-2).Size(12).RoundedFull().Bg(Accent));
        #endregion
    }

    static Node Phone(Node[] rows)
    {
        #region safe-area
        return Div().SizeFull().SafeArea(SafeAreaEdges.None).FlexCol().Children(
            Div().P(12).Bg(Panel).SafeArea(SafeAreaEdges.Top | SafeAreaEdges.Horizontal).Child(Text("Inbox")),
            Div().Flex1().MinH(0).OverflowYScroll()
                .SafeArea(SafeAreaEdges.Bottom | SafeAreaEdges.Horizontal | SafeAreaEdges.Keyboard).Children(rows),
            Div().Fixed().Right(16).Bottom(16).Size(56).RoundedFull().Bg(Accent).SafeArea(mode: SafeAreaMode.Offset));
        #endregion
    }

    static Node Mirrored(Func<Node> icon, string name)
    {
        #region right-to-left
        // The icon is at the right, the name at its left, and the count at the far left.
        return Provide(ReadingDirection, TextDirection.RightToLeft, () =>
            Div().Flex().ItemsCenter().Gap(8).Ps(12).Pe(8).Children(
                icon(),
                Text(name).Flex1(),
                Div().Me(4).Child(Text("3"))));
        #endregion
    }

    static Node Scroller(Node[] rows)
    {
        #region scroll
        // Scrolls down. OverflowXScroll() scrolls sideways.
        return Div().H(300).OverflowYScroll().Children(rows);
        #endregion
    }

    static void ScrollBy(Node list)
    {
        #region scroll-offset
        list.ScrollOffset = new Point(0, 0);                           // back to the top
        Console.WriteLine(list.ScrollOffset.Y);                         // how far it is scrolled
        #endregion
    }
}

static class Sticking
{
    sealed record Section(string Title, string[] Rows);

    static Node Sections(Func<IReadOnlyList<Section>> sections)
    {
        #region sticky
        return Div().H(400).OverflowYScroll().For(sections, s => Div().FlexNone().Children(
            Div().H(28).Px(12).Bg(t => t.SurfaceRaised).Sticky(top: 0).Child(Text(s.Title).SemiBold()),
            Div().FlexCol().Children(s.Rows.Select(r => Div().H(32).Px(12).Child(Text(r))).ToArray())));
        #endregion
    }
}
