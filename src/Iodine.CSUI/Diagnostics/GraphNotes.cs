using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>A signal, seen by tools through its graph node: what it holds, and its type.</summary>
internal interface IDescribedSource
{
    string Describe();
    string TypeName { get; }
}

/// <summary>
/// What the reactive graph tells tools beyond what it needs to run: names an app gives with <c>Named</c>, always; and,
/// only while a thread's graph records (a <see cref="DevTools"/> window is open on that thread, or <c>IODINE_DEVTOOLS=1</c>
/// was set at start), the file and line each signal, memo and effect was made at, and how often each computation has run.
/// With recording off, a computation's run pays one test of a field of its graph, and a signal made one test of a static.
/// </summary>
internal sealed class GraphNotes
{
    /// <summary>Whether any thread's graph records: a quick test before asking this thread's.</summary>
    internal static bool Recording;
    /// <summary><c>IODINE_DEVTOOLS</c> as read: 0 not read yet, 1 off, 2 on from the start.</summary>
    static int s_environment;

    /// <summary>The DevTools windows open, on any thread.</summary>
    static int s_open;

    /// <summary>Whether graphs record from when they are made: <c>IODINE_DEVTOOLS=1</c>.</summary>
    internal static bool RecordingFromStart()
    {
        if (s_environment == 0)
        {
            s_environment = Environment.GetEnvironmentVariable("IODINE_DEVTOOLS") == "1" ? 2 : 1;
            if (s_environment == 2)
            {
                Recording = true;
            }
        }
        return s_environment == 2;
    }

    /// <summary>A DevTools window opened on <paramref name="g"/>'s thread: it records until the last such closes.</summary>
    internal static void Opened(Graph g)
    {
        Interlocked.Increment(ref s_open);
        Recording = true;
        g.DevToolsOpen++;
        g.Records = true;
    }

    internal static void Closed(Graph g)
    {
        if (--g.DevToolsOpen == 0 && s_environment != 2)
        {
            g.Records = false;
        }

        if (Interlocked.Decrement(ref s_open) == 0 && s_environment != 2)
        {
            Recording = false;
        }
    }

    internal struct Note
    {
        public int Gen;
        public string? File;
        public int Line;
        public string? Name;
    }

    (int Gen, int Runs)[] _runs = [];
    readonly Dictionary<int, Note> _notes = new();

    internal void Ran(int id, int gen)
    {
        if (id >= _runs.Length)
        {
            Array.Resize(ref _runs, Math.Max(256, Math.Max(id + 1, _runs.Length * 2)));
        }

        ref var r = ref _runs[id];
        if (r.Gen != gen)
        {
            r = (gen, 0);
        }

        r.Runs++;
    }

    internal long ReservedBytes => (long)_runs.Length * 2 * sizeof(int);

    /// <summary>Give back the run counts kept for records at or above <paramref name="top"/>, which no longer exist.</summary>
    internal void TrimExcess(int top)
    {
        int cap = top <= 1 ? 0 : Math.Max(256, top);
        if (cap < _runs.Length)
        {
            Array.Resize(ref _runs, cap);
        }
    }

    internal int Runs(int id, int gen) => id < _runs.Length && _runs[id].Gen == gen ? _runs[id].Runs : 0;

    internal void Made(int id, int gen, string file, int line)
    {
        ref var n = ref CollectionsMarshal.GetValueRefOrAddDefault(_notes, id, out _);
        if (n.Gen != gen)
        {
            n = new Note { Gen = gen };
        }

        n.File = file.Length > 0 ? file : null;
        n.Line = line;
    }

    internal void Name(int id, int gen, string name)
    {
        ref var n = ref CollectionsMarshal.GetValueRefOrAddDefault(_notes, id, out _);
        if (n.Gen != gen)
        {
            n = new Note { Gen = gen };
        }

        n.Name = name;
    }

    internal bool TryGet(int id, int gen, out Note note) => _notes.TryGetValue(id, out note) && note.Gen == gen;

