using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    static readonly SvgDocument s_copy = Stroke("M7 6 V3.5 A1 1 0 0 1 8 2.5 H15 A1 1 0 0 1 16 3.5 V13 A1 1 0 0 1 15 14 H13 M4.5 6 H11.5 A1 1 0 0 1 12.5 7 V16.5 A1 1 0 0 1 11.5 17.5 H4.5 A1 1 0 0 1 3.5 16.5 V7 A1 1 0 0 1 4.5 6 Z");
    static readonly SvgDocument s_folder = Stroke("M2.5 15 V5 A1 1 0 0 1 3.5 4 H7.5 L9.2 5.8 H16.5 A1 1 0 0 1 17.5 6.8 V15 A1 1 0 0 1 16.5 16 H3.5 A1 1 0 0 1 2.5 15 Z M2.5 8.5 H17.5");
    static readonly SvgDocument s_sort = Stroke("M6.5 16.5 V3.5 M3 7 L6.5 3.5 L10 7 M13.5 3.5 V16.5 M10 13 L13.5 16.5 L17 13");
    static readonly SvgDocument s_trash = Stroke("M3.5 5 H16.5 M7.5 5 V3.5 A1 1 0 0 1 8.5 2.5 H11.5 A1 1 0 0 1 12.5 3.5 V5 M5 5 L5.8 16.5 A1 1 0 0 0 6.8 17.5 H13.2 A1 1 0 0 0 14.2 16.5 L15 5 M8.2 8 V14.5 M11.8 8 V14.5");

    /// <summary>
    /// What <c>eng/ios/uikit/Popups.m</c> opens. Each covers the whole screen under the name of UIKit's page, so none is on
    /// <see cref="Pages"/>, which show several at once.
    /// </summary>
    static readonly (string Name, Func<Node> Build)[] s_opened =
    [
        ("menu", static () => OpenedMenu(["Copy", "Duplicate", "Move", "Sort By", "Delete"], static menu =>
        [
            Ios.MenuItem(menu, "Copy", s_copy), Ios.MenuItem(menu, "Duplicate", s_copy), Ios.MenuItem(menu, "Move", s_folder),
            Ios.Submenu(menu, "Sort By", new HL.Menu<string>(Titled(["Name", "Date"])) { Parent = menu }, static () => [], s_sort),
            Ios.MenuSeparator(menu), Ios.MenuItem(menu, "Delete", s_trash, IosButtonRole.Destructive),
        ])),
        ("menu-plain", static () => OpenedMenu(["Copy", "Duplicate", "Move"], static menu => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Duplicate"), Ios.MenuItem(menu, "Move")], offered: true)),
        ("menu-checks", static () => OpenedMenu(["Name", "Date Modified", "Size", "Show Hidden Files"], static menu =>
        {
            var order = menu.RadioGroup(Signal("Name"));
            return
            [
                order.Root(Ios.MenuSection(menu, "Sort By", [.. new[] { "Name", "Date Modified", "Size" }.Select(k => Ios.MenuRadioItem(menu, order, k, k))])),
                Ios.MenuSeparator(menu), Ios.MenuCheckboxItem(menu, "Show Hidden Files", Signal(true), subtitle: "In this folder only"),
            ];
        })),
        ("menu-choices", static () => Whole(Ios.PopUpButton(Titled(["Daily", "Weekly", "Monthly"]), Weekly(), IosButtonStyle.Gray))),
        ("alert", static () => Asked("Allow Notifications?", "You can change this later in Settings.", [new("Cancel", IosButtonRole.Cancel), new("Allow", IosButtonRole.Primary)])),
        ("alert-one", static () => Asked("No Connection", "Check your network and try again.", [new("OK")])),
        ("alert-three", static () => Asked("Delete “Holiday”?", "The album is deleted from all your devices. This can’t be undone.",
            [new("Delete Album", IosButtonRole.Destructive), new("Delete Album and Photos", IosButtonRole.Destructive), new("Cancel", IosButtonRole.Cancel)])),
        ("alert-title", static () => Asked("Discard Changes?", null, [new("Cancel", IosButtonRole.Cancel), new("Delete", IosButtonRole.Destructive)])),
        ("alert-field", static () => Whole(Ios.Alert(Signal(true), "New Folder", static () => "Enter a name for this folder.",
            [new("Cancel", IosButtonRole.Cancel), new("Save", IosButtonRole.Primary)], static () => Ios.AlertField(Signal(""), "Name")))),
        ("sheet-source", static () => Whole(Ios.ActionSheet(Ios.Button("Options", IosButtonStyle.Gray), null, null,
            [new("Delete Photo", IosButtonRole.Destructive), new("Hide Photo"), new("Cancel", IosButtonRole.Cancel)]))),
        ("date-open", static () => Whole(Div().Ps(4).Child(Picks(IosDatePickerMode.Date, IosDatePickerStyle.Compact)))),
        ("sheet", static () => Whole(Ios.ActionSheet(Signal(true), "Delete this photo?", "It is deleted from all your devices.",
            [new("Delete Photo", IosButtonRole.Destructive), new("Hide Photo"), new("Cancel", IosButtonRole.Cancel)]))),
        ("popover", static () => Whole(Ios.Popover(Ios.Button("Options", IosButtonStyle.Gray), static () => Div().W(240).H(160), open: Signal(true)))),
    ];

    /// <summary>Where the button is that opens the ones that a press opens.</summary>
    public static readonly Point Opener = new(60, 87);

    public static bool OpensByPress(string name) => name is "menu-choices" or "sheet-source" or "date-open";

    static SelectionModel<string> Weekly()
    {
        var model = new SelectionModel<string>();
        var start = new ChangeDetails(ChangeReason.None);
        model.Set(["Weekly"], ref start);
        return model;
    }

    static ListCollection<string, string> Titled(string[] titles, bool offered = false) => new(() => titles, static t => t, static t => t, offered ? null : static t => t == "Move");

    static Node Whole(Node node) => Div().W(402).H(874).Child(node.Absolute().Left(20).Top(70));

    static Node Asked(string title, string? message, ReadOnlySpan<IosAlertButton> buttons) => Whole(Ios.Alert(Signal(true), title, message, buttons));

    static Node OpenedMenu(string[] titles, Func<HL.Menu<string>, Node[]> items, bool offered = false)
    {
        var menu = new HL.Menu<string>(Titled(titles, offered), Signal(true));
        return Whole(Ios.PullDownButton("Options", menu, () => items(menu), IosButtonStyle.Gray));
    }
}
