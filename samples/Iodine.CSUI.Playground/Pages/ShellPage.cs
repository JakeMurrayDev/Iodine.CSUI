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
        Menus(app), Dialogs_(app), Notify(), TrayIcon(app),
        Kit.Section("Drags between apps",
            "The Services page's board takes text and files dragged in from other apps, and its cards drag out of the " +
            "window as text. Try it with TextEdit or Finder.",
            Kit.Row(Kit.Button("Open the board", () => app.Go(Array.FindIndex(PlaygroundApp.Pages, p => p.Title == "Services"))))));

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
            "Turn on the Playground menu: its checks, enabled states and labels are read as the menu opens.",
            Kit.Split(
                Kit.Column(
                    Kit.Stat("last chosen", t => t.Append(log.Value)),
                    Kit.Row(
                        Kit.Stat("word wrap", t => t.Append(wrap.Value ? "on" : "off")),
                        Kit.Stat("zoom", t => t.Append($"{zoom.Value}%")))),
                Kit.Column(Kit.Switch("Show the Playground menu", shown))));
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
            Note(last == 0 ? $"Not shown: {Notifications.LastError ?? "no reason given"}" : $"#{last} shown");
        }

        return Kit.Section("Notifications",
            "Notification Center on macOS, toasts on Windows, the desktop's service on Linux. macOS shows them only " +
            "from an app bundle, so under dotnet run they fail; publish the playground (see Welcome) to try them.",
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
