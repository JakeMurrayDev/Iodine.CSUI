using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Iodine.CSUI.Testing;

/// <summary>Runs a named sequence of test actions on a fresh thread and reports each completed or failing step.</summary>
/// <remarks>Use stable, non-sensitive identifiers. Reports omit labels, input text, clipboard data and exception messages.
/// Keep each action deterministic and create all window state in the factory each time.</remarks>
public sealed class TestScenario
{
    readonly List<Watch> _watches = [];
    readonly string _name;
    readonly List<(string Name, Action<TestWindow> Run)> _steps = [];

    /// <summary>Initializes a new instance of the <see cref="TestScenario"/> class.</summary>
    /// <param name="name">A stable scenario identifier.</param>
    public TestScenario(string name) => _name = Identifier(name);

    static string Identifier(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 80 ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
        {
            throw new ArgumentException("Iodine: Use 1 to 80 ASCII letters, digits, dots, underscores or hyphens.", nameof(name));
        }
        return name;
    }

    /// <summary>Gets or sets a value indicating whether to read the accessibility tree at each checkpoint.</summary>
    /// <value>By default, <see langword="false"/>. Reading the tree may run application code and allocate.</value>
    public bool IncludeAccessibility { get; set; }

    /// <summary>Includes a named node and selected ancestors at each checkpoint.</summary>
    /// <param name="name">A unique, non-sensitive alias shared by both runs.</param>
    /// <param name="resolve">Returns the current handle, or the default handle when absent. Runs outside reactive tracking.</param>
    /// <param name="depth">How many parents to include, from zero to eight.</param>
    /// <param name="itemKey">An optional non-sensitive numeric key for the current logical item.</param>
    /// <returns>This scenario.</returns>
    public TestScenario WatchNode(string name, Func<Node> resolve, int depth = 3, Func<long>? itemKey = null)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        if (depth is < 0 or > 8) { throw new ArgumentOutOfRangeException(nameof(depth), "Iodine: Depth must be from zero to eight."); }
        if (_watches.Count >= 32 || _watches.Any(w => w.Name == name))
        {
            throw new ArgumentException("Iodine: Use at most 32 distinct node aliases.", nameof(name));
        }
        _watches.Add(new Watch(Identifier(name), resolve, depth, itemKey));
        return this;
    }

    /// <summary>Adds an action or assertion. Recording stops after the first action that throws.</summary>
    /// <param name="name">A stable step identifier.</param>
    /// <param name="action">The action to run on the window's thread.</param>
    /// <returns>This scenario.</returns>
    public TestScenario Step(string name, Action<TestWindow> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_steps.Count >= 1024) { throw new InvalidOperationException("Iodine: A scenario holds at most 1024 steps."); }
        _steps.Add((Identifier(name), action));
        return this;
    }

    /// <summary>Runs the scenario and delivers a JSON report before rethrowing a step failure.</summary>
    /// <param name="open">Creates a new window that the scenario disposes.</param>
    /// <param name="report">Receives the report on the calling thread.</param>
    public void Run(Func<TestWindow> open, Action<string> report) => Execute(open, report, null);

    /// <summary>Reruns the recorded prefix of this scenario with a fresh window and manual clock.</summary>
    /// <param name="open">Creates the window from the same fixture data.</param>
    /// <param name="previous">A JSON report from this scenario. Only matching registered actions can run.</param>
    /// <param name="report">Receives the new report before a step failure is rethrown.</param>
    public void Replay(Func<TestWindow> open, string previous, Action<string> report)
    {
        ArgumentNullException.ThrowIfNull(previous);
        if (previous.Length > 16 * 1024 * 1024) { throw new ArgumentException("Iodine: Report too large.", nameof(previous)); }
        using var document = JsonDocument.Parse(previous);
        var root = document.RootElement;
        var steps = root.GetProperty("steps");
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("scenario").GetString() != _name ||
            steps.GetArrayLength() > _steps.Count || steps.GetArrayLength() == 0 ||
            steps.EnumerateArray().Where((step, i) => step.GetProperty("index").GetInt32() != i ||
                step.GetProperty("name").GetString() != _steps[i].Name).Any())
        {
            throw new ArgumentException("Iodine: The report does not match this scenario.", nameof(previous));
        }
        Execute(open, report, root);
    }

    void Execute(Func<TestWindow> open, Action<string> report, JsonElement? previous)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(report);
        if (_steps.Count == 0) { throw new InvalidOperationException("Iodine: Add a step before running a scenario."); }
        var result = TestWindow.Run(() =>
        {
            var before = Live.Read();
            var capture = Capture(open, previous);
            capture.Data.BeforeOpen = before;
            capture.Data.AfterClose = Live.Read();
            return capture;
        });
        report(JsonSerializer.Serialize(result.Data, ReportJson.Default.ScenarioData));
        result.Error?.Throw();
    }

    (ScenarioData Data, ExceptionDispatchInfo? Error) Capture(Func<TestWindow> open, JsonElement? previous)
    {
        using var w = open();
        var size = w.Host.LogicalSize;
        float scale = w.Host.ScaleFactor;
        if (previous is { } old && (old.GetProperty("width").GetSingle() != size.Width ||
            old.GetProperty("height").GetSingle() != size.Height || old.GetProperty("scale").GetSingle() != scale))
        {
            throw new ArgumentException("Iodine: The replay viewport or scale differs from the report.", nameof(previous));
        }

        int count = previous?.GetProperty("steps").GetArrayLength() ?? _steps.Count;
        var data = new ScenarioData(1, _name, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(), size.Width, size.Height, scale, []);
        var events = new InputBuffer();
        w.Window.Root.OnWindowPointer(events.Pointer).OnWindowFocus(events.Focus);
        var before = IncludeAccessibility ? w.Window.Accessibility() : null;
        long start = w.Dispatcher.Now;
        int thread = Environment.CurrentManagedThreadId;
        var messages = new List<string>();
        int lost = 0, boxBudget = 1024;
        void Message(DiagnosticMessage message)
        {
            if (Environment.CurrentManagedThreadId != thread) { return; }
            if (messages.Count < 16) { messages.Add(message.Origin.ToString()); }
            else { lost++; }
        }

        Diagnostics.Message += Message;
        try
        {
            for (int index = 0; index < count; index++)
            {
                var step = _steps[index];
                messages.Clear();
                lost = 0;
                events.Reset();
                long runs = UI.FramesRun, draws = UI.FramesDrawn;
                ExceptionDispatchInfo? failure = null;
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                try { step.Run(w); }
                catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                long drawn = UI.FramesDrawn - draws;
                var stats = w.Window.LastStats;
                var viewport = w.Host.LogicalSize;
                var record = new StepData(index, step.Name, failure != null,
                    Stopwatch.GetElapsedTime(start, w.Dispatcher.Now).TotalMilliseconds,
                    viewport.Width, viewport.Height, w.Pointer.X, w.Pointer.Y, Handle.Of(w.Focused),
                    events.Copy(), events.Lost, UI.FramesRun - runs, drawn,
                    drawn == 0 ? null : new DrawData(stats.LayoutMs, stats.PaintMs, stats.Quads),
                    w.Window.LayoutProblem != null, [.. messages], lost, bytes, Live.Read());
                data.Steps.Add(record);
                try
                {
                    using var scope = Reactive.UntrackScope();
                    if (before != null)
                    {
                        var tree = w.Window.Accessibility();
                        record.Access = new AccessDelta(tree.Count, tree.ChangedSince(before).Count,
                            before.All.Count(n => tree.Find(n.Node) == null), tree.Focus?.Role.ToString());
                        before = tree;
                    }
                    foreach (var watch in _watches)
                    {
                        if (boxBudget == 0) { record.DroppedWatches++; continue; }
                        record.Nodes.Add(watch.Read(w.Window.Root, before, ref boxBudget));
                    }
                }
                catch (Exception error)
                {
                    record.ObservationFailed = true;
                    failure ??= ExceptionDispatchInfo.Capture(error);
                }
                if (failure != null) { return (data, failure); }
            }
            return (data, null);
        }
        finally { Diagnostics.Message -= Message; }
    }

    sealed class InputBuffer
    {
        readonly InputData[] _items = new InputData[32];
        int _count;

        internal int Lost => Math.Max(0, _count - _items.Length);
        internal void Reset() => _count = 0;
        internal InputData[] Copy() => _items[..Math.Min(_items.Length, _count)];

        internal void Pointer(WindowPointerEvent e) =>
            Add(new InputData(e.Phase switch
            {
                PointerPhase.Down => "down",
                PointerPhase.Up => "up",
                PointerPhase.Move => "move",
                _ => "leave"
            }, Handle.Of(e.Target), Handle.Of(e.BlockedBy), e.Position.X, e.Position.Y));

        internal void Focus(Node n) => Add(new InputData("focus", Handle.Of(n), null, null, null));

        void Add(InputData item)
        {
            if (_count < _items.Length) { _items[_count] = item; }
            _count++;
        }
    }
}

