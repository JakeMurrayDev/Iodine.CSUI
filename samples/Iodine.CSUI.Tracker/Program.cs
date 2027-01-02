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
            using var app = new TrackerApp(
                root => SignalWindow.Open(new WindowOptions { Title = "Tracker", Size = new Size(1320, 860) }, _ => root(), text), store,
                close: Platform.Quit,
                openWindow: static (a, id) => new IssueWindow(a, id));
            var window = app.Window.PlatformWindow!;
            window.CloseRequested += app.RequestClose;
            Platform.QuitRequested += app.RequestClose;
            var check = smoke ? new Checks(app, window) : null;
            check?.Start();
            Platform.Run();
            result = check?.Result ?? 0;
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
    public IssueWindow(TrackerApp app, int id)
    {
        var issue = app.Store.Peek(id)!;
        Window = SignalWindow.Open(new WindowOptions { Title = issue.Key + " — " + issue.Title, Size = new Size(560, 760) }, _ => IssueEditor.Window(app, id));
        Window.Keymap = TrackerApp.Keys(new Keymap());
        Window.PlatformWindow!.Closed += () => app.WindowClosed(id);
    }

    public SignalWindow Window { get; }

    public void Focus() => Window.PlatformWindow!.Activate();

    public void Close() => Window.PlatformWindow!.Close();
}
