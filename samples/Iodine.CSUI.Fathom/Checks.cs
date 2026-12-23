using System.Diagnostics;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// The app checking itself in real windows, through the input a person gives: <c>--smoke</c>. It works in repositories it
/// makes for this in the temporary folder, and deletes them at the end.
/// </summary>
sealed class Checks : IDisposable
{
    static readonly TimeSpan s_longest = TimeSpan.FromSeconds(15);

    readonly App _app;
    readonly string _folder = Path.Combine(Path.GetTempPath(), "iodine-fathom-smoke-" + Environment.ProcessId);
    readonly Queue<(string What, Func<bool> Holds, Action? Then)> _steps = new();
    readonly Stopwatch _waiting = new();
    int _failed;

    public Checks(App app)
    {
        _app = app;
        TestRepository.Make(First, 400, seed: 1, bigLines: 2000);
        TestRepository.Make(Second, 60, seed: 2, bigLines: 50);
    }

    string First => Path.Combine(_folder, "first");

    string Second => Path.Combine(_folder, "second");

    /// <summary>What the process returns: 0 once every check held.</summary>
    public int Result { get; private set; } = 1;

    Workspace? Of(string folder) => _app.Windows.FirstOrDefault(w => w.Workspace is { } workspace && Path.GetFileName(workspace.Repository.Root) == Path.GetFileName(folder))?.Workspace;

    SignalWindow PageOf(string folder) => _app.Windows.First(w => w.Workspace == Of(folder)).Page;

    static void Press(SignalWindow window, Key key, Modifiers modifiers = Modifiers.None) => window.Dispatch(new KeyDownEvent(key, modifiers));

    /// <summary>Waits until something holds, and then goes on.</summary>
    void Until(string what, Func<bool> holds, Action? then = null) => _steps.Enqueue((what, holds, then));

    public void Start()
    {
        var command = PlatformConventions.Current.ToggleModifier;
        int commits = 0;
        Until("the first window is the one that opens a repository", () => _app.Windows is [{ Workspace: null }], () => _app.Open(First));
        Until("the repository's window takes its place", () => _app.Windows is [{ Workspace: not null }]);
        Until("the history is listed", () => Of(First) is { History: { Read: > 400, Reading.Value: false } }, () => commits = Of(First)!.History.Read);
        Until("the newest commit's diff shows", () => Of(First)!.History.Diff is { Read: > 1000, Reading.Value: false }, () => Press(PageOf(First), Key.D1, command));
        Until("the changes show", () => Of(First) is { Page.Value: Page.Changes, Changes: { Known.Value: true, Diff.Read: > 0 } }, () => File.WriteAllText(Path.Combine(First, "Smoke.cs"), "class Smoke;\n"));
        Until("a file made by another program shows by itself", () => Of(First)!.Changes.Unstaged.Files.Any(static f => f.Path == "Smoke.cs"), () => Of(First)!.Changes.StageAll());
        Until("everything is staged", () => Of(First)!.Changes is { Unstaged.Files.Count: 0, Staged.Files.Count: > 3 }, () =>
        {
            Of(First)!.Changes.Message.Value = "Smoke";
            Press(PageOf(First), Key.Enter, command);
        });
        Until("the commit is made and listed", () => Of(First) is { Changes: { Count: 0, Message.Value: "" }, History: { Reading.Value: false } history } && history.Read == commits + 1, () => _app.Open(Second));
        Until("a second repository has a window of its own", () => _app.Windows.Count == 2 && Of(Second) is { History: { Read: > 60, Reading.Value: false } }, () => _app.Open(Second));
        Until("a repository that is open isn't opened again", () => _app.Windows.Count == 2, () => Press(PageOf(Second), Key.W, command));
        Until("closing a window leaves the other", () => _app.Windows.Count == 1 && Of(First) is not null, () =>
        {
            if (OperatingSystem.IsMacOS())
            {
                string tree = _app.Windows[0].Platform.NativeAccessibilityTree(600) ?? "";
                Say("VoiceOver is given the sidebar and the lists", tree.Contains("Repository", StringComparison.Ordinal) && tree.Contains("Not Staged", StringComparison.Ordinal), tree.Length > 400 ? tree[..400] : tree);
            }

            Result = _failed == 0 ? 0 : 1;
            Console.WriteLine(_failed == 0 ? "smoke: every check held" : $"smoke: {_failed} failed");

            // the app ends with its last window
            Press(PageOf(First), Key.W, command);
        });

        var timer = default(TimerHandle);
        _waiting.Start();
        timer = Dispatcher.Current.Every(TimeSpan.FromMilliseconds(50), () =>
        {
            if (_steps.Count == 0)
            {
                timer.Cancel();
                return;
            }

            var (what, holds, then) = _steps.Peek();
            bool held = holds();
            if (!held && _waiting.Elapsed < s_longest)
            {
                return;
            }

            _steps.Dequeue();
            Say(what, held, "it didn't within " + s_longest);
            _waiting.Restart();
            if (held)
            {
                then?.Invoke();
                return;
            }

            // what comes next builds on it
            _steps.Clear();
            Platform.Quit();
        });
    }

    void Say(string what, bool ok, string detail)
    {
        Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what + (ok ? "" : ": " + detail));
        _failed += ok ? 0 : 1;
    }

    public void Dispose() => Delete(_folder);

    /// <summary>Deletes a folder with a repository in it.</summary>
    public static void Delete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        // git makes its objects read-only, which stops Windows from deleting them
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }
}
