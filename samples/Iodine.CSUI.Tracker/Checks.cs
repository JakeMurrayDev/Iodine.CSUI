using System.Diagnostics;
using System.Globalization;
using System.Text;
using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tracker;

/// <summary>
/// The tracker checking itself: <c>--smoke</c> drives it in a real window, through the same input a person gives, and
/// <c>--soak</c> opens, uses and closes it offscreen for as long as asked, and checks nothing grows.
/// </summary>
sealed class Checks(TrackerApp app, PlatformWindow window)
{
    readonly List<string> _failed = [];
    readonly Queue<(string Name, Action Step)> _steps = new();

    /// <summary>Gets what the process returns: 0 once every check held.</summary>
    public int Result { get; private set; } = 1;

    void Check(string what, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what + (ok || detail.Length == 0 ? "" : ": " + detail));
        if (!ok)
        {
            _failed.Add(what);
        }
    }

    void Key(Key key, Modifiers modifiers = Modifiers.None) => app.Window.Dispatch(new KeyDownEvent(key, modifiers));

    void Type(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            app.Window.Dispatch(new TextInputEvent(rune));
        }
    }

    void Then(string name, Action step) => _steps.Enqueue((name, step));

    // A click at the middle of a node, as the pointer gives it: a list takes focus from a click, not from code.
    static void Click(SignalWindow window, Node node)
    {
        var at = node.WindowPosition;
        var box = node.Layout;
        var middle = new Point(at.X + box.Width / 2, at.Y + box.Height / 2);
        window.Dispatch(new MouseMoveEvent(middle));
        window.Dispatch(new MouseDownEvent(middle, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(middle, MouseButton.Left));
    }

    public void Start()
    {
        var toggle = PlatformConventions.Current.ToggleModifier;
        int id = 0;
        Then("the inbox lists every issue", () => Check("the inbox lists every issue", app.Visible.Peek().Count == app.Store.Live, $"{app.Visible.Peek().Count} of {app.Store.Live}"));
        Then("pick a row by keys", () =>
        {
            Click(app.Window, app.List.RowOf(app.Visible.Peek()[0].Id));
            Key(Iodine.CSUI.Key.Down);
            Key(Iodine.CSUI.Key.Down);
        });
        Then("one issue is picked", () =>
        {
            id = app.Shown;
            Check("the keys pick one issue, and the detail shows it", app.Selection.Count == 1 && id != 0);
            Key(Iodine.CSUI.Key.F2);
        });
        Then("rename it in its row", () => Type(" (smoke)"));
        Then("keep the rename as a draft", () =>
        {
            Key(Iodine.CSUI.Key.Enter);
            Check("a rename typed in a row is a draft, not saved", app.Drafts.IsDirty(id) && app.Store.Peek(id)!.Title.EndsWith("(smoke)", StringComparison.Ordinal) == false);
            app.Sort.Value = SortBy.Title;
            app.Filter.Value = "caret";
        });
        Then("sort and filter", () =>
        {
            Check("a filter narrows the inbox", app.Visible.Peek().Count < app.Store.Live);
            app.Filter.Value = "";
            app.Sort.Value = SortBy.Updated;
            app.Rows.ScrollToIndex(app.Visible.Peek().Count - 1);
        });
        Then("scroll back", () =>
        {
            app.Rows.ScrollToIndex(0);
            Check("the draft outlives sorting, filtering and scrolling", app.Drafts.IsDirty(id));
            Key(Iodine.CSUI.Key.D2, toggle);
        });
        Then("the board", () =>
        {
            Check("the board shows the cycle", app.View.Peek() == TrackerView.Board);
            Key(Iodine.CSUI.Key.D1, toggle);
            app.OpenWindow(id);
        });
        Then("a second window", () => Check("the issue opens in a window of its own", app.Elsewhere.Contains(id)));
        Then("close the second window", () =>
        {
            app.CloseWindowOf(id);
        });
        Then("the second window closed", () =>
        {
            Check("closing it brings the issue back to the main window", !app.Elsewhere.Contains(id));
            if (OperatingSystem.IsMacOS())
            {
                string tree = window.NativeAccessibilityTree(400) ?? "";
                Check("VoiceOver's view of the window names the inbox and its rows", tree.Contains("Issues", StringComparison.Ordinal) && tree.Contains("TRK-", StringComparison.Ordinal), tree.Length > 300 ? tree[..300] : tree);
            }

            app.RequestClose();
        });
        Then("veto the close", () =>
        {
            Check("closing over a draft asks first", app.AskingToClose && !app.Closed);
            Key(Iodine.CSUI.Key.Escape);
        });
        Then("still open", () =>
        {
            Check("Cancel keeps the app open with the draft", !app.AskingToClose && !app.Closed && app.Drafts.IsDirty(id));
            app.Revert(id);
            app.RequestClose();

            // Closing quits the run loop, so no later step would run: the last check is made here.
            Check("with nothing unsaved it closes without asking", app.Closed);
            Result = _failed.Count == 0 ? 0 : 1;
            Console.WriteLine(_failed.Count == 0 ? "smoke: every check held" : $"smoke: {_failed.Count} failed");
        });

        var timer = default(TimerHandle);
        timer = Dispatcher.Current.Every(TimeSpan.FromMilliseconds(120), () =>
        {
            if (_steps.Count == 0)
            {
                timer.Cancel();
                return;
            }

            var (name, step) = _steps.Dequeue();
            try
            {
                step();
            }
            catch (Exception e)
            {
                Check(name, false, e.ToString());
                _steps.Clear();
                Result = 1;
                window.Close();
                Platform.Quit();
            }

            window.RequestFrame();
        });
    }

    // ---- the soak ----

    /// <summary>
    /// Opens the tracker offscreen, uses it and closes it again and again for <paramref name="minutes"/>: renames,
    /// typing in the description, sorting and filtering, the board, a second window, copy and paste, a save, a revert.
    /// Fails unless managed memory, resident memory and the live node counts end where they started.
    /// </summary>
    public static int Soak(TextSystem text, double minutes, int issues)
    {
        int result = 1;
        var thread = new Thread(() => result = SoakHere(text, minutes, issues), 16 << 20);
        thread.Start();
        thread.Join();
        return result;
    }

    record struct Sample(int Cycle, double Seconds, long Managed, long Resident, int UiNodes, int GraphNodes, long Reserved);

    static Sample Measure(int cycle, Stopwatch clock)
    {
        UI.TrimExcess();
        Reactive.TrimExcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return new Sample(cycle, clock.Elapsed.TotalSeconds, GC.GetTotalMemory(true), Environment.WorkingSet,
            UI.LiveCounts.Nodes, Reactive.LiveCounts.Nodes, UI.ReservedBytes);
    }

    static int SoakHere(TextSystem text, double minutes, int issues)
    {
        Dispatcher.Current.UseManualTime();
        using var gpu = GpuContext.CreateHeadless();
        using var store = IssueStore.Open(null, issues, 1);
        var clock = Stopwatch.StartNew();
        var rng = new Random(1);
        var samples = new List<Sample>();
        int cycle = 0;
        Sample? baseline = null;
        while (clock.Elapsed.TotalMinutes < minutes || cycle < 40)
        {
            Cycle(gpu, text, store, rng);
            cycle++;
            if (cycle == 20)
            {
                baseline = Measure(cycle, clock);
                samples.Add(baseline.Value);
            }
            else if (cycle > 20 && cycle % 100 == 0)
            {
                samples.Add(Measure(cycle, clock));
            }
        }

        var end = Measure(cycle, clock);
        samples.Add(end);
        var b = baseline!.Value;
        double mb = 1024 * 1024;
        var table = new StringBuilder();
        table.AppendLine("| cycle | minutes | managed MB | resident MB | UI nodes | graph nodes | reserved MB |");
        table.AppendLine("|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var x in samples)
        {
            table.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {x.Cycle} | {x.Seconds / 60:0.0} | {x.Managed / mb:0.0} | {x.Resident / mb:0.0} | {x.UiNodes} | {x.GraphNodes} | {x.Reserved / mb:0.0} |"));
        }

        Console.Write(table);
        bool flat = end.UiNodes == b.UiNodes && end.GraphNodes == b.GraphNodes
            && end.Managed - b.Managed < 8 * mb && end.Resident - b.Resident < 96 * mb;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"soak: {cycle} cycles in {clock.Elapsed.TotalMinutes:0.0} min; managed {(end.Managed - b.Managed) / mb:+0.00;-0.00} MB, resident {(end.Resident - b.Resident) / mb:+0.0;-0.0} MB, UI nodes {b.UiNodes} → {end.UiNodes}, graph nodes {b.GraphNodes} → {end.GraphNodes}: {(flat ? "flat" : "GREW")}"));
        return flat ? 0 : 1;
    }

    sealed class OffscreenWindow : IIssueWindow
    {
        readonly HeadlessHost _host;
        readonly TrackerApp _app;
        readonly int _id;
        bool _closed;

        public OffscreenWindow(TrackerApp app, int id, GpuContext gpu, TextSystem text)
        {
            _app = app;
            _id = id;
            _host = new HeadlessHost(gpu, text, new Size(560, 760), 2);
            Window = SignalWindow.Mount(_host, () => IssueEditor.Window(app, id));
        }

        public SignalWindow Window { get; }

        public void Focus()
        {
        }

        public void Close()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            Window.Dispose();
            _host.Dispose();
            _app.WindowClosed(_id);
        }
    }

    static void Cycle(GpuContext gpu, TextSystem text, IssueStore store, Random rng)
    {
        using var host = new HeadlessHost(gpu, text, new Size(1320, 860), 2);
        var windows = new List<OffscreenWindow>();
        var app = new TrackerApp(host, store, () => { }, (a, id) =>
        {
            var w = new OffscreenWindow(a, id, gpu, text);
            windows.Add(w);
            return w;
        });
        void Frame(int ms = 16)
        {
            Dispatcher.Current.AdvanceTime(TimeSpan.FromMilliseconds(ms));
            app.Window.Draw();
            foreach (var w in windows)
            {
                w.Window.Draw();
            }
        }

        void Key(Key key, Modifiers modifiers = Modifiers.None)
        {
            app.Window.Dispatch(new KeyDownEvent(key, modifiers));
            Frame();
        }

        void Type(string s)
        {
            foreach (var rune in s.EnumerateRunes())
            {
                app.Window.Dispatch(new TextInputEvent(rune));
            }

            Frame();
        }

        Frame();
        int at = rng.Next(200);
        app.Rows.ScrollToIndex(at);
        Frame();
        Click(app.Window, app.List.RowOf(app.Visible.Peek()[at].Id));
        Frame();
        Key(Iodine.CSUI.Key.Down, Modifiers.Shift);
        Key(Iodine.CSUI.Key.Up);
        int id = app.Shown;
        Key(Iodine.CSUI.Key.F2);
        Type(" soak");
        Key(Iodine.CSUI.Key.Enter);
        if (id == 0 || !app.Drafts.IsDirty(id))
        {
            throw new InvalidOperationException("soak: the rename typed in a row made no draft, so the cycle no longer exercises what it should");
        }

        app.Sort.Value = (SortBy)rng.Next(4);
        Frame();
        app.Filter.Value = "the";
        Frame();
        app.Filter.Value = "";
        app.Rows.ScrollToIndex(rng.Next(app.Visible.Peek().Count));
        Frame();
        app.Rows.ScrollToIndex(0);
        Frame();
        app.View.Value = TrackerView.Board;
        Frame();
        app.View.Value = TrackerView.Inbox;
        Frame();
        if (id != 0 && store.Peek(id) is { } original)
        {
            app.OpenWindow(id);
            Frame();
            app.CloseWindowOf(id);
            Frame();
            _ = app.Save(id);
            Frame(400);
            store.Put(original);
            Frame();
        }

        app.Copy();
        app.Paste();
        Frame();
        var made = app.Selection.ToImmutableArray();
        store.Delete(made);
        Frame();
        app.Dispose();
    }
}
