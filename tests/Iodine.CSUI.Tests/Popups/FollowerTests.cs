using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A node that follows another (<see cref="NodeExtensions.FollowedBy"/>) goes wherever that one is put, takes no room there,
/// and is freed with it, so that a method can give a node a popup and return the node itself.
/// </summary>
public class FollowerTests
{
    readonly Dictionary<Node, string> _names = [];

    Node Box(string name) => Named(Div(), name);

    Node Portal(string name) => Named(Div().Fixed(), name);

    Node Named(Node node, string name)
    {
        _names[node] = name;
        return node;
    }

    string[] Names(Node parent) => [.. parent.ChildNodes.Select(n => _names[n])];

    [Fact]
    public void A_follower_goes_just_after_its_node_however_that_one_is_added() => TestWindow.Run(() =>
    {
        var more = Signal(true);
        var items = Signal<IReadOnlyList<string>>(["one", "two"]);
        Node row = default, shown = default, listed = default, late = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            row = Div().FlexRow().Children(Box("a").FollowedBy(Portal("a's")), Box("b")),
            shown = Div().Show(() => more.Value, () => Box("branch").FollowedBy(Portal("branch's"))).Child(Box("after")),
            listed = Div().For(() => items.Value, i => Box(i).FollowedBy(Portal(i + "'s"))),
            late = Div().Children(Box("first"), Box("last"))));
        Names(row).Should().Equal("a", "a's", "b");
        Names(shown).Should().Equal("branch", "branch's", "after");
        Names(listed).Should().Equal("one", "one's", "two", "two's");
        late.FirstChild.FollowedBy(Portal("first's")).FollowedBy(Portal("first's second"));
        Names(late).Should().Equal("first", "first's", "first's second", "last");
        items.Value = ["two", "three", "one"];
        more.Value = false;
        w.Draw();
        Names(listed).Should().Equal("two", "two's", "three", "three's", "one", "one's");
        Names(shown).Should().Equal("after");
        w.Window.CheckInvariants();
    });

    [Fact]
    public void A_follower_takes_no_room_and_its_node_fills_its_parent() => TestWindow.Run(() =>
    {
        Node filling = default;
        using var w = new TestWindow(() => Div().Child(Div().W(300).FlexRow().Gap(10).Children(
            filling = Div().H(20).FollowedBy(Portal("its")).Flex1(), Div().W(90).H(20))));
        w.Draw();
        filling.BoundsIn().Width.Should().Be(200);
    });

    [Fact]
    public void A_follower_is_freed_with_its_node_and_leaves_no_entry() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        List<Node> portals = [];
        using (var w = new TestWindow(() => Div().Children(
            Div().For(() => items.Value, i =>
            {
                var portal = Portal("its");
                portals.Add(portal);
                return Div().FollowedBy(portal);
            }),
            Div().Child(Div().FollowedBy(Portal("deep"))))))
        {
            w.Draw();
            UiStore.Current.FollowerCount.Should().Be(4);
            items.Value = [2];
            w.Draw();
            portals.Select(static p => p.IsAlive).Should().Equal(false, true, false);
            UiStore.Current.FollowerCount.Should().Be(2);
            w.Window.CheckInvariants();
        }

        UiStore.Current.FollowerCount.Should().Be(0);
        portals.Should().OnlyContain(static p => !p.IsAlive);
    });

    [Fact]
    public void What_follows_a_part_of_a_text_goes_after_the_text_and_goes_with_the_part() => TestWindow.Run(() =>
    {
        var linked = Signal(true);
        Node parent = default, text = default;
        using var w = new TestWindow(() => Div().Child(parent = Div().FlexCol().Children(
            text = Text("See ").Show(() => linked.Value, () => Text("the rules").FollowedBy(Portal("rules"))),
            Box("after"))));
        w.Draw();
        parent.ChildNodes.Should().HaveCount(3);
        _names[text.NextSibling].Should().Be("rules");
        linked.Value = false;
        w.Draw();
        parent.ChildNodes.Should().HaveCount(2);
        w.Window.CheckInvariants();
        linked.Value = true;
        w.Draw();
        _names[text.NextSibling].Should().Be("rules");
    });

    [Fact]
    public void A_window_whose_root_is_followed_holds_both() => TestWindow.Run(() =>
    {
        Node made = default;
        using var w = new TestWindow(() => made = Box("page").FollowedBy(Portal("its")), new Size(400, 300));
        w.Draw();
        Names(w.Window.Root).Should().Equal("page", "its");
        made.WindowBounds().Box.Should().Be(new Bounds(0, 0, 400, 300));
    });

    [Fact]
    public void Only_a_node_that_takes_no_room_and_has_no_parent_can_follow() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div());
        var node = Div();
        node.Invoking(static n => n.FollowedBy(Div())).Should().Throw<ArgumentException>();
        var portal = Portal("its");
        Div().Child(portal);
        node.Invoking(n => n.FollowedBy(portal)).Should().Throw<InvalidOperationException>();
    });
}