internal readonly record struct Handle(int Slot, int Generation)
{
    internal static Handle? Of(Node node) => node.Id == 0 ? null : new Handle(node.Id, node.Gen);
}

internal readonly record struct InputData(string Kind, Handle? Target, Handle? BlockedBy, float? X, float? Y);
internal sealed record AccessDelta(int Count, int Changed, int Removed, string? FocusRole);
internal sealed record DrawData(double LayoutMs, double PaintMs, int Quads);
internal sealed record StepData(int Index, string Name, bool Failed, double TimeMs, float Width, float Height,
    float X, float Y, Handle? Focus, InputData[] Events, int DroppedEvents, long Attempts, long Drawn,
    DrawData? Frame, bool LayoutProblem, string[] Diagnostics, int DroppedDiagnostics, long AllocatedBytes, Live Live)
{
    public List<Selection> Nodes { get; } = [];
    public int DroppedWatches { get; set; }
    public AccessDelta? Access { get; set; }
    public bool ObservationFailed { get; set; }
}

internal sealed record ScenarioData(int Schema, string Scenario, string Runtime, string OS, string Arch,
    float Width, float Height, float Scale, List<StepData> Steps)
{
    public Live BeforeOpen { get; set; }
    public Live AfterClose { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(ScenarioData))]
internal partial class ReportJson : JsonSerializerContext;