    /// <summary>Notes of nodes since freed, dropped when a tool asks (a node's slot and generation tell).</summary>
    internal void Prune(Graph g)
    {
        if (_notes.Count == 0)
        {
            return;
        }

        List<int>? dead = null;
        foreach (var (id, note) in _notes)
        {
            if (!g.IsLive(id, note.Gen))
            {
                (dead ??= new()).Add(id);
            }
        }

        if (dead != null)
        {
            foreach (int id in dead)
            {
                _notes.Remove(id);
            }
        }
    }

    internal sealed class SignalNote
    {
        public string? File;
        public int Line;
        public string? Name;
    }

    static readonly ConditionalWeakTable<object, SignalNote> s_signals = new();

    internal static void SignalMade(object signal, string file, int line)
    {
        var note = s_signals.GetOrCreateValue(signal);
        note.File = file.Length > 0 ? file : null;
        note.Line = line;
    }

    internal static void SignalNamed(object signal, string name) => s_signals.GetOrCreateValue(signal).Name = name;

    internal static SignalNote? SignalNoteOf(object signal) => s_signals.TryGetValue(signal, out var n) ? n : null;

    /// <summary>A value as a tool shows it: through its own <c>ToString</c>, called without boxing, cut to 60 characters.</summary>
    internal static string Format<T>(T value)
    {
        string text;
        if (!typeof(T).IsValueType)
        {
            object? o = Unsafe.As<T, object?>(ref value);
            if (o is null)
            {
                return "null";
            }

            text = o switch
            {
                string s => "\"" + s + "\"",
                System.Collections.ICollection c => $"{c.Count} item{(c.Count == 1 ? "" : "s")}",
                _ => o.ToString() ?? "",
            };
        }
        else
        {
            if (typeof(T) == typeof(bool))
            {
                return Unsafe.As<T, bool>(ref value) ? "true" : "false";
            }

            if (typeof(T) == typeof(bool?))
            {
                return Unsafe.As<T, bool?>(ref value) is { } b ? b ? "true" : "false" : "null";
            }

            text = value!.ToString() ?? "";
            if (text.Length == 0 && Nullable.GetUnderlyingType(typeof(T)) != null)
            {
                return "null";
            }
        }
        text = text.ReplaceLineEndings("⏎");
        return text.Length > 60 ? text[..59] + "…" : text;
    }

    /// <summary>A type's name as written in C#, roughly: keywords for the common ones, generic arguments by name.</summary>
    internal static string TypeName<T>() => TypeNames<T>.Name;

    static class TypeNames<T>
    {
        internal static readonly string Name = Of(typeof(T));
    }

    static string Of(Type t)
    {
        if (t == typeof(int))
        {
            return "int";
        }

        if (t == typeof(bool))
        {
            return "bool";
        }

        if (t == typeof(string))
        {
            return "string";
        }

        if (t == typeof(float))
        {
            return "float";
        }

        if (t == typeof(double))
        {
            return "double";
        }

        if (t == typeof(long))
        {
            return "long";
        }

        string name = ShortName(t);
        int tick = name.IndexOf('`');
        if (tick < 0)
        {
            return name;
        }

        var args = t.GenericTypeArguments;
        return args.Length == 0 ? name[..tick] : $"{name[..tick]}<{string.Join(", ", args.Select(Of))}>";
    }

    static string ShortName(Type t)
    {
        string full = t.ToString();
        int bracket = full.IndexOf('[');
        if (bracket >= 0)
        {
            full = full[..bracket];
        }

        int dot = full.LastIndexOfAny(['.', '+']);
        return dot < 0 ? full : full[(dot + 1)..];
    }

    /// <summary>"File.cs:42" from a full path and a line, or null.</summary>
    internal static string? Site(string? file, int line) => file is null ? null : $"{Path.GetFileName(file)}:{line}";
}

/// <summary>A graph node as a tool holds it: its slot and generation, so a freed one is told apart.</summary>
internal readonly record struct GraphItem(int Id, int Gen);

/// <summary>What tools ask the graph: the bindings writing to a UI node, what a computation reads and who reads it, and how each is named.</summary>
internal static class GraphQuery
{
    internal static bool IsLive(Graph g, GraphItem item) => g.IsLive(item.Id, item.Gen);

