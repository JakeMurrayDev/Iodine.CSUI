using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// The iPhone skin's controls as a screen shows them, in boxes named for what is in them. The Playground's iPhone page
/// draws it twice, in light and dark over the same values, and the Phone sample's Skin page once.
/// </summary>
static partial class IosControls
{
    /// <summary>What the controls hold, so that two drawings of them agree.</summary>
    public sealed class State
    {
        public readonly Signal<int> Presses = Signal(0);
        public readonly Signal<bool> Busy = Signal(false), Wifi = Signal(true), Hidden = Signal(true);
        public readonly Signal<double> Volume = Signal(40.0), Guests = Signal(2.0), Loaded = Signal(35.0);
        public readonly Signal<string> View = Signal("Day"), Name = Signal(""), Password = Signal(""), Notes = Signal(""), Search = Signal(""), Fruit = Signal("Cherry"), Order = Signal("Name"), Folder = Signal("");
        public readonly Signal<int> Page = Signal(0);
        public readonly Signal<DateTime> When = Signal(new DateTime(2026, 12, 30, 9, 30, 0));
        public readonly Signal<string> Said = Signal("Nothing chosen yet");
        public readonly SelectionModel<string> Repeat = new();

        public State()
        {
            var start = new ChangeDetails(ChangeReason.None);
            Repeat.Set(["Weekly"], ref start);
        }
    }

    static readonly (string, string)[] s_views = [("Day", "Day"), ("Week", "Week"), ("Month", "Month")];
    static readonly (string, string)[] s_fruit = [.. new[] { "Apple", "Banana", "Cherry", "Damson", "Elderberry", "Fig", "Grape", "Hazelnut" }.Select(static f => (f, f))];

    static readonly SvgDocument s_plus = Glyph("M10 2.5 V17.5 M2.5 10 H17.5");

