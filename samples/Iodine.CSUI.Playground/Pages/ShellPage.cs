using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ShellPage
{
    static ImageData? s_icon;

    /// <summary>A 32 px round icon drawn here, for the tray and notifications.</summary>
    static ImageData Icon => s_icon ??= MakeIcon(32);

    static ImageData MakeIcon(int n)
    {
        var rgba = new byte[n * n * 4];
        float r = n / 2f - 1;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f, d = MathF.Sqrt(dx * dx + dy * dy);
                float a = Math.Clamp(r - d + 0.5f, 0, 1);
                var c = Rgba.Hsl(0.62f + 0.15f * (y / (float)n), 0.7f, 0.55f);
                int i = (y * n + x) * 4;
                rgba[i] = (byte)(c.R * 255); rgba[i + 1] = (byte)(c.G * 255); rgba[i + 2] = (byte)(c.B * 255); rgba[i + 3] = (byte)(a * 255);
            }
        }

        return ImageData.FromRgba(n, n, rgba, premultiplied: false);
    }

    public static Node Build(PlaygroundApp app) => Kit.Page("Native shell",
        "What the app does with the OS around its window: the menu bar, the OS's own file dialogs, notifications and " +
        "a tray icon. These go through the platform's own controls, so they look and behave as its other apps' do.",
        Menus(app), Asked(), Windows(app), Dialogs_(app), Notify(), TrayIcon(app),
        Kit.Section("Drags between apps",
            "The Drag and drop page takes text and files dragged in from other apps, and drags text and a file out. " +
            (OperatingSystem.IsMacOS() ? "Try it with TextEdit or Finder." : "Try it with a text editor or your file manager."),
            Kit.Row(Kit.Button("Open Drag and drop", () => app.Go(Array.FindIndex(PlaygroundApp.Pages, p => p.Title == "Drag and drop"))))));

    static Node Menus(PlaygroundApp app)
    {
        var shown = Signal(false);
        var wrap = Signal(true);
        var zoom = Signal(100);
        var log = Signal("Nothing chosen yet.");
        Effect(() =>
        {
            if (!shown.Value) { app.SetExtraMenu(null); return; }
            NativeMenuItem Zoom(int z) => NativeMenuItem.Run($"{z}%", () => zoom.Value = z).Checked(() => zoom.Value == z);
            app.SetExtraMenu(new NativeMenu("Playground",
                NativeMenuItem.Run("Say Hello", () => log.Value = $"Hello, chosen at {DateTime.Now:HH:mm:ss}."),
                NativeMenuItem.Run("Word Wrap", () => wrap.Value = !wrap.Peek()).Checked(() => wrap.Value),
                NativeMenuItem.Separator(),
                Zoom(75), Zoom(100), Zoom(150),
                NativeMenuItem.Separator(),
                NativeMenuItem.Run("Reset Zoom", () => zoom.Value = 100).Enabled(() => zoom.Value != 100)
                    .Label(() => zoom.Value == 100 ? "Reset Zoom" : $"Reset Zoom from {zoom.Value}%"),
                NativeMenuItem.For("Next Page", new NextPage())));
        });
        OnCleanup(() => app.SetExtraMenu(null));

        return Kit.Section("The menu bar",
            "The View and Go menus dispatch the same actions as the keys, and show the keymap's bindings for them. " +
            "Turn on the Playground menu: its checks, enabled states and labels are read as the menu opens." +
            (OperatingSystem.IsWindows() ? " Press Alt or F10 and let go: the first title at the top of this window lights up as the key comes up. " +
                "Then the arrows move along the bar and open its menus, and Escape leaves it." : ""),
            Kit.Split(
                Kit.Column(
                    Kit.Stat("last chosen", t => t.Append(log.Value)),
                    Kit.Row(
                        Kit.Stat("word wrap", t => t.Append(wrap.Value ? "on" : "off")),
                        Kit.Stat("zoom", t => t.Append($"{zoom.Value}%")))),
                Kit.Column(Kit.Switch("Show the Playground menu", shown))));
    }

    static Node Windows(PlaygroundApp app)
    {
        var platform = app.Platform;
        if (platform == null)
        {
            return Kit.Section("Windows", "Window options need a window on screen; this one is drawn off screen.");
        }

        var placement = Signal(platform.Placement);
        var onTop = Signal(platform.AlwaysOnTop);
        var awake = Signal(false);
        void Update() => placement.Value = platform.Placement;
        platform.Moved += Update;
        platform.Resized += Update;
        platform.StateChanged += Update;
        OnCleanup(() =>
        {
            platform.Moved -= Update;
            platform.Resized -= Update;
            platform.StateChanged -= Update;
        });
        Effect(() => platform.AlwaysOnTop = onTop.Value);

        return Kit.Section("Windows",
            "A window opens at a size and place, within limits, with the OS's title bar, one the content runs under, or " +
            "none, and opaque, transparent or over the OS's material. Each window below draws its own title bar: drag it " +
            "to move the window, and double-click it to do what the OS's title bars do. Esc or Close closes it.",
            Kit.Split(
                Kit.Column(
                    Kit.Stat("this window, as it would be saved and opened again", t =>
                    {
                        var p = placement.Value;
                        t.Append($"{p.Size.Width:0}×{p.Size.Height:0} at {p.Position.X:0}, {p.Position.Y:0}, {p.State}");
                    }),
                    Kit.Row(
                        Kit.Button("Minimize", () => platform.State = WindowState.Minimized),
                        Kit.Button("Maximize or restore", () =>
                            platform.State = platform.State == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized))),
                Kit.Column(
                    Kit.Switch("Keep this window on top", onTop),
                    Kit.Switch("Keep the screen on while this page shows", awake).KeepScreenOn(() => awake.Value),
                    Kit.Row(
                        Kit.Button("Hidden title bar", () => OpenSample(platform, "Hidden title bar", new WindowOptions
                        {
                            Size = new Size(520, 320), MinimumSize = new Size(360, 220), TitleBar = TitleBarStyle.Hidden,
                        }, "The content runs under the title bar. On macOS the window's buttons stay, and the bar leaves room for them.")),
                        Kit.Button("No title bar", () => OpenSample(platform, "No title bar", new WindowOptions
                        {
                            Size = new Size(460, 280), TitleBar = TitleBarStyle.None,
                        }, "No frame at all, as a palette or a splash screen has. It still resizes from its edges.")),
                        Kit.Button("Transparent", () => OpenSample(platform, "Transparent", new WindowOptions
                        {
                            Size = new Size(460, 280), TitleBar = TitleBarStyle.None, Background = WindowBackground.Transparent,
                        }, "What is behind the window shows where it draws nothing: here, round its corners and through its translucent fill.")),
                        Kit.Button("Material", () => OpenSample(platform, "Material", new WindowOptions
                        {
                            Size = new Size(520, 320), TitleBar = TitleBarStyle.Hidden, Background = WindowBackground.Material,
                        }, "The OS's window material blurs what is behind the window, under a translucent fill."))))));
    }

    /// <summary>Opens a window of its own on the playground's thread, closed by its Close button, Esc, or the OS.</summary>
    static void OpenSample(PlatformWindow owner, string title, WindowOptions options, string note)
    {
        var window = new PlatformWindow(options with { Title = title }, owner.Text, owner.Gpu);
        var page = SignalWindow.Mount(window, () => Sample(window, title, note));
        window.Input += e =>
        {
            if (!page.Dispatch(e) && e is KeyDownEvent { Key: Key.Escape })
            {
                window.Close();
            }
        };
        window.Frame += () => page.Draw();
        window.Closed += page.Dispose;
        owner.Closed += window.Close;
    }

    static Node Sample(PlatformWindow window, string title, string note)
    {
        bool clear = window.Background != WindowBackground.Opaque, frameless = window.TitleBar == TitleBarStyle.None;
        float inset = window.WindowControls is { } c ? c.Origin.X + c.Size.Width + 16 : 16;
        return Div().SizeFull().FlexCol().Rounded(frameless ? 12 : 0).OverflowHidden()
            .Bg(t => clear ? t.Background.WithAlpha(frameless ? 0.72f : 0.45f) : t.Background)
            .Children(
                Div().MinH(40).FlexRow().ItemsCenter().Pl(inset).Pr(8).Gap(8).WindowDrag()
                    .Bg(t => clear ? Rgba.Transparent : t.Surface).BorderB(1).BorderColor(t => t.Border)
                    .Children(Text(title).SemiBold().Flex1(), Kit.Button("Close", window.Close)),
                Div().Flex1().P(20).FlexCol().Gap(10).Children(
                    Text(note),
                    Text("Drag the bar above to move the window, double-click it as you would a title bar, and press Esc to close it.")
                        .TextSm().TextColor(static t => t.TextMuted)));
    }

    static Node Dialogs_(PlaygroundApp app)
    {
        var result = Signal("No dialog opened yet.");
        var many = Signal(true);
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        async void Open()
        {
            var paths = await Dialogs.OpenFile(
                [new FileFilter("Images", "png;jpg;jpeg;gif"), new FileFilter("Text", "txt;md"), new FileFilter("Any file", "*")],
                documents + Path.DirectorySeparatorChar, many.Peek(), app.Platform);
            result.Value = paths == null ? "Cancelled." : string.Join('\n', paths);
        }

        async void Folder()
        {
            var paths = await Dialogs.OpenFolder(documents + Path.DirectorySeparatorChar, false, app.Platform);
            result.Value = paths == null ? "Cancelled." : string.Join('\n', paths);
        }

        async void Save()
        {
            var path = await Dialogs.SaveFile([new FileFilter("Text", "txt")], Path.Combine(documents, "Playground.txt"), app.Platform);
            if (path == null) { result.Value = "Cancelled."; return; }
            await File.WriteAllTextAsync(path, $"Written by the Iodine playground at {DateTime.Now}.\n");
            result.Value = "Saved " + path;
        }

        return Kit.Section("File dialogs",
            "The OS's own dialogs, as sheets on the window. Each returns a task: the code after its await runs back on " +
            "the UI thread. Save writes one line to the file you choose.",
            Kit.Split(
                Text(result).TextSm().FontMono().Selectable(),
                Kit.Column(
                    Kit.Row(Kit.Button("Open…", Open), Kit.Button("Choose a folder…", Folder), Kit.Button("Save…", Save)),
                    Kit.Switch("Open several", many))));
    }

    static Node Asked()
    {
        static string Say(bool on) => on ? "on" : "off";
        return Kit.Section("What you asked your computer for",
            "Four settings people make once, for every app, read from the OS and followed as they change. " +
            (OperatingSystem.IsWindows() ? "They are in Windows Settings, under Accessibility: Visual effects (animation and transparency), Contrast themes, and Text size."
                : OperatingSystem.IsMacOS() ? "They are in System Settings, under Accessibility: Display and Motion. macOS has no text size for every app."
                : "They are in the desktop's own settings, under Accessibility and Appearance.") +
            " The whole app follows three of them: it moves less, its text grows and its colours get more contrast. Opaque surfaces changes only what is said here.",
            Kit.Row(
                Kit.Stat("less motion", static t => t.Append(Say(Preferences.ReduceMotion))),
                Kit.Stat("more contrast", static t => t.Append(Say(Preferences.IncreaseContrast))),
                Kit.Stat("opaque surfaces", static t => t.Append(Say(Preferences.ReduceTransparency))),
                Kit.Stat("text size", static t => t.Append($"{Preferences.TextScale * 100:0}%"))),
            Text("This line grows with the text size, where the system has one."));
    }

    static Node Notify()
    {
        var log = Signal<IReadOnlyList<string>>([]);
        uint last = 0;
        void Note(string line) => log.Value = [line, .. log.Peek().Take(5)];
        Action<NotificationResponse> responded = r => Note($"#{r.Notification}: {(r.Action == NotificationResponse.Default ? "the notification itself" : r.Action)}");
        Notifications.Responded += responded;
        OnCleanup(() => Notifications.Responded -= responded);

        void Show(bool replace)
        {
            last = Notifications.Show("Playground", replace ? $"Replaced at {DateTime.Now:HH:mm:ss}" : $"Sent at {DateTime.Now:HH:mm:ss}",
                [new NotificationAction("like", "Like"), new NotificationAction("later", "Later")], Icon,
                replaces: replace ? last : 0);
            Note(last == 0 ? $"Not shown: {Notifications.LastError}" : $"#{last} shown");
        }

        return Kit.Section("Notifications",
            "Notification Center on macOS, toasts on Windows, the desktop's service on Linux. macOS shows them only " +
            "from an app bundle, so under dotnet run they fail; publish the playground (see Welcome) to try them. " +
            "When one isn't shown, the list says why." +
            (OperatingSystem.IsWindows() ? " With Do Not Disturb on, Windows puts it straight in the notification centre and tells the app it was shown." : ""),
            Kit.Split(
                Div().FlexCol().Gap(2).For(log, line => Text(line).TextSm().FontMono()),
                Kit.Column(
                    Text(() => Notifications.Supported ? "This SDL has notifications." : "This SDL lacks notifications.").TextSm(),
                    Kit.Row(
                        Kit.Button("Ask permission", () => Note(Notifications.RequestPermission() ? "Permission granted" : "Permission refused or unknown")),
                        Kit.Primary("Show", () => Show(false)),
                        Kit.Button("Replace the last", () => Show(true)),
                        Kit.Button("Remove the last", () => Note(Notifications.Remove(last) ? $"#{last} removed" : "Nothing removed"))))));
    }

    static Node TrayIcon(PlaygroundApp app)
    {
        Tray? tray = null;
        var on = Signal(false);
        var paused = Signal(false);
        var clicks = Signal(0);
        Effect(() =>
        {
            if (on.Value && tray == null)
            {
                tray = Tray.Create(Icon, "Iodine Playground", new NativeMenu("Playground",
                    NativeMenuItem.Run("Count a Click", () => clicks.Value++)
                        .Label(() => $"Count a Click ({clicks.Value} so far)"),
                    NativeMenuItem.Run("Pause Sync", () => paused.Value = !paused.Peek()).Checked(() => paused.Value),
                    NativeMenuItem.For("Next Page", new NextPage()),
                    NativeMenuItem.Separator(),
                    NativeMenuItem.Run("Remove the Icon", () => on.Value = false)), target: app.Window);
            }
            else if (!on.Value && tray != null)
            {
                tray.Dispose();
                tray = null;
            }
        });
        OnCleanup(() => { tray?.Dispose(); tray = null; });

        return Kit.Section("Tray icon",
            "An icon in the menu bar's status area, with a menu of the same items as the menu bar's. A tray menu opens " +
            "without telling the app, so its labels and checks follow signals through effects. The icon goes when you " +
            "leave this page.",
            Kit.Split(
                Kit.Row(
                    Kit.Stat("clicks from the tray", t => t.Append(clicks.Value)),
                    Kit.Stat("sync", t => t.Append(paused.Value ? "paused" : "running"))),
                Kit.Column(Kit.Switch("Show the tray icon", on), Kit.Switch("Pause sync", paused))));
    }
}
