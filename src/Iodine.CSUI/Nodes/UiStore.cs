using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// The thread's retained UI: a <see cref="LayoutTree"/> (records, links, shared styles, layout results)
/// plus the per-node data only the signals model needs. Common data lives in arrays indexed by node id;
/// rare data (mouse-down and hover handlers, child plans) lives in side tables keyed by id.
/// Like the reactive graph, it belongs to one UI thread.
/// </summary>
internal sealed partial class UiStore : ILeafMeasure
{
    [ThreadStatic] static UiStore? t_current;
    public static UiStore Current => t_current ??= new UiStore();

    public readonly LayoutTree Tree = new();

    /// <summary>The reactive graph of the store's thread, so code holding a node reaches it without a thread-static read.</summary>
    internal readonly Graph Graph;
    internal readonly NativeBuffer<UiRecord> Ui;

    readonly NativeBuffer<Rgba> _backgrounds = new(64);

    /// <summary>For a slot in <see cref="_backgrounds"/> that is a node's background, the node's first declaration, or 0.</summary>
    readonly NativeBuffer<int> _slotDeclarations = new(64);
    readonly NativeBuffer<int> _freeBackgrounds = new(64);
    int _backgroundTop, _freeBackgroundCount, _liveBackgrounds;

    readonly Dictionary<int, Point> _scroll = new();
    readonly NativeBuffer<ClickEntry> _clicks;

    internal readonly TextArena Arena = new();
    internal readonly SlotArena<ShapedGlyph> Glyphs = new(1024);
    internal readonly SlotArena<TextLine> Lines = new(64);
    TextLine[]? _lineScratch = new TextLine[16];
    internal readonly NativeBuffer<TextRun> Runs = new(256);
    int _runTop = 1, _freeRun, _liveRuns;
    char[] _scratch = new char[256];
    int _scratchLength;
    readonly Dictionary<int, Action<MouseDownEvent>> _mouseDown = new();
    Dictionary<int, Action<MouseUpEvent>>? _mouseUp;
    Dictionary<int, Func<ScrollWheelEvent, bool>>? _wheel;
    Dictionary<int, Func<PinchEvent, bool>>? _pinch;
    Dictionary<int, PanHandler>? _pan;
    Dictionary<int, Func<LongPressEvent, bool>>? _longPress;
    readonly Dictionary<int, Action<bool>> _hover = new();
    readonly Dictionary<int, InputHandlers> _input = new();
    readonly Dictionary<int, ChildPlan> _plans = new();
    readonly List<int> _freeStack = new();
    internal readonly List<(int Id, int Gen, int Root)> Restyles = new();

    /// <summary>Virtual lists on this thread; each window updates those in its tree every frame.</summary>
    internal readonly List<IVirtualList> VirtualLists = new();
    readonly Dictionary<int, SignalWindow> _windows = new();

    /// <summary>A node that asked for focus before it was in a window, or before it was ready: the window it is in gives it focus in its next frame.</summary>
    internal Node PendingFocus;

    /// <summary>The text system of the window currently laying out or painting.</summary>
    internal TextSystem? Text;

    UiStore()
    {
        Graph = Graph.Current;
        Graph.Ui = this;
        HotReload.Register(this);
        Tree.Measurer = this;
        Tree.Turned = Turned;
        Tree.TrackInk = true;
        int n = Tree.Capacity;
        Ui = new NativeBuffer<UiRecord>(n);
        _clicks = new NativeBuffer<ClickEntry>(n);
    }

    public (int Nodes, int Styles, int TextRuns, int Backgrounds) LiveCounts =>
        (Tree.LiveCount, Tree.Styles.LiveCount, _liveRuns, _liveBackgrounds);

