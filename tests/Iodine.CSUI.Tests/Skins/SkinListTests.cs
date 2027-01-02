using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>A skin's list or table that is its pane has no box of its own, and each has a place for what shows while it has no rows.</summary>
public sealed class SkinListTests
{
    public enum Kind
    {
        MacList, MacRows, MacTable, MacTableRows, WinList, WinRows, WinTable, WinTableRows, AdwList, AdwRows, AdwTable, AdwTableRows,
    }

    public static TheoryData<Kind> Kinds => [.. Enum.GetValues<Kind>()];

    sealed class Shown(Signal<IReadOnlyList<int>> numbers)
    {
        public readonly ListCollection<int, int> Items = new(() => numbers.Value, static n => n, static n => $"Row {n}");
        public int Emptied;
        public HL.ListBox<int> Box = null!;
        public HL.Table<int> Table = null!;
        public readonly List<string> Menus = [];

        Node Nothing()
        {
            Emptied++;
            return Text("Nothing here");
        }

        NativeMenu Menu(int key)
        {
            Menus.Add($"Row {key}");
            return new NativeMenu($"Row {key}", NativeMenuItem.Run("Delete", static () => { }));
        }

        public SelectableList<int> List => Box?.List ?? Table.List;

        public Node Build(Kind kind, bool fills, bool empties = true, float rowHeight = 30)
        {
            Func<Node>? empty = empties ? Nothing : null;
            var mac = new MacListOptions { Label = "Numbers", RowHeight = rowHeight, Fills = fills, Empty = empty };
            var win = new WinListOptions { Label = "Numbers", RowHeight = rowHeight, Fills = fills, Empty = empty };
            var grid = new WinTableOptions<int> { Label = "Numbers", RowHeight = rowHeight, Fills = fills, Empty = empty };
            var adw = new AdwListOptions { Label = "Numbers", RowHeight = rowHeight, Fills = fills, Empty = empty };
            if (kind is Kind.MacTable or Kind.MacTableRows or Kind.WinTable or Kind.WinTableRows or Kind.AdwTable or Kind.AdwTableRows)
            {
                Table = new HL.Table<int>(Items) { RowMenu = Menu, SelectOnRemoval = true };
            }
            else
            {
                Box = new HL.ListBox<int>(Items) { RowMenu = Menu, SelectOnRemoval = true };
            }

            Func<IReadOnlyList<int>> items = () => Items.Items;
            static int Key(int n) => n;
            static Node Cell(int n) => Text($"Row {n}");
            static Node Bound(VirtualRow<int> row) => Text(() => $"Row {row.Item}");
            return kind switch
            {
                Kind.MacList => Mac.List(Box, Items, Cell, mac),
                Kind.MacRows => Mac.List(Box, items, Key, Bound, mac),
                Kind.MacTable => Mac.Table(Table, Items, [new MacColumn<int>("Name", Cell)], mac),
                Kind.MacTableRows => Mac.Table(Table, items, Key, [new MacRowColumn<int>("Name", Bound)], mac),
                Kind.WinList => Win.ListView(Box, Items, Cell, win),
                Kind.WinRows => Win.ListView(Box, items, Key, Bound, win),
                Kind.WinTable => Win.Table(Table, Items, [new WinColumn<int>("Name", Cell)], grid),
                Kind.WinTableRows => Win.Table(Table, items, Key, [new WinRowColumn<int>("Name", Bound)], grid),
                Kind.AdwList => Adw.ListView(Box, Items, Cell, adw),
                Kind.AdwRows => Adw.ListView(Box, items, Key, Bound, adw),
                Kind.AdwTable => Adw.ColumnView(Table, Items, [new AdwColumn<int>("Name", Cell)], adw),
                _ => Adw.ColumnView(Table, items, Key, [new AdwRowColumn<int>("Name", Bound)], adw),
            };
        }
    }

    static bool Says(TestWindow w) => w.Snapshot().Contains("Nothing here", StringComparison.Ordinal);

    static TestWindow Window(Kind kind, Func<Node> content)
    {
        PlatformConventions.Current = PlatformConventions.For(kind switch
        {
            <= Kind.MacTableRows => PlatformKind.MacOS,
            <= Kind.WinTableRows => PlatformKind.Windows,
            _ => PlatformKind.Linux,
        });
        return new TestWindow(content, new Size(500, 400)).Draw();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void One_that_fills_takes_its_pane_and_draws_no_box_of_its_own(Kind kind) => TestWindow.Run(() =>
    {
        var numbers = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 100)]);
        var shown = new Shown(numbers);
        Node list = default;
        using var w = Window(kind, () => Div().FlexCol().W(500).H(400).Children(Div().H(40).FlexNone(), list = shown.Build(kind, fills: true)));
        list.WindowBounds().Box.Should().Be(new Bounds(0, 40, 500, 360));
        list.Style.BorderWidths.Should().Be(default(Edges));
        list.Style.CornerRadii.Should().Be(default(Corners));
        w.Click(shown.List.RowOf(1)).Key(Key.End).Draw();
        shown.List.FocusedIndex.Should().Be(99);
        shown.List.RowOf(100).WindowBounds().Box.Bottom.Should().BeLessThanOrEqualTo(400);

