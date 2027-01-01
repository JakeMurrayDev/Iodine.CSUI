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
        tools.RefreshInterval = TimeSpan.Zero;
        return dev;
    }

    static string Line([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => $"DevToolsTests.cs:{line}";

    [Fact]
    public void The_graph_keeps_sites_and_run_counts_only_while_recording_and_names_always() => TestWindow.Run(() =>
    {
        var g = Graph.Current;
        g.Records.Should().BeFalse();
        var before = Signal(1).Named("before");
        var quiet = Memo(() => before.Value + 1);
        int runs = 0;
        var root = Reactive.Root(o =>
        {
            Effect(() => { _ = quiet.Value; runs++; });
            return o;
        });
        before.Value = 2;
        runs.Should().Be(2);
        g.Notes.Should().BeNull();

        GraphNotes.Opened(g);
        try
        {
            g.Records.Should().BeTrue();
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

            var effects = new List<GraphItem>();
            for (int id = 1; id < g.NodeLimit; id++)
            {
                if (g.Nodes[id].Kind == NodeKind.Effect && GraphQuery.Site(g, id) == effectLine)
                {
                    effects.Add(new(id, g.Nodes[id].Gen));
                }
            }

            var effect = effects.Should().ContainSingle().Which;
            GraphQuery.Kind(g, effect.Id).Should().Be("effect");
            GraphQuery.Runs(g, effect.Id).Should().Be(3);

            var reads = new List<GraphItem>();
            GraphQuery.Reads(g, effect.Id, reads);
            var memo = reads.Should().ContainSingle().Which;
            GraphQuery.Kind(g, memo.Id).Should().Be("memo");
            GraphQuery.Name(g, memo.Id).Should().Be("length");
            GraphQuery.Label(g, memo.Id).Should().Be("length");
            GraphQuery.Site(g, memo.Id).Should().Be(memoLine);
            GraphQuery.Value(g, memo.Id).Should().Be("6");

            reads.Clear();
            GraphQuery.Reads(g, memo.Id, reads);
            var source = reads.Should().ContainSingle().Which;
            GraphQuery.Kind(g, source.Id).Should().Be("signal");
            GraphQuery.Name(g, source.Id).Should().BeNull();
            GraphQuery.Site(g, source.Id).Should().Be(signalLine);
            GraphQuery.Label(g, source.Id).Should().Be(signalLine);
            GraphQuery.Value(g, source.Id).Should().Be("\"Hopper\"");
            GraphQuery.TypeOf(g, source.Id).Should().Be("string");

            var readers = new List<GraphItem>();
            GraphQuery.ReadBy(g, source.Id, readers);
            readers.Should().ContainSingle().Which.Should().Be(memo);

            _ = Untrack(() => quiet.Value);
            (GraphNotes.SignalNoteOf(before)?.File).Should().BeNull();
            (GraphNotes.SignalNoteOf(before)?.Name).Should().Be("before");
        }
        finally { GraphNotes.Closed(g); }
        g.Records.Should().BeFalse();
    });

    [Fact]
    public void Values_are_shown_through_their_own_text_cut_short() => TestWindow.Run(() =>
    {
        GraphNotes.Format(42).Should().Be("42");
        GraphNotes.Format(false).Should().Be("false");
        GraphNotes.Format<bool?>(true).Should().Be("true");
        GraphNotes.Format<bool?>(null).Should().Be("null");
        GraphNotes.Format<string?>(null).Should().Be("null");
        GraphNotes.Format("a").Should().Be("\"a\"");
        GraphNotes.Format(new List<int> { 1, 2, 3 }).Should().Be("3 items");
        GraphNotes.Format("one\ntwo").Trim('"').Should().Be("one⏎two");
        GraphNotes.Format(new string('x', 100)).Length.Should().Be(60);
        GraphNotes.TypeName<List<int>>().Should().Be("List<int>");
        GraphNotes.TypeName<Dictionary<string, bool>>().Should().Be("Dictionary<string, bool>");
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
        var text = found.Should().ContainSingle().Which;
        GraphQuery.Kind(g, text.Id).Should().Be("binding");
        GraphQuery.Target(g, text.Id).Should().Be((label.Id, label.Gen));
        var reads = new List<GraphItem>();
        GraphQuery.Reads(g, text.Id, reads);
        GraphQuery.Name(g, reads.Should().ContainSingle().Which.Id).Should().Be("count");

        found.Clear();
        GraphQuery.BindingsOf(g, box.Id, box.Gen, found);
        GraphQuery.Kind(g, found.Should().ContainSingle().Which.Id).Should().Be("binding");
    });

    [Fact]
    public void DevTools_shows_the_tree_and_follows_the_app() => TestWindow.Run(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["one", "two"]);
        Node list = default;
        using var app = new TestWindow(() => Div().SizeFull().Child(
            list = Div().FlexRow().Gap(4).For(() => items.Value, s => Text(s))));
        using var dev = Open(app, out var tools);
        app.Window.DevTools.Should().BeSameAs(tools);
        Graph.Current.Records.Should().BeTrue();
        tools.Selected.Should().Be(app.Window.Root);

        IReadOnlyList<AccessNode> Rows() => dev.Get(Role.List, "Elements").QueryAll(Role.ListItem, exact: false);

        tools.Select(list);
        dev.Draw();
        Rows().Should().Contain(r => r.Name == "div row" && r.Has(AccessStates.Selected) && !r.Has(AccessStates.Expanded));
        Rows().Should().NotContain(r => r.Name == "text \"one\"");
        dev.Tree.All.Should().Contain(n => n.Name == $"div #{list.Id}");

        dev.Click(Rows().First(r => r.Name == "div row"));
        dev.Key(Key.Right);
        Rows().Should().Contain(r => r.Name == "div row" && r.Has(AccessStates.Expanded));
        Rows().Should().Contain(r => r.Name == "text \"one\"");
        dev.Key(Key.Right);
        tools.Selected.Text.Should().Be("one");
        dev.Key(Key.Down);
        tools.Selected.Text.Should().Be("two");
        dev.Key(Key.Left);
        tools.Selected.Should().Be(list);

        items.Value = ["one", "two", "three"];
        app.Draw();
        dev.Draw();
        Rows().Should().Contain(r => r.Name == "text \"three\"");

        dev.Key(Key.Left);
        Rows().Should().NotContain(r => r.Name == "text \"one\"");
    });

    [Fact]
    public void Fixed_position_can_be_inspected_edited_reverted_and_copied() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => Div().SizeFull().Child(card = Div().Fixed().W(120).H(40)));
        using var dev = Open(app, out var tools);
        tools.Select(card);
        dev.Draw();

        var position = dev.Get(Role.TextField, "position");
        position.Value.Should().Be("fixed");
        dev.Click(position).Key(Key.Down);
        app.Draw();
        UiStore.Current.Tree.StyleOf(card.Id).Position.Should().Be(Position.Absolute);
        dev.Click(dev.Get(Role.Button, "Revert"));
        app.Draw();
        UiStore.Current.Tree.StyleOf(card.Id).Position.Should().Be(Position.Fixed);
        dev.Click(dev.Get(Role.Button, "Copy as code"));
        dev.Host.ClipboardText.Should().Contain(".Fixed()");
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
        width.Value.Should().Be("120");
        dev.Query(Role.Label, "width edited").Should().BeNull();
        dev.Click(width).Key("secondary-a").Type("200").Key(Key.Enter);
        app.Draw();
        tree.Box(card.Id).Width.Should().Be(200);
        dev.Get(Role.TextField, "width").Value.Should().Be("200");
        dev.Tree.All.Should().Contain(n => n.Name == "width edited");

        dev.Click(dev.Get(Role.TextField, "height")).Key(Key.Up).Key(Key.Up, Modifiers.Shift);
        app.Draw();
        tree.Box(card.Id).Height.Should().Be(51);

        dev.Click(dev.Get(Role.TextField, "background")).Key("secondary-a").Type("#ff0000").Key(Key.Enter);
        app.Draw();
        UiStore.Current.BackgroundOf(card.Id).Should().Be(Rgba.Hex(0xFF0000));

        dev.Click(dev.Get(Role.TextField, "padding")).Key("secondary-a").Type("4 8").Key(Key.Enter);
        app.Draw();
        tree.StyleOf(card.Id).Padding.Should().Be(new Edges(4, 8, 4, 8));

        dev.Click(dev.Get(Role.Button, "Copy as code"));
        dev.Host.ClipboardText.Should().Be(".W(200)\n.H(51)\n.Px(8).Py(4)\n.Bg(Rgba.Hex(0xFF0000))\n");

        dev.Click(dev.Get(Role.TextField, "width")).Key("secondary-a").Type("wide").Key(Key.Enter);
        dev.Get(Role.TextField, "width").Value.Should().Be("200");
        dev.Tree.All.Should().Contain(n => n.Name == "“wide” is not a width");

        dev.Click(dev.Get(Role.Button, "Revert"));
        app.Draw();
        tree.Box(card.Id).Width.Should().Be(120);
        tree.Box(card.Id).Height.Should().Be(40);
        UiStore.Current.BackgroundOf(card.Id).Should().Be(Rgba.Hex(0x336699));
        tree.StyleOf(card.Id).Padding.Should().Be(default(Edges));
        dev.Tree.All.Should().NotContain(n => n.Name == "width edited");

        dev.Click(dev.Get(Role.Button, "Copy as code"));
        dev.Host.ClipboardText.Should().Be(".W(120)\n.H(40)\n.Bg(Rgba.Hex(0x336699))\n");
    });

    [Fact]
    public void Weight_choices_round_trip_through_the_style_and_builder() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => card = Div());
        foreach (var weight in Enum.GetValues<FontWeight>())
        {
            string name = weight.ToString().ToLowerInvariant();
            StyleEdit.Write(card, StyleField.Weight, name).Should().BeTrue();
            card.StyleRef.FontWeight.Should().Be(weight);
            StyleEdit.Read(UiStore.Current, card.Id, StyleField.Weight).Should().Be(name);
            StyleEdit.Code(StyleField.Weight, name).Should().Be($".Weight(FontWeight.{weight})");
        }

        StyleEdit.Write(card, StyleField.Weight, "inherit").Should().BeTrue();
        card.StyleRef.FontWeight.Should().BeNull();
        StyleEdit.IsDefault(UiStore.Current, card.Id, StyleField.Weight).Should().BeTrue();
    });

    [Fact]
    public void Corners_turn_as_they_are_told_to_or_as_what_they_are_in() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => card = Div());
        StyleEdit.IsDefault(UiStore.Current, card.Id, StyleField.Curve).Should().BeTrue();
        foreach (var curve in Enum.GetValues<CornerCurve>())
        {
            string name = curve.ToString().ToLowerInvariant();
            StyleEdit.Write(card, StyleField.Curve, name).Should().BeTrue();
            card.StyleRef.CornerCurve.Should().Be(curve);
            StyleEdit.Read(UiStore.Current, card.Id, StyleField.Curve).Should().Be(name);
            StyleEdit.Code(StyleField.Curve, name).Should().Be($".CornerCurve(CornerCurve.{curve})");
        }

        StyleEdit.Write(card, StyleField.Curve, "inherit").Should().BeTrue();
        card.StyleRef.CornerCurve.Should().BeNull();
    });

    [Fact]
    public void A_border_shows_one_colour_or_one_for_each_side() => TestWindow.Run(() =>
    {
        Rgba red = Rgba.Hex(0xFF0000), blue = Rgba.Hex(0x0000FF);
        Node box = default;
        using var w = new TestWindow(() => box = Div().Size(40).Border().BorderColor(red).BorderBColor(blue));
        w.Draw();
        string Now() => StyleEdit.Read(UiStore.Current, box.Id, StyleField.BorderColor);
        Now().Should().Be("#FF0000 #FF0000 #0000FF #FF0000");

        StyleEdit.Write(box, StyleField.BorderColor, "#00ff00").Should().BeTrue();
        (Now(), box.Style.BorderBottomColor).Should().Be(("#00FF00", null));
        StyleEdit.Write(box, StyleField.BorderColor, "#f00 #00f").Should().BeTrue();
        (Now(), box.Style.BorderLeftColor).Should().Be(("#FF0000 #0000FF #FF0000 #0000FF", blue));
        StyleEdit.Write(box, StyleField.BorderColor, "#f00 none").Should().BeFalse();
        Now().Should().Be("#FF0000 #0000FF #FF0000 #0000FF", "text that doesn't parse writes nothing");

        StyleEdit.Code(StyleField.BorderColor, "#f00").Should().Be(".BorderColor(Rgba.Hex(0xFF0000))");
        StyleEdit.Code(StyleField.BorderColor, "#f00 #00f").Should()
            .Be(".BorderTColor(Rgba.Hex(0xFF0000)).BorderRColor(Rgba.Hex(0x0000FF)).BorderBColor(Rgba.Hex(0xFF0000)).BorderLColor(Rgba.Hex(0x0000FF))");
    });

    [Fact]
    public void How_text_is_spaced_and_lined_is_read_and_written()
    {
        Node text = default;
        using var w = new TestWindow(() => Div().Child(text = Text("Harbour").Tracking(0.08f).Leading(1.25f).Underline()));
        string Now(StyleField f) => StyleEdit.Read(UiStore.Current, text.Id, f);
        (Now(StyleField.LetterSpacing), Now(StyleField.LineHeight)).Should().Be(("0.08", "1.25"));
        (Now(StyleField.Underline), Now(StyleField.Strikethrough)).Should().Be(("true", "inherit"));
        StyleEdit.Write(text, StyleField.LetterSpacing, "-0.02").Should().BeTrue();
        StyleEdit.Write(text, StyleField.Underline, "inherit").Should().BeTrue();
        StyleEdit.Write(text, StyleField.Strikethrough, "false").Should().BeTrue();
        StyleEdit.Write(text, StyleField.Underline, "dotted").Should().BeFalse();
        var st = UiStore.Current.Tree.StyleOf(text.Id);
        (st.LetterSpacing, st.Underline, st.Strikethrough).Should().Be((-0.02f, null, false));
        StyleEdit.IsDefault(UiStore.Current, text.Id, StyleField.Underline).Should().BeTrue();
    }

    [Fact]
    public void Style_values_parse_step_and_write_out() => TestWindow.Run(() =>
    {
        StyleEdit.Step(StyleField.Width, "50", 1).Should().Be("51");
        StyleEdit.Step(StyleField.Width, "50%", 10).Should().Be("60%");
        StyleEdit.Step(StyleField.Width, "104 text", 1).Should().Be("105 text");
        StyleEdit.Step(StyleField.Width, "auto", 1, auto: 120).Should().Be("121");
        StyleEdit.Step(StyleField.Padding, "4 8", 1).Should().Be("5 9");
        StyleEdit.Step(StyleField.Direction, "column", 1).Should().Be("row");
        StyleEdit.Step(StyleField.Justify, "start", -1).Should().Be("spacearound");
        StyleEdit.Step(StyleField.LineHeight, "1.4", 1).Should().Be("1.5");
        StyleEdit.Step(StyleField.Background, "#fff", 1).Should().BeNull();

        StyleEdit.Code(StyleField.Margin, "1 2 3 4").Should().Be(".Mt(1).Mr(2).Mb(3).Ml(4)");
        StyleEdit.Code(StyleField.Width, "100%").Should().Be(".WFull()");
        StyleEdit.Code(StyleField.Width, "50%").Should().Be(".W(Length.Fraction(0.5f))");
        StyleEdit.Code(StyleField.MinWidth, "104 text").Should().Be(".MinW(Length.Text(104))");
        StyleEdit.Code(StyleField.Height, "auto").Should().Be(".H(Length.Auto)");
        StyleEdit.Code(StyleField.Padding, "1 2 3 4").Should().Be(".Pt(1).Pr(2).Pb(3).Pl(4)");
        StyleEdit.Code(StyleField.Justify, "space-between").Should().Be(".JustifyBetween()");
        StyleEdit.Code(StyleField.AlignItems, "center").Should().Be(".ItemsCenter()");
        StyleEdit.Code(StyleField.Background, "#11223380").Should().Be(".Bg(Rgba.Hex(0x112233, 0.502f))");
        StyleEdit.Code(StyleField.Weight, "semibold").Should().Be(".Weight(FontWeight.SemiBold)");
        StyleEdit.Code(StyleField.Cursor, "pointer").Should().Be(".Cursor(CursorStyle.Pointer)");
        StyleEdit.Code(StyleField.LineHeight, "1.4").Should().Be(".Leading(1.4f)");
        StyleEdit.Step(StyleField.LetterSpacing, "inherit", -1).Should().Be("-0.01");
        StyleEdit.Code(StyleField.LetterSpacing, "-0.02").Should().Be(".Tracking(-0.02f)");
        StyleEdit.Step(StyleField.Underline, "true", 1).Should().Be("inherit");
        StyleEdit.Code(StyleField.Underline, "true").Should().Be(".Underline()");
        StyleEdit.Code(StyleField.Strikethrough, "false").Should().Be(".Strikethrough(false)");
        StyleEdit.Code(StyleField.Strikethrough, "inherit").Should().Be("// strikethrough: inherited");
    });

    [Fact]
    public void Picking_in_the_app_shows_the_node_in_DevTools() => TestWindow.Run(() =>
    {
        Node card = default;
        using var app = new TestWindow(() => Div().SizeFull().P(20).Child(card = Div().W(120).H(40).Bg(Rgba.White)));
        using var dev = Open(app, out var tools);
        dev.Click(dev.Get(Role.Button, "Pick"));
        app.Window.Picking.Should().BeTrue();
        dev.Query(Role.Button, "Picking…").Should().NotBeNull();
        var at = card.WindowPosition;
        app.Hover(new Point(at.X + 60, at.Y + 20));
        app.Click(new Point(at.X + 60, at.Y + 20));
        app.Window.Picking.Should().BeFalse();
        tools.Selected.Should().Be(card);
        app.Window.InspectorOpen.Should().BeFalse();
        dev.Draw();
        dev.Query(Role.Button, "Pick").Should().NotBeNull();

        app.Key("alt-secondary-i");
        app.Window.Picking.Should().BeTrue();
        app.Key("alt-secondary-i");
        app.Window.Picking.Should().BeFalse();

        var row = dev.Get(Role.List, "Elements").QueryAll(Role.ListItem, exact: false)[0];
        dev.Hover(row);
        app.Window.InspectorOpen.Should().BeTrue();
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
        boxes.Select(b => b.Kind).Should().Equal(["node", "binding", "memo", "signal"]);
        boxes[2].Label.Should().Be("doubled");
        boxes[2].Value.Should().Be("4");
        boxes[3].Value.Should().Be("2 : int");
        tools.Model.Edges.Should().Equal([(1, 0), (2, 1), (3, 2)]);
        dev.Tree.All.Should().Contain(n => n.Name == "count");
        dev.Tree.All.Should().Contain(n => n.Name == "2 : int");

        count.Value = 3;
        app.Draw();
        boxes = tools.Model.Boxes;
        boxes[2].Value.Should().Be("6");
        (boxes[1].Flash && boxes[2].Flash).Should().BeTrue();
        boxes[2].Runs.Should().Be(1);
        dev.Draw();
        dev.Tree.All.Should().Contain(n => n.Name == "memo · ran 1×");

        dev.Advance(TimeSpan.FromSeconds(1));
        tools.Model.Boxes[2].Flash.Should().BeFalse();
    });

    [Fact]
    public void Closing_DevTools_stops_recording_and_closing_the_app_closes_DevTools() => TestWindow.Run(() =>
    {
        var app = new TestWindow(() => Div().SizeFull());
        var dev = Open(app, out var tools);
        int nodes = UI.LiveCounts.Nodes;
        Graph.Current.Records.Should().BeTrue();
        tools.Dispose();
        app.Window.DevTools.Should().BeNull();
        Graph.Current.Records.Should().BeFalse();
        (UI.LiveCounts.Nodes < nodes).Should().BeTrue();
        dev.Dispose();

        dev = Open(app, out tools);
        Graph.Current.Records.Should().BeTrue();
        app.Dispose();
        Graph.Current.Records.Should().BeFalse();
        tools.Window.Root.IsAlive.Should().BeFalse();
        dev.Dispose();
    });
}
