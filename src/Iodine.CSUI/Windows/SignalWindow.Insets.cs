namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>What the system covers of the window, kept once anything did or something asked: a desktop window has only the reference.</summary>
    sealed class Covering(WindowInsets now)
    {
        public WindowInsets Now = now;
        public readonly Signal<Edges> SafeArea = new(now.SafeArea);
        public readonly Signal<float> Keyboard = new(now.Keyboard);
        public readonly Signal<Bounds?> Fold = new(now.Fold);
    }

    Covering? _covering;

    /// <summary>Gets how far in from each edge of the window the system's own bars, and the screen's corners and cutouts, reach.</summary>
    /// <value>The insets, in logical pixels: 0 on a desktop. Reading it inside a computation subscribes the computation.</value>
    /// <remarks>
    /// The window's root keeps its content clear of them, and of the keyboard, unless it says otherwise with
    /// <see cref="NodeExtensions.SafeArea"/>. A component reads its own window's through
    /// <see cref="WindowBounds.Insets"/> of <see cref="NodeLayout.WindowBounds"/>.
    /// </remarks>
    public Edges SafeArea => (_covering ??= new(default)).SafeArea.Value;

    /// <summary>Gets how far up from the window's bottom edge the on-screen keyboard reaches.</summary>
    /// <value>
    /// The keyboard's height over the window, in logical pixels, or 0 without one. It changes at each frame while the keyboard
    /// slides. Reading it inside a computation subscribes the computation.
    /// </value>
    /// <remarks>It overlaps the bottom of <see cref="SafeArea"/>: what stands above both takes the larger.</remarks>
    public float KeyboardInset => (_covering ??= new(default)).Keyboard.Value;

    /// <summary>Gets the strip where a folding phone, held partly folded, bends through the window.</summary>
    /// <value>
    /// The strip, in window coordinates, or <see langword="null"/> while the window is on one flat screen. Reading it inside a
    /// computation subscribes the computation.
    /// </value>
    /// <remarks>
    /// Show two things side by side as the strip divides the window, such as a picture above and its controls below. Popups
    /// already stay on the side their trigger is on.
    /// </remarks>
    public Bounds? Fold => (_covering ??= new(default)).Fold.Value;

    /// <summary>The insets the window's tree follows: the host's, as of this frame.</summary>
    internal WindowInsets InsetsNow => _covering is { } c ? c.Now : default;

    WindowInsets HostInsets => _windowHost is { } host ? host.Insets : default;

    /// <summary>
    /// Follow the host's insets, before styles are worked out: the nodes that keep clear of them, and what reads them. When more
    /// of the window is covered, the views around a focused field scroll its caret into what is left, in this frame. When less
    /// is, they only keep to their content.
    /// </summary>
    void TakeInsets()
    {
        var now = HostInsets;
        var was = InsetsNow;
        if (now == was)
        {
            return;
        }

        var covering = _covering ??= new(default);
        covering.Now = now;
        _store.InsetsChanged(_root);
        using (Reactive.BatchScope())
        {
            covering.SafeArea.Value = now.SafeArea;
            covering.Keyboard.Value = now.Keyboard;
            covering.Fold.Value = now.Fold;
        }

        var (safe, before) = (now.SafeArea, was.SafeArea);
        if (now.Keyboard > was.Keyboard || safe.Top > before.Top || safe.Right > before.Right || safe.Bottom > before.Bottom || safe.Left > before.Left)
        {
            KeepCaretClear();
        }
    }

    /// <summary>
    /// The caret of the field with focus may be covered: this frame scrolls the views around it, if it takes that to show it.
    /// Where the person scrolls one of them meanwhile, or it still coasts, it is theirs.
    /// </summary>
    void KeepCaretClear()
    {
        if (_focus.Focused is { IsAlive: true } field && !ScrolledByHand(field) && _store.AskToShowCaret(field.Id))
        {
            _repaint = true;
        }
    }

    /// <summary>Whether a pointer scrolls a view around a node, or one coasts since it was let go.</summary>
    bool ScrolledByHand(Node n)
    {
        foreach (var p in Presses)
        {
            if (p is { Contest: { Scrolls: true, Owner.Node: { IsAlive: true } view } } && _store.Within(n.Id, view.Id))
            {
                return true;
            }
        }

        return _motionField is { } motion && motion.CoastsAround(n.Id);
    }

    /// <summary>
    /// What shows of a scroll view's content: inside its border, clear of the app's bars it was told of, and of the window's
    /// insets where the view runs under them. Along each axis only the outermost view counts them, since it can bring what is in the others clear.
    /// </summary>
    Bounds ViewOf(int id, in Style st)
    {
        var tree = _store.Tree;
        ref readonly var box = ref tree.Box(id);
        var view = _store.ClearOfBars(id, Painter.Inner(st, new Bounds(0, 0, box.Width, box.Height)));
        var insets = InsetsNow;
        if (insets == default)
        {
            return view;
        }

        bool across = st.OverflowX == Overflow.Scroll, down = st.OverflowY == Overflow.Scroll;
        float x = 0, y = 0;
        for (int n = id; n != 0;)
        {
            ref readonly var at = ref tree.Box(n);
            (x, y) = (x + at.X, y + at.Y);
            int p = tree.StyleOf(n).Position == Position.Fixed ? 0 : tree.Parent(n);
            if (p != 0)
            {
                ref readonly var ps = ref tree.StyleOf(p);
                across &= ps.OverflowX != Overflow.Scroll;
                down &= ps.OverflowY != Overflow.Scroll;
                var shift = _store.ScrollShift(p);
                (x, y) = (x - shift.X, y - shift.Y);
            }

            n = p;
        }

        var clear = insets.ClearArea(_host.LogicalSize).Offset(new Point(-x, -y)).Intersect(view);
        return new Bounds(across && clear.Width > 0 ? clear.X : view.X, down && clear.Height > 0 ? clear.Y : view.Y,
            across && clear.Width > 0 ? clear.Width : view.Width, down && clear.Height > 0 ? clear.Height : view.Height);
    }
}
