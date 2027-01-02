using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.WindowsSkin;

enum Span { Day, Week, Month }

sealed record Song(int Id, string Title, string Artist, int Seconds);

sealed record NewFile;

sealed record Place(string Id, string Title, SvgDocument? Icon = null, Place[]? Inside = null);

static class WindowsSkin_
{
    static void Save() { }

    static void Close() { }

    static void Play(int id) { }

    static void App(IRenderHost host, Signal<string> name, Signal<bool> remember, Signal<Span> span)
    {
        #region win-app
        Win.UseThemes();                        // Windows 11's light and dark, and the person's accent
        SignalWindow.Mount(host, () => Win.Root(Div().FlexCol().Gap(12).P(24).Children(
            Win.TextBox(name, header: "Name"),
            Win.CheckBox("Remember me", remember),
            Win.SelectorBar(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
            Div().FlexRow().Gap(8).Children(
                Win.Button("Save", WinButtonStyle.Accent).OnClick(_ => Save()),
                Win.Button("Cancel").OnClick(_ => Close())))));
        #endregion
    }

    static Node Songs(Signal<Song[]> songs)
    {
        #region win-table
        var rows = new ListCollection<Song, int>(() => songs.Value, s => s.Id, s => s.Title);
        var sort = Signal<SortDescriptor?>(null);              // the app sorts its rows by it
        return Win.Table(rows, [
            new WinColumn<Song>("Title", s => Text(s.Title), 180, "title"),
            new WinColumn<Song>("Artist", s => Text(s.Artist), 140, "artist"),
            new WinColumn<Song>("Time", s => Text(s.Seconds), 60),
        ], sort: sort, label: "Songs", onAction: Play);
        #endregion
    }

    static Node EditedSongs(Signal<Song[]> songs)
    {
        #region win-table-edit
        var rows = new ListCollection<Song, int>(() => songs.Value, s => s.Id, s => s.Title);
        var table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple)) { OnAction = Play };
        return Win.Table(table, rows, [
            new WinColumn<Song>("Title", s => Text(s.Title), 180) { Id = "title", Editor = EditTitle },
            new WinColumn<Song>("Artist", s => Text(s.Artist), 140) { ShowsFrom = 420 },   // hides in a narrower table
            new WinColumn<Song>("Time", s => Text(s.Seconds), 60) { Align = Alignment.End },
        ], new WinTableOptions<Song> { Label = "Songs", SelectionBoxes = true, Empty = () => Text("No songs") });

