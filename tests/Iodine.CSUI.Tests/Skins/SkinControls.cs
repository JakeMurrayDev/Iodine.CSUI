using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What the arrow keys or Tab find in a control of a skin.</summary>
internal enum ControlKind
{
    /// <summary>One thing takes focus, and is the control to assistive technology.</summary>
    Single,

    /// <summary>Several do, and what holds them is the control, as a group of radio buttons is.</summary>
    Group,
}

/// <summary>A control of a skin that holds a value, as an app gets it from the skin's method.</summary>
/// <param name="Name">The method, with which of its forms it is.</param>
/// <param name="Kind">What takes focus in it.</param>
/// <param name="Build">Builds it.</param>
internal sealed record SkinControl(string Name, ControlKind Kind, Func<Node> Build)
{
    /// <summary>Gets a value indicating whether text is typed into it.</summary>
    public bool IsField { get; init; }

    /// <summary>Gets the words beside the control that are part of it, long enough to need several lines; none where it has no such words.</summary>
    public Func<string, Node>? Titled { get; init; }

    /// <summary>Gets the skin's class.</summary>
    public string Skin => Name[..Name.IndexOf('.')];

    /// <summary>Gets the method's name.</summary>
    public string Method => Name[(Name.IndexOf('.') + 1)..].Split(' ')[0];

    /// <summary>Wraps a tree as the root of a window of the skin's.</summary>
    public Node Root(Node node) => Skin switch
    {
        nameof(Win) => Win.Root(node),
        nameof(Mac) => Mac.Root(node),
        nameof(Adw) => Adw.Root(node),
        _ => Ios.Root(node),
    };

    /// <summary>Makes the skin's colors the app's.</summary>
    public void UseThemes()
    {
        switch (Skin)
        {
            case nameof(Win):
                Win.UseThemes(Rgba.Hex(0x0078D4));
                break;
            case nameof(Mac):
                Mac.UseThemes(MacAccent.Blue);
                break;
            case nameof(Adw):
                Adw.UseThemes(AdwAccent.Blue);
                break;
            default:
                Ios.UseThemes(IosColors.SystemBlue);
                break;
        }
    }

    static ListCollection<string, string> Titles() => new(static () => ["Small", "Large"], static t => t, static t => t);

    static SelectionModel<string> Chosen() => new();

    static readonly (int, string)[] s_sizes = [(1, "Small"), (2, "Large")];

    static SkinControl Field(string name, Func<Node> build) => new(name, ControlKind.Single, build) { IsField = true };