        var boxed = new Shown(numbers);
        using var other = Window(kind, () => Div().FlexCol().W(500).H(400).Child(list = boxed.Build(kind, fills: false)));
        list.WindowBounds().Box.Height.Should().BeLessThan(300);
    });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void What_shows_while_there_are_no_rows_is_in_the_middle_and_only_then(Kind kind) => TestWindow.Run(() =>
    {
        var numbers = Signal<IReadOnlyList<int>>([1, 2, 3]);
        var shown = new Shown(numbers);
        Node list = default;
        using var w = Window(kind, () => Div().FlexRow().W(500).H(400).Child(list = shown.Build(kind, fills: true)));
        shown.Emptied.Should().Be(0);
        Says(w).Should().BeFalse();
        w.Get(shown.Box is null ? Role.Grid : Role.ListBox, "Numbers");

        numbers.Value = [];
        w.Draw();
        var said = w.GetByText("Nothing here").Bounds;
        (said.X + said.Width / 2).Should().BeApproximately(250, 1);
        float middle = said.Y + said.Height / 2;
        (shown.Box is null ? middle is > 200 and < 225 : middle is > 199 and < 201).Should().BeTrue($"it is at {middle}");

        numbers.Value = [4];
        w.Draw();
        Says(w).Should().BeFalse();
        numbers.Value = [];
        w.Draw();
        Says(w).Should().BeTrue();
        shown.Emptied.Should().Be(2, "it is built anew each time, as what a condition shows is");
    });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_place_for_it_leaves_the_rows_where_they_were(Kind kind) => TestWindow.Run(() =>
    {
        var numbers = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 100)]);
        (Shown Shown, Node Node)[] lists = [(new Shown(numbers), default), (new Shown(numbers), default)];
        using var w = Window(kind, () => Div().FlexRow().W(500).H(400).Children(
            lists[0].Node = lists[0].Shown.Build(kind, fills: false, empties: false).W(240),
            lists[1].Node = lists[1].Shown.Build(kind, fills: false, empties: true).W(240)));
        foreach (int row in (int[])[1, 2, 5])
        {
            Bounds plain = lists[0].Shown.List.RowOf(row).WindowBounds().Box, with = lists[1].Shown.List.RowOf(row).WindowBounds().Box;
            (with.Y, with.Width, with.Height).Should().Be((plain.Y, plain.Width, plain.Height));
        }

        float End(Shown shown)
        {
            w.Click(shown.List.RowOf(1)).Key(Key.End).Draw();
            return shown.List.RowOf(100).WindowBounds().Box.Bottom;
        }

        End(lists[1].Shown).Should().Be(End(lists[0].Shown));
    });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Its_rows_have_their_menu_and_a_removal_selects_the_next(Kind kind) => TestWindow.Run(() =>
    {
        var numbers = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 100)]);
        var shown = new Shown(numbers);
        using var w = Window(kind, () => Div().FlexCol().W(500).H(400).Child(shown.Build(kind, fills: true)));
        w.Click(shown.List.RowOf(3), MouseButton.Right);
        shown.Menus.Should().Equal("Row 3");
        numbers.Value = [.. numbers.Peek().Where(static n => n != 3)];
        w.Draw();
        shown.List.Selected.Should().Equal(4);
    });

    [Fact]
    public void An_iPhones_list_has_no_box_and_takes_the_list_boxs_empty_part() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        var numbers = Signal<IReadOnlyList<int>>([]);
        var box = new HL.ListBox<int>(new ListCollection<int, int>(() => numbers.Value, static n => n));
        Node list = default;
        using var w = new TestWindow(() => Div().FlexCol().W(400).H(600).Child(list = Ios.List(IosListStyle.Plain, box, () => numbers.Value, static n => n, 44,
            static row => Ios.Row(Text(() => $"Row {row.Item}"), IosAccessory.None)).Flex1().Child(box.Empty(Text("Nothing here")))), new Size(400, 600));
        w.Draw();
        list.WindowBounds().Box.Should().Be(new Bounds(0, 0, 400, 600));
        list.Style.BorderWidths.Should().Be(default(Edges));
        Says(w).Should().BeTrue();
        numbers.Value = [1, 2, 3];
        w.Draw();
        Says(w).Should().BeFalse();
        box.List.RowOf(1).IsAlive.Should().BeTrue();
    });
}
