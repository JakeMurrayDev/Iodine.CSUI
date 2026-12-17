using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>One page of the playground: where it sits in the sidebar, and how it is built.</summary>
sealed record PageInfo(string Group, string Title, string Hint, Func<PlaygroundApp, Node> Build);

// The window's actions: bound to keys in the keymap and named in the menus.
sealed record GoToPage(int Index);
sealed record NextPage;
sealed record PreviousPage;
sealed record OpenPalette;
sealed record OpenDevTools;
sealed record UseTheme(ThemeMode Mode);
sealed record CycleTheme;

/// <summary>
/// The playground's window: a sidebar of pages, a header with the theme and the tools, the page shown, and a status
/// bar of live frame figures. Its state lives here, outside the root function, so a hot reload keeps the page shown.
/// </summary>
public sealed class PlaygroundApp : IDisposable
{
    internal static readonly PageInfo[] Pages =
    [
        new("Start", "Welcome", "What this is, and how to drive it", Playground.Welcome.Build),
        new("Framework", "Signals", "Signals, memos, effects, lists, resources", Playground.SignalsPage.Build),
        new("Framework", "Text", "Fonts, wrapping, scripts, emoji, selection", Playground.TextPage.Build),
        new("Framework", "Editing", "Fields, text areas, rich text, input filters", Playground.EditingPage.Build),
        new("Framework", "Drawing", "Gradients, transforms, clips, SVG, canvas", Playground.DrawingPage.Build),
        new("Framework", "Layout", "Flex, wrapping, grids, aspect ratios", Playground.LayoutPage.Build),
        new("Framework", "Lists", "Virtual lists of any length, row state", Playground.ListsPage.Build),
        new("Framework", "Drag and drop", "Boards, reordering, other apps, previews", Playground.DragDropPage.Build),
        new("Framework", "Collections", "Lists, trees, tables, selection, platform conventions", Playground.CollectionsPage.Build),
        new("Framework", "Forms", "Fields, validation, dialog buttons, access keys", Playground.FormsPage.Build),
        new("Framework", "Motion", "Curves, springs, transitions, timers", Playground.MotionPage.Build),
        new("Framework", "Services", "Themes, state styles, context, keymaps, boundaries", Playground.ServicesPage.Build),
        new("Framework", "Native shell", "Menus, dialogs, notifications, tray", Playground.ShellPage.Build),
        new("Framework", "Accessibility", "The tree a screen reader reads", Playground.AccessibilityPage.Build),
        new("Framework", "Tools", "DevTools, the inspector, frames, memory", Playground.ToolsPage.Build),
        new("Components", "Buttons", "Button, Toggle, Toggle Group, Toolbar", Playground.ButtonsPage.Build),
        new("Components", "Choices", "Switch, Checkbox, Checkbox Group, Radio Group", Playground.ChoicesPage.Build),
        new("Components", "Displays", "Progress, Meter, Separator, Avatar", Playground.DisplaysPage.Build),
        new("Components", "Disclosure", "Collapsible, Accordion, Tabs", Playground.DisclosurePage.Build),
        new("Components", "Inputs", "Input, Number Field, Slider, OTP Field, Scroll Area", Playground.InputsPage.Build),
        new("Components", "Popups", "Tooltip, Popover, Preview Card, Dialog, Drawer", Playground.PopupsPage.Build),
        new("Components", "Menus", "Menu, Context Menu, Menubar, Navigation Menu", Playground.MenusPage.Build),
        new("Components", "Pickers", "Select, Combobox, Autocomplete, filtered menus", Playground.PickersPage.Build),
        new("Components", "Toasts", "Toasts: timing, stacking, swiping, promises", Playground.ToastsPage.Build),
        new("Skins", "Mac", "macOS's look: AppKit's controls, light and dark", Playground.MacPage.Build),
    ];

    readonly PlatformWindow? _platform;
    readonly IRenderHost _host;
    readonly Signal<int> _page = new Signal<int>(0).Named("page");
    readonly Signal<ThemeMode> _mode = new(Themes.Mode);
    readonly Signal<bool> _palette = new(false);

    /// <summary>The accent colour every page draws with; the Services page changes it. The light theme's own stands for each theme's own.</summary>
    public readonly Signal<Rgba> Accent = new(Theme.Light.Accent);

