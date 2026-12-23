using System.Diagnostics;
using System.Globalization;

using Iodine.CSUI.Rendering;
using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// The app used offscreen for as long as asked, checking that nothing grows: <c>--soak MINUTES</c>. One window stays open
/// all along. Each round chooses commits, scrolls, searches, leaves a long diff half read, edits a file, stages it, takes it
/// back and commits it there, and opens and closes a second window. The repository is made for this in the temporary folder, and deleted at the end.
/// </summary>
sealed class Soak
{
    const int Commits = 20_000;
    const double Megabyte = 1e6;

    static readonly TimeSpan s_longest = TimeSpan.FromSeconds(60);

    readonly TextSystem _text;
    readonly GpuContext _gpu;
    readonly string _folder;
    readonly Random _random = new(1);

    /// <summary>How many commits the repository had, the first of which has the long diff.</summary>
    int _commits;

    Soak(TextSystem text, GpuContext gpu, string folder) => (_text, _gpu, _folder) = (text, gpu, folder);

    /// <summary>Runs the soak on a thread of its own, as it waits for git.</summary>
    /// <returns>0 if memory and the counts of live nodes stayed where they were.</returns>
    public static int Run(TextSystem text, TimeSpan length)
    {
        string folder = Path.Combine(Path.GetTempPath(), "iodine-fathom-soak-" + Environment.ProcessId);
        int result = 1;
        try
        {
            TestRepository.Make(folder, Commits, bigLines: 20_000);
            var thread = new Thread(() =>
            {
                using var gpu = GpuContext.CreateHeadless();
                result = new Soak(text, gpu, folder).Go(length);
                Dispatcher.Current.Shutdown();
            }, 16 << 20);
            thread.Start();
            thread.Join();
        }
        finally
        {
            Checks.Delete(folder);
        }

        return result;
    }

    sealed class Page : IDisposable
    {
        readonly HeadlessHost _host;
        readonly SignalWindow _window;

        public Page(Soak soak)
        {
            _host = new HeadlessHost(soak._gpu, soak._text, new Size(1280, 820), 2);
            Workspace = new Workspace(new Opening(soak._folder));
            _window = SignalWindow.Mount(_host, () => new RepositoryView(Workspace).Build());
            Workspace.Start(_window);
        }

        public Workspace Workspace { get; }

        /// <summary>Lets the app work, a frame at a time, until something holds.</summary>
        public void Until(string what, Func<bool> holds)
        {
            var waiting = Stopwatch.StartNew();
            while (!holds())
            {
                if (waiting.Elapsed > s_longest)
                {
                    throw new TimeoutException("soak: not within " + s_longest + ": " + what);
                }

                Frame();
                Thread.Sleep(1);
            }

            Frame();
        }

        public void Frame()
        {
            Dispatcher.Current.RunDue();
            _window.Draw();
        }

        public void Dispose()
        {
            Workspace.Dispose();
            _window.Dispose();
            _host.Dispose();
        }
    }

    record struct Sample(double Minutes, int Rounds, int Commits, long Objects, long Resident, int Nodes, int Graph);

    Sample Take(Stopwatch clock, int rounds, int commits)
    {
        UI.TrimExcess();
        Reactive.TrimExcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        // what is free inside the heap is used again, and comes and goes with where a collection happens to find things
        var heap = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return new Sample(clock.Elapsed.TotalMinutes, rounds, commits, heap.HeapSizeBytes - heap.FragmentedBytes, Environment.WorkingSet, UI.LiveCounts.Nodes, Reactive.LiveCounts.Nodes);
    }