    internal Node NewNode()
    {
        int id = Tree.Alloc();
        if (id >= Ui.Length)
        {
            Grow();
        }

        var node = new Node(this, id, Tree.Generation(id));
        Graph.Made?.Add((id, node.Gen));
        if (_directed && UI.ReadingDirection.Value == TextDirection.RightToLeft)
        {
            Tree.StartRightToLeft(id);
        }

        return node;
    }

    /// <summary>Error boundaries by the root node of the content they show, for errors from event handlers.</summary>
    internal readonly Dictionary<int, BoundarySegment> Boundaries = new();

    readonly Stack<List<(int Id, int Gen)>> _spareLogs = new();

    /// <summary>Record every node made from now until <see cref="EndCreationLog"/>, so a failed build can free them.</summary>
    internal List<(int Id, int Gen)> BeginCreationLog(out List<(int Id, int Gen)>? outer)
    {
        outer = Graph.Made;
        var log = _spareLogs.Count > 0 ? _spareLogs.Pop() : new List<(int Id, int Gen)>();
        Graph.Made = log;
        return log;
    }

    internal void EndCreationLog(List<(int Id, int Gen)>? outer)
    {
        Graph.Made = outer;
    }

    internal void ReturnCreationLog(List<(int Id, int Gen)> log)
    {
        log.Clear();
        _spareLogs.Push(log);
    }

    /// <summary>
    /// Build part of a tree as one step: <paramref name="build"/> runs under <paramref name="owner"/>, and if it throws,
    /// the owner is disposed with everything made under it, the nodes made that ended up in no tree are freed, and the
    /// error goes on. A list's rows, a branch, a boundary's content, a suspense's content and a window's tree are all
    /// built this way, so a builder that fails part way leaves nothing behind. What one that succeeds leaves in no tree goes
    /// with the owner.
    /// </summary>
    internal Node Build<TState>(Owner owner, TState state, Func<TState, Node> build)
    {
        var log = BeginCreationLog(out var outer);
        Node node;
        try { node = Graph.RunWithOwner(owner, state, build); }
        catch (Exception error)
        {
            EndCreationLog(outer);
            var undone = RollBack(owner, log);
            outer?.AddRange(log);
            ReturnCreationLog(log);
            if (undone != null)
            {
                throw new AggregateException("Iodine: a build failed, and a cleanup threw while undoing it.", error, undone);
            }

            throw;
        }

        EndCreationLog(outer);
        KeepUnplaced(owner, node, log);
        outer?.AddRange(log);
        ReturnCreationLog(log);
        return node;
    }

    /// <summary>
    /// As <see cref="Build"/>, for a window's tree. A builder that opens a window, or has one built again, and then fails or
    /// goes, takes none of its nodes with it.
    /// </summary>
    internal Node BuildWindow<TState>(Owner owner, TState state, Func<TState, Node> build)
    {
        var around = Graph.Made;
        Graph.Made = null;
        try { return Build(owner, state, build); }
        finally { Graph.Made = around; }
    }

    /// <summary>
    /// Lets go of what was built for a place that went as the builder ran, as where that closes its own window. A holder takes
    /// the owner of a part only once it is built, so the builder's own owner is there until it ends, and all it made goes here.
    /// </summary>
    internal void Discard(Owner owner, Node node, ref Thrown thrown)
    {
        owner.DisposeInto(ref thrown);
        FreeUnplaced(node);
    }

    /// <summary>Frees a node that is in no tree, and no window's root, if it is still there.</summary>
    internal void FreeUnplaced(Node node)
    {
        if (node.IsAlive && Tree.Parent(node.Id) == 0 && !_windows.ContainsKey(node.Id))
        {
            FreeSubtree(node.Id);
        }
    }

    /// <summary>The nodes a build made that were in no tree as it ended, for its owner to free.</summary>
    sealed record Unplaced(UiStore Store, List<(int Id, int Gen)> Nodes);

    static readonly Action<object> s_freeUnplaced = static state =>
    {
        var (store, nodes) = (Unplaced)state;
        foreach (var (id, gen) in nodes)
        {
            store.FreeUnplaced(new Node(store, id, gen));
        }
    };

