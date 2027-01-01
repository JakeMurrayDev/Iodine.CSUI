using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The skins' two panes with a divider between them: each is the headless splitter, and its panes fill their sides.</summary>
[Collection(AllocationBudgets.Name)]
public class SplitterTests
{
    sealed class Rig : IDisposable
    {
        public readonly Signal<float> Size = Signal(200f);
        public Node First, Second;
        public readonly TestWindow W;

        public Rig(string skin, Orientation orientation = Orientation.Horizontal, bool sizesSecond = false)
        {
            W = new TestWindow(() =>
            {
                First = Div().Bg(Rgba.White);
                Second = Div().Bg(Rgba.White);
                return skin == "Mac"
                    ? Mac.Root(Div().SizeFull()).Child(Mac.SplitView(First, Second, Size, 100, 400, "Folders' width", orientation, sizesSecond, usual: 180, leastOther: 150))
                    : Win.Root(Div().SizeFull()).Child(Win.Splitter(First, Second, Size, 100, 400, "Folders' width", orientation, sizesSecond, usual: 180, leastOther: 150));
            }, new Size(600, 600));
            W.Draw();
        }

        public AccessNode Divider => W.Get(Role.Separator, "Folders' width");

        public void Dispose() => W.Dispose();
    }

    public static TheoryData<string, Orientation, bool> Cases => new()
    {
        { "Mac", Orientation.Horizontal, false }, { "Mac", Orientation.Vertical, true },
        { "Win", Orientation.Horizontal, false }, { "Win", Orientation.Horizontal, true }, { "Win", Orientation.Vertical, false }, { "Win", Orientation.Vertical, true },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_divider_sizes_one_pane_and_both_fill_their_sides(string skin, Orientation orientation, bool sizesSecond) => TestWindow.Run(() =>
    {
        using var r = new Rig(skin, orientation, sizesSecond);
        bool across = orientation == Orientation.Horizontal;
        float Along(Node n) => across ? n.Layout.Width : n.Layout.Height;
        float Other(Node n) => across ? n.Layout.Height : n.Layout.Width;
        Node sized = sizesSecond ? r.Second : r.First, rest = sizesSecond ? r.First : r.Second;
        float thick = Along(r.Divider.Node);
        thick.Should().Be(skin == "Mac" ? 1 : 8);
        (Along(sized), Along(rest)).Should().Be((200, 600 - 200 - thick));
        (Other(sized), Other(rest)).Should().Be((600, 600));

        var from = r.Divider.Node.MiddleInWindow;
        r.W.Drag(from, from + (across ? new Point(30, 4) : new Point(4, 30)));
        r.Size.Value.Should().Be(sizesSecond ? 170 : 230);
        r.Divider.Node.Focus();
        r.W.Key(Key.End).Draw();
        Along(sized).Should().Be(400);
        r.W.DoubleClick(r.Divider).Draw();
        Along(sized).Should().Be(180);
        r.W.Resize(new Size(300, 300)).Draw();
        Along(rest).Should().Be(150);
    });

    [Theory]
    [InlineData("Mac")]
    [InlineData("Win")]
    public void Dragging_a_divider_allocates_nothing(string skin) => TestWindow.Run(() =>
    {
        using var r = new Rig(skin);
        var at = r.Divider.Node.MiddleInWindow;
        r.W.Press(at).Hover(new Point(220, at.Y));
        r.W.CheckAllocations(i => r.W.Hover(new Point(200 + (i % 40), at.Y)));
        r.W.Release();
    });

    [Fact]
    public void The_Windows_divider_fills_as_it_is_pointed_at_and_dragged() => TestWindow.Run(() =>
    {
        using var r = new Rig("Win");
        var divider = r.Divider.Node;
        divider.Style.Background.A.Should().Be(0);
        r.W.Hover(divider).Draw();
        var hovered = divider.Style.Background;
        hovered.A.Should().BeGreaterThan(0);
        r.W.Press(divider).Hover(new Point(590, 300)).Draw();
        divider.Style.Background.Should().NotBe(hovered, "the pointer is past the divider, which is still held");
        divider.Style.Background.A.Should().BeGreaterThan(0);
        r.W.Release().Draw();
        divider.Style.Background.A.Should().Be(0);
    });
}