    /// <summary>Every control of every skin that holds a value.</summary>
    public static readonly SkinControl[] All =
    [
        Field("Win.TextBox", static () => Win.TextBox(Signal(""))),
        Field("Win.TextBox placeholder", static () => Win.TextBox(Signal(""), "Ada")),
        Field("Win.TextBox header", static () => Win.TextBox(Signal(""), header: "Header")),
        Field("Win.TextBox rows", static () => Win.TextBox(Signal(""), rows: 3)),
        Field("Win.TextBox rows header", static () => Win.TextBox(Signal(""), header: "Header", rows: 3)),
        Field("Win.SearchBox", static () => Win.SearchBox(Signal(""))),
        Field("Win.NumberBox", static () => Win.NumberBox(Signal<double?>(null))),
        Field("Win.NumberBox header", static () => Win.NumberBox(Signal<double?>(null), header: "Header")),
        Field("Win.EditableComboBox", static () => Win.EditableComboBox(Titles(), Signal(""))),
        Field("Win.EditableComboBox header", static () => Win.EditableComboBox(Titles(), Signal(""), header: "Header")),
        Field("Win.AutoSuggestBox", static () => Win.AutoSuggestBox(Titles(), Signal(""))),
        Field("Win.AutoSuggestBox header", static () => Win.AutoSuggestBox(Titles(), Signal(""), header: "Header")),
        new("Win.ComboBox", ControlKind.Single, static () => Win.ComboBox(Titles(), Chosen())),
        new("Win.ComboBox header", ControlKind.Single, static () => Win.ComboBox(Titles(), Chosen(), header: "Header")),
        new("Win.CalendarDatePicker", ControlKind.Single, static () => Win.CalendarDatePicker(new Calendar(Signal<DateOnly?>(null)))),
        new("Win.CalendarDatePicker header", ControlKind.Single, static () => Win.CalendarDatePicker(new Calendar(Signal<DayRange?>(null)), header: "Header")),
        new("Win.CalendarView", ControlKind.Group, static () => Win.CalendarView(new Calendar(Signal<DateOnly?>(null)))),
        new("Win.Slider", ControlKind.Single, static () => Win.Slider(Signal(3.0))),
        new("Win.Slider header", ControlKind.Single, static () => Win.Slider(Signal(3.0), header: "Header")),
        new("Win.CheckBox", ControlKind.Single, static () => Win.CheckBox("Title", Signal(false))) { Titled = static t => Win.CheckBox(t, Signal(false)) },
        new("Win.ToggleSwitch", ControlKind.Single, static () => Win.ToggleSwitch(Signal(false))) { Titled = static t => Win.ToggleSwitch(Signal(true), on: t) },
        new("Win.ToggleSwitch header", ControlKind.Single, static () => Win.ToggleSwitch(Signal(false), "Header")) { Titled = static t => Win.ToggleSwitch(Signal(true), t) },
        new("Win.ToggleButton", ControlKind.Single, static () => Win.ToggleButton("Title", Signal(false))),
        new("Win.RadioButtons", ControlKind.Group, static () => Win.RadioButtons(Signal(1), s_sizes)) { Titled = static t => Win.RadioButtons(Signal(1), [(1, t), (2, "Large")]) },
        new("Win.RadioButtons header", ControlKind.Group, static () => Win.RadioButtons(Signal(1), s_sizes, "Header"))
        {
            Titled = static t => Win.RadioButtons(Signal(1), [(1, t), (2, "Large")], t, Orientation.Horizontal),
        },

        Field("Mac.TextField", static () => Mac.TextField(Signal(""))),
        Field("Mac.TextArea", static () => Mac.TextArea(Signal(""))),
        Field("Mac.SearchField", static () => Mac.SearchField(Signal(""))),
        Field("Mac.NumberField", static () => Mac.NumberField(Signal<double?>(null))),
        Field("Mac.ComboBox", static () => Mac.ComboBox(Titles(), Signal(""))),
        Field("Mac.ComboBox placeholder", static () => Mac.ComboBox(Titles(), Signal(""), "City")),
        new("Mac.PopUpButton", ControlKind.Single, static () => Mac.PopUpButton(Titles(), Chosen())),
        new("Mac.Slider", ControlKind.Single, static () => Mac.Slider(Signal(3.0), tickMarks: 3)),
        new("Mac.Checkbox", ControlKind.Single, static () => Mac.Checkbox("Title", Signal(false))) { Titled = static t => Mac.Checkbox(t, Signal(false)) },
        new("Mac.Switch", ControlKind.Single, static () => Mac.Switch(Signal(false))),
        new("Mac.Switch title", ControlKind.Single, static () => Mac.Switch(Signal(false), "Title")) { Titled = static t => Mac.Switch(Signal(false), t) },
        new("Mac.RadioGroup", ControlKind.Group, static () => Mac.RadioGroup(Signal(1), s_sizes)) { Titled = static t => Mac.RadioGroup(Signal(1), [(1, t), (2, "Large")]) },
        new("Mac.RadioGroup across", ControlKind.Group, static () => Mac.RadioGroup(Signal(1), s_sizes, Orientation.Horizontal))
        {
            Titled = static t => Mac.RadioGroup(Signal(1), [(1, t), (2, "Large")], Orientation.Horizontal),
        },
        new("Mac.Segmented", ControlKind.Group, static () => Mac.Segmented(Signal(1), s_sizes)),

        Field("Adw.Entry", static () => Adw.Entry(Signal(""))),
        Field("Adw.Entry label", static () => Adw.Entry(Signal(""), "Ada", "Header")),
        Field("Adw.TextView", static () => Adw.TextView(Signal(""))),
        Field("Adw.SearchEntry", static () => Adw.SearchEntry(Signal(""))),
        Field("Adw.SpinButton", static () => Adw.SpinButton(Signal<double?>(null))),
        Field("Adw.SpinButton label", static () => Adw.SpinButton(Signal<double?>(null), label: "Header")),
        Field("Adw.SuggestionEntry", static () => Adw.SuggestionEntry(Titles(), Signal(""))),
        Field("Adw.SuggestionEntry arrow label", static () => Adw.SuggestionEntry(Titles(), Signal(""), label: "Header", arrow: true)),
        Field("Adw.EntryRow", static () => Adw.EntryRow("Title", Signal(""))),
        new("Adw.DropDown", ControlKind.Single, static () => Adw.DropDown(Titles(), Chosen())),
        new("Adw.DropDown label", ControlKind.Single, static () => Adw.DropDown(Titles(), Chosen(), label: "Header")),
        new("Adw.Scale", ControlKind.Single, static () => Adw.Scale(Signal(3.0))),
        new("Adw.Scale label", ControlKind.Single, static () => Adw.Scale(Signal(3.0), marks: 3, label: "Header")),
        new("Adw.CheckButton", ControlKind.Single, static () => Adw.CheckButton("Title", Signal(false))) { Titled = static t => Adw.CheckButton(t, Signal(false)) },
        new("Adw.Switch", ControlKind.Single, static () => Adw.Switch(Signal(false))),
        new("Adw.SwitchRow", ControlKind.Single, static () => Adw.SwitchRow("Title", Signal(false))) { Titled = static t => Adw.SwitchRow(t, Signal(false), t) },
        new("Adw.ToggleButton", ControlKind.Single, static () => Adw.ToggleButton("Title", Signal(false))),
        new("Adw.RadioButtons", ControlKind.Group, static () => Adw.RadioButtons(Signal(1), s_sizes)) { Titled = static t => Adw.RadioButtons(Signal(1), [(1, t), (2, "Large")]) },
        new("Adw.RadioButtons across", ControlKind.Group, static () => Adw.RadioButtons(Signal(1), s_sizes, orientation: Orientation.Horizontal))
        {
            Titled = static t => Adw.RadioButtons(Signal(1), [(1, t), (2, "Large")], orientation: Orientation.Horizontal),
        },
        new("Adw.ToggleGroup", ControlKind.Group, static () => Adw.ToggleGroup(Signal(1), s_sizes)),

        Field("Ios.TextField", static () => Ios.TextField(Signal(""))),
        Field("Ios.TextField borderless", static () => Ios.TextField(Signal(""), "Ada", border: false)),
        Field("Ios.SecureField", static () => Ios.SecureField(Signal(""))),
        Field("Ios.TextArea", static () => Ios.TextArea(Signal(""))),
        Field("Ios.SearchField", static () => Ios.SearchField(Signal(""))),
        Field("Ios.AlertField", static () => Ios.AlertField(Signal(""), "Ada")),
        new("Ios.PopUpButton", ControlKind.Single, static () => Ios.PopUpButton(Titles(), Chosen())),
        new("Ios.PopUpButton label", ControlKind.Single, static () => Ios.PopUpButton(Titles(), Chosen(), label: "Header")),
        new("Ios.Wheel", ControlKind.Single, static () => Ios.Wheel(Signal(0), static () => 2, static i => i == 0 ? "Small" : "Large", "Size")),
        new("Ios.Switch", ControlKind.Single, static () => Ios.Switch(Signal(false))),
        new("Ios.Switch title", ControlKind.Single, static () => Ios.Switch(Signal(false), "Title")) { Titled = static t => Ios.Switch(Signal(false), t) },
        new("Ios.Slider", ControlKind.Single, static () => Ios.Slider(Signal(3.0))),
        new("Ios.Stepper", ControlKind.Group, static () => Ios.Stepper(Signal(3.0))),
        new("Ios.Segmented", ControlKind.Group, static () => Ios.Segmented(Signal(1), s_sizes)),
        new("Ios.Picker", ControlKind.Group, static () => Ios.Picker(Signal(1), s_sizes, "Size")),
        new("Ios.DatePicker", ControlKind.Group, static () => Ios.DatePicker(Signal(new DateTime(2027, 1, 2)))),
        new("Ios.DatePicker wheels", ControlKind.Group, static () => Ios.DatePicker(Signal(new DateTime(2027, 1, 2)), style: IosDatePickerStyle.Wheels)),
    ];