    int Go(TimeSpan length)
    {
        const int WarmUp = 10;
        using var kept = new Page(this);
        Whole(kept);
        _commits = kept.Workspace.History.Read;
        var samples = new List<Sample>();
        var clock = Stopwatch.StartNew();
        int round = 0;
        var next = TimeSpan.Zero;
        while (clock.Elapsed < length || round < WarmUp + 2)
        {
            Round(kept, round++);
            if (round >= WarmUp && clock.Elapsed >= next)
            {
                samples.Add(Take(clock, round, kept.Workspace.History.Read));
                next = clock.Elapsed + (length / 12);
            }
        }

        samples.Add(Take(clock, round, kept.Workspace.History.Read));
        var (first, last) = (samples[0], samples[^1]);
        Console.WriteLine("| minutes | rounds | commits | MB of objects | MB resident | UI nodes | graph nodes |");
        Console.WriteLine("|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var x in samples)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {x.Minutes:N1} | {x.Rounds:N0} | {x.Commits:N0} | {x.Objects / Megabyte:N1} | {x.Resident / Megabyte:N0} | {x.Nodes:N0} | {x.Graph:N0} |"));
        }

        // the commits made are listed, and each takes room
        double grown = (last.Objects - first.Objects - ((last.Commits - first.Commits) * 200.0)) / Megabyte, resident = (last.Resident - first.Resident) / Megabyte;
        bool flat = grown < 2 && resident < 64 && last.Nodes <= first.Nodes * 1.1 && last.Graph <= first.Graph * 1.1;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"soak: {round:N0} rounds in {clock.Elapsed.TotalMinutes:N1} min; objects {Math.Round(grown, 1):+0.0;-0.0;0} MB, resident {Math.Round(resident):+0;-0;0} MB: {(flat ? "flat" : "GREW")}"));
        return flat ? 0 : 1;
    }

    static void Whole(Page page) =>
        page.Until("the history is whole", () => page.Workspace is { Opened.Value: true, History: { Read: >= Commits, Reading.Value: false }, Changes.Known.Value: true });

    void Round(Page kept, int round)
    {
        var (history, changes) = (kept.Workspace.History, kept.Workspace.Changes);
        for (int i = 0; i < 4; i++)
        {
            int row = _random.Next(history.Read);
            history.PointAt(row);
            string? hash = history.Selected;
            history.Table.Layout!.ScrollToIndex(row, ScrollAlign.Center);
            kept.Until("a commit's diff shows", () => history.Details.Peek()?.Hash == hash && (history.Files.Files.Count == 0 || history.Diff is { Read: > 0, Reading.Value: false }));
        }

        history.Query.Value = round % 2 == 0 ? "frame timer" : "reyes";
        kept.Until("the search ends with some of the commits", () => !history.Searching.Peek() && history.Rows.Count > 0 && history.Rows.Count < history.Read);
        history.Query.Value = "";
        kept.Until("every commit is listed again", () => history.Rows.Count == history.Read);

        // the page is left while a long diff is half read
        history.PointAt(history.Read - _commits);
        kept.Until("the long diff begins", () => history.Diff is { Read: > 1_000 });
        kept.Workspace.Page.Value = Fathom.Page.Changes;
        File.WriteAllText(Path.Combine(_folder, "Soak.cs"), string.Create(CultureInfo.InvariantCulture, $"class Round{round};\n"));
        kept.Until("the edited file shows by itself", () => changes.Unstaged.Files.Any(static f => f.Path == "Soak.cs"));
        changes.StageAll();
        kept.Until("everything is staged", () => changes.Unstaged.Files.Count == 0);
        changes.UnstageAll();
        kept.Until("nothing is staged", () => changes.Staged.Files.Count == 0);
        changes.Unstaged.PointAt("Soak.cs");
        changes.StageChosen();
        kept.Until("the file is staged", () => changes.Staged.Files.Count == 1);
        changes.Message.Value = "Round " + round.ToString(CultureInfo.InvariantCulture);
        int before = history.Read;
        changes.Commit();
        kept.Until("the commit is made and listed", () => changes.Staged.Files.Count == 0 && history.Read == before + 1 && !history.Reading.Peek());

        using (var second = new Page(this))
        {
            Whole(second);
        }

        // each round ends the same way, for what is counted between them
        kept.Workspace.Page.Value = Fathom.Page.History;
        kept.Frame();
        history.PointAt(0);
        history.Table.Layout!.ScrollToIndex(0);
        string? newest = history.Selected;
        kept.Until("the newest commit's diff shows", () => history.Diff.Commit == newest && history.Diff is { Read: > 0, Reading.Value: false });
        for (int i = 0; i < 20; i++)
        {
            kept.Frame();
        }
    }
}
