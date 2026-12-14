using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class LayoutPage
{
    enum Ratio { Square, Video, Photo, Portrait }

    public static Node Build(PlaygroundApp app) => Kit.Page("Layout",
        "One flexbox and grid engine, its nodes 92-byte records in one array. Each control writes one field of a " +
        "container's style through a binding, and the next frame lays out only what that change reaches.",
        Flex(), Grid(), Areas(), Subgrid(), Ratios(), Scrolling());

    static Rgba Hue(int i) => Rgba.Hsl(i * 0.083f % 1, 0.55f, 0.55f);

    static Node Flex()
    {
        var row = Signal(true);
        var wrap = Signal(FlexWrap.Wrap);
        var justify = Signal(Justify.Start);
        var align = Signal(Align.Start);
        var gap = Signal(8.0);
        var count = Signal(9.0);
        var width = Signal(100.0);
        var grow = Signal(false);

        var container = Div().H(260).P(10).Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Background)
            .OverflowHidden()
            .Bind(() => row.Value, static (n, r) => n.StyleRef.Direction = r ? FlexDirection.Row : FlexDirection.Column)
            .Bind(() => wrap.Value, static (n, w) => n.StyleRef.Wrap = w)
            .Bind(() => justify.Value, static (n, j) => n.StyleRef.JustifyContent = j)
            .Bind(() => align.Value, static (n, a) => n.StyleRef.AlignItems = a)
            .Bind(() => (float)gap.Value, static (n, g) => { ref var s = ref n.StyleRef; s.RowGap = g; s.ColumnGap = g; })
            .Bind(() => (float)width.Value / 100, static (n, w) => n.StyleRef.Width = Length.Percent(w))
            .For(() => Enumerable.Range(0, (int)count.Value).ToArray(), i =>
                Div().Px(14).Py(8 + i % 3 * 6).Rounded(6).Bg(Hue(i)).Flex().ItemsCenter().JustifyCenter()
                    .Bind(() => grow.Value && i % 3 == 0, static (n, g) => n.StyleRef.FlexGrow = g ? 1 : 0)
                    .Child(Text(t => t.Append($"{i + 1}{(i % 4 == 1 ? " item" : "")}")).TextSm().SemiBold().TextColor(Rgba.White)));

        return Kit.Section("Flex",
            "Items go in a row or a column, wrap onto lines when asked, and share space by grow and shrink. Every " +
            "third item grows when Grow is on.",
            Kit.Split(container,
                Kit.Column(
                    Kit.Segmented(row, (true, "Row"), (false, "Column")),
                    Kit.Labelled("Wrap", Kit.Segmented(wrap, (FlexWrap.NoWrap, "No"), (FlexWrap.Wrap, "Wrap"), (FlexWrap.WrapReverse, "Reverse"))),
                    Kit.Labelled("Justify", Kit.Segmented(justify,
                        (Justify.Start, "Start"), (Justify.Center, "Centre"), (Justify.End, "End"),
                        (Justify.SpaceBetween, "Between"), (Justify.SpaceAround, "Around"))),
                    Kit.Labelled("Align", Kit.Segmented(align,
                        (Align.Stretch, "Stretch"), (Align.Start, "Start"), (Align.Center, "Centre"), (Align.End, "End"))),
                    Kit.Slider("Gap", gap, 0, 40),
                    Kit.Slider("Items", count, 0, 30),
                    Kit.Slider("Width (%)", width, 30, 100),
                    Kit.Switch("Grow every third item", grow))));
    }

    static Node Grid()
    {
        var fill = Signal(true);
        var columns = Signal(4.0);
        var minWidth = Signal(140.0);
        var gap = Signal(10.0);
        var dense = Signal(false);
        var spans = Signal(true);
        var count = Signal(18.0);

        var grid = Div().P(10).Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Background)
            .AutoRows(GridTrack.Px(64))
            .Bind(() => fill.Value ? GridTracks.Fill((float)minWidth.Value) : GridTracks.Repeat((int)columns.Value, GridTrack.Fr(1)),
                static (n, c) => { ref var s = ref n.StyleRef; s.Display = Display.Grid; s.Columns = c; })
            .Bind(() => (float)gap.Value, static (n, g) => { ref var s = ref n.StyleRef; s.RowGap = g; s.ColumnGap = g; })
            .Bind(() => dense.Value, static (n, d) => n.StyleRef.AutoFlow = d ? GridAutoFlow.RowDense : GridAutoFlow.Row)
            .For(() => Enumerable.Range(0, (int)count.Value).ToArray(), i =>
                Div().Rounded(6).Bg(Hue(i)).Flex().ItemsCenter().JustifyCenter()
                    .Bind(() => spans.Value && i % 5 == 1 ? 2 : 1, static (n, s) => n.StyleRef.GridColumn = n.StyleRef.GridColumn with { Span = (short)s })
                    .Child(Text(t => t.Append(i + 1)).SemiBold().TextColor(Rgba.White)));

        return Kit.Section("Grid",
            "Columns as a fixed count or as many as fit at a minimum width (resize the window to see them reflow). " +
            "Every fifth card spans two columns; dense packing fills the holes they leave.",
            Kit.Split(grid,
                Kit.Column(
                    Kit.Segmented(fill, (true, "Fill the width"), (false, "Fixed count")),
                    Kit.Slider("Columns", columns, 1, 8),
                    Kit.Slider("Minimum width", minWidth, 60, 300),
                    Kit.Slider("Gap", gap, 0, 32),
                    Kit.Slider("Cards", count, 1, 40),
                    Kit.Switch("Wide cards", spans),
                    Kit.Switch("Dense packing", dense))));
    }

    static Node Areas()
    {
        var flip = Signal(false);
        static Node Panel(string area, string label, Func<Theme, Rgba> bg) =>
            Div().GridArea(area).P(10).Rounded(6).Bg(bg).Child(Text(label).TextSm().SemiBold());
        return Kit.Section("Named areas",
            "A grid drawn as rows of cells by name. Moving the sidebar is a different drawing; the panels don't change.",
            Kit.Rebuild(() => flip.Value, f => Div().H(220).Gap(8)
                .GridAreas(f ? ["head head", "main side", "foot foot"] : ["head head", "side main", "foot foot"])
                .GridCols(f ? GridTrack.Fr() : GridTrack.Px(180), f ? GridTrack.Px(180) : GridTrack.Fr())
                .GridRows(GridTrack.Px(44), GridTrack.Fr(), GridTrack.Px(36))
                .Children(
                    Panel("head", "head", static t => t.SurfaceRaised),
                    Panel("side", "side", static t => t.Selection),
                    Panel("main", "main", static t => t.Background),
                    Panel("foot", "foot", static t => t.SurfaceRaised))),
            Kit.Row(Kit.Switch("Sidebar on the right", flip)));
    }

    static Node Subgrid()
    {
        static Node Row(string label, Node field) =>
            Div().GridCols(GridTracks.Subgrid).ColSpan(2).Py(6).BorderB(1).BorderColor(static t => t.Border).ItemsCenter()
                .Children(Text(label).TextSm().TextColor(static t => t.TextMuted), field.Label(label));
        var longest = Signal("Email address");
        return Kit.Section("Subgrid",
            "Each row is a grid of its own, sharing its parent's columns: the label column is as wide as the widest " +
            "label in any row. Edit the last label and watch every row follow.",
            Div().GridCols(GridTrack.Auto, GridTrack.Fr()).GapX(16).MaxW(560).Children(
                Row("Name", Kit.Field(TextField("Ada Lovelace"))),
                Row("Role", Kit.Field(TextField("Analyst"))),
                Div().GridCols(GridTracks.Subgrid).ColSpan(2).Py(6).ItemsCenter().Children(
                    Text(longest).TextSm().TextColor(static t => t.TextMuted),
                    Kit.Field(TextField(longest)).Label(() => longest.Value))));
    }

    static Node Ratios()
    {
        var ratio = Signal(Ratio.Video);
        var width = Signal(160.0);
        var cards = Div().Flex().FlexWrap().Gap(12).ItemsStart();
        for (int i = 0; i < 5; i++)
        {
            int k = i;
            cards.Child(Div().Rounded(8).Bg(Gradient.Linear(135, Hue(k * 2), Hue(k * 2 + 3)))
                .Bind(() => (float)width.Value, static (n, w) => n.StyleRef.Width = w)
                .Bind(() => ratio.Value, static (n, r) => n.StyleRef.AspectRatio = r switch
                {
                    Ratio.Square => 1,
                    Ratio.Video => 16f / 9f,
                    Ratio.Photo => 4f / 3f,
                    _ => 3f / 4f,
                }));
        }
        return Kit.Section("Aspect ratios", "A width and a ratio give the height.",
            Kit.Split(cards, Kit.Column(
                Kit.Segmented(ratio, (Ratio.Square, "1:1"), (Ratio.Video, "16:9"), (Ratio.Photo, "4:3"), (Ratio.Portrait, "3:4")),
                Kit.Slider("Width", width, 60, 300))));
    }

    static Node Scrolling()
    {
        var sticky = Signal(true);
        var elastic = Signal(PlatformConventions.Current.ElasticScroll);
        var zoom = Signal(1f);
        var list = Div().H(280).Rounded(8).OverflowYScroll().Bg(static t => t.Background);
        string[] letters = ["A", "B", "C", "D", "E", "F", "G", "H"];
        foreach (var letter in letters)
        {
            var section = Div().FlexNone().FlexCol();
            var heading = Div().H(28).FlexNone().Px(12).Flex().ItemsCenter().Bg(static t => t.SurfaceRaised).BorderB(1)
                .BorderColor(static t => t.Border).Child(Text(letter).SemiBold());
            heading.Bind(() => sticky.Value, static (n, on) => { if (on) { n.Sticky(top: 0); } else { n.Sticky(); } });
            section.Child(heading);
            for (int i = 1; i <= 6; i++)
            {
                section.Child(Div().H(32).FlexNone().Px(12).Flex().ItemsCenter().Child(Text($"{letter}{i} · a row of section {letter}").TextSm()));
            }

            list.Child(section);
        }

        var map = Div().H(200).Rounded(8).OverflowHidden().Bg(static t => t.Background).Flex().ItemsCenter().JustifyCenter().Child(
            Div().Size(120).Rounded(16).Bg(Gradient.Linear(135, Hue(1), Hue(4))).Flex().ItemsCenter().JustifyCenter()
                .Transform(() => Transform.Scale(zoom.Value))
                .Child(Text(() => $"{zoom.Value * 100:0}%").SemiBold().TextColor(Rgba.White)))
            .OnPinch(p =>
            {
                zoom.Value = Math.Clamp(zoom.Value * p.Scale, 0.25f, 4f);
                return true;
            });

        return Kit.Section("Sticky headings, elastic ends and pinching",
            "Each section's heading sticks to the top of the list while its section is in view, and the next section's " +
            "end pushes it away. Scrolled past an end with a trackpad, the list stretches and springs back where the " +
            "platform does. Pinch over the square to zoom it.",
            Kit.Split(Div().FlexCol().Gap(12).Children(list, map), Kit.Column(
                Kit.Switch("Sticky headings", sticky),
                Kit.Switch("Elastic ends", elastic).Bind(() => elastic.Value, static (_, on) =>
                    PlatformConventions.Current = PlatformConventions.Current with { ElasticScroll = on }),
                Kit.Button("Reset zoom", () => zoom.Value = 1))));
    }
}