    /// <summary>The methods that take a signal or a selection for something else than a value of a form's.</summary>
    public static readonly string[] NotControls =
    [
        "Win.SelectorBar", "Win.Expander", "Win.ListView", "Win.Table", "Win.ToggleMenuFlyoutItem", "Win.Flyout", "Win.ContentDialog", "Win.InfoBar",
        "Win.NavigationPane", "Win.Splitter",
        "Mac.TabView", "Mac.Disclosure", "Mac.List", "Mac.Table", "Mac.MenuCheckboxItem", "Mac.Popover", "Mac.Alert", "Mac.SplitView", "Mac.Sheet", "Mac.SourceList",
        "Adw.ViewSwitcher", "Adw.ListView", "Adw.ColumnView", "Adw.MenuCheckItem", "Adw.Popover", "Adw.AlertDialog", "Adw.Banner", "Adw.ExpanderRow", "Adw.Sidebar",
        "Ios.MenuCheckboxItem", "Ios.Popover", "Ios.Alert", "Ios.ActionSheet", "Ios.PageControl", "Ios.Sheet", "Ios.FullScreenCover",
    ];

    /// <summary>The control with a name from <see cref="All"/>.</summary>
    public static SkinControl Named(string name) => All.Single(c => c.Name == name);

    /// <summary>The names of the controls that <paramref name="which"/> picks, for a theory.</summary>
    public static TheoryData<string> Names(Func<SkinControl, bool>? which = null) => [.. All.Where(which ?? (static _ => true)).Select(static c => c.Name)];
}