    /// <summary>The toasts the whole window shows: any page can add one.</summary>
    public readonly Toasts Toasts = new() { Limit = 3 };

    // Frame figures, kept in plain fields as frames are drawn and copied into signals twice a second, so that
    // showing them never draws a frame of its own while the window is idle.
    public const int HistoryLength = 180;
    public readonly float[] History = new float[HistoryLength];
    public int HistoryCount;
    int _historyNext, _framesSince, _framesTotal;
    double _cpuSince;
    long _since = Clock.Now;
    bool _selfFrame;
    public readonly Signal<FrameStats> LastFrame = new(default);
    public readonly Signal<double> CpuMs = new(0), Fps = new(0);
    public readonly Signal<long> Reserved = new(0);
    public readonly Signal<int> FramesDrawn = new(0), StatsVersion = new(0);

    public SignalWindow Window { get; }
    /// <summary>The OS window, or null when the app is drawn off-screen (<c>--shots</c>).</summary>
    public PlatformWindow? Platform => _platform;

    public PlaygroundApp(IRenderHost host)
    {
        _host = host;
        _platform = host as PlatformWindow;
        Window = SignalWindow.Mount(host, Root);
        Window.Keymap = new Keymap()
            .Bind("secondary-k", new OpenPalette())
            .Bind("secondary-]", new NextPage())
            .Bind("secondary-[", new PreviousPage())
            .Bind("secondary-shift-l", new CycleTheme())
            .Bind("secondary-alt-d", new OpenDevTools());
        for (int i = 0; i < 9; i++)
        {
            Window.Keymap.Bind("alt-" + (i + 1), new GoToPage(i + 1));
        }

        Window.MenuBar = Menus();
    }

    public int PageIndex => _page.Peek();
    public string PageTitle => Pages[_page.Peek()].Title;

    static readonly string KeysHint = $"{Kit.Keys("secondary-k")} pages · {Kit.Keys("secondary-alt-i")} DevTools · F6 toasts";
    public void Go(int index) => _page.Value = (index % Pages.Length + Pages.Length) % Pages.Length;

    /// <summary>What went wrong while <see cref="Check"/> ran: errors caught by a page's boundary or thrown from a frame.</summary>
    internal static readonly List<string> Errors = [];
    bool _checking;

    /// <summary>What the process returns: 0, unless <see cref="Check"/> started and found errors or never finished.</summary>
    public int CheckResult { get; private set; }

    /// <summary>
    /// Visits every page, moves the pointer across it, presses Tab and tries it with the largest text, then prints what
    /// went wrong and closes the window: <c>--check</c>. Nothing is clicked, so no OS dialog opens. With <paramref name="failOnPurpose"/>
    /// (<c>--check-fails</c>) the first page's first step throws, to show that an error makes the check fail.
    /// </summary>
    public void Check(bool failOnPurpose = false)
    {
        _checking = true;
        CheckResult = 1;
        int page = 0, step = 0;
        var size = _host.LogicalSize;
        float asked = Preferences.TextScale;
        Dictionary<string, string> cramped = [];
        TimerHandle timer = default;
        timer = Every(TimeSpan.FromMilliseconds(40), () =>
        {
            try
            {
                if (step == 0)
                {
                    if (page == Pages.Length)
                    {
                        timer.Cancel();
                        Console.WriteLine(Errors.Count == 0 ? $"check: {Pages.Length} pages, no errors" : $"check: {Errors.Count} errors");
                        foreach (var e in Errors)
                        {
                            Console.WriteLine(e);
                        }

                        CheckResult = Errors.Count == 0 ? 0 : 1;
                        _platform?.Close();
                        return;
                    }
                    Go(page);
                    if (failOnPurpose && page == 0)
                    {
                        throw new InvalidOperationException("Iodine: an error made on purpose by --check-fails.");
                    }
                }
                else if (step <= 12)
                {
                    // Sweep the pointer over the page in rows, as a person moving across it would.
                    for (int i = 0; i < 12; i++)
                    {
                        Window.Dispatch(new MouseMoveEvent(new Point(240 + (size.Width - 260) * i / 11f, 60 + (size.Height - 100) * (step - 1) / 11f)));
                    }
                }
                else if (step <= 24)
                {
                    Window.Dispatch(new KeyDownEvent(Key.Tab));
                }
                else if (step == 25)
                {
                    Window.Dispatch(new MouseMoveEvent(new Point(100, 100)));
                }
                else if (step == 28)
                {
                    cramped = Cramped();
                    Preferences.TextScale = LargestText;
                }
                else if (step == 32)
                {
                    foreach (var (text, how) in Cramped())
                    {
                        if (!cramped.ContainsKey(text))
                        {
                            Errors.Add($"{Pages[page].Title}: at the largest text size, {how}");
                        }
                    }

                    Preferences.TextScale = asked;
                }

                if (++step > 33) { step = 0; page++; }
            }
            catch (Exception e) { Errors.Add($"{Pages[Math.Min(page, Pages.Length - 1)].Title}: {e}"); step = 0; page++; }
        });
    }

