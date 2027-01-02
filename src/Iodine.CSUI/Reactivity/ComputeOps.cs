using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Storage the graph trims and counts along with its own arrays.</summary>
internal interface ITrimmable
{
    /// <summary>The bytes its arrays hold, used or not.</summary>
    long ReservedBytes { get; }

    /// <summary>Give back what lies above what is in use.</summary>
    void TrimExcess();
}

/// <summary>A source made of several graph records (one per key) that must forget a key when it is released.</summary>
internal interface IKeyedSource
{
    /// <summary>Nothing observes the key any more. <paramref name="slot"/> is what its owner put in the node's Slot.</summary>
    void Release(int slot);
}

internal enum NodeKind : byte { Free, Owner, Effect, Memo, Source }

/// <summary>How a computation runs, per kind and type: one shared instance per closed generic type.</summary>
internal abstract class ComputeOps
{
    static readonly Lock s_lock = new();
    static ComputeOps[] s_table = new ComputeOps[64];
    static int s_count = 1;

    /// <summary>The stable identifier of this <see cref="ComputeOps"/> singleton.</summary>
    internal readonly ushort Id;

    protected ComputeOps()
    {
        lock (s_lock)
        {
            if (s_count >= ushort.MaxValue)
            {
                throw new InvalidOperationException("Iodine: too many distinct computation operation types.");
            }

            if (s_count == s_table.Length)
            {
                var next = new ComputeOps[s_table.Length * 2];
                Array.Copy(s_table, next, s_table.Length);
                Volatile.Write(ref s_table, next);
            }

            Id = (ushort)s_count;
            s_table[s_count++] = this;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ComputeOps? ById(ushort id) => id == 0 ? null : s_table[id];

    /// <summary>Run the user function; return true if the node's value changed (memos only).</summary>
    public abstract bool Execute(Graph g, int node);

    /// <summary>Release typed storage when the node is disposed.</summary>
    public virtual void Release(Graph g, int node) { }

    /// <summary>For tools: what the computation is ("effect", "binding", "text", "memo").</summary>
    public virtual string Kind => "effect";

    /// <summary>For tools: whether the computation writes to the UI node in its record's Slot and Aux.</summary>
    public virtual bool BindsNode => false;

    /// <summary>For tools: the computation's value, if it keeps one.</summary>
    public virtual string? Describe(Graph g, int node) => null;
}

internal sealed class EffectOps : ComputeOps
{
    public static readonly EffectOps Instance = new();
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        Unsafe.As<Action>(g.FnUnsafe(node))!();
        return false;
    }
}

/// <summary>An effect that follows one signal: its action, in the record's Target, runs with nothing following what it reads.</summary>
internal sealed class WatchSignalOps<T> : ComputeOps
{
    public static readonly WatchSignalOps<T> Instance = new();
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        var action = Unsafe.As<Action<T>>(g.TargetUnsafe(node))!;
        var value = Unsafe.As<Signal<T>>(g.FnUnsafe(node))!.Read(g);
        g.Listener = 0;
        action(value);
        return false;
    }
}

/// <summary>As <see cref="WatchSignalOps{T}"/>, for what a function reads.</summary>
internal sealed class WatchOps<T> : ComputeOps
{
    public static readonly WatchOps<T> Instance = new();
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        var action = Unsafe.As<Action<T>>(g.TargetUnsafe(node))!;
        var value = Unsafe.As<Func<T>>(g.FnUnsafe(node))!();
        g.Listener = 0;
        action(value);
        return false;
    }
}

internal sealed class BindOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        var compute = Unsafe.As<Func<T>>(g.FnUnsafe(node))!;
        var target = Unsafe.As<TTarget>(g.TargetUnsafe(node))!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, compute());
        return false;
    }
}

internal sealed class BindSignalOps<TTarget, T> : ComputeOps where TTarget : class
{
    public static readonly BindSignalOps<TTarget, T> Instance = new();
    public override string Kind => "binding";
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        var source = Unsafe.As<Signal<T>>(g.FnUnsafe(node))!;
        var target = Unsafe.As<TTarget>(g.TargetUnsafe(node))!;
        var apply = Unsafe.As<Action<TTarget, T>>(g.ApplyOf(node));
        apply(target, source.Value);
        return false;
    }
}

/// <summary>A binding whose target is a UI node handle, kept as two ints in the effect's record.</summary>
internal sealed class NodeBindOps<T> : ComputeOps
{
    public static readonly NodeBindOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var compute = Unsafe.As<Func<T>>(g.FnUnsafe(node))!;
        var apply = Unsafe.As<Action<Node, T>>(g.TargetUnsafe(node))!;
        var value = compute();
        if (ui.Tree.IsLive(slot, gen))
        {
            apply(new Node(ui, slot, gen), value);
        }

        return false;
    }
}

/// <summary>A binding whose target is a UI node handle and whose function takes a state, kept in the record's Target.</summary>
internal sealed class NodeStateBindOps<TState> : ComputeOps where TState : class
{
    public static readonly NodeStateBindOps<TState> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var apply = Unsafe.As<Action<Node, TState>>(g.FnUnsafe(node))!;
        apply(new Node(ui, n.Slot, n.Aux), Unsafe.As<TState>(g.TargetUnsafe(node))!);
        return false;
    }
}

