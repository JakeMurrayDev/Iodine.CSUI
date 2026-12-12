using System.Collections.Immutable;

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

    public static Node Build(PlaygroundApp app) => Kit.Page("Pickers",
        "Select, Combobox, Autocomplete and a menu with a filter field. In a combo box focus stays in the field: the " +
        "arrows move a highlight the field names as its active descendant, so a screen reader reads the option.",
        Selects(), Combos(), Chips(), Autocompletes(), Commands(app));

    static Node Option(Node node) => Kit.Item(node).Flex().ItemsCenter().Gap(8);

    static Node Field(Node node) => node.W(240).H(34).Px(10).Flex().ItemsCenter().Gap(6).Rounded(6).Border(1).TextSm()
        .Cursor(CursorStyle.Pointer).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
        .Hover(static s => s.BorderColor(static t => t.BorderStrong))
        .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
        .FocusVisible(static s => s.BorderColor(static t => t.Accent));

    static Node Selects()
    {
        var align = Signal(true);
        var fruit = Signal<string?>(null);
        var toppings = Signal(ImmutableArray<string>.Empty);
        Node Single(bool over)
        {
            var select = new Select<string?>(fruit) { AlignItemWithTrigger = over };
            return Div().FlexCol().Gap(6).Children(
                select.Label(Text("Fruit").TextSm().TextColor(static t => t.TextMuted)),
                select.Trigger(Field(Div()).Children(select.ValueText(Div().Flex1(), placeholder: "Pick a fruit"), select.Icon(Text("▾").TextXs()))),
                select.Portal(() => select.Positioner(Div(), new() { SideOffset = 4 }).Child(
                    select.Popup(Kit.Surface(Div()).W(240).Children(
                        select.ScrollUpArrow(Div().H(18).Flex().JustifyCenter().Child(Text("▴").TextXs())),
                        select.List(Div().FlexCol().MaxH(300).OverflowYScroll().Children(Items(select))),
                        select.ScrollDownArrow(Div().H(18).Flex().JustifyCenter().Child(Text("▾").TextXs())))))));
        }
        var many = new Select<string>(toppings) { AlignItemWithTrigger = false };
        Node Topping(string t)
        {
            var item = many.Item(t);
            return item.Root(Option(Div()).Children(item.Indicator(Div().W(12), () => Text("✓")), item.Text(Text(t))));
        }
        return Kit.Section("Select",
            "Press and hold to open, move to an option and let go; or click to open and click again. Typing on the " +
            "closed trigger chooses by text without opening it. Opened over the trigger, the list lays the chosen " +
            "option's text over the value, as a native select does. Durian is disabled.",
            Kit.Split(
                Div().Flex().Gap(24).Children(
                    Kit.Rebuild(() => align.Value, Single),
                    Div().FlexCol().Gap(6).Children(
                        many.Label(Text("Toppings (several)").TextSm().TextColor(static t => t.TextMuted)),
                        many.Trigger(Field(Div()).Children(many.ValueText(Div().Flex1(), placeholder: "None"), many.Icon(Text("▾").TextXs()))),
                        many.Portal(() => many.Positioner(Div(), new() { SideOffset = 4 }).Child(many.Popup(Kit.Surface(Div()).W(240).Children(
                            many.List(Div().FlexCol().Children(Topping("Cheese"), Topping("Olives"), Topping("Peppers"),
                                Topping("Mushrooms"), Topping("Onions"))))))))),
                Kit.Column(
                    Kit.Switch("List over the trigger", align),
                    Text(() => $"fruit = {fruit.Value ?? "null"}\ntoppings = [{string.Join(", ", toppings.Value)}]").TextSm().FontMono())));
    }

    static Node[] Items(Select<string?> select)
    {
        var nodes = new Node[Fruit.Length];
        for (int i = 0; i < Fruit.Length; i++)
        {
            nodes[i] = SelectItem(select, Fruit[i]);
        }

        return nodes;
    }

    static Node SelectItem(Select<string?> select, string value)
    {
        var item = select.Item(value, disabled: value == "Durian" ? static () => true : null);
        return item.Root(Option(Div()).Children(item.Indicator(Div().W(12), () => Text("✓")), item.Text(Text(value))));
    }

    static Node Combos()
    {
        var city = Signal<string?>(null);
        var auto = Signal(true);
        return Kit.Section("Combobox",
            "Type to narrow the list: matching ignores case, accents, width and punctuation, so \"sao\" finds São " +
            "Paulo and \"munchen\" finds München. Down opens it; Enter chooses; Escape puts back the chosen text.",
            Kit.Split(
                Kit.Rebuild(() => auto.Value, a =>
                {
                    var combo = new Combobox<string?>(city) { AutoHighlight = a };
                    var list = Div().FlexCol().MaxH(280).OverflowYScroll();
                    foreach (var c in Cities)
                    {
                        var item = combo.Item(c);
                        list.Child(item.Root(Option(Div()).Children(item.Indicator(Div().W(12), () => Text("✓")), Text(c))));
                    }
                    return Div().FlexCol().Gap(6).Children(
                        combo.Label(Text("City").TextSm().TextColor(static t => t.TextMuted)),
                        combo.InputGroup(Field(Div()).Cursor(CursorStyle.Text).Px(0).Children(
                            combo.Input(TextField(placeholder: "Search cities")).Border(0).Bg(Rgba.Transparent).Flex1().H(32).Px(10),   // the group draws the frame
                            combo.Clear(Div().Px(6).Cursor(CursorStyle.Pointer).Label("Clear").Child(Text("×"))),
                            combo.Trigger(Div().Px(8).Cursor(CursorStyle.Pointer).Label("Show cities").Child(Text("▾").TextXs())))),
                        combo.Portal(() => combo.Positioner(Div(), new() { SideOffset = 4 }).Child(
                            combo.Popup(Kit.Surface(Div()).W(240).Children(
                                combo.Empty(Div().P(10).Child(Kit.Note("No city matches"))),
                                combo.List(list))))));
                }),
                Kit.Column(
                    Kit.Switch("Highlight the first match", auto),
                    Text(() => "city = " + (city.Value ?? "null")).TextSm().FontMono())));
    }

    static Node Chips()
    {
        var people = Signal(ImmutableArray.Create("Ada"));
        var assign = new Combobox<string>(people);
        string[] all = ["Ada", "Alan", "Barbara", "Donald", "Edsger", "Frances", "Grace", "Ken", "Margaret", "Radia"];
        Node Chip(string name) => assign.Chip(Div().Flex().ItemsCenter().Gap(4).Pl(8).Pr(2).H(24).Rounded(12).TextSm()
            .Bg(static t => t.Selection)
            .FocusVisible(static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .Children(Text(name), assign.ChipRemove(Div().Size(18).Rounded(9).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Label("Remove " + name).Hover(static s => s.Bg(static t => t.Border)).Child(Text("×").TextXs()), name)), name);
        var list = Div().FlexCol().MaxH(260).OverflowYScroll();
        foreach (var p in all)
        {
            var item = assign.Item(p);
            list.Child(item.Root(Option(Div()).Children(item.Indicator(Div().W(12), () => Text("✓")), Text(p))));
        }
        return Kit.Section("Several values, as chips",
            "Choosing turns an option on or off. Left at the start of the field moves through the chips; Backspace " +
            "takes one off, and Backspace in the empty field takes the last.",
            assign.InputGroup(Div().W(420).MinH(36).P(4).Flex().FlexWrap().ItemsCenter().Gap(4).Rounded(6).Border(1)
                .BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised)
                .FocusWithin(static s => s.BorderColor(static t => t.Accent))
                .Children(
                    assign.Chips(Div().Flex().FlexWrap().Gap(4).For<string>(() => people.Value, Chip)),
                    assign.Input(TextField(placeholder: "Assign someone")).Border(0).Bg(Rgba.Transparent).Flex1().MinW(120).H(26).Px(6))),
            assign.Portal(() => assign.Positioner(Div(), new() { SideOffset = 4 }).Child(
                assign.Popup(Kit.Surface(Div()).W(240).Children(assign.List(list))))),
            Text(() => "people = [" + string.Join(", ", people.Value) + "]").TextSm().FontMono());
    }

    static Node Autocompletes()
    {
        var mode = Signal(AutocompleteMode.Both);
        var text = Signal("");
        return Kit.Section("Autocomplete",
            "Its value is the text, whatever was typed; the list only suggests. Both narrows the list and completes " +
            "the field with the option the keys highlight; Inline completes without narrowing.",
            Kit.Split(
                Kit.Rebuild(() => mode.Value, m =>
                {
                    var search = new Autocomplete<string>(text) { Mode = m };
                    var list = Div().FlexCol().MaxH(260).OverflowYScroll();
                    foreach (var f in Fruit)
                    {
                        list.Child(search.Item(f).Root(Option(Div()).Child(Text(f))));
                    }

                    return Div().Children(
                        search.Input(Kit.Field(TextField(placeholder: "Search fruit")).W(260)),
                        search.Portal(() => search.Positioner(Div(), new() { SideOffset = 4 }).Child(
                            search.Popup(Kit.Surface(Div()).W(260).Children(
                                search.Empty(Div().P(10).Child(Kit.Note("No suggestions"))),
                                search.List(list))))));
                }),
                Kit.Column(
                    Kit.Segmented(mode, (AutocompleteMode.List, "List"), (AutocompleteMode.Both, "Both"),
                        (AutocompleteMode.Inline, "Inline"), (AutocompleteMode.None, "None")),
                    Text(() => $"text = \"{text.Value}\"").TextSm().FontMono())));
    }

    static Node Commands(PlaygroundApp app)
    {
        var menu = new Menu { Filter = new MenuFilter { AutoHighlight = true } };
        (string Name, string Keys)[] commands =
        [
            ("New file", "⌘N"), ("Open file…", "⌘O"), ("Save", "⌘S"), ("Save as…", "⇧⌘S"), ("Close tab", "⌘W"),
            ("Find", "⌘F"), ("Replace", "⌥⌘F"), ("Go to line…", "⌃G"), ("Toggle sidebar", "⌘B"), ("Zoom in", "⌘+"),
            ("Zoom out", "⌘−"), ("Reload window", "⌘R"),
        ];
        var popup = Kit.Surface(Div()).W(300).Gap(1).Children(
            menu.Input(Kit.Field(TextField(placeholder: "Type a command"))),
            menu.Empty(Div().P(10).Child(Kit.Note("No commands match"))));
        foreach (var (name, keys) in commands)
        {
            popup.Child(menu.Item(Kit.Item(Div()).Flex().JustifyBetween().Children(Text(name), Text(keys).TextXs().Opacity(0.6f)),
                _ => app.Toasts.Add(new ToastOptions { Title = name, Description = "Run from the command menu." })));
        }

        return Kit.Section("A menu with a filter field",
            "A menu whose field narrows its items as you type; focus stays in the field and the arrows move the " +
            "highlight. The ⌘K page palette in the sidebar is one of these.",
            Div().Children(
                menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Commands"), Text("▾").TextXs())),
                menu.Portal(() => menu.Positioner(Div(), new() { SideOffset = 6, Align = Alignment.Start }).Child(menu.Popup(popup)))));
    }
}
