using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Apps.Signals;

/// <summary>
/// The framework services in one window: a board whose cards drag between columns, colours from theme tokens
/// that follow the OS or a chosen mode, buttons styled by hover, press and keyboard focus, shortcuts from a
/// keymap (⌘N adds a card, ⌘K then ⌘T switches the theme, Escape cancels a drag), a button disabled while it has
/// nothing to do, and a panel inside an error boundary that can be broken and retried. Its menus (<see cref="Menus"/>)
/// dispatch the same actions; text or files dragged in from other apps become cards in the column they are dropped on.
/// </summary>
public sealed class SignalsServicesApp : ISignalsPage
{
    public sealed record Card(int Id, string Title);
    sealed record NewCard;
    sealed record ToggleTheme;
    sealed record UseTheme(ThemeMode Mode);
    sealed record ExportBoard;

    static readonly string[] Titles =
        ["Sketch the settings page", "Write release notes", "Profile the startup path", "Review the grid PR", "Fix the focus ring",
         "Plan the accessibility pass", "Measure idle memory", "Try a real input method", "Update the gallery", "Port the inspector"];

    readonly SignalWindow _window;
    readonly IRenderHost _host;
    readonly Signal<IReadOnlyList<Card>>[] _columns = new Signal<IReadOnlyList<Card>>[3];
    readonly string[] _names = ["To do", "Doing", "Done"];
    readonly Signal<bool> _broken = new Signal<bool>(false).Named("chart broken");
    int _next;
    Node _clearDone;
    readonly Node[] _columnNodes = new Node[3];

    public SignalsServicesApp(IRenderHost host)
    {
        _host = host;
        for (int c = 0; c < 3; c++)
        {
            _columns[c] = new Signal<IReadOnlyList<Card>>(Array.Empty<Card>());
        }

        for (int i = 0; i < 7; i++)
        {
            Add(i < 4 ? 0 : i < 6 ? 1 : 2);
        }

        _window = SignalWindow.Mount(host, App);
        _window.Keymap = new Keymap()
            .Bind("secondary-n", new NewCard())
            .Bind("secondary-k secondary-t", new ToggleTheme());
    }

    public string Name => "services";
    public SignalWindow Window => _window;
    public FrameStats LastStats => _window.LastStats;
    public bool Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public void Dispose() => _window.Dispose();
    public IReadOnlyList<Card> Cards(int c) => _columns[c].Peek();
    public int CardCount => _columns.Sum(c => c.Peek().Count);

    /// <summary>The page's menus: its actions, with the shortcuts its keymap binds, and the platform's standard menus.</summary>
    public NativeMenuBar Menus(string appName) => new(
        NativeMenuBar.App(appName),
        new NativeMenu("File",
            NativeMenuItem.For("New Card", new NewCard()),
            NativeMenuItem.Separator(),
            NativeMenuItem.For("Export Board…", new ExportBoard())),
        NativeMenuBar.Edit(),
        new NativeMenu("View",
            NativeMenuItem.For("Switch Theme", new ToggleTheme()),
            NativeMenuItem.Separator(),
            ThemeItem("System Theme", ThemeMode.System),
            ThemeItem("Light Theme", ThemeMode.Light),
            ThemeItem("Dark Theme", ThemeMode.Dark)),
        NativeMenuBar.Window());

    static NativeMenuItem ThemeItem(string label, ThemeMode mode) => NativeMenuItem.For(label, new UseTheme(mode)).Checked(() => Themes.Mode == mode);
    public Node ColumnNode(int c) => _columnNodes[c];

    void Add(int column, string? title = null)
    {
        if (title != null)
        {
            title = title.Trim().Split('\n')[0];
            if (title.Length > 60)
            {
                title = title[..60] + "…";
            }
        }
        var card = new Card(_next, string.IsNullOrEmpty(title) ? Titles[_next % Titles.Length] : title);
        _next++;
        _columns[column].Value = [.. _columns[column].Peek(), card];
    }

