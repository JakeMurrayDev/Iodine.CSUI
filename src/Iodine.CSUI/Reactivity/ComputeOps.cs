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
        Unsafe.As<Action>(g.Nodes[node].Fn)!();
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
        ref var n = ref g.Nodes[node];
        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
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
        ref var n = ref g.Nodes[node];
        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var target = Unsafe.As<TTarget>(n.Target)!;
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
        var compute = Unsafe.As<Func<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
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

        var apply = Unsafe.As<Action<Node, TState>>(n.Fn)!;
        apply(new Node(ui, n.Slot, n.Aux), Unsafe.As<TState>(n.Target)!);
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

        ui.WriteText(new Node(ui, n.Slot, n.Aux), Unsafe.As<Action<TextBuilder>>(n.Fn)!);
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

        var source = Unsafe.As<Signal<T>>(n.Fn)!;
        var apply = Unsafe.As<Action<Node, T>>(n.Target)!;
        apply(new Node(ui, n.Slot, n.Aux), source.Read(g));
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
        var v = Unsafe.As<Func<T>>(g.Nodes[node].Fn)!();
        var store = g.Store<T>();
        int slot = g.Nodes[node].Slot;
        ref var current = ref store.Values[slot];
        if (g.Nodes[node].HasValue)
        {
            var eq = g.Nodes[node].Target as IEqualityComparer<T>;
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
