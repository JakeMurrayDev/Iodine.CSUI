using Iodine.CSUI;
using Iodine.Headless.CSUI;

using Autocomplete = Iodine.Headless.CSUI.Components.Autocomplete<string>;
using Combobox = Iodine.Headless.CSUI.Components.Combobox<string>;
using Menu = Iodine.Headless.CSUI.Components.Menu<string>;
using Select = Iodine.Headless.CSUI.Components.Select<string>;
using Toast = Iodine.Headless.CSUI.Components.Toast;
using C = Iodine.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class PickersPage
{
    static readonly string[] Fruit = ["Apple", "Apricot", "Avocado", "Banana", "Blackberry", "Blueberry", "Cherry", "Clementine",
        "Coconut", "Cranberry", "Damson", "Date", "Dragon fruit", "Durian", "Elderberry", "Fig", "Gooseberry", "Grape",
        "Grapefruit", "Guava", "Honeydew", "Jackfruit", "Kiwi", "Kumquat", "Lemon", "Lime", "Lychee", "Mango", "Melon",
        "Nectarine", "Orange", "Papaya", "Passion fruit", "Peach", "Pear", "Pineapple", "Plum", "Pomegranate", "Quince",
        "Raspberry", "Redcurrant", "Strawberry", "Tangerine", "Watermelon"];

    static readonly string[] Cities = ["Amsterdam", "Auckland", "Berlin", "Bogotá", "Cairo", "Café Vienna", "Delhi", "Dubai",
        "Helsinki", "Kraków", "Lagos", "Lisbon", "London", "Málaga", "México City", "Montréal", "München", "New York",
        "Osaka", "Paris", "Reykjavík", "São Paulo", "Seoul", "Tōkyō", "Wellington", "Zürich"];

    static readonly string[] Toppings = ["Cheese", "Olives", "Peppers", "Mushrooms", "Onions"];

    static readonly string[] People = ["Ada", "Alan", "Barbara", "Donald", "Edsger", "Frances", "Grace", "Ken", "Margaret", "Radia"];

    static readonly string[] Numbered = Enumerable.Range(1, 10_000)
        .Select(static i => "Option " + i.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    public static Node Build(PlaygroundApp app) => Kit.Page("Pickers",
        "Select, Combobox, Autocomplete and a menu with a filter field, their options from data by key. In a combo box " +
        "focus stays in the field: the arrows move a highlight the field names as its active descendant, so a screen " +
        "reader reads the option.",
        Selects(), LongSelect(), Combos(), Chips(), Autocompletes(), Commands());

    static ListCollection<string, string> Names(string[] names, Func<string, bool>? disabled = null) =>
        new(() => names, static n => n, static n => n, disabled);

    static SelectionModel<string> Chosen(SelectionMode mode, params string[] keys)
    {
        var model = new SelectionModel<string>(mode);
        var d = new ChangeDetails(ChangeReason.None);
        model.Set(keys, ref d);
        return model;
    }

    static string Shown(SelectionModel<string> model) => model.TryGetFirst(out var key) ? key : "null";

    static Node Option(Node node) => Kit.Item(node).Flex().ItemsCenter().Gap(8);

    static Node Field(Node node) => node.W(240).MinH(34).Px(10).Flex().ItemsCenter().Gap(6).Rounded(6).Border(1).TextSm()
        .Cursor(CursorStyle.Pointer).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
        .Hover(static s => s.BorderColor(static t => t.BorderStrong))
        .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
        .FocusVisible(static s => s.BorderColor(static t => t.Accent));

    static Node Selects()
    {
        var align = Signal(true);
        var fruits = Names(Fruit, static f => f == "Durian");
        var fruit = new SelectionModel<string>();
        var toppings = new SelectionModel<string>(SelectionMode.Multiple);
        Node Single(bool over) => Select.Root(fruits, static () => Div().FlexCol().Gap(6).Children(
                Select.Label(Text("Fruit").TextSm().TextColor(static t => t.TextMuted)),
                Select.Trigger(Field(Div()).Children(Select.ValueText(Div().Flex1(), placeholder: "Pick a fruit"), Select.Icon(Text("▾").TextXs()))),
                Select.Popover(() => Kit.Surface(Div()).W(240).Children(
                    Select.ScrollUpArrow(Div().Absolute().Top(4).Left(4).Right(4).Flex().JustifyCenter()
                        .Bg(static t => t.SurfaceRaised).Child(Text("▴").TextXs())),
                    Select.List(Div().FlexCol().MaxH(300).OverflowYScroll().Children(Fruit.Select(SelectItem).ToArray())),
                    Select.ScrollDownArrow(Div().Absolute().Bottom(4).Left(4).Right(4).Flex().JustifyCenter()
                        .Bg(static t => t.SurfaceRaised).Child(Text("▾").TextXs()))), new() { SideOffset = 4 })),
            fruit, alignItemWithTrigger: over);
        return Kit.Section("Select",
            "Press and hold to open, move to an option and let go; or click to open and click again. Typing on the " +
            "closed trigger chooses by text without opening it. Opened over the trigger, the list lays the chosen " +
            "option's text over the value, as a native select does. Durian is disabled: the arrows pass it by.",
            Kit.Split(
                Div().Flex().Gap(24).Children(
                    Kit.Rebuild(() => align.Value, Single),
                    Select.Root(Names(Toppings), static () => Div().FlexCol().Gap(6).Children(
                        Select.Label(Text("Toppings (several)").TextSm().TextColor(static t => t.TextMuted)),
                        Select.Trigger(Field(Div()).Children(Select.ValueText(Div().Flex1(), placeholder: "None"), Select.Icon(Text("▾").TextXs()))),
                        Select.Popover(() => Kit.Surface(Div()).W(240).Children(
                            Select.List(Div().FlexCol().Children(Toppings.Select(SelectItem).ToArray()))), new() { SideOffset = 4 })),
                        toppings, alignItemWithTrigger: false)),
                Kit.Column(
                    Kit.Switch("List over the trigger", align),
                    Text(() => $"fruit = {Shown(fruit)}\ntoppings = [{string.Join(", ", toppings.ToImmutableArray())}]").TextSm().FontMono())));
    }

    static Node SelectItem(string key) =>
        Select.Item(Option(Div()).Children(Select.ItemIndicator(Div().W(12), key, () => Text("✓")), Select.ItemText(Text(key))), key);

    static Node LongSelect()
    {
        var options = Names(Numbered);
        var chosen = new SelectionModel<string>();
        return Kit.Section("Ten thousand options",
            "The options sit in a virtual list: rows are made only for what shows, and the keys, typing and paging work " +
            "by key, so End or typing \"9\" reaches an option whose row didn't exist yet.",
            Kit.Split(
                Select.Root(options, static () => Div().FlexCol().Gap(6).Children(
                    Select.Label(Text("Option").TextSm().TextColor(static t => t.TextMuted)),
                    Select.Trigger(Field(Div()).Children(Select.ValueText(Div().Flex1(), placeholder: "Pick one"), Select.Icon(Text("▾").TextXs()))),
                    Select.Popover(() =>
                    {
                        var view = C.VirtualList<string>.Root(static () => Numbered, 30, static () =>
                            Select.Item(Option(Div()).Child(Text(static () => C.VirtualList<string>.Required.Item)), static (string n) => n));
                        Select.Current!.Layout = view;
                        return Kit.Surface(Div()).W(240).Child(Select.List(view.Node).H(300));
                    }, new() { SideOffset = 4 })), chosen, alignItemWithTrigger: false),
                Text(() => "option = " + Shown(chosen)).TextSm().FontMono()));
    }

    static Node Combos()
    {
        var cities = Names(Cities);
        var city = new SelectionModel<string>();
        var auto = Signal(true);
        return Kit.Section("Combobox",
            "Type to narrow the list: matching reads the collection's text and ignores case, accents, width and " +
            "punctuation, so \"sao\" finds São Paulo and \"munchen\" finds München. Down opens it; Enter chooses; Escape " +
            "puts back the chosen text.",
            Kit.Split(
                Kit.Rebuild(() => auto.Value, a => Combobox.Root(cities, static () =>
                    Div().FlexCol().Gap(6).Children(
                        Combobox.Label(Text("City").TextSm().TextColor(static t => t.TextMuted)),
                        Combobox.InputGroup(Field(Div()).Cursor(CursorStyle.Text).Px(0).Children(
                            Combobox.Input(TextField(placeholder: "Search cities")).Border(0).Bg(Rgba.Transparent).Flex1().MinH(32).Px(10),
                            Combobox.Clear(Div().Px(6).Cursor(CursorStyle.Pointer).Label("Clear").Child(Text("×"))),
                            Combobox.Trigger(Div().Px(8).Cursor(CursorStyle.Pointer).Label("Show cities").Child(Text("▾").TextXs())))),
                        Combobox.Popover(() => Kit.Surface(Div()).W(240).Children(
                            Combobox.Empty(Div().P(10).Child(Kit.Note("No city matches"))),
                            Combobox.List(Div().FlexCol().MaxH(280).OverflowYScroll().Children(Cities.Select(c => Combobox.Item(
                                Option(Div()).Children(Combobox.ItemIndicator(Div().W(12), () => c, () => Text("✓")), Text(c)), c)).ToArray()))),
                            new() { SideOffset = 4 })), city, autoHighlight: a)),
                Kit.Column(
                    Kit.Switch("Highlight the first match", auto),
                    Text(() => "city = " + Shown(city)).TextSm().FontMono())));
    }

    static Node Chips()
    {
        var people = Chosen(SelectionMode.Multiple, "Ada");
        static Node Chip(string name) => Combobox.Chip(Div().Flex().ItemsCenter().Gap(4).Pl(8).Pr(2).MinH(24).Rounded(12).TextSm()
            .Bg(static t => t.Selection)
            .FocusVisible(static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .Children(Text(name), Combobox.ChipRemove(Div().Size(18).Rounded(9).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Label("Remove " + name).Hover(static s => s.Bg(static t => t.Border)).Child(Text("×").FixedTextSize().TextXs()), name)), name);
        return Combobox.Root(Names(People), () => Kit.Section("Several values, as chips",
            "Choosing turns an option on or off. Left at the start of the field moves through the chips; Backspace " +
            "takes one off, and Backspace in the empty field takes the last.",
            Combobox.InputGroup(Div().W(420).MinH(36).P(4).Flex().FlexWrap().ItemsCenter().Gap(4).Rounded(6).Border(1)
                .BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised)
                .FocusWithin(static s => s.BorderColor(static t => t.Accent))
                .Children(
                    Combobox.Chips(Div().Flex().FlexWrap().Gap(4).For<string>(() => people.ToImmutableArray(), Chip)),
                    Combobox.Input(TextField(placeholder: "Assign someone").Label("Assigned to")).Border(0).Bg(Rgba.Transparent).Flex1().MinW(120).MinH(26).Px(6).Py(0))),
            Combobox.Popover(() => Kit.Surface(Div()).W(240).Child(Combobox.List(Div().FlexCol().MaxH(260).OverflowYScroll().Children(
                People.Select(p => Combobox.Item(Option(Div()).Children(Combobox.ItemIndicator(Div().W(12), () => p, () => Text("✓")), Text(p)), p)).ToArray()))),
                new() { SideOffset = 4 }),
            Text(() => "people = [" + string.Join(", ", people.ToImmutableArray()) + "]").TextSm().FontMono()), people);
    }

    static Node Autocompletes()
    {
        var fruits = Names(Fruit);
        var mode = Signal(AutocompleteMode.Both);
        var text = Signal("");
        return Kit.Section("Autocomplete",
            "Its value is the text, whatever was typed; the list only suggests. Both narrows the list and completes " +
            "the field with the option the keys highlight; Inline completes without narrowing.",
            Kit.Split(
                Kit.Rebuild(() => mode.Value, m => Autocomplete.Root(fruits, static () =>
                    Div().Children(
                        Autocomplete.Input(Kit.Field(TextField(placeholder: "Search fruit").Label("Fruit")).W(260)),
                        Autocomplete.Popover(() => Kit.Surface(Div()).W(260).Children(
                            Autocomplete.Empty(Div().P(10).Child(Kit.Note("No suggestions"))),
                            Autocomplete.List(Div().FlexCol().MaxH(260).OverflowYScroll().Children(
                                Fruit.Select(f => Autocomplete.Item(Option(Div()).Child(Text(f)), f)).ToArray()))),
                            new() { SideOffset = 4 })), text, mode: m)),
                Kit.Column(
                    Kit.Segmented(mode, (AutocompleteMode.List, "List"), (AutocompleteMode.Both, "Both"),
                        (AutocompleteMode.Inline, "Inline"), (AutocompleteMode.None, "None")),
                    Text(() => $"text = \"{text.Value}\"").TextSm().FontMono())));
    }

    static Node Commands()
    {
        (string Name, string Keys)[] commands =
        [
            ("New file", Kit.Keys("secondary-n")), ("Open file…", Kit.Keys("secondary-o")), ("Save", Kit.Keys("secondary-s")),
            ("Save as…", Kit.Keys("secondary-shift-s")), ("Close tab", Kit.Keys("secondary-w")), ("Find", Kit.Keys("secondary-f")),
            ("Replace", Kit.Keys("secondary-alt-f")), ("Go to line…", Kit.Keys("ctrl-g")), ("Toggle sidebar", Kit.Keys("secondary-b")),
            ("Zoom in", Kit.Keys("secondary-=")), ("Zoom out", Kit.Keys("secondary--")), ("Reload window", Kit.Keys("secondary-r")),
        ];
        var items = new ListCollection<(string Name, string Keys), string>(() => commands, static c => c.Name, static c => c.Name);
        var toasts = Toast.Manager!;
        return Kit.Section("A menu with a filter field",
            "A menu whose field narrows its items as you type; focus stays in the field and the arrows move the " +
            $"highlight. The {Kit.Keys("secondary-k")} page palette in the sidebar is one of these.",
            Menu.Root(items, () => Div().Children(
                Menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Commands"), Text("▾").TextXs())),
                Menu.Popover(() => Kit.Surface(Div()).W(300).Gap(1).Children(
                    Menu.Input(Kit.Field(TextField(placeholder: "Type a command"))),
                    Menu.Empty(Div().P(10).Child(Kit.Note("No commands match"))),
                    Menu.List(Div().FlexCol().Gap(1).Children(commands.Select(c => Menu.Item(
                        Kit.Item(Div()).Flex().JustifyBetween().Children(Text(c.Name), Text(c.Keys).TextXs().Opacity(0.6f)), c.Name)).ToArray()))),
                    new() { SideOffset = 6, Align = Alignment.Start })),
                onAction: (name, _) => toasts.Add(new ToastOptions { Title = name, Description = "Run from the command menu." }),
                filter: new MenuFilter { AutoHighlight = true }));
    }
}
