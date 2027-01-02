using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
{
    sealed record Place(string Id, string Title, SvgDocument Icon, Place[]? Inside = null);

    static readonly Place[] Places =
    [
        new("home", "Home", s_home),
        new("mail", "Mail", s_mail, [new("inbox", "Inbox", s_folder), new("sent", "Sent", s_folder), new("archive", "Archive", s_folder)]),
        new("drafts", "Drafts", s_edit),
    ];

    static readonly (string Key, string Title)[] FileItems = [("open", "Open…"), ("close", "Close")];

    static readonly (string Key, string Title)[] ViewItems = [("in", "Zoom in"), ("out", "Zoom out")];

    static Node WindowsSection()
    {
        var open = Signal(true);
        var said = Signal("Nothing pressed yet");
        var side = Signal(140f);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var start = new ChangeDetails(ChangeReason.None);
        selection.Set(["inbox"], ref start);
        var places = new TreeCollection<Place, string>(static () => Places, static p => p.Inside, static p => p.Id, static p => p.Title);
        places.Expanded.Add("mail");
        return Kit.Section("Navigation, menu bars, command bars and splitters",
            "The button over the pane folds it down to its icons. A place with others inside has a chevron that shows and " +
            "hides them. The menu bar opens its menus as the pointer moves along it once one is open. Under them, drag the strip " +
            "between the two panes, or give it focus and press the arrows, Home and End; a double click takes it back.",
            Both(() =>
            {
                var tree = new Tree<Place, string>(places, selection);
                var bar = new Menubar();
                var file = new Menu<string>(Keyed(FileItems)) { Bar = bar, OnAction = (k, _) => said.Value = "File › " + k };
                var view = new Menu<string>(Keyed(ViewItems)) { Bar = bar, OnAction = (k, _) => said.Value = "View › " + k };
                var toolbar = new Toolbar();
                return Div().W(460).H(440).FlexCol().Children(
                    Win.MenuBar(bar,
                        Win.MenuBarItem(file, "File", () => [Win.MenuFlyoutItem(file, "open", "secondary-o"), Win.MenuFlyoutItem(file, "close", "secondary-w")]),
                        Win.MenuBarItem(view, "View", () => [Win.MenuFlyoutItem(view, "in", "secondary-="), Win.MenuFlyoutItem(view, "out", "secondary--")])),
                    Div().Flex1().MinH(0).Child(Win.NavigationView(
                        Win.NavigationPane(tree, static p => p.Icon, open, width: 200),
                        Div().FlexCol().Children(
                            Win.CommandBar(toolbar,
                                Win.AppBarButton(toolbar, s_add, "New", () => said.Value = "New", showsName: true),
                                Win.AppBarSeparator(toolbar),
                                Win.AppBarButton(toolbar, s_edit, "Edit", () => said.Value = "Edit"),
                                Win.AppBarButton(toolbar, s_delete, "Delete", () => said.Value = "Delete", disabled: static () => true)),
                            Div().P(16).FlexCol().Gap(8).Children(
                                Win.TextBlock(() => selection.TryGetFirst(out string? id) ? places.TextAt(places.IndexOf(id)) ?? "" : "", WinTextStyle.Title),
                                Text(t => t.Append(said.Value)).TextColor(static t => t.TextMuted))))),
                    Div().H(100).BorderT(1).BorderColor(static t => t.Border).Child(Win.Splitter(
                        Div().P(12).Child(Text("Folders")),
                        Div().P(12).Child(Text(t => t.Append("The pane beside it is ").Append(side.Value, "F0").Append(" wide"))),
                        side, 90, 260, "Folders' width", leastOther: 120)));
            }));
    }
}
