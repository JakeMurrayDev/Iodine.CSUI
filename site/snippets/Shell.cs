using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Shell;

static class Shell
{
    sealed record NewCard;
    sealed record Export;
    sealed record UseTheme(ThemeMode Mode);
    sealed record Card(int Id, string Title);

    static void Bar(SignalWindow window)
    {
        #region menu-bar
        window.MenuBar = new NativeMenuBar(
            NativeMenuBar.App("Board"),                 // About, Services, Hide, Quit…
            new NativeMenu("File",
                NativeMenuItem.For("New Card", new NewCard()),  // shows the keymap's ⌘N
                NativeMenuItem.Separator(),
                NativeMenuItem.For("Export…", new Export())),
            NativeMenuBar.Edit(),                       // Undo … Select All, as keys
            new NativeMenu("View",
                ThemeItem("Light", ThemeMode.Light),
                ThemeItem("Dark", ThemeMode.Dark)),
            NativeMenuBar.Window());                    // Minimize, Zoom, Full Screen

        static NativeMenuItem ThemeItem(string label, ThemeMode mode) =>
            NativeMenuItem.For(label, new UseTheme(mode)).Checked(() => Themes.Mode == mode);
        #endregion
    }

    static NativeMenu Items(Signal<int> unread, Action showWindow)
    {
        #region menu-items
        return new NativeMenu("More",
            NativeMenuItem.Press("Copy", "secondary-c"),              // presses ⌘C where focus is
            NativeMenuItem.Run("Show Window", showWindow),            // runs a function
            NativeMenuItem.Run("Mark All Read", () => unread.Value = 0)
                .Enabled(() => unread.Value > 0)                      // read as the menu opens
                .Label(() => $"Mark {unread.Value} Read"),
            NativeMenuItem.Standard(MenuRole.Quit));                  // the OS's own
        #endregion
    }

    static async Task SaveBoard(PlatformWindow platformWindow, IEnumerable<string> lines)
    {
        #region dialogs
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var start = Path.Combine(documents, "Board.txt");
        var path = await Dialogs.SaveFile([new FileFilter("Text", "txt")], start, owner: platformWindow);
        if (path == null)
        {
            return;                           // cancelled
        }

        await File.WriteAllLinesAsync(path, lines);         // still on the UI thread after each await

        var images = await Dialogs.OpenFile(
            [new FileFilter("Images", "png;jpg;jpeg"), new FileFilter("Any file", "*")],
            many: true, owner: platformWindow);
        #endregion
        _ = images;
    }

    static Tray TrayIcon(ImageData icon, SignalWindow window, Signal<bool> paused, Action show)
    {
        #region tray
        return Tray.Create(icon, "Board", new NativeMenu("Board",
            NativeMenuItem.Run("Show Board", show),
            NativeMenuItem.For("New Card", new NewCard()),            // dispatched in the target window
            NativeMenuItem.Run("Pause Sync", () => paused.Value = !paused.Peek())
                .Checked(() => paused.Value),                         // follows the signal
            NativeMenuItem.Separator(),
            NativeMenuItem.Standard(MenuRole.Quit)), target: window);
        #endregion
    }

    static void Notify(ImageData icon, string path, Action<string> open)
    {
        #region notify
        uint id = Notifications.Show("Export finished", Path.GetFileName(path) + " is ready",
            [new NotificationAction("open", "Open")], image: icon);
        Notifications.Responded += r =>
        {
            if (r.Notification == id && r.Action is "open" or NotificationResponse.Default)
            {
                open(path);
            }
        };
        #endregion
    }

    static Node DragOutCard(Card card)
    {
        #region drag-out
        return Div().Px(10).Py(8).Child(Text(card.Title))
            .Draggable(() => card, c => Div().W(220).Px(10).Py(8).Bg(t => t.Accent).Child(Text(c.Title)))
            .DragOut((Card c) => DragData.Text(c.Title));   // past the window's edge: text for any app
        #endregion
    }

    static Node DragOutFile(string path)
    {
        #region drag-out-file
        return Div().Child(Text(Path.GetFileName(path)))
            .Draggable(() => new FileInfo(path))
            .DragOut((FileInfo f) => DragData.Files(f.FullName));   // Finder or Explorer copies it
        #endregion
    }

    static async Task Load(Signal<IReadOnlyList<string>> rows, string path)
    {
        #region ui-thread
        var lines = await Task.Run(() => File.ReadAllLines(path));   // read on the thread pool
        rows.Value = lines;                                           // back on the UI thread

        new Thread(() =>
        {
            var count = CountWords(path);                              // on a thread of its own
            Platform.Post(() => rows.Value = [$"{count} words"]);      // handed to the UI thread
        }).Start();
        #endregion
    }

    static int CountWords(string path) => File.ReadAllText(path).Split(' ').Length;
}
