using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A length in characters is measured before whatever reads it, however the tree is made and whichever way it is laid out.</summary>
public class CharacterLengthTreesTests
{
    static Length InTen => Length.Characters(10);

    static List<Bounds> Boxes(Node root)
    {
        var tree = root.Store.Tree;
        var boxes = new List<Bounds>();
        void Add(int id)
        {
            var b = tree.Box(id);
            boxes.Add(new Bounds(b.X, b.Y, b.Width, b.Height));
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                Add(c);
            }
        }

        Add(root.Id);
        return boxes;
    }

    static float Wide(TestWindow w, float size) =>
        w.Window.Text.CharacterWidth(TextStyle.Default with { Family = FontFamily.Monospace, FontSize = size });

    [Theory]
    [InlineData("width")]
    [InlineData("least")]
    [InlineData("nested")]
    [InlineData("rows")]
    public void A_subgrids_items_size_the_columns_of_the_grid_it_is_in(string what) => TestWindow.Run(() =>
    {
        var size = Signal(10f);
        var after = new List<Node>();
        Node After()
        {
            var n = Div().H(10);
            after.Add(n);
            return n;
        }

        Node Row(Node first) => Div().ColSpan(2).GridCols(GridTracks.Subgrid).Children(first, After());
        using var w = new TestWindow(() => Div().SizeFull().FontMono().TextSize(() => size.Value).GridCols(GridTrack.Auto, GridTrack.Fr()).Children(what switch
        {
            "width" => [Row(Div().W(InTen).H(10))],
            "least" => [Row(Div().MinW(InTen).H(10))],
            "nested" => [Div().ColSpan(2).GridCols(GridTracks.Subgrid).Child(Row(Div().W(InTen).H(10)))],
            _ => [Row(Div().W(Length.Characters(4)).H(10)), Row(Div().W(InTen).H(10)), Row(Div().H(10))],
        }), new Size(600, 200));
        void Check()
        {
            foreach (var n in after)
            {
                n.WindowPosition.X.Should().BeApproximately(10 * Wide(w, size.Peek()), 0.6f);
            }
        }

        Check();
        foreach (float px in (ReadOnlySpan<float>)[20, 12, 10])
        {
            size.Value = px;
            w.Draw();
            Check();
            w.Resize(new Size(500 + px, 200));
            Check();
        }
    });

    const int Depth = 4;

    /// <summary>A tree from a seed. It is the same tree whichever unit <paramref name="length"/> gives, for a number of characters at a text size.</summary>
    static Node Tree(Random random, int depth, int columns, float scale, Func<float> size, Func<bool> more, Func<float, float, Length> length)
    {
        Length Some() => length(random.Next(1, 9), scale);
        bool subgrid = columns > 1 && depth > 0 && random.Next(2) == 0;
        int kind = depth == 0 ? 0 : subgrid ? 5 : random.Next(1, 5), own = subgrid ? columns : random.Next(2, 4);
        var n = Div();
        if (random.Next(4) == 0 && depth < Depth)
        {
            scale *= 1.5f;
            float inner = scale;
            n.TextSize(() => size() * inner);
        }

        switch (random.Next(7))
        {
            case 0: n.W(Some()); break;
            case 1: n.MinW(Some()); break;
            case 2: n.MaxW(Some()); break;
            case 3: n.H(Some()); break;
            case 4: n.FlexBasis(Some()).FlexShrink(0); break;
        }

        _ = kind switch
        {
            1 => n.FlexRow(),
            2 => n.FlexCol().ItemsStart(),
            3 => n.FlexRow().FlexWrap(),
            4 => own == 2 ? n.GridCols(GridTrack.Auto, GridTrack.Fr()) : n.GridCols(GridTrack.Auto, GridTrack.Auto, GridTrack.Fr()),
            5 => n.ColSpan(columns).GridCols(GridTracks.Subgrid),
            _ => n.MinH(5),
        };
        for (int i = kind == 0 ? 0 : random.Next(2, 5); i > 0; i--)
        {
            int seed = random.Next();
            Node Child() => Tree(new Random(seed), depth - 1, kind >= 4 ? own : 0, scale, size, more, length);
            _ = random.Next(6) switch
            {
                0 => n.Show(more, Child),
                1 => n.Child(Child().Absolute().Top(3).Left(3)),
                _ => n.Child(Child()),
            };
        }

        return n;
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(40);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_tree_in_characters_is_laid_out_as_the_same_in_pixels(int seed) => TestWindow.Run(() =>
    {
        var random = new Random(seed);
        var size = Signal(12f);
        var more = Signal(false);
        var window = new Size(500, 400);
        Node Root(Func<float> px, Func<bool> shown, Func<float, float, Length> length) =>
            Tree(new Random(seed), Depth, 0, 1, px, shown, length).SizeFull().FontMono().TextSize(px);
        using var w = new TestWindow(() => Root(() => size.Value, () => more.Value, static (count, _) => Length.Characters(count)), window);
        for (int step = 0; step < FuzzSeeds.Steps(8); step++)
        {
            switch (step == 0 ? 3 : random.Next(3))
            {
                case 0: size.Value = random.Next(8, 24); w.Draw(); break;
                case 1: more.Value = !more.Peek(); w.Draw(); break;
                case 2: w.Resize(window = new Size(random.Next(200, 700), 400)); break;
            }

            float px = size.Peek();
            bool shown = more.Peek();
            using var other = new TestWindow(() => Root(() => px, () => shown, (count, scale) => Length.Px(count * Wide(w, px * scale))), window);
            Boxes(w.Window.Root).Should().Equal(Boxes(other.Window.Root), $"of step {step}");
        }
    });

    static void Carry(TestWindow w)
    {
        w.Window.Dispatch(new MouseDownEvent(new Point(10, 10), MouseButton.Left));
        w.Window.Dispatch(new MouseMoveEvent(new Point(40, 40)));
        w.Window.Dispatch(new MouseMoveEvent(new Point(80, 80)));
        w.Draw();
        w.Window.IsDragging.Should().BeTrue();
    }

    [Fact]
    public void What_is_carried_in_a_drag_is_as_wide_as_its_characters() => TestWindow.Run(() =>
    {
        Node carried = default, inner = default, name = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(40).Draggable(static () => "a name too long to show",
            s => carried = Div().FontMono().TextSize(20).W(Length.Characters(20)).FlexCol().ItemsStart().Children(
                inner = Div().W(InTen).H(4), name = Text(s).Truncate().MaxW(InTen)))), new Size(600, 400));
        Carry(w);
        float wide = Wide(w, 20);
        carried.Layout.Width.Should().BeApproximately(20 * wide, 0.01f);
        inner.Layout.Width.Should().BeApproximately(10 * wide, 0.01f);
        name.Layout.Width.Should().BeApproximately(10 * wide, 0.01f);
    });

    [Fact]
    public void What_is_carried_may_be_a_text_cut_short() => TestWindow.Run(() =>
    {
        Node carried = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(40).Draggable(static () => "a name too long to show",
            s => carried = Text(s).FontMono().TextSize(20).Truncate().MaxW(InTen))), new Size(600, 400));
        Carry(w);
        carried.Layout.Width.Should().BeApproximately(10 * Wide(w, 20), 0.01f);
    });
}

/// <summary>Alone, as it has the process forget that a length was ever counted in characters.</summary>
[Collection(AllocationBudgets.Name)]
public sealed class FirstCharacterLengthTests
{
    [Fact]
    public void The_first_such_length_may_be_made_by_what_is_carried_in_a_drag() => TestWindow.Run(() =>
    {
        bool counted = Length.CountsCharacters;
        Node carried = default, inner = default;
        try
        {
            Length.CountsCharacters = false;
            using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(40).Draggable(static () => "x",
                _ => carried = Div().FlexCol().ItemsStart().Child(inner = Div().W(Length.Characters(10)).H(4)))), new Size(600, 400));
            Length.CountsCharacters.Should().BeFalse();
            w.Window.Dispatch(new MouseDownEvent(new Point(10, 10), MouseButton.Left));
            w.Window.Dispatch(new MouseMoveEvent(new Point(40, 40)));
            w.Window.Dispatch(new MouseMoveEvent(new Point(80, 80)));
            w.Draw();
            inner.Layout.Width.Should().BeGreaterThan(40);
            carried.Layout.Width.Should().Be(inner.Layout.Width);
        }
        finally
        {
            Length.CountsCharacters |= counted;
        }
    });
}
