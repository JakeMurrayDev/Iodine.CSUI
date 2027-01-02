using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal ref Style MutableStyle(Node n) => ref MutableStyle(Check(n));

    /// <summary>A node's style for the app to write anything in, which may hide the node, and with it what has focus.</summary>
    internal ref Style WrittenStyle(Node n)
    {
        int id = Check(n);
        if (Ui[id].PaintStamp != 0)
        {
            Hides(id);
        }

        return ref MutableStyle(id);
    }

    ref Style MutableStyle(int id)
    {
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
        PartMayHaveChanged(id);
        return ref style;
    }

    /// <summary>Make a node a grid with these column or row tracks.</summary>
    internal void SetTracks(Node n, bool columns, ReadOnlySpan<GridTrack> tracks, bool fill) =>
        GridTracks.Set(ref MutableStyle(n), Tree.Styles, columns, tracks, fill);

    /// <summary>Let go of the lists of grid tracks no style here uses any more, once enough were made to be worth looking.</summary>
    internal void SweepTrackLists()
    {
        var styles = Tree.Styles;
        if (styles.TrackLists < styles.SweepTrackListsAt)
        {
            return;
        }

        var sweep = new GridTrackLists.Sweep(styles);
        try
        {
            styles.UseTrackLists(ref sweep);
            foreach (var (_, state) in _states)
            {
                sweep.Use(in state.Base);
            }
        }
        finally
        {
            sweep.Dispose();
        }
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

    /// <summary>
    /// The person asks for larger or smaller text, or a window's tree was just made: shape the text below
    /// <paramref name="root"/> again, and let what has a length that grows with text be laid out at the new size. Text with
    /// drawings in it looks at theirs again.
    /// </summary>
    internal void TakeTextScale(int root, float scale)
    {
        if (Tree.SetTextScale(scale))
        {
            foreach (var text in _richTexts)
            {
                if (text is InlineText inline)
                {
                    inline.Stale = true;
                }
            }
        }

        ReshapeBelow(root);
    }

    /// <summary>
    /// Drop the glyphs and lines of every shaped text node in <paramref name="top"/>'s subtree, and mark it for layout, with
    /// every node there that has a length counted in characters, and no other. The rows its virtual lists keep for reuse are
    /// out of the tree, but inherit from it again when they next show.
    /// </summary>
    internal void ReshapeBelow(int top)
    {
        bool characters = Length.CountsCharacters;
        for (int n = top; ;)
        {
            if ((Ui[n].Flags & UiFlags.Plan) != 0)
            {
                foreach (var list in VirtualLists)
                {
                    if (list.Node.Id == n)
                    {
                        list.ReshapeParked();
                    }
                }
            }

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

            if (characters)
            {
                Tree.FontChanged(n);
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
            int declarations = ui.Background;
            ui.Background = AllocBackground();
            _slotDeclarations[ui.Background] = declarations;
            ui.Flags |= UiFlags.OwnBackground;
        }
        _backgrounds[ui.Background] = c;
        InvalidateBox(id, FrameReason.Background);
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
            _backgrounds.Resize(_backgrounds.Length + _backgrounds.Length / 2);
            _slotDeclarations.Resize(_backgrounds.Length);
        }

        return _backgroundTop++;
    }

    void FreeBackground(int slot)
    {
        if (--_liveBackgrounds == 0) { _backgroundTop = 0; _freeBackgroundCount = 0; return; }
        if (_freeBackgroundCount == _freeBackgrounds.Length)
        {
            _freeBackgrounds.Resize(_freeBackgrounds.Length * 2);
        }

        _freeBackgrounds[_freeBackgroundCount++] = slot;
    }

    /// <summary>An offset within a scroll view, from the top of its content rather than from where layout starts it.</summary>
    internal Point WholeOffset(int id, Point s) => Tree.OriginOf(id) is var above && above == 0 ? s : new Point(s.X, s.Y + above);

    /// <summary>All of a node's content, what lies above where layout starts it included.</summary>
    internal Size WholeContent(int id)
    {
        var content = Tree.ContentSize(id);
        return Tree.OriginOf(id) is var above && above == 0 ? content : new Size(content.Width, content.Height + above);
    }

    /// <summary>A node's scroll offset, from where layout starts its content; zero for a node never scrolled.</summary>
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

    internal void SetBorderColor(Node n, Rgba c) => SetBorderColor(n, Declared.BorderColors, c);

    /// <summary>The border has a new colour on the sides <paramref name="properties"/> name; <see cref="Declared.BorderColor"/> is that of the sides with none of their own.</summary>
    internal void SetBorderColor(Node n, Declared properties, Rgba c, ReadingEdges reading = ReadingEdges.None)
    {
        int id = Check(n);
        properties = Kept(id, properties);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            PutBorderColor(ref BaseStyle(id), properties, c, reading);
            return;
        }

        if ((Ui[id].Flags & UiFlags.Transitions) != 0)
        {
            BeforeStyleWrite(id);
        }
        else if (HoldsBorderColor(in Tree.StyleOf(id), properties, c, reading))
        {
            return;
        }

        PutBorderColor(ref Tree.MutableStyle(id), properties, c, reading);
        Tree.ReshareStyle(id);
        InvalidateBox(id);
    }

    static void PutBorderColor(ref Style st, Declared properties, Rgba c, ReadingEdges reading)
    {
        if ((properties & (Declared.BorderLeftColor | Declared.BorderRightColor)) != 0)
        {
            st.Reading = (st.Reading & ~ReadingEdges.BorderColors) | reading;
        }

        if ((properties & Declared.BorderColor) != 0)
        {
            st.BorderColor = c;
            st.ClearSideColors(SidesOf(properties));
            return;
        }

        if ((properties & Declared.BorderTopColor) != 0)
        {
            st.BorderTopColor = c;
        }

        if ((properties & Declared.BorderRightColor) != 0)
        {
            st.BorderRightColor = c;
        }

        if ((properties & Declared.BorderBottomColor) != 0)
        {
            st.BorderBottomColor = c;
        }

        if ((properties & Declared.BorderLeftColor) != 0)
        {
            st.BorderLeftColor = c;
        }
    }

    static BoxSides SidesOf(Declared p) =>
        (BoxSides)((ulong)(p & Declared.BorderSideColors) / (ulong)Declared.BorderTopColor);

    static bool HoldsBorderColor(in Style st, Declared p, Rgba c, ReadingEdges reading)
    {
        if ((p & (Declared.BorderLeftColor | Declared.BorderRightColor)) != 0 && (st.Reading & ReadingEdges.BorderColors) != reading)
        {
            return false;
        }

        if ((p & Declared.BorderColor) != 0)
        {
            return st.BorderColor == c && !st.HasSideColors(SidesOf(p));
        }

        var packed = Packed(c);
        return ((p & Declared.BorderTopColor) == 0 || Packed(st.BorderTopColor) == packed)
            && ((p & Declared.BorderRightColor) == 0 || Packed(st.BorderRightColor) == packed)
            && ((p & Declared.BorderBottomColor) == 0 || Packed(st.BorderBottomColor) == packed)
            && ((p & Declared.BorderLeftColor) == 0 || Packed(st.BorderLeftColor) == packed);

        static (uint, bool)? Packed(Rgba? c) => c is { } own ? (own.Pack(out bool wide), wide) : null;
    }

    internal void SetHidden(Node n, bool hidden)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            BaseStyle(id).Hidden = hidden;
            Hides(id);
            return;
        }

        if (Tree.StyleOf(id).OwnHidden == hidden)
        {
            return;
        }

        Tree.MutableStyle(id).Hidden = hidden;
        ShownOrHidden(id);
    }

    /// <summary>The control a node is a part of hides it or stops: beside what the app says, not in its place.</summary>
    internal void SetPartHidden(Node n, bool hidden)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            BaseStyle(id).PartHidden = hidden;
            Hides(id);
            return;
        }

        if (Tree.StyleOf(id).PartHidden == hidden)
        {
            return;
        }

        Tree.MutableStyle(id).PartHidden = hidden;
        ShownOrHidden(id);
    }

    void ShownOrHidden(int id)
    {
        Tree.ReshareStyle(id);
        Tree.MarkDirty(id);
        PartMayHaveChanged(id);
        Hides(id);
    }

    /// <summary>
    /// Flag the root above <paramref name="id"/> for repaint. A hidden node, or one in something hidden, asks for none:
    /// nothing of it is drawn, and showing it again lays it out, which repaints.
    /// </summary>
    internal void InvalidatePaint(int id)
    {
        int n = ShownRoot(id);
        if (n == 0)
        {
            return;
        }

        Ui[n].Flags |= UiFlags.PaintDirty;
        if (_profiles != 0) { RecordSource(n, id, FrameReason.NodePaint); }
    }

    /// <summary>The root above a node, or 0 if the node or anything around it is hidden.</summary>
    int ShownRoot(int id)
    {
        int root = id;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden)
            {
                return 0;
            }

            root = n;
        }

        return root;
    }

    /// <summary>
    /// Only the colours of this node's own box changed. If the node is in a mounted window, queue it so
    /// the window can restyle its quad in the kept scene; otherwise fall back to a repaint.
    /// </summary>
    internal void InvalidateBox(int id) => InvalidateBox(id, FrameReason.Box);

    void InvalidateBox(int id, FrameReason reason)
    {
        if (_profiles == 0 && (Ui[id].Flags & UiFlags.BoxQueued) != 0)
        {
            return;
        }

        int root = ShownRoot(id);
        if (root == 0)
        {
            return;
        }

        if (_profiles != 0) { RecordSource(root, id, reason); }
        if ((Ui[id].Flags & UiFlags.BoxQueued) != 0)
        {
            return;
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
        ValidateDeclarations();
        ValidateStates();
        ValidateSafeAreas();
        foreach (int root in _windows.Keys)
        {
            if (Tree.IsLayoutValid(root) && !HasRestyles(root))
            {
                Tree.ValidateCharacters(root);
            }
        }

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

    /// <summary>A window that is open beside <paramref name="one"/>, and isn't closing either, or null when none is.</summary>
    internal SignalWindow? AnotherWindow(SignalWindow one)
    {
        foreach (var window in _windows.Values)
        {
            if (window != one && window.HasTree)
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>Has every window let go of GPU memory: what its last frame did without, or all that its next one can make again.</summary>
    internal void LetGo(bool all)
    {
        foreach (var window in _windows.Values)
        {
            window.LetGo(all);
        }
    }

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