    /// <summary>
    /// A node made ahead of the place it is for, such as a search box a shortcut can focus before its page is built, goes with
    /// what made it if it was never put there. Most builds leave no such node, and this costs them a look at each one made.
    /// </summary>
    void KeepUnplaced(Owner owner, Node built, List<(int Id, int Gen)> log)
    {
        List<(int Id, int Gen)>? unplaced = null;
        foreach (var made in CollectionsMarshal.AsSpan(log))
        {
            if (Tree.Parent(made.Id) == 0 && made.Id != built.Id && Tree.IsLive(made.Id, made.Gen) && !Follows(built.Id, made.Id))
            {
                (unplaced ??= []).Add(made);
            }
        }

        if (unplaced is not null && !owner.IsDisposed)
        {
            Graph.AddCleanup(owner.Id, s_freeUnplaced, new Unplaced(this, unplaced));
        }
    }

    /// <summary>
    /// Undo a build that failed: dispose its owner, then free each node it made that is in no tree. Returns what a
    /// cleanup threw while the owner was disposed, if anything did; the undoing finishes either way.
    /// </summary>
    internal Exception? RollBack(Owner owner, List<(int Id, int Gen)> log)
    {
        Exception? undone = null;
        try { Graph.Dispose(owner.Id, owner.Gen); }
        catch (Exception error) { undone = error; }
        foreach (var made in log)
        {
            FreeUnplaced(new Node(this, made.Id, made.Gen));
        }

        return undone;
    }

    /// <summary>Hand an event handler's error to the nearest error boundary around <paramref name="from"/>.</summary>
    internal bool RouteHandlerError(Node from, Exception error)
    {
        if (!from.IsAlive || Boundaries.Count == 0)
        {
            return false;
        }

        for (int id = from.Id; id != 0; id = Tree.Parent(id))
        {
            if (Boundaries.TryGetValue(id, out var boundary) && boundary.Report(error))
            {
                return true;
            }
        }

        return false;
    }

    internal Node NewText(ReadOnlySpan<char> text)
    {
        var node = NewNode();
        int r = _freeRun;
        if (r != 0)
        {
            _freeRun = Runs[r].Offset;
        }
        else
        {
            if (_runTop == Runs.Length)
            {
                Runs.Resize(Runs.Length + Runs.Length / 2);
            }

            r = _runTop++;
        }
        ref var run = ref Runs[r];
        run = default;
        run.Offset = Arena.Alloc(text.Length, out int sizeClass);
        run.Class = (byte)sizeClass;
        text.CopyTo(Arena.Chars.AsSpan(run.Offset));
        run.Length = text.Length;
        run.GlyphCount = -1;
        run.GlyphClass = run.LineClass = TextRun.NoSlot;
        _liveRuns++;
        Tree.SetLeaf(node.Id, r);
        Ui[node.Id].Flags = UiFlags.Text;
        return node;
    }

    /// <summary>A text node with <paramref name="value"/> formatted straight into its storage.</summary>
    internal Node NewText<T>(T value, string? format) where T : ISpanFormattable
    {
        int start = _scratchLength;
        try
        {
            ScratchFormat(value, format);
            return NewText(_scratch.AsSpan(start, _scratchLength - start));
        }
        finally { _scratchLength = start; }
    }

    void FreeRun(int r)
    {
        ref var run = ref Runs[r];
        if (run.Tall)
        {
            _tall?.Remove(run.GlyphOffset);
        }

        if (run.Rich != 0)
        {
            FreeRich(run.Rich);
        }

        Arena.Free(run.Offset, run.Class);
        if (run.GlyphClass != TextRun.NoSlot)
        {
            Glyphs.Free(run.GlyphOffset, run.GlyphClass);
        }

        if (run.LineClass != TextRun.NoSlot)
        {
            Lines.Free(run.LineOffset, run.LineClass);
        }

        run = default;
        run.Offset = _freeRun;
        run.GlyphCount = FreeRunMark;
        _freeRun = r;
        if (--_liveRuns == 0) { _runTop = 1; _freeRun = 0; }
    }

