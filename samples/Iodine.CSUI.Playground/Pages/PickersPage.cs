using Iodine.CSUI;
using Iodine.Headless.CSUI;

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
        Selects(), LongSelect(), Combos(), Chips(), Autocompletes(), Commands(app));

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
        Node Single(bool over)
        {
            var select = new Select<string>(fruits, fruit) { AlignItemWithTrigger = over };
            return Div().FlexCol().Gap(6).Children(
                select.Label(Text("Fruit").TextSm().TextColor(static t => t.TextMuted)),
                select.Trigger(Field(Div()).Children(select.ValueText(Div().Flex1(), placeholder: "Pick a fruit"), select.Icon(Text("▾").TextXs()))),
                select.Popover(() => Kit.Surface(Div()).W(240).Children(
                    select.ScrollUpArrow(Div().Absolute().Top(4).Left(4).Right(4).Flex().JustifyCenter()
                        .Bg(static t => t.SurfaceRaised).Child(Text("▴").TextXs())),
                    select.List(Div().FlexCol().MaxH(300).OverflowYScroll().Children(Fruit.Select(f => SelectItem(select, f)).ToArray())),
                    select.ScrollDownArrow(Div().Absolute().Bottom(4).Left(4).Right(4).Flex().JustifyCenter()
                        .Bg(static t => t.SurfaceRaised).Child(Text("▾").TextXs()))), new() { SideOffset = 4 }));
        }
        var many = new Select<string>(Names(Toppings), toppings) { AlignItemWithTrigger = false };
        return Kit.Section("Select",
            "Press and hold to open, move to an option and let go; or click to open and click again. Typing on the " +
            "closed trigger chooses by text without opening it. Opened over the trigger, the list lays the chosen " +
            "option's text over the value, as a native select does. Durian is disabled: the arrows pass it by.",
            Kit.Split(
                Div().Flex().Gap(24).Children(
                    Kit.Rebuild(() => align.Value, Single),
                    Div().FlexCol().Gap(6).Children(
                        many.Label(Text("Toppings (several)").TextSm().TextColor(static t => t.TextMuted)),
                        many.Trigger(Field(Div()).Children(many.ValueText(Div().Flex1(), placeholder: "None"), many.Icon(Text("▾").TextXs()))),
                        many.Popover(() => Kit.Surface(Div()).W(240).Children(
                            many.List(Div().FlexCol().Children(Toppings.Select(t => SelectItem(many, t)).ToArray()))), new() { SideOffset = 4 }))),
                Kit.Column(
                    Kit.Switch("List over the trigger", align),
                    Text(() => $"fruit = {Shown(fruit)}\ntoppings = [{string.Join(", ", toppings.ToImmutableArray())}]").TextSm().FontMono())));
    }

    static Node SelectItem(Select<string> select, string key) =>
        select.Item(Option(Div()).Children(select.ItemIndicator(Div().W(12), key, () => Text("✓")), select.ItemText(Text(key))), key);

    static Node LongSelect()
    {
        var options = Names(Numbered);
        var chosen = new SelectionModel<string>();
        var select = new Select<string>(options, chosen) { AlignItemWithTrigger = false };
        return Kit.Section("Ten thousand options",
            "The options sit in a virtual list: rows are made only for what shows, and the keys, typing and paging work " +
            "by key, so End or typing \"9\" reaches an option whose row didn't exist yet.",
            Kit.Split(
                Div().FlexCol().Gap(6).Children(
                    select.Label(Text("Option").TextSm().TextColor(static t => t.TextMuted)),
                    select.Trigger(Field(Div()).Children(select.ValueText(Div().Flex1(), placeholder: "Pick one"), select.Icon(Text("▾").TextXs()))),
                    select.Popover(() =>
                    {
                        var view = VirtualList<string>(() => Numbered, 30,
                            row => select.Item(Option(Div()).Child(Text(() => row.Item)), row, static n => n));
                        select.Layout = view;
                        return Kit.Surface(Div()).W(240).Child(select.List(view.Node).H(300));
                    }, new() { SideOffset = 4 })),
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
                Kit.Rebuild(() => auto.Value, a =>
                {
                    var combo = new Combobox<string>(cities, city) { AutoHighlight = a };
                    return Div().FlexCol().Gap(6).Children(
                        combo.Label(Text("City").TextSm().TextColor(static t => t.TextMuted)),
                        combo.InputGroup(Field(Div()).Cursor(CursorStyle.Text).Px(0).Children(
                            combo.Input(TextField(placeholder: "Search cities")).Border(0).Bg(Rgba.Transparent).Flex1().MinH(32).Px(10),
                            combo.Clear(Div().Px(6).Cursor(CursorStyle.Pointer).Label("Clear").Child(Text("×"))),
                            combo.Trigger(Div().Px(8).Cursor(CursorStyle.Pointer).Label("Show cities").Child(Text("▾").TextXs())))),
                        combo.Popover(() => Kit.Surface(Div()).W(240).Children(
                            combo.Empty(Div().P(10).Child(Kit.Note("No city matches"))),
                            combo.List(Div().FlexCol().MaxH(280).OverflowYScroll().Children(Cities.Select(c => combo.Item(
                                Option(Div()).Children(combo.ItemIndicator(Div().W(12), () => c, () => Text("✓")), Text(c)), c)).ToArray()))),
                            new() { SideOffset = 4 }));
                }),
                Kit.Column(
                    Kit.Switch("Highlight the first match", auto),
                    Text(() => "city = " + Shown(city)).TextSm().FontMono())));
    }

    static Node Chips()
    {
        var people = Chosen(SelectionMode.Multiple, "Ada");
        var assign = new Combobox<string>(Names(People), people);
        Node Chip(string name) => assign.Chip(Div().Flex().ItemsCenter().Gap(4).Pl(8).Pr(2).MinH(24).Rounded(12).TextSm()
            .Bg(static t => t.Selection)
            .FocusVisible(static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .Children(Text(name), assign.ChipRemove(Div().Size(18).Rounded(9).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Label("Remove " + name).Hover(static s => s.Bg(static t => t.Border)).Child(Text("×").FixedTextSize().TextXs()), name)), name);
        return Kit.Section("Several values, as chips",
            "Choosing turns an option on or off. Left at the start of the field moves through the chips; Backspace " +
            "takes one off, and Backspace in the empty field takes the last.",
            assign.InputGroup(Div().W(420).MinH(36).P(4).Flex().FlexWrap().ItemsCenter().Gap(4).Rounded(6).Border(1)
                .BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised)
                .FocusWithin(static s => s.BorderColor(static t => t.Accent))
                .Children(
                    assign.Chips(Div().Flex().FlexWrap().Gap(4).For<string>(() => people.ToImmutableArray(), Chip)),
                    assign.Input(TextField(placeholder: "Assign someone").Label("Assigned to")).Border(0).Bg(Rgba.Transparent).Flex1().MinW(120).MinH(26).Px(6).Py(0))),
            assign.Popover(() => Kit.Surface(Div()).W(240).Child(assign.List(Div().FlexCol().MaxH(260).OverflowYScroll().Children(
                People.Select(p => assign.Item(Option(Div()).Children(assign.ItemIndicator(Div().W(12), () => p, () => Text("✓")), Text(p)), p)).ToArray()))),
                new() { SideOffset = 4 }),
            Text(() => "people = [" + string.Join(", ", people.ToImmutableArray()) + "]").TextSm().FontMono());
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
                Kit.Rebuild(() => mode.Value, m =>
                {
                    var search = new Autocomplete<string>(fruits, text) { Mode = m };
                    return Div().Children(
                        search.Input(Kit.Field(TextField(placeholder: "Search fruit").Label("Fruit")).W(260)),
                        search.Popover(() => Kit.Surface(Div()).W(260).Children(
                            search.Empty(Div().P(10).Child(Kit.Note("No suggestions"))),
                            search.List(Div().FlexCol().MaxH(260).OverflowYScroll().Children(
                                Fruit.Select(f => search.Item(Option(Div()).Child(Text(f)), f)).ToArray()))),
                            new() { SideOffset = 4 }));
                }),
                Kit.Column(
                    Kit.Segmented(mode, (AutocompleteMode.List, "List"), (AutocompleteMode.Both, "Both"),
                        (AutocompleteMode.Inline, "Inline"), (AutocompleteMode.None, "None")),
                    Text(() => $"text = \"{text.Value}\"").TextSm().FontMono())));
    }

    static Node Commands(PlaygroundApp app)
    {
        (string Name, string Keys)[] commands =
        [
            ("New file", Kit.Keys("secondary-n")), ("Open file…", Kit.Keys("secondary-o")), ("Save", Kit.Keys("secondary-s")),
            ("Save as…", Kit.Keys("secondary-shift-s")), ("Close tab", Kit.Keys("secondary-w")), ("Find", Kit.Keys("secondary-f")),
            ("Replace", Kit.Keys("secondary-alt-f")), ("Go to line…", Kit.Keys("ctrl-g")), ("Toggle sidebar", Kit.Keys("secondary-b")),
            ("Zoom in", Kit.Keys("secondary-=")), ("Zoom out", Kit.Keys("secondary--")), ("Reload window", Kit.Keys("secondary-r")),
        ];
        var items = new ListCollection<(string Name, string Keys), string>(() => commands, static c => c.Name, static c => c.Name);
        var menu = new Menu<string>(items)
        {
            Filter = new MenuFilter { AutoHighlight = true },
            OnAction = (name, _) => app.Toasts.Add(new ToastOptions { Title = name, Description = "Run from the command menu." }),
        };
        return Kit.Section("A menu with a filter field",
            "A menu whose field narrows its items as you type; focus stays in the field and the arrows move the " +
            $"highlight. The {Kit.Keys("secondary-k")} page palette in the sidebar is one of these.",
            Div().Children(
                menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Commands"), Text("▾").TextXs())),
                menu.Popover(() => Kit.Surface(Div()).W(300).Gap(1).Children(
                    menu.Input(Kit.Field(TextField(placeholder: "Type a command"))),
                    menu.Empty(Div().P(10).Child(Kit.Note("No commands match"))),
                    menu.List(Div().FlexCol().Gap(1).Children(commands.Select(c => menu.Item(
                        Kit.Item(Div()).Flex().JustifyBetween().Children(Text(c.Name), Text(c.Keys).TextXs().Opacity(0.6f)), c.Name)).ToArray()))),
                    new() { SideOffset = 6, Align = Alignment.Start })));
    }
}