    static SvgDocument Glyph(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    static bool Yes() => true;

    public static Node Build(State state) => Div().FlexCol().Gap(28).Children(
        Buttons(state), Values(state), Choices(state), Progress(state), Writing(state), Pickers(state), Dates(state), Menus(state), Questions(state));

    static Node Box(string title, params ReadOnlySpan<Node> content) =>
        Div().FlexCol().Gap(12).Role(Role.Group).Label(title)
            .Child(Ios.Label(title, IosTextStyle.Headline).Heading(2))
            .Children(content);

    static Node Row(params ReadOnlySpan<Node> items) => Div().FlexRow().FlexWrap().ItemsCenter().Gap(12).Children(items);

    static Node Buttons(State s) => Box("Buttons",
        Row(
            Ios.Button("Plain").OnClick(_ => s.Presses.Value++),
            Ios.Button("Gray", IosButtonStyle.Gray).OnClick(_ => s.Presses.Value++),
            Ios.Button("Tinted", IosButtonStyle.Tinted).OnClick(_ => s.Presses.Value++),
            Ios.Button("Filled", IosButtonStyle.Filled).OnClick(_ => s.Presses.Value++)),
        Row(
            Ios.Button("Glass", IosButtonStyle.Glass).OnClick(_ => s.Presses.Value++),
            Ios.Button("Prominent", IosButtonStyle.ProminentGlass).OnClick(_ => s.Presses.Value++),
            Ios.IconButton(s_plus, "New", IosButtonStyle.Glass).OnClick(_ => s.Presses.Value++),
            Ios.Tooltip(Ios.Button("Add", IosButtonStyle.Gray, icon: s_plus, busy: () => s.Busy.Value).OnClick(_ => s.Busy.Value = !s.Busy.Peek()), "Starts and stops its indicator")),
        Row(
            Ios.Button("Small", IosButtonStyle.Tinted, size: IosControlSize.Small),
            Ios.Button("Delete", IosButtonStyle.Tinted, IosButtonRole.Destructive),
            Ios.Button("Disabled", IosButtonStyle.Filled, disabled: Yes)),
        Ios.Button("Large", IosButtonStyle.Filled, size: IosControlSize.Large),
        Ios.Label(() => $"Pressed {s.Presses.Value} times", IosTextStyle.Footnote).TextColor(IosColors.SecondaryLabel));

    static Node Setting(string title, Node control) => Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().Gap(12).MinH(44).Children(Ios.Label(title, IosTextStyle.Body), control);

    static Node Values(State s) => Box("Switches and sliders",
        Ios.Switch(s.Wifi, "Wi-Fi").MinH(44),
        Ios.Switch(s.Wifi, "Disabled", disabled: Yes).MinH(44),
        Ios.Slider(s.Volume).Label("Volume"),
        Setting("Volume", Ios.Label(() => $"{s.Volume.Value:0}", IosTextStyle.Body).TextColor(IosColors.SecondaryLabel)),
        Setting("Guests", Div().FlexRow().ItemsCenter().Gap(12).Children(Ios.Label(() => $"{s.Guests.Value:0}", IosTextStyle.Body), Ios.Stepper(s.Guests, 1, 8).Label("Guests"))));

    static Node Choices(State s) => Box("Choices",
        Ios.Segmented(s.View, s_views).Label("View"),
        Div().FlexRow().JustifyCenter().Child(Ios.PageControl(s.Page, static () => 5, background: true).Label("Page")),
        Setting("Unread", Ios.Badge(static () => "12")));

    static Node Progress(State s) => Box("Progress",
        Ios.ProgressBar(() => s.Loaded.Value).Label("Loading"),
        Row(Ios.ActivityIndicator(), Ios.ActivityIndicator(IosControlSize.Large), Ios.Button("More", IosButtonStyle.Gray).OnClick(_ => s.Loaded.Value = s.Loaded.Peek() >= 100 ? 0 : s.Loaded.Peek() + 20)));

    static Node Writing(State s) => Box("Text",
        Ios.SearchField(s.Search),
        Ios.TextField(s.Name, "Name"),
        Ios.SecureField(s.Password, "Password"),
        Ios.TextArea(s.Notes, "Notes", rows: 3));

    static Node Pickers(State s) => Box("Picker", Ios.Picker(s.Fruit, s_fruit, "Fruit"), Setting("Fruit", Ios.Label(() => s.Fruit.Value, IosTextStyle.Body)));

    static Node Dates(State s) => Box("Dates",
        Setting("Starts", Ios.DatePicker(s.When, IosDatePickerMode.DateAndTime, format: Specimens.American)),
        Ios.DatePicker(s.When, IosDatePickerMode.DateAndTime, IosDatePickerStyle.Wheels, format: Specimens.American),
        Ios.DatePicker(s.When, style: IosDatePickerStyle.Inline, format: Specimens.American));

    static ListCollection<string, string> Titled(params string[] titles) => new(() => titles, static t => t, static t => t, static t => t == "Move");

    static Node Menus(State s)
    {
        var actions = new HL.Menu<string>(Titled("Copy", "Duplicate", "Move", "Sort By", "Hidden Files", "Delete")) { OnAction = (k, _) => s.Said.Value = k };
        var held = new HL.ContextMenu<string>(Titled("Open", "Share", "Delete")) { OnAction = (k, _) => s.Said.Value = k };
        Node[] Items()
        {
            var sort = new HL.Menu<string>(Titled("Name", "Date")) { Parent = actions };
            return
            [
                Ios.MenuItem(actions, "Copy", s_plus), Ios.MenuItem(actions, "Duplicate", s_plus), Ios.MenuItem(actions, "Move", s_plus),
                Ios.Submenu(actions, "Sort By", sort, () =>
                {
                    var order = sort.RadioGroup(s.Order);
                    return [order.Root(Div().FlexCol()).Children(Ios.MenuRadioItem(sort, order, "Name", "Name"), Ios.MenuRadioItem(sort, order, "Date", "Date"))];
                }),
                Ios.MenuSection(actions, "Show", Ios.MenuCheckboxItem(actions, "Hidden Files", s.Hidden, subtitle: "In this folder only")),
                Ios.MenuSeparator(actions),
                Ios.MenuItem(actions, "Delete", s_plus, IosButtonRole.Destructive),
            ];
        }

        return Box("Menus",
            Row(Ios.PullDownButton("Options", actions, Items, IosButtonStyle.Gray),
                Ios.PopUpButton(Titled("Daily", "Weekly", "Monthly"), s.Repeat, IosButtonStyle.Gray, label: "Repeat"),
                Ios.Popover(Ios.Button("Popover", IosButtonStyle.Gray), static () => Div().W(240).P(20).Child(Ios.Label("A panel of glass by its button.", IosTextStyle.Body)))),
            Ios.ContextMenu(Div().H(88).Rounded(20).Bg(IosColors.SecondarySystemBackground).FlexRow().ItemsCenter().JustifyCenter().Label("Hold here").Child(Ios.Label("Hold here", IosTextStyle.Body)),
                held, () => [Ios.MenuItem(held, "Open"), Ios.MenuItem(held, "Share"), Ios.MenuSeparator(held), Ios.MenuItem(held, "Delete", role: IosButtonRole.Destructive)]),
            Ios.Label(() => s.Said.Value, IosTextStyle.Footnote).TextColor(IosColors.SecondaryLabel));
    }

    static Node Questions(State s)
    {
        Signal<bool> two = Signal(false), three = Signal(false), folder = Signal(false), sheet = Signal(false);
        return Box("Alerts",
            Row(
                Ios.Button("Two buttons", IosButtonStyle.Gray).OnClick(_ => two.Value = true),
                Ios.Button("Three buttons", IosButtonStyle.Gray).OnClick(_ => three.Value = true),
                Ios.Button("With a field", IosButtonStyle.Gray).OnClick(_ => folder.Value = true)),
            Row(
                Ios.Button("Sheet", IosButtonStyle.Gray).OnClick(_ => sheet.Value = true),
                Ios.ActionSheet(Ios.Button("Sheet by its button", IosButtonStyle.Gray), null, null,
                    [new("Delete Photo", IosButtonRole.Destructive, () => s.Said.Value = "Deleted"), new("Hide Photo", Pressed: () => s.Said.Value = "Hidden"), new("Cancel", IosButtonRole.Cancel, () => s.Said.Value = "Canceled")])),
            Ios.Label(() => s.Said.Value, IosTextStyle.Footnote).TextColor(IosColors.SecondaryLabel),
            Ios.Alert(two, "Allow Notifications?", "You can change this later in Settings.",
                [new("Cancel", IosButtonRole.Cancel, () => s.Said.Value = "Canceled"), new("Allow", IosButtonRole.Primary, () => s.Said.Value = "Allowed")]),
            Ios.Alert(three, "Delete “Holiday”?", "The album is deleted from all your devices. This can’t be undone.",
                [new("Delete Album", IosButtonRole.Destructive, () => s.Said.Value = "Deleted"), new("Delete Album and Photos", IosButtonRole.Destructive, () => s.Said.Value = "All deleted"), new("Cancel", IosButtonRole.Cancel)]),
            Ios.Alert(folder, "New Folder", static () => "Enter a name for this folder.",
                [new("Cancel", IosButtonRole.Cancel), new("Save", IosButtonRole.Primary, () => s.Said.Value = s.Folder.Peek())], () => Ios.AlertField(s.Folder, "Name")),
            Ios.ActionSheet(sheet, "Delete this photo?", "It is deleted from all your devices.",
                [new("Delete Photo", IosButtonRole.Destructive, () => s.Said.Value = "Deleted"), new("Cancel", IosButtonRole.Cancel)]));
    }
}
