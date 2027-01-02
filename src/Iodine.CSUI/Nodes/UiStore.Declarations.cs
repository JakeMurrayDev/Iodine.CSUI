using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>One binding a node declared, with the properties it still sets: a later declaration takes its own away.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct Declaration
{
    public Declared Properties;

    /// <summary>The binding's graph record and its generation. The record is 0 in a free entry.</summary>
    public int Binding, Gen;

    /// <summary>The node's next declaration, or the next free entry.</summary>
    public int Next;
}

/// <summary>
/// The last declaration of a property on a node replaces the one before it. A node keeps a list of the bindings it
/// declared; a plain value needs no entry, since it only has to remove the bindings of what it sets.
/// </summary>
internal sealed partial class UiStore
{
    readonly NativeBuffer<Declaration> _declarations = new(64);
    int _declarationTop = 1, _freeDeclaration, _liveDeclarations;

    /// <summary>Declare properties kept in a node's style, and get the style to write them in.</summary>
    internal ref Style DeclareStyle(Node n, Declared properties)
    {
        int id = Check(n);
        ref var ui = ref Ui[id];
        if (ui.Background != 0 || (ui.Flags & (UiFlags.OwnBackground | UiFlags.OwnTextColor)) != 0)
        {
            ReplaceStyle(n, properties);
        }

        if ((properties & Declared.Hidden) != 0)
        {
            Hides(id);
        }

        return ref MutableStyle(id);
    }

    /// <summary>Declare properties kept elsewhere than in a node's style, before they are written.</summary>
    internal void Declare(Node n, Declared properties)
    {
        if (FirstDeclaration(Check(n)) != 0 && !Rerunning(n))
        {
            Replace(n, properties);
        }
    }

    /// <summary>Declare properties as a binding.</summary>
    internal void Declare<T>(Node n, Declared properties, Func<T> compute, Action<Node, T> apply)
    {
        Replace(n, properties);
        Keep(n, properties, Reactive.Bind(n, compute, apply));
    }

    /// <summary>Declare properties as a binding straight to a signal.</summary>
    internal void Declare<T>(Node n, Declared properties, Signal<T> source, Action<Node, T> apply)
    {
        Replace(n, properties);
        Keep(n, properties, Reactive.Bind(n, source, apply));
    }

    /// <summary>Declare properties as a binding that reads what it writes from <paramref name="state"/>.</summary>
    internal void Declare<TState>(Node n, Declared properties, TState state, Action<Node, TState> apply) where TState : class
    {
        Replace(n, properties);
        Keep(n, properties, Reactive.Bind(n, state, apply));
    }

    /// <summary>Declare properties as a background binding to a selector key.</summary>
    internal void DeclareSelectorBg<TKey>(Node n, Selector<TKey> selector, TKey key, Rgba selected, Rgba otherwise)
        where TKey : notnull
    {
        Replace(n, Declared.Background);
        Keep(n, Declared.Background, Reactive.BindSelectorBg(n, selector, key, selected, otherwise));
    }

    /// <summary>Declare properties as a background binding computed from <paramref name="state"/>.</summary>
    internal void DeclareStateBg<TState>(Node n, TState state, Func<TState, Rgba> color) where TState : class
    {
        Replace(n, Declared.Background);
        Keep(n, Declared.Background, Reactive.BindStateBg(n, state, color));
    }

    /// <summary>A plain value is about to go in the style: a colour kept beside the style would hide it.</summary>
    void ReplaceStyle(Node n, Declared properties)
    {
        if (Rerunning(n))
        {
            return;
        }

        Replace(n, properties);
        ref var ui = ref Ui[n.Id];
        if ((properties & Declared.Background) != 0 && (ui.Flags & UiFlags.OwnBackground) != 0)
        {
            int slot = ui.Background;
            ui.Background = _slotDeclarations[slot];
            ui.Flags &= ~UiFlags.OwnBackground;
            FreeBackground(slot);
        }

        if ((properties & Declared.TextColor) != 0 && (ui.Flags & UiFlags.OwnTextColor) != 0)
        {
            FreeBackground(ui.TextColor);
            ui.TextColor = 0;
            ui.Flags &= ~UiFlags.OwnTextColor;
        }
    }

    /// <summary>
    /// Whether a binding of the node is running again. What it writes then is no new declaration: a later one may have
    /// been made since. Its first run is part of declaring it.
    /// </summary>
    bool Rerunning(Node n)
    {
        int running = Graph.CurrentOwner;
        if (running == 0 || running == Graph.Starting)
        {
            return false;
        }

        ref var r = ref Graph.Nodes[running];
        return r.Kind == NodeKind.Effect && r.Slot == n.Id && r.Aux == n.Gen && ComputeOps.ById(r.OpsId) is { BindsNode: true };
    }

    /// <summary>The node's first declaration, or 0. It is kept where the slot of the node's own background would be, or with that slot.</summary>
    ref int FirstDeclaration(int id)
    {
        ref var ui = ref Ui[id];
        return ref (ui.Flags & UiFlags.OwnBackground) != 0 ? ref _slotDeclarations[ui.Background] : ref ui.Background;
    }

