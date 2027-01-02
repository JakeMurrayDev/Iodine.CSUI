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

    static NativeMenuItem OpenRecent(Signal<string[]> recent, Action<string> open)
    {
        #region menu-made-as-it-opens
        return NativeMenuItem.Of("Open Recent", () => new NativeMenu("",
            [.. recent.Value.Select(path =>
                NativeMenuItem.Run(Path.GetFileName(path), () => open(path)))]));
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

    static Node DragOutPromise(string title, Func<string> export)
    {
        #region drag-out-promise
        return Div().Child(Text(title))
            .Draggable(() => title)
            .DragOut((string t) => DragData.Promise(t + ".csv", path => File.WriteAllText(path, export())));   // made once it is wanted
        #endregion
    }

    static Node ContextMenuOf(string path, Signal<bool> favorite, Action delete)
    {
        #region native-context-menu
        return Div().Child(Text(Path.GetFileName(path)))
            .NativeContextMenu(() => new NativeMenu(Path.GetFileName(path),
                NativeMenuItem.Run("Favorite", () => favorite.Value = !favorite.Value).Symbol("star").Checked(() => favorite.Value),
                NativeMenuItem.Separator(),
                NativeMenuItem.Run("Delete", delete).Symbol("trash").Destructive()));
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

static class Windows
{
    static void Save(WindowPlacement placement) { }

    static Node Content(PlatformWindow window) => Div();

    static void Open(WindowPlacement saved)
    {
        #region window-options
        var notes = SignalWindow.Open(new WindowOptions
        {
            Title = "Notes",
            Size = new Size(900, 600),
            MinimumSize = new Size(480, 320),
            TitleBar = TitleBarStyle.Hidden,          // the content runs under the title bar
            Background = WindowBackground.Material,   // the OS's blurred material behind it
        }.At(saved), window => Content(window));      // where it was last time, and what goes in it

        var window = notes.PlatformWindow!;
        window.Closed += () => Save(window.Placement);
        #endregion
    }

    static Node Links(string address, string savedTo)
    {
        #region links-and-files
        return Div().Children(
            Text(address).OnClick(_ => Platform.OpenUrl(address)),          // in the browser, or the mail app
            Text("Show in Folder").OnClick(_ => Platform.Reveal(savedTo)),  // in Finder, Explorer or the file manager
            Text("Privacy Settings").OnClick(_ =>
                Platform.OpenUrl("ms-settings:privacy", "ms-settings")));   // another scheme, for this call only
        #endregion
    }

    static bool HasChanges(PlatformWindow window) => false;

    static void AskToSave(PlatformWindow window) { }

    static void ReviewChanges(IReadOnlyList<PlatformWindow> windows) { }

    static void Closing(List<PlatformWindow> documents)
    {
        #region quit-requested
        foreach (var window in documents)
        {
            window.CloseRequested += () =>
            {
                if (HasChanges(window))
                {
                    AskToSave(window);                 // it stays open; Close() once saved or discarded
                }
                else
                {
                    window.Close();
                }
            };
        }

        Platform.QuitRequested += () =>                // ⌘Q, the Dock, the tray's Quit, logging out
        {
            var unsaved = documents.Where(HasChanges).ToList();
            if (unsaved.Count == 0)
            {
                Platform.Quit();
            }
            else
            {
                ReviewChanges(unsaved);                // one prompt for all of them, then Quit()
            }
        };
        #endregion
    }

    static Node TitleBar(PlatformWindow window)
    {
        #region window-drag
        float buttons = window.WindowControls?.Right ?? 0;    // macOS's buttons, over the top-left corner
        return Div().H(38).Flex().ItemsCenter().Pl(buttons + 12).Pr(8).WindowDrag().Children(
            Text("Notes").SemiBold(),
            Div().Flex1(),
            Div().Px(8).Py(2).Rounded(6).OnClick(_ => { }).Child(Text("Share")));   // keeps its presses
        #endregion
    }

    static Node Recipe() => Div();

    static Node Film() => Div();

    static Node Watched(Signal<bool> playing) =>
        #region keep-screen-on
        Div().Children(
            Recipe().KeepScreenOn(),                       // while it shows
            Film().KeepScreenOn(() => playing.Value));     // while it shows and plays
        #endregion

    sealed record BoardCard(string Title, string Html, byte[] Bytes);

    static void Copy(SignalWindow window, BoardCard card, Action<BoardCard> paste)
    {
        #region clipboard
        window.Clipboard.Set(
            ClipboardItem.Text(card.Title),                                // for any app
            ClipboardItem.Html(card.Html),                                 // for one that takes formatting
            new ClipboardItem("application/x-board-card", card.Bytes));   // for this app

        if (window.Clipboard.Get("application/x-board-card") is { } bytes)
        {
            paste(card with { Bytes = bytes });
        }
        else if (window.Clipboard.GetText() is { } text)
        {
            paste(new BoardCard(text, "", []));
        }
        #endregion
    }

    static Node PasteLink(Signal<string> link)
    {
        #region paste-button
        return Div().Px(14).H(40).ItemsCenter().Rounded(10).Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
            .PasteButton(item => link.Value = item.GetString())
            .Child(Text("Paste"));
        #endregion
    }

    static class Phone
    {
        static Node Notes() => Div();

        static void SaveDraft() { }

        static void OpenNote(OpenRequest request) { }

        static Node Note(string? id) => Notes();

        static PlatformWindow? WindowOf(string id) => null;

        #region phone
        [STAThread]
        static void Main() => Platform.Launch(Run);      // on a desktop, this just calls Run

        static void Run()
        {
            Platform.AppStateChanged += () =>
            {
                if (Platform.AppState == AppState.Background)
                {
                    SaveDraft();                         // the app may never run again
                }
            };
            Platform.Opened += OpenNote;                 // a link or a document, also the one that started the app

            SignalWindow.Open(new WindowOptions { Title = "Notes", Size = new Size(400, 800) }, _ => Notes());
            Platform.Run();
        }
        #endregion

        #region several-windows
        static void OpenWindow(string? noteId) => SignalWindow.Open(
            new WindowOptions { Title = "Notes", RestoreKey = noteId },
            window => Note(window.RestoreKey));                                  // on an iPad, perhaps the note it showed last time

        static void RunNotes()
        {
            Platform.WindowRequested += request => OpenWindow(request.RestoreKey);   // the person asked the iPad for a window
            OpenWindow(null);
            Platform.Run();
        }

        static void OpenInItsOwnWindow(string noteId)
        {
            if (WindowOf(noteId) is { } open)
            {
                open.Activate();
            }
            else if (Platform.SupportsMultipleWindows)                             // false on an iPhone
            {
                OpenWindow(noteId);
            }
        }
        #endregion
    }
}
