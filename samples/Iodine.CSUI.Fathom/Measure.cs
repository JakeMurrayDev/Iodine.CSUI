using System.Diagnostics;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// How long a repository takes to show, counted from the start of the process: <c>--measure FOLDER</c>. A time is taken
/// once the frame that shows it has been handed to the display.
/// </summary>
sealed class Measure(App app, string folder)
{
    readonly List<(string What, double Ms)> _times = [];
    readonly Queue<(string What, Func<bool> Shown)> _wanted = new();

    /// <summary>What the process returns: 0 once everything has shown.</summary>
    public int Result { get; private set; } = 1;

    static double SinceStart => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;

    public bool Start()
    {
        double main = SinceStart;
        if (app.Open(folder) is { } problem)
        {
            Console.Error.WriteLine(problem);
            return false;
        }

        _times.Add(("Main runs", main));
        var workspace = app.Windows[0].Workspace!;
        var (history, diff) = (workspace.History, workspace.History.Diff);
        _wanted.Enqueue(("the window shows", static () => true));
        _wanted.Enqueue(("the first commits show", () => history.Read > 0));
        _wanted.Enqueue(("the newest commit's diff shows its first lines", () => diff.Read > 0));
        _wanted.Enqueue(("the diff is whole", () => diff.Read > 0 && !diff.Reading.Peek()));
        _wanted.Enqueue(("the history is whole", () => history.Read > 0 && !history.Reading.Peek()));
        app.Windows[0].Platform.Frame += () =>
        {
            for (int left = _wanted.Count; left > 0; left--)
            {
                var (what, shown) = _wanted.Dequeue();
                if (shown())
                {
                    _times.Add((what, SinceStart));
                }
                else
                {
                    _wanted.Enqueue((what, shown));
                }
            }

            if (_wanted.Count == 0 && Result != 0)
            {
                Result = 0;
                Report(workspace);
            }
        };
        return true;
    }

    void Report(Workspace workspace)
    {
        foreach (var (what, ms) in _times.OrderBy(static t => t.Ms))
        {
            Console.WriteLine($"{ms,8:N0} ms  {what}");
        }

        GC.Collect();
        Console.WriteLine($"{workspace.History.Read,8:N0} commits, {workspace.History.Diff.Read:N0} lines of diff");
        Console.WriteLine($"{GC.GetTotalMemory(true) / 1e6,8:N0} MB of objects, {Environment.WorkingSet / 1e6:N0} MB resident");
        Platform.Quit();
    }
}