    /// <summary>Take <paramref name="properties"/> from the bindings that set them, and dispose those left with none.</summary>
    void Replace(Node n, Declared properties)
    {
        while (TakeReplaced(Check(n), properties, out var replaced))
        {
            Graph.Dispose(replaced.Binding, replaced.Gen);
        }
    }

    /// <summary>One at a time: disposing a binding runs its cleanups, which can declare something themselves.</summary>
    bool TakeReplaced(int id, Declared properties, out Declaration replaced)
    {
        ref int at = ref FirstDeclaration(id);
        while (at != 0)
        {
            ref var d = ref _declarations[at];
            d.Properties &= ~properties;
            if (d.Properties == 0)
            {
                replaced = d;
                int entry = at;
                at = d.Next;
                FreeDeclaration(entry);
                return true;
            }

            at = ref d.Next;
        }

        replaced = default;
        return false;
    }

    void Keep(Node n, Declared properties, Effect binding)
    {
        if (!Tree.IsLive(n.Id, n.Gen) || !Graph.IsLive(binding.Id, binding.Gen))
        {
            return;
        }

        int entry = _freeDeclaration;
        if (entry != 0)
        {
            _freeDeclaration = _declarations[entry].Next;
        }
        else
        {
            if (_declarationTop == _declarations.Length)
            {
                _declarations.Resize(_declarations.Length + _declarations.Length / 2);
            }

            entry = _declarationTop++;
        }

        _liveDeclarations++;
        ref int first = ref FirstDeclaration(n.Id);
        _declarations[entry] = new Declaration { Properties = properties, Binding = binding.Id, Gen = binding.Gen, Next = first };
        first = entry;
    }

    /// <summary>Whether a binding of a property on the node reads a signal, itself or through memos, that an animation moves now.</summary>
    bool IsAnimated(int id, Declared property)
    {
        for (int entry = FirstDeclaration(id); entry != 0; entry = _declarations[entry].Next)
        {
            ref var d = ref _declarations[entry];
            if ((d.Properties & property) != 0 && Graph.IsLive(d.Binding, d.Gen))
            {
                return Graph.ReadsAnimated(d.Binding, _animator);
            }
        }

        return false;
    }

    void FreeDeclaration(int entry)
    {
        _declarations[entry] = new Declaration { Next = _freeDeclaration };
        _freeDeclaration = entry;
        if (--_liveDeclarations == 0)
        {
            _declarationTop = 1;
            _freeDeclaration = 0;
        }
    }

    /// <summary>The node is freed: let go of its entries. Its bindings go with their owner.</summary>
    void FreeDeclarations(int id)
    {
        for (int entry = FirstDeclaration(id); entry != 0;)
        {
            int next = _declarations[entry].Next;
            FreeDeclaration(entry);
            entry = next;
        }
    }

    /// <summary>The part of <paramref name="properties"/> the running binding still sets. Nothing is taken from it before its first run ends.</summary>
    Declared Kept(int id, Declared properties)
    {
        int running = Graph.CurrentOwner;
        for (int entry = FirstDeclaration(id); entry != 0; entry = _declarations[entry].Next)
        {
            ref var d = ref _declarations[entry];
            if (d.Binding == running && Graph.IsLive(d.Binding, d.Gen))
            {
                return d.Properties;
            }
        }

        return properties;
    }

    /// <summary>A bound width, height, limit or flex basis has a new value.</summary>
    internal void SetLengths(Node n, Declared properties, Length v)
    {
        int id = Check(n);
        properties = Kept(id, properties);
        if (!Writes(id) && Holds(in Tree.StyleOf(id), properties, v))
        {
            return;
        }

        ref var st = ref MutableStyle(id);
        Put(ref st.Width, Declared.Width);
        Put(ref st.Height, Declared.Height);
        Put(ref st.MinWidth, Declared.MinWidth);
        Put(ref st.MinHeight, Declared.MinHeight);
        Put(ref st.MaxWidth, Declared.MaxWidth);
        Put(ref st.MaxHeight, Declared.MaxHeight);
        Put(ref st.FlexBasis, Declared.FlexBasis);
        Reshare(id);

        void Put(ref Length to, Declared property)
        {
            if ((properties & property) != 0)
            {
                to = v;
            }
        }
    }

    /// <summary>A bound padding, margin, inset, gap or text size has a new value.</summary>
    internal void SetSpacing(Node n, Declared properties, float v, ReadingEdges reading = ReadingEdges.None)
    {
        int id = Check(n);
        properties = Kept(id, properties);
        var pairs = PairsOf(properties);
        if (!Writes(id) && Holds(in Tree.StyleOf(id), properties, v) && (Tree.StyleOf(id).Reading & pairs) == reading)
        {
            return;
        }

        ref var st = ref MutableStyle(id);
        st.Reading = (st.Reading & ~pairs) | reading;
        st.Padding = Sides(st.Padding, Declared.PaddingTop);
        st.Margin = Sides(st.Margin, Declared.MarginTop);
        st.Inset = Sides(st.Inset, Declared.InsetTop);
        st.RowGap = Put(st.RowGap, Declared.RowGap);
        st.ColumnGap = Put(st.ColumnGap, Declared.ColumnGap);
        if ((properties & Declared.FontSize) != 0)
        {
            st.FontSize = v;
        }

        Reshare(id);

        float Put(float was, Declared property) => (properties & property) != 0 ? v : was;

        Edges Sides(Edges was, Declared top) => new(
            Put(was.Top, top), Put(was.Right, (Declared)((ulong)top << 1)), Put(was.Bottom, (Declared)((ulong)top << 2)), Put(was.Left, (Declared)((ulong)top << 3)));
    }

