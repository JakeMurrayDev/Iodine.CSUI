using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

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
            for (int i = 0; i < cells.Length; i++) root.Child(cells[i] = Div().H(10.5f).Px(4.25f).Bg(Rgba.Black));
            return root;
        });
        window.Draw();
        Assert.Equal(101, LiveCounts.Nodes - before.Nodes);
        Assert.Equal(2, LiveCounts.Styles - before.Styles);   // the root's, and one shared by all 100 cells

        var original = cells[8].Style.BorderColor;
        cells[7].SetBorderColor(Rgba.White);
        Assert.Equal(3, LiveCounts.Styles - before.Styles);   // cell 7 now has its own copy
        Assert.Equal(Rgba.White, cells[7].Style.BorderColor);
        Assert.Equal(original, cells[8].Style.BorderColor);

        cells[7].SetBorderColor(original);
        Assert.Equal(2, LiveCounts.Styles - before.Styles);   // identical again: it rejoins the shared one

        cells[7].StyleRef.BorderColor = Rgba.White;
        cells[7].StyleRef.BorderColor = original;   // a fluent change: copy-on-write, but no automatic rejoin
        Assert.Equal(3, LiveCounts.Styles - before.Styles);

        // A bound background or text colour is the node's own and never copies the style.
        cells[9].SetBackground(Rgba.White);
        cells[9].SetTextColor(Rgba.White);
        Assert.Equal(3, LiveCounts.Styles - before.Styles);
        Assert.Equal(Rgba.White, cells[9].Background);
        Assert.Equal(Rgba.Black, cells[10].Background);
        Assert.Null(cells[9].Style.TextColor);   // the shared style is untouched

        window.Dispose();
        Assert.Equal(before, LiveCounts);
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
        Assert.False(window.Draw());
        Assert.Equal(version, window.Scene.Version);

        var red = Rgba.Hex(0xE5484D);
        labelled.SetTextColor(red);
        Assert.True(window.Draw());
        Assert.Equal(version, window.Scene.Version);   // no repaint: the glyphs took the colour where they are
        var colours = new HashSet<Rgba>();
        for (int i = 0; i < window.Scene.SpriteCount; i++) colours.Add(window.Scene.SortedSprites[i].Color);
        Assert.Equal([Rgba.Black, red], colours.OrderBy(c => c.R));   // "kept" sets its own colour; "follows" takes the new one

        // A state style takes the set colour as its base, so a hover colour can win over it.
        labelled.Hover(s => s.TextColor(Rgba.White));
        labelled.SetTextColor(Rgba.Black);
        window.Draw();
        colours.Clear();
        for (int i = 0; i < window.Scene.SpriteCount; i++) colours.Add(window.Scene.SortedSprites[i].Color);
        Assert.Equal([Rgba.Black], colours);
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
        Assert.True(two.IsAlive);
        int nodes = LiveCounts.Nodes;

        items.Value = [1, 3];
        Assert.False(two.IsAlive);
        Assert.Equal(nodes - 2, LiveCounts.Nodes);
        Assert.Throws<ObjectDisposedException>(() => two.SetBackground(Rgba.White));

        // The freed slot is reused by the next node; the old handle still sees its own node as gone.
        items.Value = [1, 3, 4];
        Assert.False(two.IsAlive);
        Assert.True(made[4].IsAlive);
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
        Assert.Equal(1, runs);

        items.Value = [1];          // frees the target
        color.Value = Rgba.White;   // the effect runs but finds its node gone, and must not throw
        Assert.Equal(1, runs);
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
        Assert.Equal(mounted - 1, LiveCounts.Nodes);   // two nodes replaced by one
        on.Value = true;
        Assert.Equal(mounted, LiveCounts.Nodes);
        window.Dispose();
        Assert.Equal(before, LiveCounts);
    }

    [Fact]
    public void A_node_can_have_only_one_parent()
    {
        var child = Text("x");
        var window = SignalWindow.Mount(Host, () => Div().Child(child));
        Assert.Throws<InvalidOperationException>(() => window.Root.Child(child));
        window.Dispose();
    }

    [Fact]
    public void Static_children_keep_their_place_around_a_list()
    {
        var items = Signal<IReadOnlyList<string>>(["b", "c"]);
        var window = SignalWindow.Mount(Host, () => Div().Child(Text("a")).For(items, s => Text(s)).Child(Text("z")));
        window.Draw();
        Assert.Equal("abcz", Texts(window.Root));
        items.Value = ["c", "x", "b"];
        Assert.Equal("acxbz", Texts(window.Root));
        window.Dispose();

        static string Texts(Node parent) => string.Concat(parent.ChildNodes.Select(c => c.Text));
    }
}
