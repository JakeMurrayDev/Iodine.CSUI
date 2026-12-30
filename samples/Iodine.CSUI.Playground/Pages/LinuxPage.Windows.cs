using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class LinuxPage
{
    sealed record Place(string Id, string Title, SvgDocument Icon, int Count = 0);

    static readonly Place[] Places =
        [new("home", "Home", s_home), new("inbox", "Inbox", s_mail, 4), new("drafts", "Drafts", s_edit), new("files", "Files", s_open)];

    static readonly (string Key, string Title)[] FileItems = [("open", "Open…"), ("close", "Close")];

    static readonly (string Key, string Title)[] ViewItems = [("in", "Zoom in"), ("out", "Zoom out")];

    static Node WindowsSection()
    {
        var said = Signal("Nothing pressed yet");
        var selection = new SelectionModel<string>(SelectionMode.Single);
        var start = new ChangeDetails(ChangeReason.None);
        selection.Set(["inbox"], ref start);
        var places = new ListCollection<Place, string>(static () => Places, static p => p.Id, static p => p.Title);
        return Kit.Section("Split views, header bars, menu bars and toolbars",
            "A sidebar beside a page, each with its header bar. The button with three lines is the main menu GNOME's apps " +
            "have; the bar under it is a menu bar, for an app that needs one.",
            Both(() =>
            {
                var bar = new Menubar();
                var main = new Menu<string>(Keyed(ViewItems)) { OnAction = (k, _) => said.Value = "Main menu › " + k };
                var file = new Menu<string>(Keyed(FileItems)) { Bar = bar, OnAction = (k, _) => said.Value = "File › " + k };
                var view = new Menu<string>(Keyed(ViewItems)) { Bar = bar, OnAction = (k, _) => said.Value = "View › " + k };
                var toolbar = new Toolbar();
                return Div().W(560).H(340).Rounded(12).OverflowHidden().Border(1).BorderColor(static t => t.Border).FlexCol().Child(
                    Adw.NavigationSplitView(
                        Div().Flex1().MinH(0).FlexCol().Children(
                            Adw.HeaderBar(null, static () => "Mail"),
                            Adw.Sidebar(places, selection, static p => p.Icon,
                                static p => p.Count == 0 ? Div() : Text(p.Count.ToString()).TextColor(static t => t.TextMuted), "Places")),
                        Div().Flex1().MinH(0).FlexCol().Children(
                            Adw.HeaderBar(null, () => selection.TryGetFirst(out string? id) ? places.TextAt(places.IndexOf(id)) ?? "" : "",
                                end: () => Adw.MenuButton(Svg(s_menu).Size(16), "Main menu", main, () => [Adw.MenuItem(main, "in", "secondary-="), Adw.MenuItem(main, "out", "secondary--")])),
                            Adw.MenuBar(bar,
                                Adw.MenuBarItem(file, "File", () => [Adw.MenuItem(file, "open", "secondary-o"), Adw.MenuItem(file, "close", "secondary-w")]),
                                Adw.MenuBarItem(view, "View", () => [Adw.MenuItem(view, "in", "secondary-="), Adw.MenuItem(view, "out", "secondary--")])),
                            Div().Flex1().MinH(0).P(16).FlexCol().Gap(8).Children(
                                Adw.Label("Split view", AdwTextStyle.Title2),
                                Text(t => t.Append(said.Value)).TextColor(static t => t.TextMuted)),
                            Adw.Toolbar(toolbar,
                                Adw.ToolbarButton(toolbar, s_add, "New", () => said.Value = "New", showsName: true),
                                Adw.ToolbarSeparator(toolbar),
                                Adw.ToolbarButton(toolbar, s_edit, "Edit", () => said.Value = "Edit"),
                                Adw.ToolbarButton(toolbar, s_delete, "Delete", () => said.Value = "Delete", disabled: static () => true)))));
            }));
    }
}