    /// <summary>The pairs of edges a write of these properties sets a side of.</summary>
    static ReadingEdges PairsOf(Declared p) =>
        ((p & Declared.PaddingX) != 0 ? ReadingEdges.Padding : 0) | ((p & Declared.MarginX) != 0 ? ReadingEdges.Margin : 0)
        | ((p & Declared.InsetX) != 0 ? ReadingEdges.Inset : 0);

    /// <summary>Whether a write must go through even if it changes nothing: a base under state styles isn't the style shown, and to a transition any write is a target.</summary>
    bool Writes(int id) => (Ui[id].Flags & (UiFlags.StateStyled | UiFlags.Transitions)) != 0;

    void Reshare(int id)
    {
        if ((Ui[id].Flags & UiFlags.StateStyled) == 0)
        {
            Tree.ReshareStyle(id);
        }
    }

    static bool Holds(in Style s, Declared p, Length v) =>
        ((p & Declared.Width) == 0 || s.Width == v) && ((p & Declared.Height) == 0 || s.Height == v)
        && ((p & Declared.MinWidth) == 0 || s.MinWidth == v) && ((p & Declared.MinHeight) == 0 || s.MinHeight == v)
        && ((p & Declared.MaxWidth) == 0 || s.MaxWidth == v) && ((p & Declared.MaxHeight) == 0 || s.MaxHeight == v)
        && ((p & Declared.FlexBasis) == 0 || s.FlexBasis == v);

    static bool Holds(in Style s, Declared p, float v) =>
        ((p & Declared.PaddingTop) == 0 || s.Padding.Top == v) && ((p & Declared.PaddingRight) == 0 || s.Padding.Right == v)
        && ((p & Declared.PaddingBottom) == 0 || s.Padding.Bottom == v) && ((p & Declared.PaddingLeft) == 0 || s.Padding.Left == v)
        && ((p & Declared.MarginTop) == 0 || s.Margin.Top == v) && ((p & Declared.MarginRight) == 0 || s.Margin.Right == v)
        && ((p & Declared.MarginBottom) == 0 || s.Margin.Bottom == v) && ((p & Declared.MarginLeft) == 0 || s.Margin.Left == v)
        && ((p & Declared.InsetTop) == 0 || s.Inset.Top.Equals(v)) && ((p & Declared.InsetRight) == 0 || s.Inset.Right.Equals(v))
        && ((p & Declared.InsetBottom) == 0 || s.Inset.Bottom.Equals(v)) && ((p & Declared.InsetLeft) == 0 || s.Inset.Left.Equals(v))
        && ((p & Declared.RowGap) == 0 || s.RowGap == v) && ((p & Declared.ColumnGap) == 0 || s.ColumnGap == v)
        && ((p & Declared.FontSize) == 0 || s.FontSize == v);

    /// <summary>Give back the entries above the last one in use (part of <see cref="TrimExcess"/>).</summary>
    void TrimDeclarations()
    {
        while (_declarationTop > 1 && _declarations[_declarationTop - 1].Binding == 0)
        {
            _declarationTop--;
        }

        _freeDeclaration = 0;
        for (int entry = _declarationTop - 1; entry > 0; entry--)
        {
            if (_declarations[entry].Binding == 0)
            {
                _declarations[entry].Next = _freeDeclaration;
                _freeDeclaration = entry;
            }
        }

        if (Math.Max(64, _declarationTop) < _declarations.Length)
        {
            _declarations.Resize(Math.Max(64, _declarationTop));
        }
    }

    /// <summary>Check that each entry in use is in one live node's list, and that no two bindings of a node set one property.</summary>
    void ValidateDeclarations()
    {
        int found = 0;
        for (int id = 1; id < Tree.Capacity; id++)
        {
            if (!Tree.IsLive(id, Tree.Generation(id)))
            {
                continue;
            }

            var set = Declared.None;
            for (int entry = FirstDeclaration(id); entry != 0; entry = _declarations[entry].Next)
            {
                ref var d = ref _declarations[entry];
                if (++found > _liveDeclarations || d.Binding == 0 || d.Properties == 0 || (set & d.Properties) != 0)
                {
                    throw new InvalidOperationException($"Iodine: node {id}'s declarations cycle, hold a freed one, or set {set & d.Properties} twice.");
                }

                set |= d.Properties;
            }
        }

        if (found != _liveDeclarations)
        {
            throw new InvalidOperationException($"Iodine: {_liveDeclarations} declarations are counted live, and {found} belong to a live node.");
        }
    }
}
