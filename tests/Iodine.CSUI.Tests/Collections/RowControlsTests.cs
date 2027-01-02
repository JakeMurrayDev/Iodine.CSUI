using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class RowControlsTests
{
    static readonly string[] Names = ["Apple", "Banana", "Cherry", "Date"];

    static SelectableList<string> ListOf(Action<string>? act = null, bool tree = false) => new(
        new ListCollection<string, string>(static () => Names, static n => n, static n => n), new SelectionModel<string>(SelectionMode.Multiple))
    {
        OnAction = act,
        Role = tree ? Role.Tree : Role.ListBox,
    };

    static Node Show(SelectableList<string> list, Func<string, Node> control) =>
        list.Root(Div().FlexCol().Label("Fruit").Children(
            [.. Names.Select(n => list.Row(Div().H(30).W(400).FlexRow().ItemsCenter().Gap(10).Children(Div().W(100).Child(Text(n)), control(n)), n))]));

    static Node ControlOf(SelectableList<string> list, string name) => list.RowOf(name).FirstChild.NextSibling;

    public static TheoryData<string> Controls => ["button", "check box", "field", "link", "slider", "disabled button"];

    static Node Control(string kind, string name, Action<string> pressed) => kind switch
    {
        "button" => Div().W(60).H(20).OnClick(_ => pressed(name)).Label($"Act on {name}"),
        "check box" => Div().W(20).H(20).Role(Role.CheckBox).OnClick(_ => pressed(name)).Label($"Act on {name}"),
        "field" => TextField(name).W(120).Label($"Act on {name}"),
        "link" => Div().W(60).H(20).Role(Role.Link).OnClick(_ => pressed(name)).Child(Div().W(50).H(16)).Label($"Act on {name}"),
        "slider" => Div().W(60).H(20).Focusable().Role(Role.Slider).Label($"Act on {name}"),
        _ => Div().W(60).H(20).OnClick(_ => pressed(name)).Disabled().Label($"Act on {name}"),
    };

    [Theory]
    [MemberData(nameof(Controls))]
    public void A_press_on_a_control_in_a_row_is_the_controls(string kind) => TestWindow.Run(() =>
    {
        foreach (var pointer in new[] { PointerKind.Mouse, PointerKind.Touch })
        {
            foreach (bool tree in new[] { false, true })
            {
                var pressed = new List<string>();
                var acted = new List<string>();
                var list = ListOf(acted.Add, tree);
                using var w = new TestWindow(() => Show(list, n => Control(kind, n, pressed.Add)));
                w.Click(list.RowOf("Apple").FirstChild);
                w.PointerKind = pointer;
                var control = ControlOf(list, "Cherry");
                w.Click(control, count: 2);
                list.Selection.ToImmutableArray().Should().Equal("Apple");
                acted.Should().BeEmpty();
                w.Focused.Should().NotBe(list.RowOf("Cherry"));
                if (kind is "button" or "check box" or "link")
                {
                    pressed.Should().Equal("Cherry", "Cherry");
                }

                if (kind != "disabled button")
                {
                    w.Focused.Should().Be(control);
                }
            }
        }
    });

    [Fact]
    public void A_cell_that_hears_clicks_is_still_a_part_of_its_row() => TestWindow.Run(() =>
    {
        foreach (var pointer in new[] { PointerKind.Mouse, PointerKind.Touch })
        {
            var rows = new ListCollection<string, string>(static () => Names, static n => n, static n => n);
            var table = new Table<string>(rows, new SelectionModel<string>(SelectionMode.Multiple));
            var pressed = new List<string>();
            using var w = new TestWindow(() => table.Root(Div().W(400).FlexCol()).For(() => Names, n => table.Row(Div().H(30).FlexRow().Children(
                table.RowHeader(Div().W(100).OnClick(_ => pressed.Add(n))).Child(Text(n)),
                table.Cell(Div().W(100).OnClick(_ => pressed.Add(n))).Child(Div().W(40).H(20).OnClick(static _ => { }).Label($"Act on {n}"))), n)));
            w.PointerKind = pointer;
            var row = table.List.RowOf("Cherry");
            w.Click(row.FirstChild);
            pressed.Should().Equal("Cherry");
            table.Selection.ToImmutableArray().Should().Equal("Cherry");
            w.Focused.Should().Be(row);
            w.Click(table.List.RowOf("Apple").FirstChild.NextSibling.FirstChild);
            table.Selection.ToImmutableArray().Should().Equal("Cherry");
        }
    });

    [Fact]
    public void A_press_on_the_rest_of_the_row_still_selects_it() => TestWindow.Run(() =>
    {
        var list = ListOf();
        using var w = new TestWindow(() => Show(list, static n => Control("button", n, static _ => { })));
        w.Click(list.RowOf("Banana").FirstChild);
        list.Selection.ToImmutableArray().Should().Equal("Banana");
        w.Focused.Should().Be(list.RowOf("Banana"));
    });

    [Fact]
    public void A_field_in_a_row_keeps_every_key_typed_into_it() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var acted = new List<string>();
        var list = ListOf(acted.Add);
        string typed = "";
        using var w = new TestWindow(() => Show(list, n => TextField(n, changed: t => typed = t.ToString()).W(120)));
        w.Click(list.RowOf("Apple").FirstChild);
        var field = ControlOf(list, "Cherry");
        w.Click(field);
        w.Key(Key.End).Type(" cake").Key(Key.Home).Type("d");
        typed.Should().Be("dCherry cake");
        foreach (var key in new[] { Key.Enter, Key.Escape, Key.Up, Key.Down, Key.Left, Key.Right, Key.Home, Key.End, Key.PageUp, Key.PageDown, Key.Space })
        {
            w.Key(key);
            w.Focused.Should().Be(field, $"{key} is the field's");
        }

        w.Key(Key.A, Modifiers.Control);
        list.Selection.ToImmutableArray().Should().Equal("Apple");
        acted.Should().BeEmpty();
    });

    [Fact]
    public void Enter_and_Space_press_a_button_in_a_row_and_the_arrows_go_on_from_its_row() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var pressed = new List<string>();
        var acted = new List<string>();
        var list = ListOf(acted.Add);
        using var w = new TestWindow(() => Show(list, n => Control("button", n, pressed.Add)));
        w.Click(list.RowOf("Apple").FirstChild);
        ControlOf(list, "Cherry").Focus();
        w.Key(Key.Enter).Key(Key.Space);
        pressed.Should().Equal("Cherry", "Cherry");
        acted.Should().BeEmpty();
        list.Selection.ToImmutableArray().Should().Equal("Apple");
        w.Key(Key.Down);
        w.Focused.Should().Be(list.RowOf("Date"));
        list.Selection.ToImmutableArray().Should().Equal("Date");
    });

    [Fact]
    public void Shift_and_Tab_from_a_control_go_back_to_its_row() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var list = ListOf();
        using var w = new TestWindow(() => Show(list, static n => Control("button", n, static _ => { })));
        w.Click(list.RowOf("Apple").FirstChild).Click(ControlOf(list, "Cherry"));
        w.Tab(backward: true);
        w.Focused.Should().Be(list.RowOf("Cherry"));
        list.Selection.ToImmutableArray().Should().Equal("Apple");
    });

    [Fact]
    public void A_clickable_part_that_takes_no_focus_leaves_focus_where_it_was() => TestWindow.Run(() =>
    {
        var pressed = new List<string>();
        var list = ListOf();
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().H(20).Focusable().Label("Elsewhere"),
            Show(list, n => Div().W(60).H(20).OnClick(_ => pressed.Add(n)).Focusable(false).Label($"Act on {n}"))));
        var elsewhere = w.Get(Role.Group, "Elsewhere").Node;
        foreach (var pointer in new[] { PointerKind.Mouse, PointerKind.Touch })
        {
            elsewhere.Focus();
            w.PointerKind = pointer;
            w.Click(ControlOf(list, "Cherry"));
            w.Focused.Should().Be(elsewhere);
            list.Selection.IsEmpty.Should().BeTrue();
        }

        pressed.Should().Equal("Cherry", "Cherry");
    });

    [Fact]
    public void A_popup_that_opens_from_a_row_is_no_part_of_the_list() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var list = ListOf();
        var open = Signal(false);
        Node first = default, plain = default;
        using var w = new TestWindow(() => Show(list, n =>
        {
            if (n != "Cherry")
            {
                return Div().W(20).H(20);
            }

            var popup = new Popup(open) { TakesFocus = true };
            var trigger = Div().W(20).H(20).Focusable();
            popup.AddTrigger(trigger);
            return Div().Children(trigger, popup.Portal(() => popup.Positioner(Div()).Child(popup.Surface(Div().FlexCol().Children(
                first = Div().W(60).H(20).OnClick(static _ => { }).Label("First"), plain = Div().W(60).H(20)), Role.Dialog))));
        }));
        w.Click(list.RowOf("Apple").FirstChild);
        open.Value = true;
        w.Draw().Draw();
        w.Focused.Should().Be(first);
        w.Click(plain);
        foreach (var key in new[] { Key.Down, Key.Up, Key.Home, Key.End, Key.Space, Key.Enter, Key.B })
        {
            w.Key(key);
        }

        open.Value.Should().BeTrue();
        list.Selection.ToImmutableArray().Should().Equal("Apple");
        list.IsFocused("Apple").Should().BeTrue();
    });

    [Fact]
    public void A_node_can_say_whose_its_presses_are() => TestWindow.Run(() =>
    {
        int heard = 0;
        var list = ListOf();
        using var w = new TestWindow(() => Show(list, n => n == "Banana"
            ? Div().W(60).H(20).OnClick(_ => heard++).PressesRow()
            : Div().W(60).H(20).OnMouseDown(_ => heard++).PressesRow(false).Child(Div().W(40).H(10))));
        w.Click(ControlOf(list, "Banana"));
        heard.Should().Be(1);
        list.Selection.ToImmutableArray().Should().Equal("Banana");
        w.Click(ControlOf(list, "Cherry").FirstChild);
        heard.Should().Be(2);
        list.Selection.ToImmutableArray().Should().Equal("Banana");
    });

    [Fact]
    public void A_field_in_a_tree_keeps_the_arrow_keys() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var items = new TreeCollection<string, string>(static () => ["Fruit"], static n => n == "Fruit" ? Names : null, static n => n);
        var tree = new Tree<string, string>(items);
        tree.Expand("Fruit");
        Node field = default;
        using var w = new TestWindow(() => tree.Root(Div().FlexCol().For(() => items.Items, n =>
            tree.Item(Div().H(30).W(300).FlexRow().Children(Div().W(100).Child(Text(n)), n == "Fruit" ? field = TextField("Fruit").W(100) : Div()), n))));
        w.Click(field);
        w.Key(Key.Left).Key(Key.Left);
        tree.Items.IsExpanded("Fruit").Should().BeTrue();
        w.Focused.Should().Be(field);
    });

    [Fact]
    public void A_field_in_a_virtual_row_keeps_focus_as_typing_changes_its_item() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        var items = Signal<IReadOnlyList<(int Id, string Name)>>([.. Enumerable.Range(1, 50).Select(static i => (i, $"Item {i}"))]);
        var list = new SelectableList<int>(new ListCollection<(int Id, string Name), int>(() => items.Value, static p => p.Id, static p => p.Name));
        using var w = new TestWindow(() =>
        {
            void Rename(int id, string name) => items.Value = [.. items.Peek().Select(p => p.Id == id ? (id, name) : p)];
            var view = VirtualList<(int Id, string Name)>(() => items.Value, 24, row => list.Row(Div().H(24).Child(
                TextField("", changed: text => Rename(row.Item.Id, text.ToString())).Label("Name")), row, static p => p.Id));
            list.Layout = view;
            return list.Root(view.H(200));
        });
        var field = list.RowOf(3).FirstChild;
        field.Focus();
        w.Type("Ann").Draw();
        w.Focused.Should().Be(field);
        items.Value[2].Name.Should().Be("Ann");
        field.Selection.Should().Be((3, 3));
    });
}
