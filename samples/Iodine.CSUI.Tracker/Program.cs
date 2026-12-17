// The tracker: Iodine.CSUI's reference app. 100,000 issues kept locally, a journal of what was saved, an inbox to sort,
// filter and pick from with keys, rich text, a form that checks titles against the store, a board, and windows of
// their own.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Tracker
//
//   --data DIR        where the journal lives (default: the user's local app data, "Iodine Tracker")
//   --issues N        how many issues a new store is seeded with (default 100000)
//   --seed N          the seed a new store is made from (default 1)
//   --smoke           drives the app in a real window, checks what it should, and quits: 0 if all held
//   --soak MINUTES    opens, uses and closes the app offscreen until the time is up: 0 if memory stayed flat

using Iodine.CSUI;
using Iodine.CSUI.Tracker;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        int issues = int.TryParse(Arg("--issues"), out int n) ? n : 100_000;
        int seed = int.TryParse(Arg("--seed"), out int s) ? s : 1;
        var text = TextSystem.CreateDefault();

        if (Arg("--soak") is { } minutes)
        {
            return Checks.Soak(text, double.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture), issues);
        }

        bool smoke = args.Contains("--smoke");
        string data = Arg("--data") ?? (smoke
            ? Path.Combine(Path.GetTempPath(), "iodine-tracker-smoke-" + Environment.ProcessId)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Iodine Tracker"));

        int result;
        using (var store = IssueStore.Open(data, issues, seed))
        {
            using var window = new PlatformWindow("Tracker", 1320, 860, text);
            TrackerApp? app = null;
            app = new TrackerApp(window, store,
                close: () =>
                {
                    window.Close();
                    Platform.Quit();
                },
                openWindow: (a, id) => new IssueWindow(a, id, text, window));
            window.Input += e => app.Window.Dispatch(e);
            window.Frame += () => app.Window.Draw();
            window.CloseRequested += app.RequestClose;
            Platform.QuitRequested += app.RequestClose;
            var check = smoke ? new Checks(app, window) : null;
            check?.Start();
            window.Run();
            result = check?.Result ?? 0;
            app.Dispose();
        }

        if (smoke && Arg("--data") is null)
        {
            Directory.Delete(data, recursive: true);
        }

        return result;
    }
}

/// <summary>An issue open in a platform window of its own.</summary>
sealed class IssueWindow : IIssueWindow
{
    readonly PlatformWindow _platform;
    readonly SignalWindow _window;

    public IssueWindow(TrackerApp app, int id, TextSystem text, PlatformWindow main)
    {
        var issue = app.Store.Peek(id)!;
        _platform = new PlatformWindow(issue.Key + " — " + issue.Title, 560, 760, text, main.Gpu);
        _window = SignalWindow.Mount(_platform, () => IssueEditor.Window(app, id));
        _window.Keymap = TrackerApp.Keys(new Keymap());
        _platform.Input += e => _window.Dispatch(e);
        _platform.Frame += () => _window.Draw();
        _platform.Closed += () =>
        {
            _window.Dispose();
            app.WindowClosed(id);
            Platform.Post(_platform.Dispose);
        };
    }

    public SignalWindow Window => _window;

    public void Focus() => _platform.Activate();

    public void Close() => _platform.Close();
}
