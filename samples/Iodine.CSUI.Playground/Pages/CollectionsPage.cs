using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using C = Iodine.CSUI.Components;
using SortDescriptor = Iodine.Headless.CSUI.SortDescriptor;
using SortDirection = Iodine.Headless.CSUI.SortDirection;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class CollectionsPage
{
    sealed record Fruit(int Id, string Name, string Colour, bool Out = false);

    sealed record Entry(string Path, string Name, Entry[]? Children = null);

    sealed record Person(int Id, string Name, string Team, int Commits);

    static readonly Fruit[] Fruits =
    [
        new(1, "Apple", "Red"), new(2, "Apricot", "Orange"), new(3, "Banana", "Yellow"), new(4, "Blueberry", "Blue"),
        new(5, "Cherry", "Red"), new(6, "Date", "Brown", Out: true), new(7, "Elderberry", "Purple"), new(8, "Fig", "Purple"),
        new(9, "Grape", "Green"), new(10, "Kiwi", "Green"), new(11, "Lemon", "Yellow"), new(12, "Mango", "Orange"),
    ];

    public static Node Build(PlaygroundApp app) => Kit.Page("Collections",
        "Lists, trees and tables made from data by key: a collection, a selection, and the behaviour that moves through " +
        "them, as each platform does. Pick a platform to see its conventions: what a plain press does, the modifier that " +
        "adds to a selection, where Tab goes, and how a dialog orders its buttons.",
        Conventions(), ListBoxes(), Trees(), Tables(), LongList(), Folders());

    static Node Conventions()
    {
        var platform = Signal(PlatformConventions.Current.Platform);
        Effect(() => PlatformConventions.Current = PlatformConventions.For(platform.Value) with
        {
            KeyboardReach = PlatformConventions.Default.KeyboardReach,
        });
        OnCleanup(static () => PlatformConventions.Current = PlatformConventions.Default);
        return Kit.Section("Platform conventions", "One record per platform, read from the OS where it can be; the app or a test may set its own.",
            Kit.Segmented(platform, (PlatformKind.MacOS, "macOS"), (PlatformKind.Windows, "Windows"), (PlatformKind.Linux, "Linux"),
                (PlatformKind.IOS, "iOS"), (PlatformKind.Android, "Android")),
            Kit.Column(
                Kit.Stat("A plain press", t => t.Append(PlatformConventions.For(platform.Value).ListSelection == SelectionBehavior.Replace ? "replaces the selection" : "toggles an item")),
                Kit.Stat("Adds to a selection", t => t.Append(PlatformConventions.For(platform.Value).ToggleModifier == Modifiers.Super ? "⌘" : "Ctrl")),
                Kit.Stat("Tab reaches", t => t.Append(PlatformConventions.Current.KeyboardReach == KeyboardReach.AllControls ? "every control" : "text fields and lists")),
                Kit.Stat("Dialog buttons", t => t.Append(PlatformConventions.For(platform.Value).ButtonOrder == ButtonOrder.AffirmativeLast ? "OK last" : "OK first")),
                Kit.Stat("Access keys", t => t.Append(PlatformConventions.For(platform.Value).AccessKeys ? "Alt and a letter" : "none")),
                Kit.Stat("Tooltip delay", t => t.Append((int)PlatformConventions.For(platform.Value).TooltipDelay.TotalMilliseconds).Append(" ms"))));
    }

    static Node ListBoxes()
    {
        var fruit = new ListCollection<Fruit, int>(() => Fruits, static f => f.Id, static f => f.Name, static f => f.Out);
        var single = new SelectionModel<int>();
        var many = new SelectionModel<int>(SelectionMode.Multiple);
        Node Box(SelectionModel<int> selection, string label)
        {
            var caption = Kit.Heading(label);
            var list = ListBox<int>.Root(fruit, () =>
            {
                ListBox<int>.Label(caption);
                var node = Div().H(220).TextW(220).OverflowYScroll().FlexCol().P(4).Rounded(8).Border(1).BorderColor(static t => t.Border);
                foreach (var f in Fruits)
                {
                    node.Child(ListBox<int>.Item(Option(Div(), f.Name, f.Colour), f.Id));
                }
                return node;
            }, selection);
            return Kit.Column(caption, list);
        }
        return Kit.Section("List boxes", "Arrows, Home, End, Page Up and Down, and typing move; Shift extends; the platform's modifier adds; it and A selects all; Escape clears. Date is out of stock: disabled.",
            Kit.Row(
                Box(single, "One fruit"),
                Box(many, "Fruit for a smoothie"),
                Kit.Column(
                    Kit.Stat("One", t => t.Append(single.TryGetFirst(out int k) ? Fruits[k - 1].Name : "none")),
                    Kit.Stat("Several", t => t.Append(many.Count).Append(" chosen")))));
    }

    static Node Option(Node node, string name, string detail) =>
        Look(node).JustifyBetween().Children(Text(name), Text(detail).TextXs());

    static Node Look(Node node) =>
        node.Flex().ItemsCenter().Px(10).Py(6).Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
            .Hover(static s => s.Bg(static t => t.Border))
            .When(NodeStates.Selected, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Border))
            .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled));

    static Node Trees()
    {
        Entry[] files =
        [
            new("/src", "src", [
                new("/src/Iodine.CSUI", "Iodine.CSUI", [
                    new("/src/Iodine.CSUI/Nodes", "Nodes", [new("/src/Iodine.CSUI/Nodes/Node.cs", "Node.cs")]),
                    new("/src/Iodine.CSUI/Collections", "Collections", [new("/src/Iodine.CSUI/Collections/Selection.cs", "Selection.cs")]),
                ]),
                new("/src/Iodine.CSUI.Core", "Iodine.CSUI.Core", [new("/src/Iodine.CSUI.Core/Layout.cs", "Layout.cs")]),
            ]),
            new("/tests", "tests", [
                new("/tests/Iodine.CSUI.Tests", "Iodine.CSUI.Tests", [
                    new("/tests/Iodine.CSUI.Tests/Forms", "Forms", [new("/tests/Iodine.CSUI.Tests/Forms/FormTests.cs", "FormTests.cs")]),
                ]),
            ]),
            new("/README.md", "README.md"),
        ];
        var items = new TreeCollection<Entry, string>(() => files, static e => e.Children, static e => e.Path, static e => e.Name);
        return Kit.Section("Trees", "Up and Down move through what shows; Right expands, then enters; Left collapses, then climbs. The triangle expands without taking focus.",
            Tree<Entry, string>.Root(items, () => Div().W(320).FlexCol().P(4).Rounded(8).Border(1).BorderColor(static t => t.Border).Label("Files")
                .For(() => items.Items, e => Tree<Entry, string>.Item(Look(Div()).Children(
                    Div().Flex().ItemsCenter().Gap(4).Children(
                        Div().W(Depth(e) * 14),
                        Tree<Entry, string>.Toggle(Div().W(14).Child(Text(() => items.IsExpanded(e.Path) ? "▾" : "▸")), e.Path),
                        Text(e.Name))), e.Path))));
    }

    static int Depth(Entry e) => e.Path.Count(static c => c == '/') - 1;

    static Node Tables()
    {
        Person[] people =
        [
            new(1, "Ada", "Layout", 412), new(2, "Grace", "Text", 380), new(3, "Linus", "Rendering", 129),
            new(4, "Barbara", "Services", 251), new(5, "Edsger", "Layout", 97), new(6, "Margaret", "Rendering", 333),
        ];
        var sort = Signal<SortDescriptor?>(null);
        var sorted = Memo<IReadOnlyList<Person>>(() => sort.Value switch
        {
            { Column: "name" } s => s.Direction == SortDirection.Ascending ? people.OrderBy(p => p.Name).ToArray() : people.OrderByDescending(p => p.Name).ToArray(),
            { Column: "commits" } s => s.Direction == SortDirection.Ascending ? people.OrderBy(p => p.Commits).ToArray() : people.OrderByDescending(p => p.Commits).ToArray(),
            _ => people,
        });
        var rows = new ListCollection<Person, int>(() => sorted.Value, static p => p.Id, static p => p.Name);
        Node Header(string label, string id, bool sortable, float width) => Table<int>.Column(
            Div().TextW(width).Px(8).Py(6).TextSm().SemiBold().Cursor(sortable ? CursorStyle.Pointer : CursorStyle.Arrow)
                .Child(Text(() => label + (Table<int>.Current!.DirectionOf(id) switch { SortDirection.Ascending => " ▲", SortDirection.Descending => " ▼", _ => "" }))),
            id, sortable);
        return Kit.Section("Tables", "Press Name or Commits to sort; the app sorts its data by the descriptor. Rows select as a list does; Right and Left move into a row's cells, and Up and Down keep the column.",
            Table<int>.Root(rows, () => Div().TextW(440).FlexCol().Rounded(8).Border(1).BorderColor(static t => t.Border).Label("Contributors").Children(
                Table<int>.Header(Div().FlexRow().BorderB(1).BorderColor(static t => t.Border).Children(
                    Header("Name", "name", true, 160), Header("Team", "team", false, 140), Header("Commits", "commits", true, 120))),
                Div().FlexCol().For(() => sorted.Value, p => Table<int>.Row(Look(Div()).Px(0).Py(0).FlexRow().Children(
                    Table<int>.RowHeader(Div().TextW(160).Px(8).Py(6).Child(Text(p.Name))),
                    Table<int>.Cell(Div().TextW(140).Px(8).Py(6).Child(Text(p.Team))),
                    Table<int>.Cell(Div().TextW(120).Px(8).Py(6).Child(Text(p.Commits)))), p.Id))),
                new SelectionModel<int>(SelectionMode.Multiple), sort));
    }

    static Node LongList()
    {
        var items = Enumerable.Range(1, 100_000).Select(i => new Fruit(i, "Item " + i.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), "")).ToArray();
        var collection = new ListCollection<Fruit, int>(() => items, static f => f.Id, static f => f.Name);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        static Node Row() => ListBox<int>.Item(Look(Div()).Child(Text(static () => C.VirtualList<Fruit>.Required.Item.Name)),
            static (Fruit fruit) => fruit.Id);
        Node List()
        {
            var view = C.VirtualList<Fruit>.Root(() => items, 30, Row);
            ListBox<int>.Current!.Layout = view;
            return view.Node;
        }
        return Kit.Section("A hundred thousand options", "Rows are made only for what shows; keys, paging and selecting work by key, so End reaches an option whose row didn't exist yet.",
            Kit.Row(
                ListBox<int>.Root(collection, List, selection).H(300).W(240).P(4).Rounded(8).Border(1).BorderColor(static t => t.Border).Label("Items"),
                Kit.Stat("Chosen", t => t.Append(selection.Count))));
    }

    static Node Folders()
    {
        static IReadOnlyList<Fruit> Made(string folder) => [.. Enumerable.Range(1, 500).Select(i => new Fruit(i, $"{folder} {i}", ""))];
        var folder = Signal("Invoice");
        var items = Signal(Made("Invoice"));
        void Show(string name)
        {
            using var _ = Reactive.BatchScope();
            folder.Value = name;
            items.Value = Made(name);
        }

        var collection = new ListCollection<Fruit, int>(() => items.Value, static f => f.Id, static f => f.Name);
        var selection = new SelectionModel<int>(SelectionMode.Multiple);
        void Delete() => items.Value = [.. items.Peek().Where(f => !selection.Keys.Contains(f.Id))];
        var box = new Iodine.Headless.CSUI.ListBox<int>(collection, selection)
        {
            SelectOnRemoval = true,
            RowMenu = key => new NativeMenu("",
                NativeMenuItem.Run(selection.Count == 1 ? "Delete" : $"Delete {selection.Count} Files", Delete)),
        };
        var view = VirtualList<Fruit>(() => items.Value, 30, row => box.Item(Look(Div()).Child(Text(() => row.Item.Name)), row, static f => f.Id))
            .StartsOverWith(() => folder.Value);
        box.Layout = view;
        return Kit.Section("Folders", "A right press selects the row it is on, and its menu acts on all that are selected. Once they are deleted, the one in their place is selected. " +
            "Another folder starts at its top, and a deletion leaves the list where it is. The system draws the menu, so there is none on Linux.",
            Kit.Row(
                box.Root(view.Node.H(300).W(240).P(4).Rounded(8).Border(1).BorderColor(static t => t.Border).Label("Files"))
                    .Child(box.Empty(Kit.Note("No files left").P(10))),
                Kit.Column(
                    Kit.Button("Invoices", () => Show("Invoice")),
                    Kit.Button("Letters", () => Show("Letter")),
                    Kit.Button("Delete", Delete, () => selection.Count == 0),
                    Kit.Button("Delete all", () => items.Value = []),
                    Kit.Stat("Chosen", t => t.Append(selection.Count)))));
    }
}