    /// <summary>The bindings that write to UI node <paramref name="ui"/>, oldest first: a scan of the graph, for a tool that asks now and then.</summary>
    internal static void BindingsOf(Graph g, int ui, int uiGen, List<GraphItem> into)
    {
        for (int id = 1, end = g.NodeLimit; id < end; id++)
        {
            ref var n = ref g.Nodes[id];
            if (n.Kind == NodeKind.Effect && n.Slot == ui && n.Aux == uiGen && ComputeOps.ById(n.OpsId) is { BindsNode: true })
            {
                into.Add(new(id, n.Gen));
            }
        }
    }

    /// <summary>What <paramref name="id"/> read on its last run, in the order it read them.</summary>
    internal static void Reads(Graph g, int id, List<GraphItem> into)
    {
        for (int l = g.Nodes[id].DepsHead; l != 0; l = g.Links[l].NextDep)
        {
            int d = g.Links[l].Dep;
            into.Add(new(d, g.Nodes[d].Gen));
        }
    }

    /// <summary>The computations that read <paramref name="id"/>.</summary>
    internal static void ReadBy(Graph g, int id, List<GraphItem> into)
    {
        for (int l = g.Nodes[id].SubsHead; l != 0; l = g.Links[l].NextSub)
        {
            int s = g.Links[l].Sub;
            into.Add(new(s, g.Nodes[s].Gen));
        }
    }

    internal static string Kind(Graph g, int id)
    {
        ref var n = ref g.Nodes[id];
        return n.Kind switch
        {
            NodeKind.Source => g.FnOf(id) is IKeyedSource ? "selector key" : "signal",
            NodeKind.Memo or NodeKind.Effect => ComputeOps.ById(n.OpsId)!.Kind,
            NodeKind.Owner => "owner",
            _ => "freed",
        };
    }

    /// <summary>The name given with <c>Named</c>, if any.</summary>
    internal static string? Name(Graph g, int id)
    {
        ref var n = ref g.Nodes[id];
        if (n.Kind == NodeKind.Source)
        {
            return g.FnOf(id) is { } s ? GraphNotes.SignalNoteOf(s)?.Name : null;
        }

        return g.Notes is { } notes && notes.TryGet(id, n.Gen, out var note) ? note.Name : null;
    }

    /// <summary>Where it was made, as "File.cs:42", if that was recorded.</summary>
    internal static string? Site(Graph g, int id)
    {
        ref var n = ref g.Nodes[id];
        if (n.Kind == NodeKind.Source)
        {
            return g.FnOf(id) is { } s && GraphNotes.SignalNoteOf(s) is { } sn ? GraphNotes.Site(sn.File, sn.Line) : null;
        }

        return g.Notes is { } notes && notes.TryGet(id, n.Gen, out var note) ? GraphNotes.Site(note.File, note.Line) : null;
    }

    /// <summary>Its name, else where it was made, else what it is.</summary>
    internal static string Label(Graph g, int id) => Name(g, id) ?? Site(g, id) ?? Kind(g, id);

    /// <summary>The value a signal holds or a memo keeps, as text; null for what keeps none.</summary>
    internal static string? Value(Graph g, int id)
    {
        ref var n = ref g.Nodes[id];
        return n.Kind switch
        {
            NodeKind.Source => (g.FnOf(id) as IDescribedSource)?.Describe(),
            NodeKind.Memo => ComputeOps.ById(n.OpsId)!.Describe(g, id),
            _ => null,
        };
    }

    /// <summary>A signal's value type, by name.</summary>
    internal static string? TypeOf(Graph g, int id) => g.Nodes[id].Kind == NodeKind.Source ? (g.FnOf(id) as IDescribedSource)?.TypeName : null;

    /// <summary>How often it has run while recording.</summary>
    internal static int Runs(Graph g, int id) => g.Notes?.Runs(id, g.Nodes[id].Gen) ?? 0;

    /// <summary>The UI node a binding writes to, or (0, 0).</summary>
    internal static (int Id, int Gen) Target(Graph g, int id)
    {
        ref var n = ref g.Nodes[id];
        return n.Kind == NodeKind.Effect && ComputeOps.ById(n.OpsId) is { BindsNode: true } ? (n.Slot, n.Aux) : (0, 0);
    }
}
