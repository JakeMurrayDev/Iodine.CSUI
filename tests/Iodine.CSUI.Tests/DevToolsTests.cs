using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// DevTools: what the graph keeps for it, and its window, driven as a person would: a second test window on the same
/// thread, looking at the first.
/// </summary>
public class DevToolsTests
{
    static TestWindow Open(TestWindow app, out DevTools tools)
    {
        var dev = TestWindow.Attach(host => app.Window.OpenDevTools(host).Window, new Size(1000, 700));
        tools = app.Window.DevTools!;
        tools.RefreshInterval = TimeSpan.Zero;   // catch up as the app draws
        return dev;
    }

    static string Line([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => $"DevToolsTests.cs:{line}";

    [Fact]
    public void The_graph_keeps_sites_and_run_counts_only_while_recording_and_names_always() => TestWindow.Run(() =>
    {
        var g = Graph.Current;
        Assert.False(g.Records);
        var before = Signal(1).Named("before");
        var quiet = Memo(() => before.Value + 1);
        int runs = 0;
        var root = Reactive.Root(o =>
        {
            Effect(() => { _ = quiet.Value; runs++; });
            return o;
        });
        before.Value = 2;
        Assert.Equal(2, runs);
        Assert.Null(g.Notes);                         // nothing kept: not a run count, not a site

        GraphNotes.Opened(g);
        try
        {
            Assert.True(g.Records);
            Signal<string> name = null!;
            Memo<int> length = default;
            string signalLine = "", memoLine = "", effectLine = "";
            var owner = Reactive.Root(o =>
            {
                name = Signal("Ada"); signalLine = Line();
                length = Memo(() => name.Value.Length).Named("length"); memoLine = Line();
                Effect(() => _ = length.Value); effectLine = Line();
                return o;
            });
            name.Value = "Grace";
            name.Value = "Hopper";

            // The effect, the memo and the signal, found by following what the effect read.
            var effects = new List<GraphItem>();
            for (int id = 1; id < g.NodeLimit; id++)
                if (g.Nodes[id].Kind == NodeKind.Effect && GraphQuery.Site(g, id) == effectLine) effects.Add(new(id, g.Nodes[id].Gen));
            var effect = Assert.Single(effects);
            Assert.Equal("effect", GraphQuery.Kind(g, effect.Id));
            Assert.Equal(3, GraphQuery.Runs(g, effect.Id));       // its first run and one for each change

            var reads = new List<GraphItem>();
            GraphQuery.Reads(g, effect.Id, reads);
            var memo = Assert.Single(reads);
            Assert.Equal("memo", GraphQuery.Kind(g, memo.Id));
            Assert.Equal("length", GraphQuery.Name(g, memo.Id));
            Assert.Equal("length", GraphQuery.Label(g, memo.Id));
            Assert.Equal(memoLine, GraphQuery.Site(g, memo.Id));
            Assert.Equal("6", GraphQuery.Value(g, memo.Id));

            reads.Clear();
            GraphQuery.Reads(g, memo.Id, reads);
            var source = Assert.Single(reads);
            Assert.Equal("signal", GraphQuery.Kind(g, source.Id));
            Assert.Null(GraphQuery.Name(g, source.Id));
            Assert.Equal(signalLine, GraphQuery.Site(g, source.Id));
            Assert.Equal(signalLine, GraphQuery.Label(g, source.Id));   // no name: where it was made
            Assert.Equal("\"Hopper\"", GraphQuery.Value(g, source.Id));
            Assert.Equal("string", GraphQuery.TypeOf(g, source.Id));

            var readers = new List<GraphItem>();
            GraphQuery.ReadBy(g, source.Id, readers);
            Assert.Equal(memo, Assert.Single(readers));

            // A signal made before recording has its name, but no site.
            _ = Untrack(() => quiet.Value);
            Assert.Null(GraphNotes.SignalNoteOf(before)?.File);
            Assert.Equal("before", GraphNotes.SignalNoteOf(before)?.Name);
        }
        finally { GraphNotes.Closed(g); }
        Assert.False(g.Records);
    });

    [Fact]
    public void Values_are_shown_through_their_own_text_cut_short() => TestWindow.Run(() =>
    {
        Assert.Equal("42", GraphNotes.Format(42));
        Assert.Equal("false", GraphNotes.Format(false));
        Assert.Equal("true", GraphNotes.Format<bool?>(true));
        Assert.Equal("null", GraphNotes.Format<bool?>(null));
        Assert.Equal("null", GraphNotes.Format<string?>(null));
        Assert.Equal("\"a\"", GraphNotes.Format("a"));
        Assert.Equal("3 items", GraphNotes.Format(new List<int> { 1, 2, 3 }));
        Assert.Equal("one⏎two", GraphNotes.Format("one\ntwo").Trim('"'));
        Assert.Equal(60, GraphNotes.Format(new string('x', 100)).Length);
        Assert.Equal("List<int>", GraphNotes.TypeName<List<int>>());
        Assert.Equal("Dictionary<string, bool>", GraphNotes.TypeName<Dictionary<string, bool>>());
    });

    [Fact]
    public void A_ui_nodes_bindings_are_found_with_what_they_read() => TestWindow.Run(() =>
    {
        var count = Signal(2).Named("count");
        Node label = default, box = default;
        using var w = new TestWindow(() => Div().Children(
            label = Text(() => $"{count.Value}"),
            box = Div().W(10).H(10).Bg(() => count.Value > 2 ? Rgba.White : Rgba.Black)));
        var g = Graph.Current;
        var found = new List<GraphItem>();
        GraphQuery.BindingsOf(g, label.Id, label.Gen, found);
        var text = Assert.Single(found);
        Assert.Equal("binding", GraphQuery.Kind(g, text.Id));
        Assert.Equal((label.Id, label.Gen), GraphQuery.Target(g, text.Id));
        var reads = new List<GraphItem>();
        GraphQuery.Reads(g, text.Id, reads);
        Assert.Equal("count", GraphQuery.Name(g, Assert.Single(reads).Id));

        found.Clear();
        GraphQuery.BindingsOf(g, box.Id, box.Gen, found);
        Assert.Equal("binding", GraphQuery.Kind(g, Assert.Single(found).Id));
    });

    [Fact]
    public void DevTools_shows_the_tree_and_follows_the_app() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["one", "two"]);
        Node list = default;
        using var app = new TestWindow(() => Div().SizeFull().Child(
            list = Div().FlexRow().Gap(4).For(() => items.Value, s => Text(s))));
        using var dev = Open(app, out var tools);
        Assert.Same(tools, app.Window.DevTools);
        Assert.True(Graph.Current.Records);
        Assert.Equal(app.Window.Root, tools.Selected);

        IReadOnlyList<AccessNode> Rows() => dev.Get(Role.List, "Elements").QueryAll(Role.ListItem, exact: false);

        // Selecting a node opens the rows above it, not its own.
        tools.Select(list);
        dev.Draw();
        Assert.Contains(Rows(), r => r.Name == "div row" && r.Has(AccessStates.Selected) && !r.Has(AccessStates.Expanded));
        Assert.DoesNotContain(Rows(), r => r.Name == "text \"one\"");
        Assert.Contains(dev.Tree.All, n => n.Name == $"div #{list.Id}");

        // Arrow keys walk the tree: right opens, down goes to the first text, left back up, and left again closes.
        dev.Click(Rows().First(r => r.Name == "div row"));
        dev.Key(Key.Right);
        Assert.Contains(Rows(), r => r.Name == "div row" && r.Has(AccessStates.Expanded));
        Assert.Contains(Rows(), r => r.Name == "text \"one\"");
        dev.Key(Key.Right);
        Assert.Equal("one", tools.Selected.Text);
        dev.Key(Key.Down);
        Assert.Equal("two", tools.Selected.Text);
        dev.Key(Key.Left);
        Assert.Equal(list, tools.Selected);

        // The app changes; DevTools follows when it draws.
        items.Value = ["one", "two", "three"];
        app.Draw();
        dev.Draw();
        Assert.Contains(Rows(), r => r.Name == "text \"three\"");

        dev.Key(Key.Left);
        Assert.DoesNotContain(Rows(), r => r.Name == "text \"one\"");
    });

    [Fact]
    public void Style_edits_go_to_the_live_node_are_marked_and_copy_as_builder_calls() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => Div().SizeFull().Child(
            card = Div().W(120).H(40).Bg(Rgba.Hex(0x336699)).Child(Text("Hello"))));
        using var dev = Open(app, out var tools);
        tools.Select(card);
        dev.Draw();
        var tree = UiStore.Current.Tree;

        var width = dev.Get(Role.TextField, "width");
        Assert.Equal("120", width.Value);
        Assert.Null(dev.Query(Role.Label, "width edited"));
        dev.Click(width).Key("secondary-a").Type("200").Key(Key.Enter);
        app.Draw();
        Assert.Equal(200, tree.Box(card.Id).Width);
        Assert.Equal("200", dev.Get(Role.TextField, "width").Value);
        Assert.Contains(dev.Tree.All, n => n.Name == "width edited");

        // ↑ steps by 1, Shift+↑ by 10.
        dev.Click(dev.Get(Role.TextField, "height")).Key(Key.Up).Key(Key.Up, Modifiers.Shift);
        app.Draw();
        Assert.Equal(51, tree.Box(card.Id).Height);

        dev.Click(dev.Get(Role.TextField, "background")).Key("secondary-a").Type("#ff0000").Key(Key.Enter);
        app.Draw();
        Assert.Equal(Rgba.Hex(0xFF0000), UiStore.Current.BackgroundOf(card.Id));

        dev.Click(dev.Get(Role.TextField, "padding")).Key("secondary-a").Type("4 8").Key(Key.Enter);
        app.Draw();
        Assert.Equal(new Edges(4, 8, 4, 8), tree.StyleOf(card.Id).Padding);

        dev.Click(dev.Get(Role.Button, "Copy as code"));
        Assert.Equal(".W(200)\n.H(51)\n.Px(8).Py(4)\n.Bg(Rgba.Hex(0xFF0000))\n", dev.Host.ClipboardText);

        // What doesn't parse is refused, and said so.
        dev.Click(dev.Get(Role.TextField, "width")).Key("secondary-a").Type("wide").Key(Key.Enter);
        Assert.Equal("200", dev.Get(Role.TextField, "width").Value);
        Assert.Contains(dev.Tree.All, n => n.Name == "“wide” is not a width");

        // Revert puts each edited property back.
        dev.Click(dev.Get(Role.Button, "Revert"));
        app.Draw();
        Assert.Equal(120, tree.Box(card.Id).Width);
        Assert.Equal(40, tree.Box(card.Id).Height);
        Assert.Equal(Rgba.Hex(0x336699), UiStore.Current.BackgroundOf(card.Id));
        Assert.Equal(default, tree.StyleOf(card.Id).Padding);
        Assert.DoesNotContain(dev.Tree.All, n => n.Name == "width edited");

        // Nothing edited: Copy as code gives every property not at its default.
        dev.Click(dev.Get(Role.Button, "Copy as code"));
        Assert.Equal(".W(120)\n.H(40)\n.Bg(Rgba.Hex(0x336699))\n", dev.Host.ClipboardText);
    });

    [Fact]
    public void Style_values_parse_step_and_write_out() => TestWindow.Run(() =>
    {
        Assert.Equal("51", StyleEdit.Step(StyleField.Width, "50", 1));
        Assert.Equal("60%", StyleEdit.Step(StyleField.Width, "50%", 10));
        Assert.Equal("121", StyleEdit.Step(StyleField.Width, "auto", 1, auto: 120));
        Assert.Equal("5 9", StyleEdit.Step(StyleField.Padding, "4 8", 1));
        Assert.Equal("row", StyleEdit.Step(StyleField.Direction, "column", 1));
        Assert.Equal("spacearound", StyleEdit.Step(StyleField.Justify, "start", -1));
        Assert.Equal("1.5", StyleEdit.Step(StyleField.LineHeight, "1.4", 1));
        Assert.Null(StyleEdit.Step(StyleField.Background, "#fff", 1));

        Assert.Equal(".WFull()", StyleEdit.Code(StyleField.Width, "100%"));
        Assert.Equal(".W(Length.Percent(0.5f))", StyleEdit.Code(StyleField.Width, "50%"));
        Assert.Equal(".H(Length.Auto)", StyleEdit.Code(StyleField.Height, "auto"));
        Assert.Equal(".Pt(1).Pr(2).Pb(3).Pl(4)", StyleEdit.Code(StyleField.Padding, "1 2 3 4"));
        Assert.Equal(".JustifyBetween()", StyleEdit.Code(StyleField.Justify, "space-between"));
        Assert.Equal(".ItemsCenter()", StyleEdit.Code(StyleField.AlignItems, "center"));
        Assert.Equal(".Bg(Rgba.Hex(0x112233, 0.502f))", StyleEdit.Code(StyleField.Background, "#11223380"));
        Assert.Equal(".Weight(FontWeight.SemiBold)", StyleEdit.Code(StyleField.Weight, "semibold"));
        Assert.Equal(".Cursor(CursorStyle.Pointer)", StyleEdit.Code(StyleField.Cursor, "pointer"));
        Assert.Equal(".Leading(1.4f)", StyleEdit.Code(StyleField.LineHeight, "1.4"));
    });

    [Fact]
    public void Picking_in_the_app_shows_the_node_in_DevTools() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => Div().SizeFull().P(20).Child(card = Div().W(120).H(40).Bg(Rgba.White)));
        using var dev = Open(app, out var tools);
        dev.Click(dev.Get(Role.Button, "Pick"));
        Assert.True(app.Window.Picking);
        Assert.NotNull(dev.Query(Role.Button, "Picking…"));
        var at = card.WindowPosition;
        app.Hover(new Point(at.X + 60, at.Y + 20));
        app.Click(new Point(at.X + 60, at.Y + 20));
        Assert.False(app.Window.Picking);
        Assert.Equal(card, tools.Selected);
        Assert.False(app.Window.InspectorOpen);              // the outline goes with the pick
        dev.Draw();
        Assert.NotNull(dev.Query(Role.Button, "Pick"));

        // With DevTools open, the inspector's shortcut picks, and again stops.
        app.Key("alt-secondary-i");
        Assert.True(app.Window.Picking);
        app.Key("alt-secondary-i");
        Assert.False(app.Window.Picking);

        // Hovering a row outlines its node in the app.
        var row = dev.Get(Role.List, "Elements").QueryAll(Role.ListItem, exact: false)[0];
        dev.Hover(row);
        Assert.True(app.Window.InspectorOpen);
    });

    [Fact]
    public void The_graph_view_shows_what_writes_to_a_node_and_flashes_what_ran() => TestWindow.Run(() =>
    {
        Signal<int> count = null!;
        Memo<int> doubled = default;
        Node label = default;
        using var app = new TestWindow(() =>
        {
            count = Signal(2).Named("count");
            doubled = Memo(() => count.Value * 2).Named("doubled");
            return Div().SizeFull().Child(label = Text(() => $"{doubled.Value}"));
        });
        using var dev = Open(app, out var tools);
        tools.Select(label);
        dev.Click(dev.Get(Role.Tab, "Graph"));
        var boxes = tools.Model.Boxes;
        Assert.Equal(["node", "binding", "memo", "signal"], boxes.Select(b => b.Kind));
        Assert.Equal("doubled", boxes[2].Label);
        Assert.Equal("4", boxes[2].Value);
        Assert.Equal("2 : int", boxes[3].Value);
        Assert.Equal([(1, 0), (2, 1), (3, 2)], tools.Model.Edges);
        Assert.Contains(dev.Tree.All, n => n.Name == "count");
        Assert.Contains(dev.Tree.All, n => n.Name == "2 : int");

        count.Value = 3;
        app.Draw();                                          // the app draws, DevTools catches up
        boxes = tools.Model.Boxes;
        Assert.Equal("6", boxes[2].Value);
        Assert.True(boxes[1].Flash && boxes[2].Flash);
        Assert.Equal(1, boxes[2].Runs);
        dev.Draw();
        Assert.Contains(dev.Tree.All, n => n.Name == "memo · ran 1×");

        dev.Advance(TimeSpan.FromSeconds(1));                // the flash goes out
        Assert.False(tools.Model.Boxes[2].Flash);
    });

    [Fact]
    public void Closing_DevTools_stops_recording_and_closing_the_app_closes_DevTools() => TestWindow.Run(() =>
    {
        var app = new TestWindow(() => Div().SizeFull());
        var dev = Open(app, out var tools);
        int nodes = UI.LiveCounts.Nodes;
        Assert.True(Graph.Current.Records);
        tools.Dispose();
        Assert.Null(app.Window.DevTools);
        Assert.False(Graph.Current.Records);
        Assert.True(UI.LiveCounts.Nodes < nodes);            // its tree freed
        dev.Dispose();

        dev = Open(app, out tools);
        Assert.True(Graph.Current.Records);
        app.Dispose();
        Assert.False(Graph.Current.Records);
        Assert.False(tools.Window.Root.IsAlive);
        dev.Dispose();
    });
}
