using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal ref Style MutableStyle(Node n)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            return ref BaseStyle(id);
        }

        if ((Ui[id].Flags & UiFlags.Transitions) != 0)
        {
            BeforeStyleWrite(id);
        }

        ref var style = ref Tree.MutableStyle(id);
        if (Tree.Parent(id) != 0 || Tree.FirstChild(id) != 0 || (Ui[id].Flags & UiFlags.Text) != 0)
        {
            _textWrites.Add((id, Tree.Generation(id), style.ShapeKey));
        }

        Tree.MarkDirty(id);
        return ref style;
    }

    readonly List<(int Id, int Gen, TextShapeKey Was)> _textWrites = new(16);

    /// <summary>Shape and measure again the text below every node whose write changed what shaping reads (before layout).</summary>
    internal void FlushTextWrites()
    {
        if (_textWrites.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _textWrites.Count; i++)
        {
            var (id, gen, was) = _textWrites[i];
            if (Tree.IsLive(id, gen) && Tree.StyleOf(id).ShapeKey != was)
            {
                ReshapeBelow(id);
            }
        }
        _textWrites.Clear();
    }

    /// <summary>Drop the glyphs and lines of every shaped text node in <paramref name="top"/>'s subtree, and mark it for layout.</summary>
    internal void ReshapeBelow(int top)
    {
        for (int n = top; ;)
        {
            if ((Ui[n].Flags & UiFlags.Text) != 0)
            {
                ref var run = ref Runs[Tree.Payload(n)];
                if (run.GlyphCount >= 0)
                {
                    run.GlyphCount = -1;
                    run.Edited = false;
                    run.LineCount = 0;
                    Tree.MarkDirty(n);
                }
            }
            int c = Tree.FirstChild(n);
            if (c != 0) { n = c; continue; }
            while (n != top && Tree.NextSibling(n) == 0)
            {
                n = Tree.Parent(n);
            }

            if (n == top)
            {
                return;
            }

            n = Tree.NextSibling(n);
        }
    }

    /// <summary>Deduplicate a finished node's style (called when it is attached).</summary>
    internal void Share(Node n) => Tree.ShareStyle(Check(n));

    internal void SetBackground(Node n, Rgba c)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0) { BaseStyle(id).Background = c; return; }
        TransitionWritten(id, StyleProps.Background);
        if (BackgroundOf(id) == c)
        {
            return;
        }

        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.OwnBackground) == 0)
        {
            int binding = ui.Background;
            ui.Background = AllocBackground();
            _backgroundBindings[ui.Background] = binding;
            ui.Flags |= UiFlags.OwnBackground;
        }
        _backgrounds[ui.Background] = c;
        InvalidateBox(id);
    }

    static readonly Action<Node, Rgba> ApplyBackground = static (n, c) => n.SetBackground(c);

    /// <summary>Bind a node's background, in place of what was declared for it before.</summary>
    internal void BindBackground(Node n, Func<Rgba> color)
    {
        ReleaseBackgroundBinding(Check(n));
        KeepBackgroundBinding(n, Reactive.Bind(n, color, ApplyBackground));
    }

    /// <inheritdoc cref="BindBackground(Node, Func{Rgba})"/>
    internal void BindBackground(Node n, Signal<Rgba> color)
    {
        ReleaseBackgroundBinding(Check(n));
        KeepBackgroundBinding(n, Reactive.Bind(n, color, ApplyBackground));
    }

    /// <summary>
    /// A plain background is about to be written to the node's style: its own colour goes, and the binding that set one.
    /// </summary>
    internal void DropBackground(Node n)
    {
        int id = Check(n);
        if (Ui[id].Background == 0 && (Ui[id].Flags & UiFlags.OwnBackground) == 0)
        {
            return;
        }

        ReleaseBackgroundBinding(id);
        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.OwnBackground) != 0)
        {
            FreeBackground(ui.Background);
            ui.Background = 0;
            ui.Flags &= ~UiFlags.OwnBackground;
        }
    }

    /// <summary>
    /// The graph record of the binding that sets a node's background, or 0. The record may since have been freed, and
    /// given to something else: see <see cref="ReleaseBackgroundBinding"/>.
    /// </summary>
    ref int BackgroundBinding(int id)
    {
        ref var ui = ref Ui[id];
        return ref (ui.Flags & UiFlags.OwnBackground) != 0 ? ref _backgroundBindings[ui.Background] : ref ui.Background;
    }

    void KeepBackgroundBinding(Node n, Effect binding)
    {
        if (Tree.IsLive(n.Id, n.Gen) && Graph.IsLive(binding.Id, binding.Gen))
        {
            BackgroundBinding(n.Id) = binding.Id;
        }
    }

    /// <summary>Dispose the binding that sets a node's background, if its record still is that binding.</summary>
    void ReleaseBackgroundBinding(int id)
    {
        ref int kept = ref BackgroundBinding(id);
        int binding = kept;
        kept = 0;
        if (binding != 0)
        {
            Graph.DisposeNodeBinding(binding, id, Tree.Generation(id), ApplyBackground);
        }
    }

    internal Rgba BackgroundOf(int id) =>
        (Ui[id].Flags & UiFlags.OwnBackground) != 0 ? _backgrounds[Ui[id].Background] : Tree.StyleOf(id).Background;

    /// <summary>The background a node paints with: its bound one if it has one, else its style's.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Rgba BackgroundOf(in UiRecord ui, in Style st) =>
        (ui.Flags & UiFlags.OwnBackground) != 0 ? _backgrounds[ui.Background] : st.Background;

    int AllocBackground()
    {
        _liveBackgrounds++;
        if (_freeBackgroundCount != 0)
        {
            return _freeBackgrounds[--_freeBackgroundCount];
        }

        if (_backgroundTop == _backgrounds.Length)
        {
            Array.Resize(ref _backgrounds, _backgrounds.Length + _backgrounds.Length / 2);
            Array.Resize(ref _backgroundBindings, _backgrounds.Length);
        }

        return _backgroundTop++;
    }

    void FreeBackground(int slot)
    {
        if (--_liveBackgrounds == 0) { _backgroundTop = 0; _freeBackgroundCount = 0; return; }
        if (_freeBackgroundCount == _freeBackgrounds.Length)
        {
            Array.Resize(ref _freeBackgrounds, _freeBackgrounds.Length * 2);
        }

        _freeBackgrounds[_freeBackgroundCount++] = slot;
    }

    /// <summary>A node's scroll offset; zero for a node never scrolled.</summary>
    internal Point ScrollOf(int id) => (Ui[id].Flags & UiFlags.Scroll) != 0 ? _scroll[id] : default;

    /// <summary>A node's scroll offset, made if it has none. Valid until the scroll table next changes size.</summary>
    internal ref Point ScrollRef(int id)
    {
        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.Scroll) == 0)
        {
            ui.Flags |= UiFlags.Scroll;
            Tree.MarkChanged(id);
        }
        return ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_scroll, id, out _);
    }

    internal void SetTextColor(Node n, Rgba c)
    {
        int id = Check(n);
        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.StateStyled) != 0) { BaseStyle(id).TextColor = c; return; }
        TransitionWritten(id, StyleProps.TextColor);
        if ((ui.Flags & UiFlags.OwnTextColor) != 0)
        {
            if (_backgrounds[ui.TextColor] == c)
            {
                return;
            }
        }
        else
        {
            if (Tree.StyleOf(id).TextColor == c)
            {
                return;
            }

            ui.TextColor = AllocBackground();
            ui.Flags |= UiFlags.OwnTextColor;
        }
        _backgrounds[ui.TextColor] = c;
        TextColorChanged(id);
    }

    /// <summary>The text colour a node sets, if it sets one: its own (from <see cref="SetTextColor"/>), else its style's.</summary>
    internal Rgba? TextColorOf(int id) =>
        (Ui[id].Flags & UiFlags.OwnTextColor) != 0 ? _backgrounds[Ui[id].TextColor] : Tree.StyleOf(id).TextColor;

    /// <summary>The text style a node passes on: <paramref name="refined"/> (the inherited one refined by its style), with its own text colour if it has one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TextStyle WithOwnColor(in UiRecord ui, TextStyle refined) =>
        (ui.Flags & UiFlags.OwnTextColor) != 0 ? refined with { Color = _backgrounds[ui.TextColor] } : refined;

    /// <summary>
    /// <paramref name="id"/>'s text colour changed. Text that inherits it is queued to be recoloured in place; an
    /// editor or content (an SVG may fill with the current colour) repaints. A subtree that sets its own colour is
    /// skipped, and one that draws nothing with it costs nothing.
    /// </summary>
    void TextColorChanged(int id)
    {
        var stack = _walkStack;
        stack.Add(id);
        while (stack.Count > 0)
        {
            int x = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            var f = Ui[x].Flags;
            if (x != id && ((f & UiFlags.OwnTextColor) != 0 || Tree.StyleOf(x).TextColor.HasValue))
            {
                continue;
            }

            if ((f & (UiFlags.Content | UiFlags.Editor)) != 0) { stack.Clear(); InvalidatePaint(id); return; }
            if ((f & UiFlags.Text) != 0) { InvalidateBox(x); continue; }
            for (int c = Tree.FirstChild(x); c != 0; c = Tree.NextSibling(c))
            {
                stack.Add(c);
            }
        }
    }
    readonly List<int> _walkStack = new();

    internal void SetBorderColor(Node n, Rgba c)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0) { BaseStyle(id).BorderColor = c; return; }
        TransitionWritten(id, StyleProps.BorderColor);
        if (Tree.StyleOf(id).BorderColor == c)
        {
            return;
        }

        Tree.MutableStyle(id).BorderColor = c;
        Tree.ReshareStyle(id);
        InvalidateBox(id);
    }

    internal void SetHidden(Node n, bool hidden)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0) { BaseStyle(id).Hidden = hidden; return; }
        if (Tree.StyleOf(id).Hidden == hidden)
        {
            return;
        }

        Tree.MutableStyle(id).Hidden = hidden;
        Tree.ReshareStyle(id);
        Tree.MarkDirty(id);
    }

    /// <summary>Flag the root above <paramref name="id"/> for repaint.</summary>
    internal void InvalidatePaint(int id)
    {
        int n = id;
        for (int p = Tree.Parent(n); p != 0; p = Tree.Parent(p))
        {
            n = p;
        }

        Ui[n].Flags |= UiFlags.PaintDirty;
    }

    /// <summary>
    /// Only the colours of this node's own box changed. If the node is in a mounted window, queue it so
    /// the window can restyle its quad in the kept scene; otherwise fall back to a repaint.
    /// </summary>
    internal void InvalidateBox(int id)
    {
        if ((Ui[id].Flags & UiFlags.BoxQueued) != 0)
        {
            return;
        }

        int root = id;
        for (int p = Tree.Parent(root); p != 0; p = Tree.Parent(p))
        {
            root = p;
        }

        if (_windows.ContainsKey(root))
        {
            Ui[id].Flags |= UiFlags.BoxQueued;
            Restyles.Add((id, Tree.Generation(id), root));
        }
        else
        {
            Ui[root].Flags |= UiFlags.PaintDirty;
        }
    }

    internal void AddWindow(int root, SignalWindow window) => _windows.Add(root, window);

    /// <summary>How many windows this thread's store has, for leak checks.</summary>
    internal int WindowCount => _windows.Count;

    /// <summary>For <see cref="SignalWindow.CheckInvariants"/>: the tree, and the rows virtual lists keep for reuse.</summary>
    internal void Validate()
    {
        Tree.Validate();
        ValidateEditors();
        ValidateWatches();
        foreach (var list in VirtualLists)
        {
            if (list.ParkedInTree() is { IsAlive: true } parked)
            {
                throw new InvalidOperationException($"Iodine: a virtual list's row kept for reuse, node {parked.Id}, is still in the tree.");
            }
        }
    }

    /// <summary>Build every window of this store again from its root function (hot reload).</summary>
    internal void RebuildWindows()
    {
        foreach (var window in _windows.Values.ToArray())
        {
            window.Rebuild();
        }
    }
    internal void RemoveWindow(int root) => _windows.Remove(root);

    int RootOf(int id)
    {
        int n = id;
        for (int p = Tree.Parent(n); p != 0; p = Tree.Parent(p))
        {
            n = p;
        }

        return n;
    }

    /// <summary>Whether a box under <paramref name="root"/> is waiting to be restyled.</summary>
    internal bool HasRestyles(int root)
    {
        foreach (var (_, _, r) in Restyles)
        {
            if (r == root)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Drop <paramref name="root"/>'s entries from the queue, keeping other windows' in order.</summary>
    internal void ClearRestyles(int root)
    {
        int kept = 0;
        for (int i = 0; i < Restyles.Count; i++)
        {
            var entry = Restyles[i];
            if (entry.Root != root) { Restyles[kept++] = entry; continue; }
            if (Tree.IsLive(entry.Id, entry.Gen))
            {
                Ui[entry.Id].Flags &= ~UiFlags.BoxQueued;
            }
        }
        Restyles.RemoveRange(kept, Restyles.Count - kept);
    }
}
