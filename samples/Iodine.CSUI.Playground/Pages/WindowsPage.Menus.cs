using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI.Components;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    static readonly string[] Sizes = ["Small", "Medium", "Large", "Extra large"];

    static readonly string[] Cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Reykjavík", "Seoul", "Zürich"];

    static readonly (string Key, string Title)[] EditItems =
    [
        ("cut", "Cut"), ("copy", "Copy"), ("paste", "Paste without formatting"), ("bold", "Bold"), ("italic", "Italic"),
        ("small", "Small"), ("normal", "Normal"), ("large", "Large"), ("share", "Share"), ("undo", "Undo typing"),
    ];

    static readonly (string Key, string Title)[] ShareItems = [("mail", "Mail"), ("chat", "Chat"), ("nearby", "Nearby sharing")];

    static readonly (string Key, string Title)[] BoardItems = [("new", "New card"), ("edit", "Edit"), ("all", "Select all"), ("delete", "Delete")];

    static ListCollection<(string Key, string Title), string> Keyed((string Key, string Title)[] items, Func<string, bool>? disabled = null) =>
        new(() => items, static i => i.Key, static i => i.Title, disabled is null ? null : i => disabled(i.Key));

    static ListCollection<string, string> Titled(string[] titles) => new(() => titles, static t => t, static t => t);

    static Node MenusSection()
    {
        var size = new SelectionModel<string>();
        var start = new ChangeDetails(ChangeReason.None);
        size.Set(["Medium"], ref start);
        var bold = Signal(true);
        var italic = Signal(false);
        var textSize = Signal("normal");
        var city = Signal("");
        var found = Signal("");
        var pinned = Signal(false);
        var said = Signal("Nothing chosen yet");
        Node Share()
        {
            var parent = Menu<string>.Current!;
            return Menu<string>.Root(Keyed(ShareItems), () =>
            {
                var share = Menu<string>.Current!;
                return Win.MenuFlyoutSubItem(parent, "share", share, () =>
                    [Win.MenuFlyoutItem(share, "mail"), Win.MenuFlyoutItem(share, "chat"), Win.MenuFlyoutItem(share, "nearby")]);
            }, parent: parent, onAction: (k, _) => said.Value = "Share › " + k);
        }

        Node Edit() => Menu<string>.Root(Keyed(EditItems, static k => k == "undo"), () =>
        {
            var edit = Menu<string>.Current!;
            return Win.DropDownButton("Edit", edit, () =>
            [
                Win.MenuFlyoutItem(edit, "cut", "secondary-x"),
                Win.MenuFlyoutItem(edit, "copy", "secondary-c"),
                Win.MenuFlyoutItem(edit, "paste", "secondary-shift-v"),
                Win.MenuFlyoutSeparator(edit),
                Win.ToggleMenuFlyoutItem(edit, "bold", bold, "secondary-b"),
                Win.ToggleMenuFlyoutItem(edit, "italic", italic, "secondary-i"),
                Win.MenuFlyoutSeparator(edit),
                Menu<string>.RadioGroup(textSize, () =>
                {
                    var sizing = MenuRadioGroup<string, string>.Current!;
                    return sizing.Root(Div().FlexCol().Label("Text size").Children(
                        Win.RadioMenuFlyoutItem(edit, sizing, "small", "small"),
                        Win.RadioMenuFlyoutItem(edit, sizing, "normal", "normal"),
                        Win.RadioMenuFlyoutItem(edit, sizing, "large", "large")));
                }),
                Win.MenuFlyoutSeparator(edit),
                Share(),
                Win.MenuFlyoutItem(edit, "undo", "secondary-z"),
            ]);
        }, onAction: (k, _) => said.Value = "Edit › " + k);

        Node Board() => ContextMenu<string>.Root(Keyed(BoardItems), static () =>
        {
            var board = ContextMenu<string>.Current!;
            return Win.ContextMenu(Div().H(90).Rounded(8).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
                .Label("Board").Focusable().Child(Text("Right-click the board").TextColor(static t => t.TextMuted)), board, () =>
                [
                    Win.MenuFlyoutItem(board, "new", "secondary-n", s_add),
                    Win.MenuFlyoutItem(board, "edit", "f2", s_edit),
                    Win.MenuFlyoutSeparator(board),
                    Win.MenuFlyoutItem(board, "all", "secondary-a"),
                    Win.MenuFlyoutItem(board, "delete", "delete", s_delete),
                ]);
        }, onAction: (k, _) => said.Value = "Board › " + k);

        Node Note() => Win.ContextMenu(Div().H(60).Rounded(8).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
            .Label("Note").Focusable().Child(Text(() => pinned.Value ? "Right-click the pinned note" : "Right-click the note").TextColor(static t => t.TextMuted)),
            () => NoteMenu.Of(pinned, said));

        return Kit.Section("Combo boxes and menus",
            "A combo box opens its list over itself, the chosen item over the box's text. The Edit menu has shortcuts, two " +
            "items with check marks, a group of which one is chosen, a submenu and a disabled item. Right-click the board for " +
            "its context menu, whose items have icons. The note's menu is a NativeMenu, as the menu bar takes: its keys come " +
            "from the keymap.",
            Both(() =>
            {
                var sizes = Titled(Sizes);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Win.ComboBox(sizes, size, header: "Size"),
                        Win.ComboBox(sizes, size, header: "Disabled", disabled: static () => true),
                        Win.EditableComboBox(Titled(Cities), city, "City", "City").W(170)),
                    Row(Edit(), Win.AutoSuggestBox(Titled(Cities), found, "Find a city")),
                    Board(),
                    Note(),
                    Text(() => $"{said.Value} · bold {(bold.Value ? "on" : "off")} · italic {(italic.Value ? "on" : "off")} · size {textSize.Value} · city “{city.Value}”")
                        .TextColor(static t => t.TextMuted));
            }));
    }
}
