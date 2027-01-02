using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.Headless.CSUI.Components;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class LinuxPage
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
                return Adw.MenuSubmenu(parent, "share", share, () =>
                    [Adw.MenuItem(share, "mail"), Adw.MenuItem(share, "chat"), Adw.MenuItem(share, "nearby")]);
            }, parent: parent, onAction: (k, _) => said.Value = "Share › " + k);
        }

        Node Edit() => Menu<string>.Root(Keyed(EditItems, static k => k == "undo"), () =>
        {
            var edit = Menu<string>.Current!;
            return Adw.MenuButton("Edit", edit, () =>
            [
                Adw.MenuItem(edit, "cut", "secondary-x"),
                Adw.MenuItem(edit, "copy", "secondary-c"),
                Adw.MenuItem(edit, "paste", "secondary-shift-v"),
                Adw.MenuSeparator(edit),
                Adw.MenuCheckItem(edit, "bold", bold, "secondary-b"),
                Adw.MenuCheckItem(edit, "italic", italic, "secondary-i"),
                Adw.MenuSeparator(edit),
                Menu<string>.RadioGroup(textSize, () =>
                {
                    var sizing = MenuRadioGroup<string, string>.Current!;
                    return sizing.Root(Div().FlexCol().Label("Text size").Children(
                        Adw.MenuRadioItem(edit, sizing, "small", "small"),
                        Adw.MenuRadioItem(edit, sizing, "normal", "normal"),
                        Adw.MenuRadioItem(edit, sizing, "large", "large")));
                }),
                Adw.MenuSeparator(edit),
                Share(),
                Adw.MenuItem(edit, "undo", "secondary-z"),
            ]);
        }, onAction: (k, _) => said.Value = "Edit › " + k);

        Node Board() => ContextMenu<string>.Root(Keyed(BoardItems), static () =>
        {
            var board = ContextMenu<string>.Current!;
            return Adw.ContextMenu(Div().H(90).Rounded(12).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
                .Label("Board").Focusable().Child(Text("Right-click the board").TextColor(static t => t.TextMuted)), board, () =>
                [
                    Adw.MenuItem(board, "new", "secondary-n", s_add),
                    Adw.MenuItem(board, "edit", "f2", s_edit),
                    Adw.MenuSeparator(board),
                    Adw.MenuItem(board, "all", "secondary-a"),
                    Adw.MenuItem(board, "delete", "delete", s_delete),
                ]);
        }, onAction: (k, _) => said.Value = "Board › " + k);

        Node Note() => Adw.ContextMenu(Div().H(60).Rounded(12).Border(1).BorderColor(static t => t.Border).FlexRow().ItemsCenter().JustifyCenter()
            .Label("Note").Focusable().Child(Text(() => pinned.Value ? "Right-click the pinned note" : "Right-click the note").TextColor(static t => t.TextMuted)),
            () => NoteMenu.Of(pinned, said));

        return Kit.Section("Drop-downs and menus",
            "A drop-down opens its list under itself, with a check mark beside the chosen item. The Edit menu has shortcuts, " +
            "two items with check marks, a group of which one is chosen, a submenu and a disabled item. Right-click the board " +
            "for its context menu, whose items have icons. The note's menu is a NativeMenu, as the system's menus take: its " +
            "keys come from the keymap.",
            Both(() =>
            {
                var sizes = Titled(Sizes);
                return Div().FlexCol().Gap(18).Children(
                    Row(
                        Adw.DropDown(sizes, size, label: "Size"),
                        Adw.DropDown(sizes, size, label: "Disabled", disabled: static () => true),
                        Edit()),
                    Row(
                        Adw.SuggestionEntry(Titled(Cities), city, "City", arrow: true).W(200),
                        Adw.SuggestionEntry(Titled(Cities), found, "Find a city").W(200)),
                    Board(),
                    Note(),
                    Text(() => $"{said.Value} · bold {(bold.Value ? "on" : "off")} · italic {(italic.Value ? "on" : "off")} · size {textSize.Value} · city “{city.Value}”")
                        .TextColor(static t => t.TextMuted));
            }));
    }
}
