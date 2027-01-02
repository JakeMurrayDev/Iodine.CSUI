using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A virtual list that scrolls across its rows and is told how much room they need.</summary>
public sealed class RowsAcrossTests
{
    [Theory]
    [InlineData(Orientation.Vertical)]
    [InlineData(Orientation.Horizontal)]
    public void The_content_is_as_wide_as_the_app_says_and_narrows_again(Orientation orientation) => TestWindow.Run(() =>
    {
        var width = Signal(500f);
        IReadOnlyList<int> items = [.. Enumerable.Range(0, 1000)];
        bool down = orientation == Orientation.Vertical;
        Node view = default;
        using var w = new TestWindow(() =>
        {
            view = VirtualList(() => items, 20, r => (down ? Div().H(20) : Div().W(20)).Child(Div().Size(900).Absolute()), orientation: orientation)
                .RowsAcross(() => width.Value);
            return Div().Child(view.Size(300).OverflowScroll());
        });
        float Across() => down ? view.ContentSize.Width : view.ContentSize.Height;
        float Row() => down ? view.ChildNodes.First(static n => n.Layout.Height == 20).Layout.Width : view.ChildNodes.First(static n => n.Layout.Width == 20).Layout.Height;
        Across().Should().Be(500, "what a row holds isn't asked");
        Row().Should().Be(500);
        width.Value = 400;
        w.Draw();
        Across().Should().Be(400);
        width.Value = 100;
        w.Draw();
        Across().Should().Be(300, "the view is wider");
        width.Value = 600;
        w.Draw();
        view.ScrollOffset = down ? new Point(300, 4000) : new Point(4000, 300);
        w.Draw();
        Across().Should().Be(600);
        _ = down ? view.OverflowYScroll() : view.OverflowXScroll();
        w.Draw();
        width.Value = 700;
        w.Draw();
        Row().Should().Be(300);
        view.OverflowScroll();
        w.Draw();
        Across().Should().Be(700);
    });
}