    void Move(Card card, int to)
    {
        for (int c = 0; c < 3; c++)
        {
            if (_columns[c].Peek().Contains(card))
            {
                _columns[c].Value = _columns[c].Peek().Where(x => x != card).ToArray();
            }
        }

        _columns[to].Value = [.. _columns[to].Peek(), card];
    }

    /// <summary>Save the board as text where the person chooses: the OS's save dialog, awaited on the UI thread.</summary>
    async Task Export()
    {
        var start = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Board.txt");
        var path = await Dialogs.SaveFile([new FileFilter("Text", "txt")], start, _host as PlatformWindow);
        if (path == null)
        {
            return;
        }

        var lines = new List<string>();
        for (int c = 0; c < 3; c++)
        {
            lines.Add(_names[c]);
            foreach (var card in _columns[c].Peek())
            {
                lines.Add("  " + card.Title);
            }
        }
        await File.WriteAllLinesAsync(path, lines);
    }

    static void CycleTheme() => Themes.Mode = Themes.IsDark ? ThemeMode.Light : ThemeMode.Dark;

    /// <summary>Keys in the keymap's notation as this platform writes them: <c>secondary-n</c> is ⌘N on macOS and Ctrl+N elsewhere.</summary>
    static string Keys(string keys) =>
        string.Join(" ", keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static k => Keystroke.Parse(k).ToString()));

    Node App() =>
        Div().SizeFull().Bg(t => t.Background).TextColor(t => t.Text).TextSm().P(16).Gap(14)
            .OnAction<NewCard>(_ => Add(0)).OnAction<ToggleTheme>(_ => CycleTheme()).OnAction<UseTheme>(a => Themes.Mode = a.Mode)
            .OnAction<ExportBoard>(e => { _ = Export(); })
            .Children(
                Div().Flex().ItemsCenter().Gap(8).Children(
                    Div().Flex1().Gap(2).Children(
                        Text("Board").TextLg().SemiBold().Heading(1),
                        Text($"Drag cards between columns · {Keys("secondary-n")} adds one · {Keys("secondary-k secondary-t")} switches the theme")
                            .TextXs().TextColor(t => t.TextMuted)),
                    ModeButton("System", ThemeMode.System),
                    ModeButton("Light", ThemeMode.Light),
                    ModeButton("Dark", ThemeMode.Dark)),
                Div().Flex().Flex1().Gap(12).Children(ColumnView(0), ColumnView(1), ColumnView(2), Side()));

    Node ModeButton(string label, ThemeMode mode) =>
        Button(label, () => Themes.Mode = mode)
            .Bind(() => Themes.Mode == mode, static (n, on) => n.StyleRef.BorderWidths = Edges.All(on ? 2 : 1));

    static Node Button(string label, Action click) =>
        Div().Px(12).Py(6).Rounded(6).Border().Focusable().Cursor(CursorStyle.Pointer)
            .Bg(t => t.Surface).BorderColor(t => t.Border)
            .Hover(s => s.Bg(t => t.SurfaceRaised).BorderColor(t => t.BorderStrong))
            .Active(s => s.Bg(t => t.Border))
            .FocusVisible(s => s.BorderColor(t => t.Focus))
            .OnClick(_ => click())   // focusable, so Enter and Space click it too
            .Child(Text(label));

    Node ColumnView(int c) =>
        _columnNodes[c] = Div().Flex1().MinW(0).Gap(8).P(10).Rounded(10).Border()
            .Bg(t => t.Surface).BorderColor(t => t.Border)
            .OnDrop<Card>((card, _) => Move(card, c))
            .OnDrop<DroppedText>((t, _) => Add(c, t.Text))                          // text from another app
            .OnDrop<DroppedFile>((f, _) => Add(c, Path.GetFileName(f.Path)))       // a file from Finder or Explorer
            .DragOver(s => s.BorderColor(t => t.Accent).Bg(t => t.SurfaceRaised))
            .Children(
                Div().Flex().ItemsCenter().Children(
                    Text(_names[c]).SemiBold().Flex1(),
                    Text(t => t.Append(_columns[c].Value.Count)).TextColor(tk => tk.TextMuted)),
                Div().Flex1().MinH(0).Gap(6).OverflowYScroll().Role(Role.List).Label(_names[c]).For(_columns[c], CardView),
                c == 2 ? (_clearDone = Button("Clear done", () => _columns[2].Value = Array.Empty<Card>())
                    .Disabled(() => _columns[2].Value.Count == 0, s => s.Cursor(CursorStyle.Arrow).TextColor(t => t.TextMuted).BorderColor(t => t.Border)))
                       : Button("Add a card", () => Add(c)));

    static Node CardView(Card card) =>
        Div().Px(10).Py(8).Rounded(8).Border().Cursor(CursorStyle.Grab).Role(Role.ListItem).Label(card.Title)
            .Bg(t => t.SurfaceRaised).BorderColor(t => t.Border)
            .Hover(s => s.BorderColor(t => t.BorderStrong))
            .Draggable(() => card, c => Div().W(220).Px(10).Py(8).Rounded(8).Bg(t => t.Accent).TextColor(t => t.TextOnAccent).Child(Text(c.Title)))
            .DragOut((Card c) => DragData.Text(c.Title))   // out of the window, it is the card's title for any app
            .Children(
                Text("#" + card.Id).TextXs().TextColor(t => t.TextMuted),
                Text(card.Title));

    Node Side() =>
        Div().W(260).Gap(8).P(10).Rounded(10).Border().Bg(t => t.Surface).BorderColor(t => t.Border).Children(
            Text("Inside an error boundary").SemiBold().Heading(2),
            Div().ErrorBoundary(
                () => Div().Gap(6).Children(
                    Text(() => _broken.Value ? throw new InvalidOperationException("The chart's data went missing.") : "Throughput: 42 cards a week"),
                    Button("Break it", () => _broken.Value = true)),
                (error, retry) => Div().Gap(6).P(8).Rounded(6).Bg(t => t.Danger.WithAlpha(0.15f)).Children(
                    Text("Something went wrong").SemiBold().TextColor(t => t.Danger),
                    Text(error.Message).TextXs(),
                    Button("Retry", () => { _broken.Value = false; retry(); }))));

    /// <summary>Hover the buttons, drag a card to the next column now and then, switch the theme by its shortcut, break and retry the panel.</summary>
    public void Poke(int tick)
    {
        var top = _columnNodes[0].WindowPosition;
        _window.Dispatch(new MouseMoveEvent(new Point(top.X + 40 + tick * 3 % 200, top.Y + 60)));
        int phase = tick % 120;
        int from = tick / 120 % 3, next = (from + 1) % 3;   // round the board, so no column fills up
        if (phase == 10 && _columns[from].Peek().Count > 0)
        {
            var at = _columnNodes[from].WindowPosition;
            _window.Dispatch(new MouseDownEvent(new Point(at.X + 30, at.Y + 50), MouseButton.Left));
        }
        else if (phase is > 10 and < 30 && _window.IsDragging || phase == 11)
        {
            var to = _columnNodes[next].WindowPosition;
            _window.Dispatch(new MouseMoveEvent(new Point(to.X + 30 + phase, to.Y + 80 + phase)));
        }
        else if (phase == 30 && _window.IsDragging)
        {
            var to = _columnNodes[next].WindowPosition;
            _window.Dispatch(new MouseUpEvent(new Point(to.X + 60, to.Y + 110), MouseButton.Left));
        }
        if (tick % 240 == 200)
        {
            _window.Dispatch(new KeyDownEvent(Key.K, ModifierKeys.Primary));
            _window.Dispatch(new KeyDownEvent(Key.T, ModifierKeys.Primary));
        }
        if (tick % 180 == 90)
        {
            _broken.Value = !_broken.Peek();
        }

        if (tick % 300 == 150 && _next < 12)
        {
            _window.Dispatch(new KeyDownEvent(Key.N, ModifierKeys.Primary));
        }
    }
}
