using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class LayoutProbes
{
    [ThreadStatic] static Node s_a, s_b, s_view;

    public static void Register()
    {
        Runner.Add("layout.baseline", Outcome.Holds, "Text of two sizes in a row can sit on one baseline", () => Kit.Bare(() => Div().Flex().ItemsBaseline().Bg(Rgba.Hex(0xFFFFFF)).TextColor(Rgba.Hex(0x000000)).Children(s_a = Text("H").TextSize(12), s_b = Text("H").TextSize(40)), static w =>
            new(Foot(w, s_a) == Foot(w, s_b), $"a 12 px H stands at y={Foot(w, s_a):0.#} and a 40 px H beside it at y={Foot(w, s_b):0.#}")));

        Runner.Add("layout.lengths", Outcome.Fails, "Lengths cover content-based and font-relative sizes, and percent padding and gaps", () =>
            new(Enum.GetNames<LengthKind>().Length > 3, "LengthKind has " + string.Join(", ", Enum.GetNames<LengthKind>()) + "; padding, margin, gap and inset are floats in pixels"));

        Runner.Add("layout.clamp", Outcome.Holds, "Width, MinW and MaxW in percent and pixels together clamp a box", () => Kit.Bare(() => Div().SizeFull().Child(s_a = Div().H(10).W(Length.Percent(0.5f)).MinW(120).MaxW(160)), static w =>
            new(s_a.Layout.Width == 160, $"50% of 400 clamped to 120–160 is {s_a.Layout.Width}")));

        Runner.Add("layout.field.width", Outcome.Fails, "A text area in a column narrower than itself fits the column, as a plain box does", () => Kit.Bare(() => Div().Flex().Child(Div().W(200).FlexCol().Children(s_a = TextArea(""), s_b = Div().H(10))), static w =>
            new(s_a.Layout.Width <= 200, $"in a 200 px column the area is {s_a.Layout.Width:0} px and a box is {s_b.Layout.Width:0} px: fields start with a fixed width (240, areas 320), which WFull() replaces")));

        Runner.Add("layout.tracks.animated", Outcome.Holds, "A grid track that follows a drag allocates nothing a frame, as a width does (Release)", () =>
        {
            var width = Signal(100f);
            return Kit.Bare(() => Div().SizeFull().Bind(() => width.Value, static (n, v) => n.GridCols(GridTrack.Px(v), GridTrack.Fr(1))).Children(Div().H(10), Div().H(10)), w =>
            {
                for (int i = 0; i < 300; i++)
                {
                    width.Value += 0.25f;
                    w.Window.Draw();
                }

                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    width.Value += 0.25f;
                    w.Window.Draw();
                }

                long bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / 200;
                return new(bytes == 0, $"{bytes:n0} B a frame");
            });
        });

        Runner.Add("layout.rtl.mirror", Outcome.Holds, "A right-to-left part of the tree mirrors its rows", () => Kit.Bare(() => Provide(ReadingDirection, TextDirection.RightToLeft, () => Div().SizeFull().Flex().Children(s_a = Div().Size(20), s_b = Div().Size(20).Flex1())), static w =>
            new(s_a.Layout.Local.X > s_b.Layout.Local.X, $"the first child is at x={s_a.Layout.Local.X:0}, the second at x={s_b.Layout.Local.X:0}")));

        Runner.Add("layout.rtl.composed", Outcome.Holds, "Edges set by start and end mirror with the row around them", () => Kit.Bare(() => Provide(ReadingDirection, TextDirection.RightToLeft, () => Div().SizeFull().Flex().Children(s_a = Div().Size(20).Ps(4).Me(6), s_b = Div().Size(20))), static w =>
            new(s_a.Style.Padding.Right == 4 && s_a.Layout.Local.X - (s_b.Layout.Local.X + 20) == 6, $"a start padding of 4 is {s_a.Style.Padding.Right:0} on the right, and an end margin of 6 leaves {s_a.Layout.Local.X - s_b.Layout.Local.X - 20:0} on the left")));

        Runner.Add("scroll.anchor.list", Outcome.Fails, "Adding an item above the view keeps a plain scrolled list's content where it was", () => Anchor(virtualList: false));
        Runner.Add("scroll.anchor.virtual", Outcome.Holds, "Adding an item above the view keeps a virtual list's content where it was", () => Anchor(virtualList: true));

        Runner.Add("scroll.nested", Outcome.Holds, "The wheel moves the inner view first, then the outer one once the inner is at its end", () => Kit.Bare(() => s_view = Div().SizeFull().OverflowYScroll().Children(
            s_a = Div().H(120).FlexNone().OverflowYScroll().Child(Div().H(200).FlexNone()), Div().H(900).FlexNone()), static w =>
        {
            w.Wheel(new Point(100, 60), 40).Advance(TimeSpan.FromMilliseconds(400));
            (float inner, float outer) first = (s_a.ScrollOffset.Y, s_view.ScrollOffset.Y);
            for (int i = 0; i < 4; i++)
            {
                w.Wheel(new Point(100, 60), 60).Advance(TimeSpan.FromMilliseconds(400));
            }

            return new(first.inner > 0 && first.outer == 0 && s_view.ScrollOffset.Y > 0, $"first notch inner {first.inner:0} outer {first.outer:0}; later inner {s_a.ScrollOffset.Y:0} outer {s_view.ScrollOffset.Y:0}");
        }));

        Runner.Add("layout.subgrid", Outcome.Holds, "Rows that are subgrids line up their label column", () => Kit.Bare(() => Div().W(300).GridCols(GridTrack.Auto, GridTrack.Fr()).Children(
            Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Text("A"), s_a = Div().H(10)), Div().GridCols(GridTracks.Subgrid).ColSpan(2).Children(Text("A much longer label"), s_b = Div().H(10))), static w =>
            new(s_a.WindowPosition.X == s_b.WindowPosition.X, $"fields start at {s_a.WindowPosition.X:0} and {s_b.WindowPosition.X:0}")));

        Runner.Add("style.shadows", Outcome.Fails, "A box can hold more than one shadow, or an inset one", () =>
            new(typeof(Style).GetProperty("Shadow")!.PropertyType != typeof(BoxShadow?), "Style.Shadow is one " + typeof(BoxShadow).Name + "(" + string.Join(", ", typeof(BoxShadow).GetProperties().Select(static p => p.Name)) + "); wrappers add outer ones, nothing draws an inset one"));

        Runner.Add("style.shadows.composed", Outcome.Holds, "A wrapper box adds a second outer shadow without a canvas", () => Kit.Bare(() => Div().P(40).Child(s_a = Div().Rounded(8).Shadow(new BoxShadow(Rgba.Black, default, 2, 0)).Child(s_b = Div().Size(60).Rounded(8).Shadow(new BoxShadow(Rgba.Black, new Point(0, 8), 24, 0)))), static w =>
            new(s_a.Layout.Width >= 60 && w.Window.LastStats.Shadows == 2, $"{w.Window.LastStats.Shadows} shadows drawn")));

        Runner.Add("style.border-colors", Outcome.Fails, "Each side of a border can have its own colour", () =>
            new(typeof(Style).GetField("BorderColor")!.FieldType != typeof(Rgba), "Style.BorderColor is one Rgba for four widths"));

        Runner.Add("type.details", Outcome.Fails, "Static text can be letter-spaced, underlined, given OpenType features or mixed styles", () =>
        {
            string[] wanted = ["LetterSpacing", "Tracking", "Underline", "Decoration", "Features", "Spans", "Runs"];
            var have = typeof(StyledExtensions).GetMethods().Concat(typeof(TextBuilder).GetMethods()).Select(static m => m.Name).Concat(typeof(Style).GetFields().Select(static f => f.Name)).Distinct().Where(m => wanted.Any(m.Contains)).ToList();
            return new(have.Count > 0, have.Count == 0 ? "none of them on Style, the fluent methods or TextBuilder; underline and mixed runs exist only in RichTextArea" : string.Join(", ", have));
        });
    }

    /// <summary>Where the last dark row of pixels in a node's box ends, in the window.</summary>
    static float Foot(TestWindow w, Node text)
    {
        var picture = w.Picture();
        var box = text.WindowBounds().Box;
        for (int y = (int)(box.Bottom * picture.Scale) - 1; y >= box.Y * picture.Scale; y--)
        {
            for (int x = (int)(box.X * picture.Scale); x < box.Right * picture.Scale; x++)
            {
                if (picture.Pixels.Span[(y * picture.Width + x) * 4] < 110)
                {
                    return (y + 1) / picture.Scale;
                }
            }
        }

        return float.NaN;
    }

    static Finding Anchor(bool virtualList)
    {
        var items = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 200)]);
        return Kit.Bare(() => virtualList
            ? Div().SizeFull().FlexCol().Child(s_view = VirtualList<int>(() => items.Value, 30, static row => Div().H(30).Child(Text(() => "Item " + row.Item))).Flex1())
            : s_view = Div().SizeFull().OverflowYScroll().For(() => items.Value, static i => Div().H(30).FlexNone().Child(Text("Item " + i))), w =>
        {
            s_view.ScrollOffset = new Point(0, 1500);
            w.Draw().Draw();
            float before = w.GetByText("Item 52").Bounds.Y;
            items.Value = [-1, -2, .. items.Peek()];
            w.Draw().Draw();
            float after = w.GetByText("Item 52").Bounds.Y;
            return new(before == after, $"item 52 was at y={before:0} and is at y={after:0} after two items arrive above");
        });
    }
}
