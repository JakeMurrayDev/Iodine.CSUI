using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI.Components;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class MacPage
{
    static readonly string[] Sizes = ["Small", "Medium", "Large", "Extra large"];

    static readonly string[] Cities = ["Amsterdam", "Berlin", "Lisbon", "London", "Osaka", "Paris", "Reykjavík", "Seoul", "Zürich"];

    static readonly (string Key, string Title)[] EditItems =
    [
        ("cut", "Cut"), ("copy", "Copy"), ("paste", "Paste and Match Style"), ("bold", "Bold"), ("italic", "Italic"),
        ("small", "Small"), ("normal", "Normal"), ("large", "Large"), ("share", "Share"), ("undo", "Undo Typing"),
    ];

    static readonly (string Key, string Title)[] ShareItems = [("mail", "Mail"), ("messages", "Messages"), ("airdrop", "AirDrop")];

    static readonly (string Key, string Title)[] BoardItems = [("new", "New Card"), ("paste", "Paste"), ("all", "Select All"), ("delete", "Delete")];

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
        var pinned = Signal(false);
        var said = Signal("Nothing chosen yet");
        Node Share()
        {
            var parent = Menu<string>.Current!;
            return Menu<string>.Root(Keyed(ShareItems), () =>
            {
                var share = Menu<string>.Current!;
                return Mac.Submenu(parent, "share", share, () =>
                    [Mac.MenuItem(share, "mail"), Mac.MenuItem(share, "messages"), Mac.MenuItem(share, "airdrop")]);
            }, parent: parent, onAction: (k, _) => said.Value = "Share › " + k);
        }

        Node Edit() => Menu<string>.Root(Keyed(EditItems, static k => k == "undo"), () =>
        {
            var edit = Menu<string>.Current!;
            return Mac.PullDownButton("Edit", edit, () =>
            [
                Mac.MenuItem(edit, "cut", "secondary-x"),
                Mac.MenuItem(edit, "copy", "secondary-c"),
                Mac.MenuItem(edit, "paste", "secondary-alt-shift-v"),
                Mac.MenuSeparator(edit),
                Mac.MenuCheckboxItem(edit, "bold", bold, "secondary-b"),
                Mac.MenuCheckboxItem(edit, "italic", italic, "secondary-i"),
                Mac.MenuSeparator(edit),
                Menu<string>.RadioGroup(textSize, () =>
                {
                    var sizing = MenuRadioGroup<string, string>.Current!;
                    return Mac.MenuSection(edit, "Text Size",
                        Mac.MenuRadioItem(edit, sizing, "small", "small"),
                        Mac.MenuRadioItem(edit, sizing, "normal", "normal"),
                        Mac.MenuRadioItem(edit, sizing, "large", "large"));
                }),
                Mac.MenuSeparator(edit),
                Share(),
                Mac.MenuItem(edit, "undo", "secondary-z"),
            ]);
        }, onAction: (k, _) => said.Value = "Edit › " + k);

        Node Board() => ContextMenu<string>.Root(Keyed(BoardItems), static () =>
        {
            var board = ContextMenu<string>.Current!;
            return Mac.ContextMenu(Div().H(90).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
                .Label("Board").Focusable().Child(Text("Right-click the board").TextColor(static t => t.TextMuted)), board, () =>
                [
                    Mac.MenuItem(board, "new", "secondary-n"),
                    Mac.MenuItem(board, "paste", "secondary-v"),
                    Mac.MenuSeparator(board),
                    Mac.MenuItem(board, "all", "secondary-a"),
                    Mac.MenuItem(board, "delete", "backspace"),
                ]);
        }, onAction: (k, _) => said.Value = "Board › " + k);

        Node Note() => Mac.ContextMenu(Div().H(60).Rounded(10).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
            .Label("Note").Focusable().Child(Text(() => pinned.Value ? "Right-click the pinned note" : "Right-click the note").TextColor(static t => t.TextMuted)),
            () => NoteMenu.Of(pinned, said));

        return Kit.Section("Pop-up buttons, menus and combo boxes",
            "A pop-up button opens its menu over itself, the chosen title over the button's; press, move to an item and " +
            "let go to choose in one gesture. The pull-down's menu has shortcuts, a check box, a group of which one is " +
            "chosen, a section, a submenu and a disabled item. Right-click the board for its context menu. " +
            "The note's menu is a NativeMenu, as the menu bar takes: its keys come from the keymap.",
            Both(() =>
            {
                var sizes = Titled(Sizes);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Mac.PopUpButton(sizes, size),
                        Mac.PopUpButton(sizes, size, MacControlSize.Small),
                        Mac.PopUpButton(sizes, size, MacControlSize.Mini),
                        Mac.PopUpButton(sizes, size, bordered: false)),
                    Row(
                        Mac.PopUpButton(sizes, size, MacControlSize.Large),
                        Mac.PopUpButton(sizes, size, disabled: static () => true),
                        Edit(),
                        Mac.ComboBox(Titled(Cities), city, "City")),
                    Board(),
                    Note(),
                    Text(() => $"{said.Value} · bold {(bold.Value ? "on" : "off")} · italic {(italic.Value ? "on" : "off")} · size {textSize.Value} · city “{city.Value}”")
                        .TextColor(static t => t.TextMuted));
            }));
    }
}