    /// <summary>As large as Windows lets a person ask text to be.</summary>
    const float LargestText = 2.25f;

    /// <summary>The texts that run out of a box they are in, on the page that shows: what large text does to a box of a fixed height.</summary>
    Dictionary<string, string> Cramped()
    {
        var store = Window.Root.Store;
        var tree = store.Tree;
        Dictionary<string, string> found = [];
        Look(Window.Root.Id);
        return found;

        void Look(int id)
        {
            if (tree.StyleOf(id).Hidden)
            {
                return;
            }

            if ((store.Ui[id].Flags & UiFlags.Text) != 0 && store.GetText(store.NodeOf(id)) is { Length: > 0 } text)
            {
                Fits(id, text);
            }

            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                Look(c);
            }
        }

        void Fits(int id, string text)
        {
            const float Slack = 1.5f;
            ref readonly var box = ref tree.Box(id);
            float left = box.X, top = box.Y, width = box.Width, height = box.Height;
            bool wide = tree.StyleOf(id).Position == Position.Relative, tall = wide;
            for (int p = tree.Parent(id); p != 0 && (wide || tall); p = tree.Parent(p))
            {
                ref readonly var style = ref tree.StyleOf(p);
                ref readonly var around = ref tree.Box(p);
                wide &= style.OverflowX == Overflow.Visible;
                tall &= style.OverflowY != Overflow.Scroll && !((store.Ui[p].Flags & UiFlags.Editor) != 0 && store.EditorRef(p).Multiline);
                if ((wide && (left < -Slack || left + width > around.Width + Slack)) || (tall && (top < -Slack || top + height > around.Height + Slack)))
                {
                    string shown = text.Length > 40 ? text[..40] + "…" : text;
                    found.TryAdd(text, $"\"{shown.ReplaceLineEndings(" ")}\" is {width:0} × {height:0} in a box of {around.Width:0} × {around.Height:0}");
                    return;
                }

                if (style.Position != Position.Relative)
                {
                    return;
                }

                left += around.X;
                top += around.Y;
            }
        }
    }

    /// <summary>
    /// Draws every page into <paramref name="host"/>, off-screen, and saves each as a PNG in <paramref name="dir"/>:
    /// <c>--shots dir</c>. Each page gets a few frames, with posted work and due timers run between them, so
    /// what it loads off the UI thread and its first transitions have landed.
    /// </summary>
    public int Shots(HeadlessHost host, string dir, string? only = null)
    {
        Directory.CreateDirectory(dir);
        var dispatcher = Dispatcher.Current;
        for (int i = 0; i < Pages.Length; i++)
        {
            if (only is not null && !Pages[i].Title.Equals(only, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Go(i);
            for (int f = 0; f < 30; f++)
            {
                dispatcher.RunDue();
                Window.Draw();
                if (f == 10)
                {
                    Thread.Sleep(150);   // images load on the thread pool
                }
            }
            var name = $"{i + 1:00}-{Pages[i].Title.ToLowerInvariant().Replace(' ', '-')}.png";
            host.SavePng(Path.Combine(dir, name));
            Console.WriteLine(name);
            foreach (string how in Cramped().Values)
            {
                Console.WriteLine("  " + how);
            }
        }
        foreach (var e in Errors)
        {
            Console.WriteLine(e);
        }

        return Errors.Count == 0 ? 0 : 1;
    }

    /// <summary>Draws a frame if anything changed, and notes its figures.</summary>
    public void Frame()
    {
        bool drew;
        try { drew = Window.Draw(); }
        catch (Exception e) when (_checking)
        {
            Errors.Add($"{Pages[_page.Peek()].Title} (frame): {e}");
            return;
        }
        if (!drew)
        {
            return;
        }

        if (_selfFrame) { _selfFrame = false; return; }
        var s = Window.LastStats;
        _framesSince++;
        _framesTotal++;
        _cpuSince += s.CpuMs;
        History[_historyNext] = (float)s.CpuMs;
        _historyNext = (_historyNext + 1) % HistoryLength;
        if (HistoryCount < HistoryLength)
        {
            HistoryCount++;
        }

        _last = s;
    }

    FrameStats _last;

    /// <summary>The figure <paramref name="ago"/> frames back, 0 the latest.</summary>
    public float HistoryAt(int ago) => History[((_historyNext - 1 - ago) % HistoryLength + HistoryLength) % HistoryLength];

    void Publish()
    {
        long now = Clock.Now;
        double seconds = Clock.Between(_since, now) / 1000;
        if (_framesSince > 0)
        {
            using var _ = BatchScope();
            CpuMs.Value = _cpuSince / _framesSince;
            Fps.Value = _framesSince / Math.Max(seconds, 0.001);
            LastFrame.Value = _last;
            FramesDrawn.Value = _framesTotal;
            Reserved.Value = UI.ReservedBytes;
            StatsVersion.Value++;
            _selfFrame = true;
            if (_platform != null)
            {
                _platform.Title = $"Iodine Playground — {Pages[_page.Peek()].Title} · {CpuMs.Peek():0.00} ms CPU · {Fps.Peek():0} fps";
            }
        }
        else if (Fps.Peek() != 0) { Fps.Value = 0; _selfFrame = true; }
        _framesSince = 0;
        _cpuSince = 0;
        _since = now;
    }

    // ---- the window ----

    Node Root()
    {
        Every(TimeSpan.FromMilliseconds(500), Publish);
        Effect(() => Themes.Mode = _mode.Value);
        Effect(() =>
        {
            var accent = Accent.Value;
            bool chosen = accent != Theme.Light.Accent;
            Themes.LightTheme = chosen ? Tint(Theme.Light, accent) : Theme.Light;
            Themes.DarkTheme = chosen ? Tint(Theme.Dark, accent) : Theme.Dark;
        });

        return Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text)
            .OnAction<GoToPage>(a => Go(a.Index - 1))
            .OnAction<NextPage>(_ => Go(_page.Peek() + 1))
            .OnAction<PreviousPage>(_ => Go(_page.Peek() - 1))
            .OnAction<OpenPalette>(_ => _palette.Value = true)
            .OnAction<OpenDevTools>(_ => Window.OpenDevTools())
            .OnAction<ShowToast>(a => Toasts.Add(new ToastOptions { Title = a.Title, Description = "From a key binding." }))
            .OnAction<UseTheme>(a => _mode.Value = a.Mode)
            .OnAction<CycleTheme>(_ => _mode.Value = _mode.Peek() switch
            {
                ThemeMode.System => ThemeMode.Light,
                ThemeMode.Light => ThemeMode.Dark,
                _ => ThemeMode.System,
            })
            .Children(
                Div().Flex().Flex1().MinH(0).Children(Sidebar(), Main()),
                StatusBar(),
                Toaster.Build(Toasts));
    }

    /// <summary>A theme in another accent: text on it in whichever of white and near-black reads better, and its other shades further from that.</summary>
    static Theme Tint(Theme theme, Rgba accent)
    {
        bool light = Luminance(accent) > 0.18;
        return theme with
        {
            Accent = accent,
            AccentHover = Mix(accent, light ? Rgba.White : Rgba.Black, 0.12f),
            AccentPressed = Mix(accent, light ? Rgba.White : Rgba.Black, 0.24f),
            TextOnAccent = light ? Theme.Dark.TextOnAccent : Rgba.White,
            Focus = accent,
            Selection = accent.WithAlpha(theme.IsDark ? 0.35f : 0.25f),
        };
    }

    /// <summary>How bright a colour is, from 0 to 1, as WCAG measures it.</summary>
    static double Luminance(Rgba c)
    {
        static double Linear(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    static Rgba Mix(Rgba a, Rgba b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A);

    Node Sidebar()
    {
        var nav = new Composite { Orientation = Orientation.Vertical, HomeAndEnd = true };
        var list = Div().FlexCol().Gap(1).Role(Role.List).Label("Pages");
        string? group = null;
        for (int i = 0; i < Pages.Length; i++)
        {
            var page = Pages[i];
            if (page.Group != group)
            {
                group = page.Group;
                list.Child(Text(group.ToUpperInvariant()).TextXs().SemiBold().TextColor(static t => t.TextMuted)
                    .Px(10).Pt(i == 0 ? 4 : 16).Pb(4));
            }
            int index = i;
            list.Child(nav.Item(Div().Px(10).MinH(30).Flex().ItemsCenter().Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                    .Role(Role.ListItem).Label(page.Title).Description(page.Hint)
                    .Selected(() => _page.Value == index)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                    .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection).SemiBold())
                    .OnClick(_ => Go(index))
                    .Child(Text(page.Title)),
                active: () => _page.Value == index));
        }

        return Div().W(() => 232 * MathF.Min(Preferences.TextScale, 1.4f)).FlexNone().FlexCol().BorderR(1).BorderColor(static t => t.Border).Bg(static t => t.Surface).Children(
            Div().Px(16).Pt(18).Pb(12).FlexCol().Gap(2).Children(
                Text("Iodine Playground").TextLg().Bold(),
                Text("Iodine.CSUI · signals · WebGPU").TextXs().TextColor(static t => t.TextMuted)),
            Div().Px(10).Pb(8).Child(Palette()),
            Div().Flex1().MinH(0).OverflowYScroll().Px(6).Pb(12).Child(nav.Root(list)));
    }

    /// <summary>⌘K: a menu whose field filters the pages, made with the headless Menu and its filter.</summary>
    Node Palette()
    {
        int[] indices = [.. Enumerable.Range(0, Pages.Length)];
        var pages = new ListCollection<int, int>(() => indices, static i => i, static i => Pages[i].Title + " " + Pages[i].Hint);
        var menu = new Menu<int>(pages, _palette) { Filter = new MenuFilter { AutoHighlight = true }, OnAction = (i, _) => Go(i) };
        return Div().Children(
            menu.Trigger(Kit.ButtonBox(Div()).WFull().JustifyBetween().Children(
                Text("Go to…").TextColor(static t => t.TextMuted), Kit.Kbd(Kit.Keys("secondary-k")))),
            menu.Popover(() => Kit.Surface(Div()).W(300).MaxH(420).Gap(2).Children(
                menu.Input(Kit.Field(TextField(placeholder: "Go to a page…")).Label("Go to a page")),
                menu.Empty(Div().P(10).Child(Kit.Note("No page matches"))),
                menu.List(Div().FlexCol().Gap(2).Flex1().MinH(0).OverflowYScroll().Children(indices.Select(i => menu.Item(
                    Kit.Item(Div()).FlexCol().Gap(1).Children(Text(Pages[i].Title).Medium(), Text(Pages[i].Hint).TextXs().Opacity(0.7f)),
                    i)).ToArray()))),
                new() { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 6 }));
    }

    Node Main() =>
        Div().Flex1().MinW(0).FlexCol().Children(Header(), Div().Flex1().MinH(0).For<PageInfo>(
            () => [Pages[_page.Value]], page => Div().SizeFull().ErrorBoundary(
                () => page.Build(this),
                (error, retry) => Fallback(page, error, retry))));

    static Node Fallback(PageInfo page, Exception error, Action retry)
    {
        Errors.Add($"{page.Title}: {error}");
        return Div().P(32).FlexCol().Gap(10).Children(
                    Text("This page threw while it was built").TextLg().SemiBold().TextColor(static t => t.Danger),
                    Kit.Code(error.ToString()),
                    Kit.Row(Kit.Button("Try again", retry)));
    }

    Node Header() =>
        Div().MinH(52).FlexNone().Flex().ItemsCenter().Gap(12).Px(20).BorderB(1).BorderColor(static t => t.Border).Children(
            Text(() => Pages[_page.Value].Group).TextSm().TextColor(static t => t.TextMuted),
            Text("/").TextSm().TextColor(static t => t.TextMuted),
            Text(() => Pages[_page.Value].Title).TextSm().SemiBold().MinW(0).Truncate(),
            Div().Flex1(),
            Kit.Button("‹", () => Go(_page.Peek() - 1)).Label("Previous page").W(32).Px(0),
            Kit.Button("›", () => Go(_page.Peek() + 1)).Label("Next page").W(32).Px(0),
            Kit.Segmented(_mode, (ThemeMode.System, "System"), (ThemeMode.Light, "Light"), (ThemeMode.Dark, "Dark")),
            Kit.Button("Inspector", () => Window.InspectorOpen = !Window.InspectorOpen),
            Kit.Primary("DevTools", () => Window.OpenDevTools()));

    Node StatusBar()
    {
        static Node Item(Action<TextBuilder> text) => Text(text).TextXs().FontMono().TextColor(static t => t.TextMuted);
        return Div().MinH(26).FlexNone().Flex().FlexWrap().ItemsCenter().GapX(18).Px(14).BorderT(1).BorderColor(static t => t.Border)
            .Bg(static t => t.Surface).Children(
                Item(t => t.Append($"{CpuMs.Value:0.000} ms CPU a frame")),
                Item(t => t.Append($"{Fps.Value:0} frames/s")),
                Item(t => t.Append($"layout {LastFrame.Value.LayoutMs:0.000} · paint {LastFrame.Value.PaintMs:0.000} ms")),
                Item(t => t.Append($"{LastFrame.Value.Quads} quads · {LastFrame.Value.Sprites} sprites · {LastFrame.Value.DrawCalls} draws")),
                Item(t => t.Append($"{LastFrame.Value.UploadedBytes:N0} B uploaded")),
                Div().Flex1(),
                Item(t => t.Append($"{FramesDrawn.Value:N0} frames · {Reserved.Value / 1048576.0:0.0} MB reserved")),
                Item(static t => t.Append(KeysHint)));
    }

    NativeMenu? _extraMenu;

    /// <summary>Puts a menu of the page's own between View and Go, or takes it away.</summary>
    public void SetExtraMenu(NativeMenu? menu)
    {
        _extraMenu = menu;
        Window.MenuBar = Menus();
    }

    NativeMenuBar Menus()
    {
        var go = new List<NativeMenuItem>();
        string? group = null;
        for (int i = 0; i < Pages.Length; i++)
        {
            if (group != null && Pages[i].Group != group)
            {
                go.Add(NativeMenuItem.Separator());
            }

            group = Pages[i].Group;
            go.Add(NativeMenuItem.For(Pages[i].Title, new GoToPage(i + 1)));
        }
        var menus = new List<NativeMenu>();
        menus.Add(NativeMenuBar.App("Iodine Playground"));
        menus.Add(NativeMenuBar.Edit());
        menus.Add(new NativeMenu("View",
                NativeMenuItem.For("Go to a Page…", new OpenPalette()),
                NativeMenuItem.For("Next Page", new NextPage()),
                NativeMenuItem.For("Previous Page", new PreviousPage()),
                NativeMenuItem.Separator(),
                ThemeItem("System Theme", ThemeMode.System),
                ThemeItem("Light Theme", ThemeMode.Light),
                ThemeItem("Dark Theme", ThemeMode.Dark),
                NativeMenuItem.Separator(),
                NativeMenuItem.For("DevTools", new OpenDevTools()),
                NativeMenuItem.Run("Inspector", () => Window.InspectorOpen = !Window.InspectorOpen)
                    .Checked(() => Window.InspectorOpen)));
        if (_extraMenu != null)
        {
            menus.Add(_extraMenu);
        }

        menus.Add(new NativeMenu("Go", [.. go]));
        menus.Add(NativeMenuBar.Window());
        return new NativeMenuBar([.. menus]);
    }

    static NativeMenuItem ThemeItem(string label, ThemeMode mode) =>
        NativeMenuItem.For(label, new UseTheme(mode)).Checked(() => Themes.Mode == mode);

    public void Dispose() => Window.Dispose();
}