        TableCellEditor EditTitle(Song song)
        {
            var title = Signal(song.Title);
            return new TableCellEditor(Win.TextBox(title), () =>
            {
                if (title.Value.Length == 0)
                {
                    return "A song needs a title";                     // shown at the cell, and the editor stays
                }

                songs.Value = [.. songs.Value.Select(s => s.Id == song.Id ? s with { Title = title.Value } : s)];
                return null;
            });
        }
        #endregion
    }

    static Node Menus(Signal<bool> bold, Signal<string> city)
    {
        #region win-menus
        string[] sizes = ["Small", "Medium", "Large"];
        var size = new SelectionModel<string>();
        string[] cities = ["Berlin", "Lisbon", "Osaka"];
        string[] edit = ["Cut", "Copy", "Bold", "Share"];
        var menu = new Menu<string>(new ListCollection<string, string>(() => edit, e => e, e => e));
        var sharing = new ListCollection<string, string>(() => ["Mail", "Chat"], m => m, m => m);
        var share = new Menu<string>(sharing) { Parent = menu };
        return Div().FlexRow().Gap(8).Children(
            Win.ComboBox(new ListCollection<string, string>(() => sizes, t => t, t => t), size),
            Win.DropDownButton("Edit", menu, () => [
                Win.MenuFlyoutItem(menu, "Cut", "secondary-x"),     // Ctrl+X on Windows
                Win.MenuFlyoutItem(menu, "Copy", "secondary-c"),
                Win.MenuFlyoutSeparator(menu),
                Win.ToggleMenuFlyoutItem(menu, "Bold", bold, "secondary-b"),
                Win.MenuFlyoutSubItem(menu, "Share", share, () => [
                    Win.MenuFlyoutItem(share, "Mail"), Win.MenuFlyoutItem(share, "Chat")]),
            ]),
            Win.EditableComboBox(
                new ListCollection<string, string>(() => cities, c => c, c => c), city, "City"));
        #endregion
    }

    static Node Dates(Signal<DateOnly?> arrival, Signal<DayRange?> stay)
    {
        #region win-dates
        var today = DateOnly.FromDateTime(DateTime.Today);
        return Div().FlexRow().Gap(8).Children(
            Win.CalendarDatePicker(new Calendar(arrival) { Min = () => today }, header: "Arrival"),
            Win.CalendarDatePicker(new Calendar(stay), "Any dates", "Stay", beside: popover =>
                popover.Close(Win.Button("Any dates", WinButtonStyle.Subtle))
                    .OnClick(_ => stay.Value = null)),
            Win.CalendarView(new Calendar(arrival), weekNumbers: true));
        #endregion
    }

    static void Accent()
    {
        #region win-accent
        Win.UseThemes();                         // follows the accent picked in Settings
        Win.UseThemes(Rgba.Hex(0x107C10));       // or one of yours, in shades that text reads on
        var green = Win.ShadesOf(Rgba.Hex(0x107C10));
        var sidebar = ProvideTheme(() => Win.ThemeFor(green, dark: true), () => Div());
        #endregion
    }

    static Node About(Action<string> delete)
    {
        #region win-alert-about
        var deleting = Signal<string?>(null);                       // the file to ask about
        return Div().Children(
            Win.Button("Delete…").OnClick(_ => deleting.Value = "Report.pdf"),
            Win.ContentDialog(deleting, file => $"Delete “{file}”?", _ => "You can’t undo this.",
            [
                new WinDialogButton<string>("Delete", delete, IsDefault: true),
                new WinDialogButton<string>("Cancel"),
            ]));
        #endregion
    }

    static Node Popups(Signal<bool> replacing, Signal<bool> saved)
    {
        #region win-popups
        return Div().FlexCol().Gap(8).Children(
            Win.ToolTip(Win.Button("Info"), "Shows the file's details"),
            Win.ToolTip(Win.Button("New"), "New file", new NewFile()),          // "New file (Ctrl+N)", from the keymap
            Win.Flyout(Win.Button("Rename…"), () => Win.TextBox(Signal("Untitled")), Side.Bottom, align: Alignment.Start),
            Win.InfoBar(saved, "Saved", "Everything is up to date.", WinSeverity.Success),
            Win.ContentDialog(replacing, "Replace “Notes.txt”?", "A file with that name already exists.", [
                new WinDialogButton("Replace", () => Save(), IsDefault: true),
                new WinDialogButton("Cancel"),
            ]));
        #endregion
    }

    static Node NewFolder(Signal<bool> open, Func<string, CancellationToken, Task> create)
    {
        #region win-dialog-form
        return Win.ContentDialog(open, "New folder", () =>
        {
            var name = Signal("");
            var form = new Form { OnSubmit = async stop => await create(name.Value, stop) };
            return form.Root(Div(), () =>
            {
                var field = new FormField("name") { Validate = () => name.Value.Length == 0 ? "Enter a name" : null };
                return Div().FlexCol().Gap(4).Children(
                    field.Control(Win.TextBox(name, header: "Name"), () => name.Value),
                    field.ErrorText(Div().TextColor(t => t.Danger)));
            });
        }, [new WinDialogButton("Create", IsDefault: true), new WinDialogButton("Cancel")], width: 400);
        #endregion
    }

    static Node Messages(Node page, Action undo)
    {
        #region win-toasts
        var toasts = new Toasts();
        toasts.Add(new ToastOptions { Title = "Moved to Archive", Type = "success", Action = new ToastAction("Undo", undo) });
        return Div().SizeFull().Children(page, Win.Toasts(toasts));
        #endregion
    }

    static Node OwnPopup()
    {
        #region win-surface
        var popover = new Popover();
        return popover.Trigger(Win.Button("Colors")).FollowedBy(popover.Portal(() =>
            popover.Positioner(Div(), new() { SideOffset = 4 }).Child(
                popover.Popup(Win.PopupSurface(() => popover.Status).P(12).Child(Text("Anything"))))));
        #endregion
    }

    static Node Shell(PlatformWindow window, Place[] all, Func<Node> page)
    {
        #region win-window
        var places = new TreeCollection<Place, string>(() => all, p => p.Inside, p => p.Id, p => p.Title);
        var tree = new Tree<Place, string>(places);
        var open = Signal(true);                                // false folds the pane to its icons
        return Win.Root(Div().SizeFull().FlexCol().Children(
            Win.TitleBar(window, () => "Notes"),                // for a window with TitleBarStyle.Hidden
            Div().Flex1().MinH(0).Child(Win.NavigationView(
                Win.NavigationPane(tree, p => p.Icon, open),
                page()))));
        #endregion
    }
}
