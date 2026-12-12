using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Retained nodes as handles into the thread's store, and styles shared between them.</summary>
public class NodeStoreTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());

    [Fact]
    public void Identical_styles_are_stored_once_and_a_changed_one_rejoins_when_it_changes_back()
    {
        var before = LiveCounts;
        var cells = new Node[100];
        var window = SignalWindow.Mount(Host, () =>
        {
            var root = Div().FlexCol().Gap(3.25f);
            for (int i = 0; i < cells.Length; i++)
            {
                root.Child(cells[i] = Div().H(10.5f).Px(4.25f).Bg(Rgba.Black));
            }

            return root;
        });
        window.Draw();
        (LiveCounts.Nodes - before.Nodes).Should().Be(101);
        (LiveCounts.Styles - before.Styles).Should().Be(2);   // the root's, and one shared by all 100 cells

        var original = cells[8].Style.BorderColor;
        cells[7].SetBorderColor(Rgba.White);
        (LiveCounts.Styles - before.Styles).Should().Be(3);   // cell 7 now has its own copy
        cells[7].Style.BorderColor.Should().Be(Rgba.White);
        cells[8].Style.BorderColor.Should().Be(original);

        cells[7].SetBorderColor(original);
        (LiveCounts.Styles - before.Styles).Should().Be(2);   // identical again: it rejoins the shared one

        cells[7].StyleRef.BorderColor = Rgba.White;
        cells[7].StyleRef.BorderColor = original;   // a fluent change: copy-on-write, but no automatic rejoin
        (LiveCounts.Styles - before.Styles).Should().Be(3);

        // A bound background or text colour is the node's own and never copies the style.
        cells[9].SetBackground(Rgba.White);
        cells[9].SetTextColor(Rgba.White);
        (LiveCounts.Styles - before.Styles).Should().Be(3);
        cells[9].Background.Should().Be(Rgba.White);
        cells[10].Background.Should().Be(Rgba.Black);
        cells[9].Style.TextColor.Should().BeNull();   // the shared style is untouched

        window.Dispose();
        LiveCounts.Should().Be(before);
    }

    [Fact]
    public void A_text_colour_change_recolours_the_text_under_it_in_place()
    {
        Node bare = default, labelled = default;
        var window = SignalWindow.Mount(Host, () => Div().FlexCol()
            .Child(bare = Div().H(10).Child(Div().H(4)))
            .Child(labelled = Div().H(20).Child(Div().TextColor(Rgba.Black).Child(Text("kept"))).Child(Text("follows"))));
        window.Draw();
        int version = window.Scene.Version;

        bare.SetTextColor(Rgba.White);   // nothing under it draws with a text colour
        window.Draw().Should().BeFalse();
        window.Scene.Version.Should().Be(version);

        var red = Rgba.Hex(0xE5484D);
        labelled.SetTextColor(red);
        window.Draw().Should().BeTrue();
        window.Scene.Version.Should().Be(version);   // no repaint: the glyphs took the colour where they are
        var colours = new HashSet<Rgba>();
        for (int i = 0; i < window.Scene.SpriteCount; i++)
        {
            colours.Add(window.Scene.SortedSprites[i].Color);
        }

        colours.OrderBy(c => c.R).Should().Equal([Rgba.Black, red]);   // "kept" sets its own colour; "follows" takes the new one

        // A state style takes the set colour as its base, so a hover colour can win over it.
        labelled.Hover(s => s.TextColor(Rgba.White));
        labelled.SetTextColor(Rgba.Black);
        window.Draw();
        colours.Clear();
        for (int i = 0; i < window.Scene.SpriteCount; i++)
        {
            colours.Add(window.Scene.SortedSprites[i].Color);
        }

        colours.Should().Equal([Rgba.Black]);
        window.Dispose();
    }

    [Fact]
    public void A_removed_item_frees_its_nodes_and_old_handles_report_it()
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var made = new Dictionary<int, Node>();
        var window = SignalWindow.Mount(Host, () => Div().For(items, i => made[i] = Div().Child(Text($"{i}"))));
        window.Draw();
        var two = made[2];
        two.IsAlive.Should().BeTrue();
        int nodes = LiveCounts.Nodes;

        items.Value = [1, 3];
        two.IsAlive.Should().BeFalse();
        LiveCounts.Nodes.Should().Be(nodes - 2);
        FluentActions.Invoking(() => two.SetBackground(Rgba.White)).Should().ThrowExactly<ObjectDisposedException>();

        // The freed slot is reused by the next node; the old handle still sees its own node as gone.
        items.Value = [1, 3, 4];
        two.IsAlive.Should().BeFalse();
        made[4].IsAlive.Should().BeTrue();
        window.Dispose();
    }

    [Fact]
    public void A_binding_outliving_its_node_stops_applying()
    {
        var items = Signal<IReadOnlyList<int>>([1, 2]);
        var color = Signal(Rgba.Black);
        Node target = default;
        var window = SignalWindow.Mount(Host, () => Div().For(items, i => i == 2 ? target = Div() : Div()));
        int runs = 0;
        var binding = Reactive.Bind(target, color, (n, c) => { runs++; n.SetBackground(c); });   // owned by no scope
        runs.Should().Be(1);

        items.Value = [1];          // frees the target
        color.Value = Rgba.White;   // the effect runs but finds its node gone, and must not throw
        runs.Should().Be(1);
        binding.Dispose();
        window.Dispose();
    }

    [Fact]
    public void Show_frees_the_branch_it_replaces()
    {
        var before = LiveCounts;
        var on = Signal(true);
        var window = SignalWindow.Mount(Host, () => Div().Show(() => on.Value, () => Div().Child(Text("a")), () => Text("b")));
        window.Draw();
        int mounted = LiveCounts.Nodes;
        on.Value = false;
        LiveCounts.Nodes.Should().Be(mounted - 1);   // two nodes replaced by one
        on.Value = true;
        LiveCounts.Nodes.Should().Be(mounted);
        window.Dispose();
        LiveCounts.Should().Be(before);
    }

    [Fact]
    public void A_node_can_have_only_one_parent()
    {
        var child = Text("x");
        var window = SignalWindow.Mount(Host, () => Div().Child(child));
        FluentActions.Invoking(() => window.Root.Child(child)).Should().ThrowExactly<InvalidOperationException>();
        window.Dispose();
    }

    [Fact]
    public void Static_children_keep_their_place_around_a_list()
    {
        var items = Signal<IReadOnlyList<string>>(["b", "c"]);
        var window = SignalWindow.Mount(Host, () => Div().Child(Text("a")).For(items, s => Text(s)).Child(Text("z")));
        window.Draw();
        Texts(window.Root).Should().Be("abcz");
        items.Value = ["c", "x", "b"];
        Texts(window.Root).Should().Be("acxbz");
        window.Dispose();

        static string Texts(Node parent) => string.Concat(parent.ChildNodes.Select(c => c.Text));
    }
}
