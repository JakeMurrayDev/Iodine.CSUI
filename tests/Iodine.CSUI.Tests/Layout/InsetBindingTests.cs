using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A box out of the flow follows bound insets, and moving it lays out nothing else again.</summary>
[Collection(AllocationBudgets.Name)]
public class InsetBindingTests
{
    public static TheoryData<string> Sides => ["Top", "Right", "Bottom", "Left", "Start", "End"];

    static Node Bind(Node n, string side, Func<float> inset) => side switch
    {
        "Top" => n.Top(inset),
        "Right" => n.Right(inset),
        "Bottom" => n.Bottom(inset),
        "Left" => n.Left(inset),
        "Start" => n.Start(inset),
        _ => n.End(inset),
    };

    static float Where(Node box, string side, bool mirrored)
    {
        var b = box.Layout;
        return side switch
        {
            "Top" => b.Y,
            "Bottom" => 200 - b.Y - b.Height,
            "Left" => b.X,
            "Right" => 400 - b.X - b.Width,
            "Start" => mirrored ? 400 - b.X - b.Width : b.X,
            _ => mirrored ? b.X : 400 - b.X - b.Width,
        };
    }

    [Theory]
    [MemberData(nameof(Sides))]
    public void A_box_out_of_the_flow_follows_its_bound_inset(string side) => TestWindow.Run(() =>
    {
        foreach (bool mirrored in new[] { false, true })
        {
            foreach (bool @fixed in new[] { false, true })
            {
                foreach (bool stated in new[] { false, true })
                {
                    var at = Signal(10f);
                    Node box = default;
                    using var w = new TestWindow(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
                    {
                        box = Div().Size(20);
                        box = Bind(@fixed ? box.Fixed() : box.Absolute(), side, () => at.Value);
                        if (stated)
                        {
                            box.Hover(static s => s.Opacity(0.5f));
                        }

                        return Div().SizeFull().Child(box);
                    }), new Size(400, 200));
                    Where(box, side, mirrored).Should().Be(10);
                    at.Value = 35;
                    w.Draw();
                    Where(box, side, mirrored).Should().Be(35);
                    at.Value = 35;
                    w.Draw();
                    Where(box, side, mirrored).Should().Be(35);
                    at.Value = 5;
                    w.Draw();
                    Where(box, side, mirrored).Should().Be(5);
                }
            }
        }
    });

    [Fact]
    public void Two_bound_insets_stretch_a_box_and_what_it_holds() => TestWindow.Run(() =>
    {
        Signal<float> left = Signal(10f), right = Signal(20f);
        Node box = default, inner = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(
            box = Div().Absolute().Top(0).H(30).Left(() => left.Value).Right(() => right.Value).Flex().Child(inner = Div().Flex1())), new Size(400, 200));
        (box.Layout.X, inner.Layout.Width).Should().Be((10, 370));
        left.Value = 50;
        w.Draw();
        (box.Layout.X, inner.Layout.Width).Should().Be((50, 330));
        right.Value = 150;
        w.Draw();
        (box.Layout.X, inner.Layout.Width).Should().Be((50, 200));
    });

    [Fact]
    public void A_box_put_where_the_tree_reads_the_other_way_keeps_following() => TestWindow.Run(() =>
    {
        var at = Signal(10f);
        var box = Div().Size(20).Absolute().Top(0).Start(() => at.Value);
        using var w = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () => Div().SizeFull().Child(box)), new Size(400, 200));
        box.Layout.X.Should().Be(370);
        at.Value = 30;
        w.Draw();
        box.Layout.X.Should().Be(350);
    });

    [Fact]
    public void A_moved_box_is_drawn_and_pressed_where_it_is_now() => TestWindow.Run(() =>
    {
        var down = Signal(0f);
        int presses = 0;
        Node box = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(box = Div().Size(20).Absolute().Left(0).Top(() => down.Value).Bg(Rgba.Black).OnClick(_ => presses++)), new Size(400, 200));
        down.Value = 100;
        w.Draw();
        box.WindowBounds().Box.Y.Should().Be(100);
        w.Click(new Point(10, 10));
        presses.Should().Be(0);
        w.Click(new Point(10, 110));
        presses.Should().Be(1);
    });

    [Fact]
    public void Moving_a_box_lays_out_neither_what_it_holds_nor_what_is_beside_it() => TestWindow.Run(() =>
    {
        var at = Signal(0f);
        Node box = default, beside = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            beside = Div().FlexCol().Children(Text("One"), Text("Two")),
            box = Div().Size(20).Absolute().Top(() => at.Value).Left(0).Child(Text("Moved"))), new Size(400, 400));
        var tree = box.Store.Tree;
        at.Value = 50;
        box.Store.Graph.Flush();
        tree.IsLayoutValid(box.Parent.Id).Should().BeFalse();
        tree.IsLayoutValid(beside.Id).Should().BeTrue();
        tree.IsLayoutValid(box.FirstChild.Id).Should().BeTrue();
        w.Draw();
        box.Layout.Y.Should().Be(50);
    });

    [Fact]
    public void A_bound_inset_moves_its_box_with_no_allocation() => TestWindow.Run(() =>
    {
        var at = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Text("Above"), Div().Flex1().Child(Div().Size(20).Absolute().Top(() => at.Value).Start(() => at.Value * 2).Child(Text("Moved")))));
        w.CheckAllocations(i => at.Value = i % 90);
    });
}