    const int FreeRunMark = int.MinValue;

    internal long ReservedBytes =>
        Tree.ReservedBytes + Arena.ReservedBytes + Glyphs.ReservedBytes + Lines.ReservedBytes
        + (long)Ui.Length * Unsafe.SizeOf<UiRecord>() + ClicksReservedBytes + ColorsReservedBytes
        + (long)Runs.Length * Unsafe.SizeOf<TextRun>()
        + (long)_backgrounds.Length * (Unsafe.SizeOf<Rgba>() + 4) + _freeBackgrounds.Length * 4L
        + (long)_declarations.Length * Unsafe.SizeOf<Declaration>() + (long)_variants.Length * Unsafe.SizeOf<Variant>();

    void Grow()
    {
        int n = Tree.Capacity;
        Ui.Resize(n);
        _clicks.Resize(n);
    }

    /// <summary>
    /// Give back the capacity above what live nodes, text and backgrounds use (all of it once a thread's
    /// windows are closed). Nothing live moves, so handles stay valid, and a handle to a slot given back
    /// stays stale.
    /// </summary>
    internal void TrimExcess()
    {
        SweepWindowHandlers();
        Tree.TrimExcess();
        TrimAccess();
        TrimTransitions();
        if (Ui.Length > Tree.Capacity)
        {
            Ui.Resize(Tree.Capacity);
            _clicks.Resize(Tree.Capacity);
        }

        TrimClicks();

        int top = _runTop;
        while (top > 1 && Runs[top - 1].GlyphCount == FreeRunMark)
        {
            top--;
        }

        if (top < _runTop)
        {
            int head = 0, tail = 0;
            for (int f = _freeRun; f != 0;)
            {
                int next = Runs[f].Offset;
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        Runs[tail].Offset = f;
                    }

                    tail = f;
                }
                f = next;
            }
            if (tail != 0)
            {
                Runs[tail].Offset = 0;
            }

