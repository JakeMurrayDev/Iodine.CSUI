using System.Reflection;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Actions an assistive technology offers by name, for what others do with a gesture.</summary>
public class NamedActionTests
{
    [Fact]
    public void A_node_offers_actions_by_name() => TestWindow.Run(() =>
    {
        List<string> did = [];
        Signal<bool> read = Signal(false), busy = Signal(false);
        using var w = new TestWindow(() => Div().Children(
            Div().H(40).Role(Role.Button).Label("Letter").OnClick(_ => did.Add("open")).Disabled(() => busy.Value)
                .OnAccessAction("Delete", () => did.Add("delete"))
                .OnAccessAction(() => read.Value ? "Mark as unread" : "Mark as read", () => read.Value = !read.Peek())
                .OnAccessAction(() => read.Value ? "Archive" : null, () => did.Add("archive")),
            Div().H(40).Role(Role.Button).Label("Other")));
        w.Get(Role.Button, "Other").Actions.Should().BeEmpty();
        w.Get(Role.Button, "Letter").Actions.Should().Equal("Delete", "Mark as read");
        w.Do(w.Get(Role.Button, "Letter"), "Delete").Do(w.Get(Role.Button, "Letter"), "Mark as read");
        did.Should().Equal("delete");
        w.Get(Role.Button, "Letter").Actions.Should().Equal("Delete", "Mark as unread", "Archive");
        FluentActions.Invoking(() => w.Do(w.Get(Role.Button, "Letter"), "Mark as read")).Should().ThrowExactly<InvalidOperationException>();

        var source = Bridge(w);
        ulong letter = SignalWindow.AccessKitId(w.Get(Role.Button, "Letter").Node, w.Tree.Root.Node);
        source.NamedActions(letter).Should().Equal("Delete", "Mark as unread", "Archive");
        source.Perform(letter, "Archive").Should().BeTrue();
        source.Perform(letter, "Fly").Should().BeFalse();
        did.Should().Equal("delete", "archive");
        busy.Value = true;
        source.NamedActions(letter).Should().BeEmpty("a disabled node does nothing");
        source.Perform(letter, "Archive").Should().BeFalse();
        source.NamedActions(12345).Should().BeEmpty("a node that is gone offers nothing");
    });

    [Fact]
    public void A_node_in_an_inert_part_does_nothing_by_name_either() => TestWindow.Run(() =>
    {
        int did = 0;
        var inert = Signal(true);
        Node letter = default;
        using var w = new TestWindow(() => Div().Inert(() => inert.Value).Child(
            letter = Div().H(40).Role(Role.Button).Label("Letter").OnClick(_ => did++).OnAccessAction("Delete", () => did++)));
        w.Window.DoAccessAction(letter, AccessAction.Click).Should().BeFalse();
        w.Window.DoAccessAction(letter, "Delete").Should().BeFalse();
        did.Should().Be(0);
        letter.Store.NamedActions(letter).Should().BeEmpty();
        inert.Value = false;
        w.Draw();
        w.Window.DoAccessAction(letter, "Delete").Should().BeTrue();
    });

    [Fact]
    public void An_action_may_take_its_own_node_away() => TestWindow.Run(() =>
    {
        var there = Signal(true);
        using var w = new TestWindow(() => Div().Show(() => there.Value, () => Div().H(40).Role(Role.Button).Label("Letter").OnAccessAction("Delete", () => there.Value = false)));
        w.Do(w.Get(Role.Button, "Letter"), "Delete").Draw();
        w.Query(Role.Button).Should().BeNull();
    });

    static IAccessSource Bridge(TestWindow w)
    {
        w.Window.AccessKitUpdate(full: true);
        return (IAccessSource)typeof(SignalWindow).GetField("_accessBridge", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.Window)!;
    }
}