internal sealed class NodeTextOps : ComputeOps
{
    public static readonly NodeTextOps Instance = new();
    public override string Kind => "text";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        ui.WriteText(new Node(ui, n.Slot, n.Aux), Unsafe.As<Action<TextBuilder>>(g.FnUnsafe(node))!);
        return false;
    }
}

internal sealed class NodeBindSignalOps<T> : ComputeOps
{
    public static readonly NodeBindSignalOps<T> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var source = Unsafe.As<Signal<T>>(g.FnUnsafe(node))!;
        var apply = Unsafe.As<Action<Node, T>>(g.TargetUnsafe(node))!;
        apply(new Node(ui, n.Slot, n.Aux), source.Read(g));
        return false;
    }
}

internal sealed class NodeBindTextSignalOps : ComputeOps
{
    public static readonly NodeBindTextSignalOps Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        var source = Unsafe.As<Signal<string>>(g.FnUnsafe(node))!;
        ui.SetText(new Node(ui, n.Slot, n.Aux), source.Read(g));
        return false;
    }
}

internal sealed class SelectorColorBinding<TKey>(Selector<TKey> selector, Rgba selected, Rgba otherwise) where TKey : notnull
{
    public readonly Selector<TKey> Selector = selector;
    public readonly Rgba Selected = selected;
    public readonly Rgba Otherwise = otherwise;
}

internal sealed class NodeBindIntSelectorBgOps : ComputeOps
{
    public static readonly NodeBindIntSelectorBgOps Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux, key = n.Arg;
        var b = Unsafe.As<SelectorColorBinding<int>>(g.FnUnsafe(node))!;
        var color = b.Selector.IsSelected(key) ? b.Selected : b.Otherwise;
        if (ui.Tree.IsLive(slot, gen))
        {
            ui.SetBackground(new Node(ui, slot, gen), color);
        }

        return false;
    }
}

internal sealed class NodeBindSelectorBgOps<TKey> : ComputeOps where TKey : notnull
{
    public static readonly NodeBindSelectorBgOps<TKey> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var key = g.Store<TKey>().Values[n.Arg];
        var b = Unsafe.As<SelectorColorBinding<TKey>>(g.FnUnsafe(node))!;
        var color = b.Selector.IsSelected(key) ? b.Selected : b.Otherwise;
        if (ui.Tree.IsLive(slot, gen))
        {
            ui.SetBackground(new Node(ui, slot, gen), color);
        }

        return false;
    }

    public override void Release(Graph g, int node) => g.Store<TKey>().Free(g.Nodes[node].Arg);
}

internal sealed class NodeStateBgOps<TState> : ComputeOps where TState : class
{
    public static readonly NodeStateBgOps<TState> Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var compute = Unsafe.As<Func<TState, Rgba>>(g.FnUnsafe(node))!;
        var state = Unsafe.As<TState>(g.TargetUnsafe(node))!;
        var color = compute(state);
        if (ui.Tree.IsLive(slot, gen))
        {
            ui.SetBackground(new Node(ui, slot, gen), color);
        }

        return false;
    }
}

internal sealed class NodeStateBoolOps : ComputeOps
{
    public static readonly NodeStateBoolOps Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var states = (NodeStates)n.Arg;
        bool on = Unsafe.As<Func<bool>>(g.FnUnsafe(node))!();
        if (ui.Tree.IsLive(slot, gen))
        {
            ui.SetComponentStates(new Node(ui, slot, gen), states, on ? states : NodeStates.None);
        }

        return false;
    }
}

internal sealed class NodeStateMaskOps : ComputeOps
{
    public static readonly NodeStateMaskOps Instance = new();
    public override string Kind => "binding";
    public override bool BindsNode => true;
    public override bool Execute(Graph g, int node)
    {
        g.EffectRuns++;
        ref var n = ref g.Nodes[node];
        var ui = g.Ui!;
        if (!ui.Tree.IsLive(n.Slot, n.Aux))
        {
            return false;
        }

        int slot = n.Slot, gen = n.Aux;
        var mask = (NodeStates)n.Arg;
        var value = Unsafe.As<Func<NodeStates>>(g.FnUnsafe(node))!();
        if (ui.Tree.IsLive(slot, gen))
        {
            ui.SetComponentStates(new Node(ui, slot, gen), mask, value & mask);
        }

        return false;
    }
}

internal sealed class MemoOps<T> : ComputeOps
{
    public static readonly MemoOps<T> Instance = new();
    public override string Kind => "memo";

    public override string? Describe(Graph g, int node) =>
        g.Nodes[node].HasValue ? GraphNotes.Format(g.Store<T>().Values[g.Nodes[node].Slot]) : "not read yet";

    public override bool Execute(Graph g, int node)
    {
        var v = Unsafe.As<Func<T>>(g.FnUnsafe(node))!();
        var store = g.Store<T>();
        int slot = g.Nodes[node].Slot;
        ref var current = ref store.Values[slot];
        if (g.Nodes[node].HasValue)
        {
            var eq = g.TargetOf(node) as IEqualityComparer<T>;
            if (eq is null ? EqualityComparer<T>.Default.Equals(v, current) : eq.Equals(v, current))
            {
                return false;
            }
        }
        current = v;
        g.Nodes[node].HasValue = true;
        return true;
    }

    public override void Release(Graph g, int node) => g.Store<T>().Free(g.Nodes[node].Slot);
}
