using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>Several windows on an iPad: opening, naming and closing them, and which of them are seen.</summary>
/// <remarks>
/// Arguments such as <c>"press=Open a window"</c> press the buttons of the first window by themselves, one after the other,
/// three seconds apart. Which windows there are, and how many frames each drew, is written to the console every two seconds.
/// </remarks>
static class WindowsPage
{
    /// <summary>The window a page is in.</summary>
    public static readonly Context<PlatformWindow?> Window = new(null);

    static readonly Signal<IReadOnlyList<Entry>> s_windows = Signal<IReadOnlyList<Entry>>([]);
    static readonly Signal<int> s_changes = Signal(0);
    static readonly Signal<string> s_last = Signal("Nothing yet");
    static readonly Dictionary<string, Action> s_buttons = [];
    static int s_number;
    static bool s_started;

    sealed class Entry(PlatformWindow window, SignalWindow content, int number)
    {
        public PlatformWindow Window { get; } = window;
        public SignalWindow Content { get; } = content;
        public int Number { get; } = number;
        public int Frames { get; set; }

        public override string ToString() =>
            $"{Number}: {Window.RestoreKey}, {Window.State}, {Window.LogicalSize.Width:0} by {Window.LogicalSize.Height:0}{(Window.IsActive ? ", has the keyboard" : "")}";
    }

    /// <summary>Lists a window until it closes.</summary>
    public static void Follow(PlatformWindow window, SignalWindow content)
    {
        var entry = new Entry(window, content, ++s_number);
        window.Title = $"Phone {entry.Number}";
        s_windows.Value = [.. s_windows.Value, entry];
        window.Frame += () => entry.Frames++;
        window.StateChanged += Changed;
        window.Resized += Changed;
        window.Input += static e =>
        {
            if (e is WindowFocusEvent)
            {
                Changed();
            }
        };
        window.Closed += () =>
        {
            Say($"Window {entry.Number} closed");
            s_windows.Value = [.. s_windows.Value.Where(w => w != entry)];
        };
        Say($"Window {entry.Number} opened");
        if (!s_started)
        {
            s_started = true;
            Dispatcher.Current.Every(TimeSpan.FromSeconds(2), Report);
            var presses = Foundation.NSProcessInfo.ProcessInfo.Arguments.Where(static a => a.StartsWith("press=", StringComparison.Ordinal)).Select(static a => a["press=".Length..]).ToArray();
            for (int i = 0; i < presses.Length; i++)
            {
                string name = presses[i];
                Dispatcher.Current.After(TimeSpan.FromSeconds(2 + (3 * i)), () =>
                {
                    if (s_buttons.TryGetValue(name, out var press))
                    {
                        Console.WriteLine("Iodine: pressing " + name);
                        press();
                    }
                });
            }
        }
    }

    /// <summary>What a window shows.</summary>
    public static SignalWindow ContentOf(PlatformWindow window) => s_windows.Value.First(w => w.Window == window).Content;

    /// <summary>The windows there are besides one.</summary>
    public static IEnumerable<PlatformWindow> Besides(PlatformWindow window) => s_windows.Value.Select(static w => w.Window).Where(w => w != window);

    /// <summary>Shows what the system asked the app to open, and in which window.</summary>
    public static void Opened(OpenRequest request)
    {
        string read = File.Exists(request.Location) ? $" ({File.ReadAllBytes(request.Location).Length} bytes)" : "";
        Say($"Window {s_windows.Value.FirstOrDefault(w => w.Window == request.Window)?.Number} was asked to open {request.Location}{read}");
    }

    static void Changed() => s_changes.Value++;

    static void Report()
    {
        foreach (var w in s_windows.Value)
        {
            Console.WriteLine($"Iodine: window {w}, {w.Frames} frames, insets {w.Window.Insets.SafeArea}, the app is {Platform.AppState}");
            w.Frames = 0;
        }
    }

    static void Say(string words)
    {
        s_last.Value = words;
        Console.WriteLine("Iodine: " + words);
    }

    public static Node Build()
    {
        var window = Window.Value!;
        var ticks = Signal(0);
        var clock = Dispatcher.Current.Every(TimeSpan.FromSeconds(0.1), () => ticks.Value++);
        OnCleanup(clock.Cancel);
        return Div().SizeFull().FlexCol().Gap(12).Px(20).Children(
            Text(() => $"Window {s_windows.Value.FirstOrDefault(w => w.Window == window)?.Number}").TextSize(20).SemiBold().Heading(2),
            Text(static () => s_last.Value).SemiBold(),
            Text(t => t.Append("Drawing for ").Append(ticks.Value / 10).Append(" s")).TabularNums(),
            Text(Platform.SupportsMultipleWindows ? "The system opens several windows" : "The system opens one window"),
            Div().FlexRow().FlexWrap().Gap(8).FlexNone().Children(
                Button("Open a window", static () => Program.Open(new WindowOptions { MinimumSize = new Size(320, 400) })),
                Button("Open the Services window", static () =>
                {
                    if (s_windows.Value.FirstOrDefault(static w => w.Window.RestoreKey == "Services") is { } open)
                    {
                        open.Window.Activate();
                        return;
                    }

                    Program.Open(new WindowOptions { RestoreKey = "Services" });
                }),
                Button("Close this window", window.Close),
                Button("Close the others", () =>
                {
                    foreach (var w in s_windows.Value.Where(w => w.Window != window))
                    {
                        w.Window.Close();
                    }
                }),
                Button("Bring the first forward", static () => s_windows.Value[0].Window.Activate()),
                Button("Bring the last forward", static () => s_windows.Value[^1].Window.Activate()),
                Button("Show on another display", static () => Program.Open(new WindowOptions { ExternalDisplay = true }))),
            Text("Windows").TextSize(20).SemiBold().Heading(2),
            Div().FlexCol().Gap(4).Role(Role.List).Label("Windows").For(s_windows, static w => Text(() =>
            {
                _ = s_changes.Value;
                return w.ToString();
            }).Role(Role.ListItem).TextSize(13)));
    }

    static Node Button(string name, Action press)
    {
        s_buttons.TryAdd(name, Press);
        return Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(44).Px(14).Rounded(12).Border(1).BorderColor(static t => t.Border)
            .Bg(static t => t.Surface).Active(static s => s.Opacity(0.6f)).OnClick(_ => Press()).Child(Text(name));

        void Press()
        {
            try { press(); }
            catch (InvalidOperationException e) { Say(e.Message); }
        }
    }
}