            _freeRun = head;
            _runTop = top;
        }
        if (Math.Max(256, top) < Runs.Length)
        {
            Runs.Resize(Math.Max(256, top));
        }

        Arena.TrimExcess();
        Glyphs.TrimExcess();
        Lines.TrimExcess();

        _freeBackgrounds.AsSpan(0, _freeBackgroundCount).Sort();
        while (_freeBackgroundCount > 0 && _freeBackgrounds[_freeBackgroundCount - 1] == _backgroundTop - 1)
        {
            _freeBackgroundCount--;
            _backgroundTop--;
        }
        if (Math.Max(64, _backgroundTop) < _backgrounds.Length)
        {
            _backgrounds.Resize(Math.Max(64, _backgroundTop));
            _slotDeclarations.Resize(_backgrounds.Length);
        }

        if (Math.Max(64, _freeBackgroundCount) < _freeBackgrounds.Length)
        {
            _freeBackgrounds.Resize(Math.Max(64, _freeBackgroundCount));
        }

        TrimDeclarations();
        TrimVariants();
        TrimLayoutWatches();
        TrimStrays();
        TrimColors();
        _safeAreas?.TrimExcess();
        if (_scratchLength == 0 && _scratch.Length > 256)
        {
            _scratch = new char[256];
        }

        _scroll.TrimExcess();
        _mouseDown.TrimExcess();
        _hover.TrimExcess();
        _input.TrimExcess();
        _editors.TrimExcess();
        _plans.TrimExcess();
        _freeStack.Capacity = Math.Min(_freeStack.Capacity, 64);
    }

    /// <summary>Free a node and everything below it.</summary>
    internal void FreeSubtree(int root)
    {
        var stack = _freeStack;
        stack.Add(root);
        while (stack.Count > 0)
        {
            int id = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            for (int c = Tree.FirstChild(id); c != 0; c = Tree.NextSibling(c))
            {
                stack.Add(c);
            }

            ref var ui = ref Ui[id];
            var f = ui.Flags;
            if ((f & UiFlags.Text) != 0)
            {
                FreeRun(Tree.Payload(id));
            }

            if ((f & UiFlags.Click) != 0)
            {
                FreeClick(id);
            }

            if ((f & UiFlags.MouseDown) != 0)
            {
                _mouseDown.Remove(id);
            }

            if ((f & UiFlags.Hover) != 0)
            {
                _hover.Remove(id);
            }

            if ((f & UiFlags.Input) != 0)
            {
                _input.Remove(id);
                _submits?.Remove(id);
                _mouseUp?.Remove(id);
                _wheel?.Remove(id);
                _pinch?.Remove(id);
                _pan?.Remove(id);
                _longPress?.Remove(id);
                _tips?.Remove(id);
            }
            if ((f & UiFlags.Editor) != 0 && _editors.Remove(id, out var editor))
            {
                ForgetSecretLine(editor.Line);
                editor.Secret?.Clear();
            }

            if ((f & UiFlags.Selectable) != 0)
            {
                _selections.Remove(id);
            }

            if (_marks.Count != 0)
            {
                _marks.Remove(id);
            }

            _standsFor?.Remove(id);
            _formFields?.Remove(id);

            if ((f & UiFlags.Plan) != 0)
            {
                _plans.Remove(id);
            }

            if (HasFollowers)
            {
                FreeFollower(id, stack);
            }

            if (ui.Background != 0 || (f & UiFlags.OwnBackground) != 0)
            {
                FreeDeclarations(id);
            }

            if ((f & UiFlags.OwnBackground) != 0)
            {
                FreeBackground(ui.Background);
            }

            if ((f & UiFlags.OwnTextColor) != 0)
            {
                FreeBackground(ui.TextColor);
            }

            if ((f & UiFlags.Scroll) != 0)
            {
                _scroll.Remove(id);
            }

            ForgetOwnScrollbars(id);
            if ((f & (UiFlags.Effects | UiFlags.Content)) != 0)
            {
                FreeDrawing(id, f);
            }

            if ((f & (UiFlags.StateStyled | UiFlags.Disabled)) != 0)
            {
                FreeStates(id, f);
            }

            if ((f & UiFlags.Actions) != 0)
            {
                FreeActions(id);
            }

            if ((f & (UiFlags.Draggable | UiFlags.DropTarget)) != 0)
            {
                FreeDragDrop(id, f);
            }

            if ((f & UiFlags.Access) != 0)
            {
                FreeAccess(id);
                _forms?.Remove(id);
            }

            if ((f & UiFlags.Transitions) != 0)
            {
                FreeTransitions(id);
            }

            if (_safeAreas is { Count: > 0 })
            {
                FreeSafeArea(id);
            }

            if ((f & UiFlags.Focusable) != 0 && _ringThemes.Count > 0)
            {
                _ringThemes.Remove(id);
            }

            ui = default;
            Tree.Free(id);
        }

        AnchorsFreed();
        TellFreed();
    }

    /// <summary>A handle to the live node <paramref name="id"/>.</summary>
    internal Node NodeOf(int id) => new(this, id, Tree.Generation(id));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Check(Node n)
    {
        if (!Tree.IsLive(n.Id, n.Gen))
        {
            ThrowFreed(n);
        }

        return n.Id;
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    internal static void ThrowFreed(Node n) => throw (n == default
        ? new InvalidOperationException("This is no node: it is a default Node, never made by a builder such as UI.Div. To leave an optional child out, build the list of children without it.")
        : new ObjectDisposedException(nameof(Node), "This node has been freed."));
}
