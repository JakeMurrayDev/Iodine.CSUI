using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A node that takes the pointer beyond its box.</summary>
public class HitOutsetTests
{
    [Fact]
    public void Rows_with_a_gap_between_them_take_it_with_half_each_and_stay_where_they_were() => TestWindow.Run(() =>
    {
        var clicked = new List<int>();
        var rows = new Node[3];
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(4).Children(
            rows[0] = Div().H(20).HitOutset(4, 2).OnClick(_ => clicked.Add(0)),
            rows[1] = Div().H(20).HitOutset(4, 2).OnClick(_ => clicked.Add(1)),
            rows[2] = Div().H(20).OnClick(_ => clicked.Add(2))));
        rows[1].WindowBounds().Box.Y.Should().Be(44);
        w.Click(new Point(50, 41)).Click(new Point(50, 43)).Click(new Point(17, 50)).Click(new Point(15, 50)).Click(new Point(50, 65)).Click(new Point(50, 67));
        clicked.Should().Equal(0, 1, 1, 1);
        rows[2].HitOutset(4, 2);
        w.Draw().Click(new Point(50, 67));
        rows[0].HitOutset(0, 0);
        w.Draw().Click(new Point(50, 41));
        clicked.Should().Equal(0, 1, 1, 1, 2);
    });

    [Fact]
    public void What_clips_a_node_clips_its_room_and_a_sibling_drawn_later_keeps_its_own() => TestWindow.Run(() =>
    {
        int small = 0, over = 0;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Absolute().Left(0).Top(0).Size(100).OverflowHidden().Child(
                Div().Absolute().Left(80).Top(0).Size(20).HitOutset(20, 20).OnClick(_ => small++)),
            Div().Absolute().Left(0).Top(30).Size(100).OnClick(_ => over++)));
        w.Click(new Point(110, 10));
        small.Should().Be(0);
        w.Click(new Point(70, 10)).Click(new Point(70, 35));
        (small, over).Should().Be((1, 1));
    });

    [Fact]
    public void Hovering_the_room_hovers_the_node() => TestWindow.Run(() =>
    {
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(node = Div().Size(20).HitOutset(10, 10).Hover(static s => s.Bg(Rgba.Black))));
        w.Hover(new Point(12, 12));
        node.Style.Background.Should().Be(Rgba.Black);
        w.Hover(new Point(5, 5));
        node.Style.Background.IsTransparent.Should().BeTrue();
    });

    [Fact]
    public void Room_is_never_negative() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div());
        var node = w.Window.Root;
        FluentActions.Invoking(() => node.HitOutset(-1, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => node.HitOutset(0, float.PositiveInfinity)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => node.HitOutset(float.NaN, 0)).Should().Throw<ArgumentOutOfRangeException>();
    });
}
