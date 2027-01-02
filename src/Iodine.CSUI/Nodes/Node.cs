using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Represents a retained UI node: a handle, an index and a generation, into the thread's node store.</summary>
/// <remarks>
/// <para>A node is a handle the way <see cref="Effect"/> and <see cref="Memo{T}"/> are handles into the reactive graph.
/// Components are plain functions that run once and return a tree of these. Afterwards only the effects bound to
/// individual properties run again, and they write straight into the store, marking just the layout or just the paint
/// as stale.</para>
/// <para>A node is freed when <c>For</c> or <c>Show</c> drops it, or when its window is disposed. A handle to a freed
/// node reports <see cref="IsAlive"/> as <see langword="false"/>, and using it throws.</para>
/// </remarks>
public readonly struct Node : IStyledNode, IEquatable<Node>
{
    readonly UiStore? _store;
    internal readonly int Id, Gen;

    internal Node(UiStore store, int id, int gen) { _store = store; Id = id; Gen = gen; }

    Node IStyledNode.Node => this;

    ref Style IStyled.Declare(Declared properties) => ref Store.DeclareStyle(this, properties);

    bool IStyled.IsRightToLeft => Store.Tree.IsRightToLeft(Store.Check(this));

    void IStyled.SetTracks(bool columns, ReadOnlySpan<GridTrack> tracks, bool fill) => Store.SetTracks(this, columns, tracks, fill);

    /// <summary>The store the node lives in. A default handle has none, and using it throws.</summary>
    internal UiStore Store
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var s = _store;
            if (s is null)
            {
                UiStore.ThrowFreed(this);
            }

            return s;
        }
    }

    /// <summary>Gets a value indicating whether the node still exists.</summary>
    /// <value><see langword="true"/> if the handle names a live node; otherwise, <see langword="false"/>, as for a
    /// freed node or a default handle.</value>
    public bool IsAlive => _store is { } s && s.Tree.IsLive(Id, Gen);

    /// <inheritdoc />
    /// <remarks>
    /// A style shared with other nodes is copied for this node first, and the node's layout is invalidated.
    /// </remarks>
    public ref Style StyleRef => ref Store.WrittenStyle(this);

    /// <summary>Gets the node's current style.</summary>
    /// <value>The style, shared with identical nodes; read-only.</value>
    public ref readonly Style Style => ref Store.Tree.StyleOf(Store.Check(this));

    /// <summary>Adds <paramref name="child"/> after the node's other children.</summary>
    /// <param name="child">The node to add. It must not have a parent yet.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="child"/> already has a parent.</exception>
    public Node Child(Node child)
    {
        Store.AddChild(this, child);
        return this;
    }

    /// <summary>Adds <paramref name="children"/>, in order, after the node's other children.</summary>
    /// <param name="children">The nodes to add. None may have a parent yet.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">One of <paramref name="children"/> already has a parent.</exception>
    public Node Children(params ReadOnlySpan<Node> children)
    {
        var store = Store;
        foreach (var c in children)
        {
            store.AddChild(this, c);
        }

        return this;
    }

    /// <summary>Gets the node's current children, in order.</summary>
    /// <value>The children.</value>
    /// <remarks>
    /// Reading it allocates an iterator: it is for tools and tests, not frames. <see cref="FirstChild"/> and
    /// <see cref="NextSibling"/> walk the tree without allocating.
    /// </remarks>
    public IEnumerable<Node> ChildNodes => Store.ChildrenOf(this);

    /// <summary>Gets the node holding this one.</summary>
    /// <value>The parent, or <c>default</c> (not alive) for a root or a node not yet added.</value>
    public Node Parent => Link(Store.Tree.Parent(Store.Check(this)));

    /// <summary>Gets the node's first child.</summary>
    /// <value>The first child, or <c>default</c> if the node has none.</value>
    /// <remarks>With <see cref="NextSibling"/>, it walks the tree without allocating.</remarks>
    public Node FirstChild => Link(Store.Tree.FirstChild(Store.Check(this)));

    /// <summary>Gets the next child of this node's parent.</summary>
    /// <value>The next sibling, or <c>default</c> after the last.</value>
    public Node NextSibling => Link(Store.Tree.NextSibling(Store.Check(this)));

    Node Link(int id) => id == 0 ? default : _store!.NodeOf(id);

    /// <summary>
    /// Adds a handler called when the node is clicked: the primary button pressed and let go over it.
    /// </summary>
    /// <param name="handler">The handler, given the click.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The node becomes a button: it becomes <see cref="Focusable"/>, a stop for Tab, and while it has focus Enter
    /// clicks it too, and so does Space when let go, as with a native button. Key handlers hear those keys first, so
    /// one can give Enter another meaning. A surface only the pointer should use, such as a backdrop that closes a
    /// popup, says <c>Focusable(false)</c>. A node can have several click handlers: the one added last runs first.
    /// </remarks>
    public Node OnClick(Action<ClickEvent> handler) { Store.SetClick(this, handler); return this; }

    /// <summary>
    /// Adds a click handler passing <paramref name="state"/> so that a <c>static</c> lambda allocates no closure.
    /// </summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="state">The object passed to <paramref name="handler"/>.</param>
    /// <param name="handler">The handler, given <paramref name="state"/> and the click.</param>
    /// <returns>The node.</returns>
    public Node OnClick<TState>(TState state, Action<TState, ClickEvent> handler) where TState : class
    {
        Store.SetClick(this, state, handler);
        return this;
    }

    /// <summary>
    /// Adds a click handler passing <paramref name="state"/> and an integer key <paramref name="arg"/> so that
    /// repeated rows share one handler without allocating closures.
    /// </summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="state">The object passed to <paramref name="handler"/>.</param>
    /// <param name="arg">The integer argument passed to <paramref name="handler"/>.</param>
    /// <param name="handler">The handler, given <paramref name="state"/>, <paramref name="arg"/> and the click.</param>
    /// <returns>The node.</returns>
    public Node OnClick<TState>(TState state, int arg, Action<TState, int, ClickEvent> handler) where TState : class
    {
        Store.SetClick(this, state, arg, handler);
        return this;
    }

    /// <summary>Adds a handler called when a mouse button, finger or pen presses the node.</summary>
    /// <param name="handler">The handler, given the press.</param>
    /// <returns>The node.</returns>
    /// <remarks>Handlers add up, the one added last running first.</remarks>
    public Node OnMouseDown(Action<MouseDownEvent> handler) { Store.SetMouseDown(this, handler); return this; }

    /// <summary>Adds a handler called when the pointer comes over the node or leaves it.</summary>
    /// <param name="handler">The handler, given <see langword="true"/> as the pointer comes over the node and
    /// <see langword="false"/> as it leaves.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Handlers add up, the one added last running first. A pointer that stands still is heard too: a node built, moved
    /// or scrolled under it hears it come over it once the frame that shows it is drawn, and one moved away hears it
    /// leave. A drag in progress holds them back until the pointer moves again. A finger hovers nothing: nothing is said
    /// of it, so show nothing on hover alone that a touch screen would miss.
    /// </remarks>
    public Node OnHover(Action<bool> handler) { Store.SetHover(this, handler); return this; }

    /// <summary>
    /// Adds a handler called when the button that pressed the node, or a node inside it, comes up, wherever the pointer
    /// is then.
    /// </summary>
    /// <param name="handler">The handler, given the release.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Every press ends with one, so it ends what <see cref="OnMouseDown"/> began. <see cref="MouseUpEvent.IsCanceled"/>
    /// says the press became something else first, such as a scroll by touch. Pressed nodes hear it innermost first,
    /// before any click. Handlers add up, the one added last running first.
    /// </remarks>
    public Node OnMouseUp(Action<MouseUpEvent> handler) { Store.SetMouseUp(this, handler); return this; }

    /// <summary>
    /// Adds a handler called for the wheel or trackpad over the node, innermost first and before the node scrolls.
    /// </summary>
    /// <param name="handler">The handler, given the wheel event. It returns <see langword="true"/> to take the event,
    /// or <see langword="false"/> to let it go on to the node's own scrolling and the nodes around it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Handlers add up: the one added last hears the event first, and returning <see langword="true"/> stops the
    /// others.
    /// </remarks>
    public Node OnWheel(Func<ScrollWheelEvent, bool> handler) { Store.SetWheel(this, handler); return this; }

    /// <summary>Adds a handler called as two fingers pinch or spread over the node, on a trackpad or a touch screen.</summary>
    /// <param name="handler">The handler, given the pinch. It returns <see langword="true"/> to take it, or
    /// <see langword="false"/> to let it go on to the nodes around it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The innermost node under the pointer whose handler takes the pinch as it begins hears the rest of it, wherever the
    /// pointer goes, until it ends. Multiply each event's <see cref="PinchEvent.Scale"/> for the scale since it began.
    /// Handlers add up: the one added last hears the event first, and returning <see langword="true"/> stops the others.
    /// </remarks>
    public Node OnPinch(Func<PinchEvent, bool> handler) { Store.SetPinch(this, handler); return this; }

    /// <summary>Adds a handler that takes drags: a slider's, a splitter's, a card swiped away.</summary>
    /// <param name="handler">The handler, given the pan. As the pan begins, it returns <see langword="true"/> to take the
    /// drag, or <see langword="false"/> to leave it to the nodes around it; while none takes it, it is asked again with
    /// each move. What it returns after that is not looked at.</param>
    /// <param name="along">The way the node is dragged, or <see langword="null"/> for either way. A drag mostly the other
    /// way goes to a node around it that wants it, so a page can scroll under a finger that began on a slider.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>A drag has one owner. Once the pointer has moved 4 pixels, the innermost node the press went through that is
    /// dragged that way is asked first: one that pans, one that can be picked up (<c>Draggable</c>), or a view that
    /// scrolls, for a finger or with <c>DragScroll</c>, and isn't already at that end. Where one node alone wants the drag and
    /// nothing wants a click or a long press, its pan begins with the first move.</para>
    /// <para>The owner hears every move until the button comes up, wherever the pointer goes, and then
    /// <see cref="PanPhase.Ended"/>, or <see cref="PanPhase.Canceled"/>. The other nodes hear <see cref="OnMouseUp"/>,
    /// canceled, and nothing is clicked. Handlers add up, the one added last asked first.</para>
    /// </remarks>
    public Node OnPan(Func<PanEvent, bool> handler, Orientation? along = null) { Store.SetPan(this, handler, along); return this; }

    /// <summary>Adds a handler called when the primary button is held on the node for half a second, within 10 pixels of where it went down.</summary>
    /// <param name="handler">The handler, given the long press. It returns <see langword="true"/> to take the press, or
    /// <see langword="false"/> to leave it to the nodes around it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The innermost node whose handler takes it has the press: it can't become a drag or a click, and the other nodes
    /// hear <see cref="OnMouseUp"/>, canceled. Nothing shows that a node can be held, and a keyboard can't hold it, so
    /// offer what it does somewhere else too. Handlers add up, the one added last asked first. A finger feels a medium impact
    /// as its press is taken, unless the handler answers with a <see cref="Haptics"/> of its own; one of strength 0 is silent.
    /// </remarks>
    public Node OnLongPress(Func<LongPressEvent, bool> handler) { Store.SetLongPress(this, handler); return this; }

    /// <summary>
    /// Adds a handler called when the pointer moves over the node, and wherever it moves while a press that began on
    /// the node is held.
    /// </summary>
    /// <param name="handler">The handler, given the move.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press on the node captures the pointer until the button is released, or until the drag becomes something
    /// else's: a view around the node that scrolls by dragging takes it, and <see cref="OnMouseUp"/> says so. A node that
    /// is dragged takes drags with <see cref="OnPan"/>. Handlers add up, the one added last running first.
    /// </remarks>
    public Node OnMouseMove(Action<MouseMoveEvent> handler)
    {
        ref var h = ref Store.InputRef(this);
        h.MouseMove = h.MouseMove is { } earlier ? handler + earlier : handler;
        return this;
    }

    /// <summary>
    /// Adds a handler called for a key pressed while this node or one inside it has focus, innermost first.
    /// </summary>
    /// <param name="handler">The handler, given the key. It returns <see langword="true"/> when it handled the key, to
    /// stop it going further up.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Keys no node handles fall to the window: Tab moves focus. A node can have several handlers: the one added last
    /// hears the key first, and returning <see langword="true"/> stops the others.
    /// </remarks>
    public Node OnKeyDown(Func<KeyDownEvent, bool> handler)
    {
        ref var h = ref Store.InputRef(this);
        h.KeyDown = Before(handler, h.KeyDown);
        return this;
    }

    /// <summary>
    /// Adds a handler called for a key released while this node or one inside it has focus, as <see cref="OnKeyDown"/>
    /// is for a key pressed.
    /// </summary>
    /// <param name="handler">The handler, given the key. It returns <see langword="true"/> when it handled the key, to
    /// stop it going further up.</param>
    /// <returns>The node.</returns>
    public Node OnKeyUp(Func<KeyUpEvent, bool> handler)
    {
        ref var h = ref Store.InputRef(this);
        h.KeyUp = Before(handler, h.KeyUp);
        return this;
    }

    /// <summary>
    /// Adds a handler called for text typed while this node or one inside it has focus, as <see cref="OnKeyDown"/> is
    /// for keys.
    /// </summary>
    /// <param name="handler">The handler, given what the keys produced, after the keyboard layout and dead keys. It
    /// returns <see langword="true"/> when it handled the text, to stop it going further up.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A handler that moves focus into a text field and doesn't handle the text leaves it to that field, which types it,
    /// as a page does: a menu's trigger hands what is typed on it to the menu's search field so.
    /// </remarks>
    public Node OnTextInput(Func<TextInputEvent, bool> handler) => OnTextInput(handler, keyboard: true);

    /// <summary>
    /// Adds a handler called for text typed while this node or one inside it has focus, and says whether typing is what the
    /// node is for.
    /// </summary>
    /// <param name="handler">The handler, given what the keys produced, after the keyboard layout and dead keys. It
    /// returns <see langword="true"/> when it handled the text, to stop it going further up.</param>
    /// <param name="keyboard"><see langword="true"/> to have a system with an on-screen keyboard show it while the node has focus,
    /// as for an editor the app draws itself; <see langword="false"/> to hear a hardware keyboard alone, as for finding an item of
    /// a list by its first letters.</param>
    /// <returns>The node.</returns>
    /// <remarks>See <see cref="OnTextInput(Func{TextInputEvent, bool})"/>. The keyboard shows if any of a node's handlers wants it.</remarks>
    public Node OnTextInput(Func<TextInputEvent, bool> handler, bool keyboard)
    {
        ref var h = ref Store.InputRef(this);
        h.TextInput = Before(handler, h.TextInput);
        h.TextKeyboard |= keyboard;
        return this;
    }

    /// <summary>Adds a handler called when the node gains focus or loses it.</summary>
    /// <param name="handler">The handler, given <see langword="true"/> as the node gains focus and
    /// <see langword="false"/> as it loses it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Handlers add up, the one added last running first. A node that is hidden or removed while it has focus loses it, and
    /// hears so once: as it is removed, with all it reads still there, or by the next frame or input after it is hidden.
    /// </remarks>
    public Node OnFocus(Action<bool> handler)
    {
        ref var h = ref Store.InputRef(Store.ControlOf(this));
        h.Focus = h.Focus is { } earlier ? handler + earlier : handler;
        return this;
    }

    internal static Func<T, bool> Before<T>(Func<T, bool> later, Func<T, bool>? earlier) =>
        earlier is null ? later : e => later(e) || earlier(e);

    /// <summary>Makes the node take focus when pressed, and a stop for Tab and Shift+Tab, in tree order.</summary>
    /// <param name="focusable"><see langword="true"/> to make the node focusable; <see langword="false"/> to keep it
    /// out of focus and Tab, even once it has a click handler.</param>
    /// <returns>The node.</returns>
    /// <remarks>A node with a click handler is focusable already.</remarks>
    public Node Focusable(bool focusable = true) { Store.SetFocusable(this, focusable); return this; }

    /// <summary>
    /// Makes a press on the node, or on a node inside it that cannot take focus, leave focus where it is instead of
    /// moving it to nothing.
    /// </summary>
    /// <param name="keeps"><see langword="true"/> to leave focus where it is; <see langword="false"/> to stop.</param>
    /// <returns>The node.</returns>
    /// <remarks>A number field's stepper buttons keep the caret in their field this way. A focusable node takes focus by
    /// Tab and from code still: a button that formats what is selected in a text is pressed without leaving the text, and
    /// reached by key.</remarks>
    public Node KeepsFocus(bool keeps = true)
    {
        if (keeps)
        {
            Store.GainFlag(this, UiFlags.KeepsFocus);
        }
        else
        {
            Store.SetFlag(this, UiFlags.KeepsFocus, false);
        }

        return this;
    }

    /// <summary>
    /// Sets whether Tab and Shift+Tab stop at the node, as they do at every focusable node unless told otherwise.
    /// </summary>
    /// <param name="stop"><see langword="true"/> to make the node a Tab stop; <see langword="false"/> to have Tab pass
    /// it by.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// An item of a group that moves focus with the arrow keys says <see langword="false"/> for all but the group's
    /// current item, so Tab enters the group at that item and leaves from it. The node can still take focus by press,
    /// by key or from <see cref="Focus"/>.
    /// </remarks>
    public Node TabStop(bool stop = true) { Store.SetFlag(this, UiFlags.NotTabStop, !stop); return this; }

    /// <summary>
    /// Keeps the node focusable while it is disabled: it stays a Tab stop, can take focus, and keeps focus when it
    /// becomes disabled.
    /// </summary>
    /// <param name="focusable"><see langword="true"/> to keep the node focusable while disabled;
    /// <see langword="false"/> to stop.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// While disabled the node takes no clicks, presses or keys, which go on to its ancestors, so the arrow keys still
    /// move through a group past a disabled item. It is for controls a person should still find, such as a disabled tab
    /// or toolbar button, or one that disables itself while it works.
    /// </remarks>
    public Node FocusableWhenDisabled(bool focusable = true) { Store.SetFlag(this, UiFlags.FocusableDisabled, focusable); return this; }

    /// <summary>Sets whether Enter clicks the node while it has focus, as it does a button; Space still does.</summary>
    /// <param name="on"><see langword="true"/> to have Enter click the node; <see langword="false"/> to leave Enter to
    /// the nodes around it.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A check box or a radio button says <see langword="false"/>, so a form or a dialog can take Enter.
    /// </remarks>
    public Node ActivateOnEnter(bool on = true) { Store.SetFlag(this, UiFlags.NoEnterActivation, !on); return this; }

    /// <summary>
    /// Sets whether Space clicks the node as it goes down rather than as it comes up, its release then doing nothing,
    /// as a native toolbar's buttons do.
    /// </summary>
    /// <param name="on"><see langword="true"/> to click as Space goes down; <see langword="false"/> to click as it
    /// comes up.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is for the buttons of a group the arrow keys move through: a toolbar, a toggle group, a tab list, a menubar.
    /// </remarks>
    public Node PressOnKeyDown(bool on = true)
    {
        if (on || (Store.Ui[Store.Check(this)].Flags & UiFlags.Input) != 0)
        {
            Store.InputRef(this).PressOnKeyDown = on;
        }

        return this;
    }

    /// <summary>Sets what an iPad's pointer does as it comes onto the node: become a highlight behind it, go under it, or stay.</summary>
    /// <param name="effect">What it does. The default lets the system choose by the node's size.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The pointer takes the shape of the node's box with its rounded corners, and <see cref="HitOutset"/> doesn't change that.
    /// It goes before the node's cursor. A disabled node has none. The pointers of the other platforms stay as they are.
    /// </remarks>
    public Node PointerEffect(PointerEffect effect = Iodine.CSUI.PointerEffect.Automatic)
    {
        int id = Store.Check(this);
        if (effect != Iodine.CSUI.PointerEffect.None || (Store.Ui[id].Flags & UiFlags.Input) != 0)
        {
            Store.InputRef(this).PointerEffect = effect;
            Store.HasPointerEffect |= effect != Iodine.CSUI.PointerEffect.None;
        }

        return this;
    }

    /// <summary>
    /// Has the node take the pointer beyond its box too, so that what is drawn small or apart from its neighbors is easy to hit.
    /// </summary>
    /// <param name="x">How far to its left and right, in pixels.</param>
    /// <param name="y">How far above and below, in pixels.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Layout and what is drawn stay as they were. A node drawn later keeps its own part of the room, as it does of the box,
    /// and an ancestor that clips its content clips the room too. Rows with a gap between them take the whole of it with half
    /// the gap each.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is negative or isn't a finite number.</exception>
    public Node HitOutset(float x, float y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(float.IsFinite(x) ? nameof(y) : nameof(x));
        }

        int id = Store.Check(this);
        var outset = new Size(x, y);
        if (outset != default || (Store.Ui[id].Flags & UiFlags.Input) != 0)
        {
            ref var input = ref Store.InputRef(this);
            if (input.HitOutset != outset)
            {
                input.HitOutset = outset;
                Store.HasHitOutset = true;
                Store.InvalidatePaint(id);
            }
        }

        return this;
    }

    /// <summary>
    /// Makes the node a place that moves its window when dragged, as a title bar does: a press on it, or on what it holds
    /// that takes no press of its own, drags the window through the OS, and a double click there does what one on the
    /// platform's title bars does (on macOS by the choice in System Settings, on Windows maximize or restore).
    /// </summary>
    /// <param name="on"><see langword="true"/> to drag the window from the node; <see langword="false"/> to stop.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press that drags the window never reaches the window's content. A button, a field or anything else that takes
    /// presses inside the node keeps its own, and so does an overlay drawn over it. It works in a window on screen; a
    /// host that can't move its window ignores it. A custom title bar, in a window opened with
    /// <see cref="TitleBarStyle.Hidden"/> or <see cref="TitleBarStyle.None"/>, is made this way.
    /// </remarks>
    public Node WindowDrag(bool on = true)
    {
        if (on || (Store.Ui[Store.Check(this)].Flags & UiFlags.Input) != 0)
        {
            Store.InputRef(this).WindowDrag = on;
            Store.HasWindowDrag |= on;
        }

        return this;
    }

    /// <summary>
    /// Makes the node the default button of the dialog or window around it: Enter presses it when nothing that has focus
    /// takes Enter, as when focus is in a text field.
    /// </summary>
    /// <param name="on"><see langword="true"/> to make it the default button; <see langword="false"/> to stop.</param>
    /// <returns>The node.</returns>
    public Node DefaultButton(bool on = true) => DialogButton(on ? DialogButtonRole.Default : DialogButtonRole.None);

    /// <summary>
    /// Makes the node the cancel button of the dialog or window around it: Escape presses it when nothing else takes
    /// Escape.
    /// </summary>
    /// <param name="on"><see langword="true"/> to make it the cancel button; <see langword="false"/> to stop.</param>
    /// <returns>The node.</returns>
    public Node CancelButton(bool on = true) => DialogButton(on ? DialogButtonRole.Cancel : DialogButtonRole.None);

    /// <summary>
    /// Gives the node an access key: where the platform uses them, Alt with <paramref name="key"/> presses the node, or
    /// focuses it if it takes text, from anywhere in its dialog or window.
    /// </summary>
    /// <param name="key">The letter or digit, matched without regard to case; <c>'\0'</c> to take the key away.</param>
    /// <returns>The node.</returns>
    public Node AccessKey(char key)
    {
        if (key != '\0' || (Store.Ui[Store.Check(this)].Flags & UiFlags.Input) != 0)
        {
            Store.InputRef(this).AccessKey = char.ToUpperInvariant(key);
        }

        return this;
    }

    Node DialogButton(DialogButtonRole role)
    {
        if (role != DialogButtonRole.None || (Store.Ui[Store.Check(this)].Flags & UiFlags.Input) != 0)
        {
            Store.InputRef(this).DialogRole = role;
        }

        return this;
    }

    /// <summary>Lets the reader select this text node's text and copy it.</summary>
    /// <param name="highlight">The selection's colour, or <see langword="null"/> for the default.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Drag to select, double-press for a word, triple-press for a paragraph, and copy with ⌘C (Ctrl+C elsewhere). The
    /// node takes focus when pressed. A finger's drag scrolls what is around the node instead, and its taps select as it
    /// lifts.
    /// </remarks>
    public Node Selectable(Rgba? highlight = null) { Store.MakeSelectable(this, highlight ?? UiStore.DefaultSelectionColor); return this; }

    /// <summary>Gives the node, or the control it stands for, focus in its window.</summary>
    /// <remarks>Before the node is in a window, it takes focus when it is mounted.</remarks>
    public void Focus() => Store.RequestFocus(this);

    /// <summary>
    /// Clicks the node as a key press does: its click handlers run with the primary button at its centre and
    /// <see cref="PointerKind.Keyboard"/>.
    /// </summary>
    /// <remarks>Nothing happens when the node has no click handler or is disabled.</remarks>
    public void Click() => Store.Click(this);

    /// <summary>Gets the control the node stands for, such as the field in a box made of a field and its title.</summary>
    /// <value>The control that <see cref="NodeExtensions.StandsFor"/> gave the node, through each that stands for the next, or
    /// the node itself when it stands for none.</value>
    public Node Control => Store.ControlOf(this);

    /// <summary>Gets a value indicating whether the node, or the control it stands for, has focus in its window.</summary>
    /// <value><see langword="true"/> if the node is focused; otherwise, <see langword="false"/>.</value>
    public bool IsFocused => (Store.Ui[Store.Check(Store.ControlOf(this))].Flags & UiFlags.Focused) != 0;

    /// <summary>Gets a value indicating whether any of the node's properties move to new values by a transition.</summary>
    internal bool HasTransitions => Store.HasTransitions(Store.Check(this));

    /// <summary>Gets the states the node is in now, as its styles see them.</summary>
    /// <value>The states, such as hovered, focused, checked or open.</value>
    public NodeStates States => Store.StatesNow(Store.Check(this));

    /// <summary>Gets a value indicating whether the node, or a node holding it, is disabled.</summary>
    /// <value><see langword="true"/> if the node or an ancestor is disabled; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsDisabled => Store.IsDisabled(Store.Check(this));

    /// <summary>Gets a value indicating whether the node, or the control it stands for, could take focus now.</summary>
    /// <value><see langword="true"/> if the node is focusable, neither it nor a node holding it is hidden, and it is
    /// not disabled (or is focusable when disabled); otherwise, <see langword="false"/>.</value>
    /// <remarks>A group moving focus with the arrow keys passes over the nodes that cannot. A node that hears it lost focus
    /// because it is being removed can't take it back, so its handler can tell that from focus that moved on.</remarks>
    public bool CanFocus => Store.CanFocus(Store.Check(Store.ControlOf(this)));

    /// <summary>Gets a text field's or selectable text's selection, as UTF-16 offsets into its text.</summary>
    /// <value><c>Anchor</c> where the selection began and <c>Caret</c> where it ends, where a field's caret blinks.
    /// They are equal when nothing is selected, and while an input method composes: its text isn't the field's yet, so
    /// both are where it will go.</value>
    /// <remarks>
    /// A binding that reads it runs again when the selection or the text changes, in the same frame. To follow the
    /// selection on the screen, ask <see cref="NodeLayout.TextBounds"/> for its box.
    /// </remarks>
    public (int Anchor, int Caret) Selection
    {
        get
        {
            var store = Store;
            store.ReadsText(this);
            return store.SelectionOf(this);
        }
    }

    /// <summary>
    /// Selects the text from <paramref name="anchor"/> to <paramref name="caret"/> in a text field or selectable text.
    /// </summary>
    /// <param name="anchor">The UTF-16 offset where the selection begins.</param>
    /// <param name="caret">The UTF-16 offset where it ends, where the caret goes.</param>
    /// <remarks>
    /// The offsets are clamped to the text and moved off the middle of a character. Selectable text shows the selection
    /// while it has focus.
    /// </remarks>
    public void Select(int anchor, int caret) => Store.SetSelection(this, anchor, caret);

    /// <summary>Gets a rich text area's formatting commands.</summary>
    /// <value>The commands for this node, a rich text area made by <c>UI.RichTextArea</c>.</value>
    public TextFormatting Formatting => new(this);

    /// <summary>
    /// Gets where the node's top-left corner is drawn in its window, from the last layout, the current scroll offsets and
    /// the transforms on the node and around it.
    /// </summary>
    /// <value>The corner, in logical pixels.</value>
    /// <remarks>
    /// To find where in the node the pointer is, read <see cref="MouseDownEvent.LocalPosition"/> or call
    /// <see cref="ToLocal"/>: subtracting this from a window position is wrong once something around the node is scaled
    /// or turned.
    /// </remarks>
    public Point WindowPosition => ToWindow(Point.Zero);

    /// <summary>The middle of the node in the window, where it is drawn: of its first line, for part of some text, as the middle of its box may be between its lines.</summary>
    internal Point MiddleInWindow => Store.MiddleOf(this);

    /// <summary>Converts a position in the window to one in the node.</summary>
    /// <param name="window">The position, in logical pixels from the window's top-left corner.</param>
    /// <returns>
    /// The position, in logical pixels from the top-left corner of the node's border box, before any transform on the
    /// node or around it.
    /// </returns>
    /// <remarks>
    /// It goes back through scrolling and transforms as of the last layout, and isn't tracked. A pointer event already
    /// holds its position in the node that hears it, as <see cref="MouseDownEvent.LocalPosition"/>; this finds it in
    /// another node, such as a slider's track from a handler on its thumb.
    /// </remarks>
    public Point ToLocal(Point window) => Store.PlaceOf(Store.Check(this)).ToLocal(window);

    /// <summary>Converts a position in the node to where it is drawn in the window.</summary>
    /// <param name="local">The position, in logical pixels from the top-left corner of the node's border box.</param>
    /// <returns>The position, in logical pixels from the window's top-left corner.</returns>
    /// <remarks>It is the way back from <see cref="ToLocal"/>, and isn't tracked.</remarks>
    public Point ToWindow(Point local) => Store.PlaceOf(Store.Check(this)).ToWindow(local);

    /// <summary>Gets or sets the text of a text node or a text field.</summary>
    /// <value>The text.</value>
    /// <remarks>
    /// Setting it copies the characters into the node's own storage and, if they differ, reshapes the line and lays out
    /// again. Reading it makes a string: it is for tools and tests, not frames.
    /// </remarks>
    public string Text
    {
        get => Store.GetText(this);
        set => Store.SetText(this, value);
    }

    /// <summary>Sets a text node's characters from any span, such as a stack buffer, with no string needed.</summary>
    /// <param name="text">The new text.</param>
    public void SetText(ReadOnlySpan<char> text) => Store.SetText(this, text);

    /// <summary>Gets the background this node paints: its own, if it has one, otherwise its style's.</summary>
    /// <value>The background colour.</value>
    public Rgba Background => Store.BackgroundOf(Store.Check(this));

    /// <summary>Gives the node its own background, which wins over its style's.</summary>
    /// <param name="c">The background colour.</param>
    /// <remarks>
    /// Bindings such as <c>.Bg(() => …)</c> use this: a bound background lives on the node, so changing it never copies
    /// a shared style. It replaces no binding, which writes again when its inputs change; <c>.Bg(color)</c> does.
    /// </remarks>
    public void SetBackground(Rgba c) => Store.SetBackground(this, c);

    /// <summary>
    /// Gives the node its own text colour, which wins over its style's and passes down to the text it holds.
    /// </summary>
    /// <param name="c">The text colour.</param>
    /// <remarks>
    /// The colour is kept beside the style, as a bound background is, so a theme switch touches neither the style table
    /// nor its sharing. Text under the node is recoloured in place; a subtree that draws nothing with the colour costs
    /// nothing.
    /// </remarks>
    public void SetTextColor(Rgba c) => Store.SetTextColor(this, c);

    /// <summary>Sets the colour of the node's border, on every side.</summary>
    /// <param name="c">The border colour.</param>
    /// <remarks>Only the node's box is restyled; nothing is laid out again.</remarks>
    public void SetBorderColor(Rgba c) => Store.SetBorderColor(this, c);

    /// <summary>
    /// Hides or shows the node: a hidden node takes no space, paints nothing, takes no events and is left out of the
    /// accessibility tree.
    /// </summary>
    /// <param name="hidden"><see langword="true"/> to hide the node; <see langword="false"/> to show it.</param>
    public void SetHidden(bool hidden) => Store.SetHidden(this, hidden);

    /// <summary>Marks the node's layout as stale, so that its window lays it out again at the next frame.</summary>
    public void InvalidateLayout() => Store.Tree.MarkDirty(Store.Check(this));

    /// <summary>Marks the window holding the node for a repaint at the next frame.</summary>
    public void InvalidatePaint() => Store.InvalidatePaint(Store.Check(this));

    /// <summary>Gets the last frame's layout of the node.</summary>
    /// <value>The node's box, relative to its parent.</value>
    public LayoutBox Layout => Store.Tree.Box(Store.Check(this));

    /// <summary>
    /// Gets how far the node's in-flow content reached at the last layout, from its border box's corner, padding
    /// included.
    /// </summary>
    /// <value>The size a scroll container scrolls over, or what a node whose style has
    /// <see cref="Style.MeasureContent"/> holds. Any other node gives its own size.</value>
    /// <remarks>Along the axes it scrolls, a scroll container's content takes in what runs out of its children, such as a line
    /// that doesn't wrap, unless they hide it or scroll it themselves.</remarks>
    public Size ContentSize
    {
        get
        {
            var store = Store;
            return store.WholeContent(store.Check(this));
        }
    }

    /// <summary>Gets or sets how far a scroll container's content is scrolled.</summary>
    /// <value>The offset, clamped to the content at the next paint.</value>
    public Point ScrollOffset
    {
        get
        {
            var store = Store;
            int id = store.Check(this);
            return store.WholeOffset(id, store.ScrollOf(id));
        }
        set
        {
            var store = Store;
            int id = store.Check(this);
            var to = new Point(value.X, value.Y - store.Tree.OriginOf(id));
            ref var s = ref store.ScrollRef(id);
            if (s == to)
            {
                return;
            }

            s = to;
            store.Tree.MarkMoved(id, MoveMarks.Scrolled);
            store.InvalidatePaint(id);
            store.ScrollMoved(id, byUser: false);
        }
    }

    /// <summary>
    /// Sets whether the window draws its overlay scrollbars over this scroll view, as it does by default.
    /// </summary>
    /// <param name="shown"><see langword="true"/> to draw the window's scrollbars; <see langword="false"/> for a view
    /// with scrollbars of its own, such as a scroll area's.</param>
    /// <returns>The node.</returns>
    public Node Scrollbars(bool shown)
    {
        var store = Store;
        store.SetOwnScrollbars(store.Check(this), !shown);
        store.InvalidatePaint(Id);
        return this;
    }

    /// <summary>Leaves what a scroll view shows where it is on the screen while room is made before it, or taken away.</summary>
    /// <param name="by">How much more there is above what the view holds from this frame's layout on; below 0 for less.</param>
    /// <remarks>
    /// <para>Call it as the view's padding at the top or something before its content changes by as much. The view's offset takes
    /// the difference, and a finger that drags the view goes on from there. What the offset can't take stretches the view past its
    /// start, from where it springs back.</para>
    /// <para>So a pull to refresh makes room for its spinner under the finger, with nothing moving, and takes it back at the
    /// end in the view's own spring.</para>
    /// </remarks>
    public void KeepShown(float by)
    {
        var store = Store;
        int id = store.Check(this);
        if (store.FindWindow(id) is { } window)
        {
            window.KeepShown(this, by);
        }
        else
        {
            ScrollOffset = new Point(ScrollOffset.X, MathF.Max(0, ScrollOffset.Y + by));
        }
    }

    /// <summary>Scrolls the node, a scroll view, to a place in its content.</summary>
    /// <param name="offset">The place that comes to the view's start, no further than the content goes.</param>
    /// <param name="animate"><see langword="true"/> to ease the scroll; <see langword="false"/> to jump.</param>
    /// <remarks>
    /// The last place asked for is where the view ends up: one it was easing or coasting to is given up, and so is a node or an item
    /// that was to show in it. A finger that holds the view moves it on from there. Content added just before counts, though it isn't
    /// laid out yet. To show a node wherever it is, use <see cref="ScrollIntoView"/> on that.
    /// </remarks>
    public void ScrollTo(Point offset, bool animate = false)
    {
        var store = Store;
        if (store.FindWindow(store.Check(this)) is { } window && window.ScrollTo(this, offset, animate))
        {
            return;
        }

        ScrollOffset = offset;
    }

    /// <summary>Scrolls every scroll view around the node so that it shows.</summary>
    /// <param name="align">Where the node lands in each view.</param>
    /// <param name="animate"><see langword="true"/> to ease the scroll; <see langword="false"/> to jump.</param>
    /// <remarks>
    /// It happens at the window's next frame, after layout, so a node just added can be scrolled to at once. Moving
    /// focus with Tab does this for the node it reaches.
    /// </remarks>
    public void ScrollIntoView(ScrollAlign align = ScrollAlign.Nearest, bool animate = false) =>
        Store.RequestScrollIntoView(this, align, animate);

    /// <inheritdoc />
    public bool Equals(Node o) => Id == o.Id && Gen == o.Gen && ReferenceEquals(_store, o._store);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Node o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);

    /// <inheritdoc />
    /// <remarks>
    /// It says what the node is, for a debugger, a log or a failing test: its role and label, or its text, such as
    /// <c>Button "Send"</c>, <c>text "Copied."</c> or <c>box</c>. Either is cut short after 40 characters.
    /// </remarks>
    public override string ToString()
    {
        if (!IsAlive)
        {
            return Id == 0 ? "no node" : "a freed node";
        }

        var store = Store;
        var info = store.AccessOf(Id);
        bool text = (store.Ui[Id].Flags & UiFlags.Text) != 0;
        string what = info is { Role: not Role.Unknown } ? info.Role.ToString() : text ? "text" : "box";
        string? words = info?.Label ?? (text ? store.GetText(this) : null);
        return words is null ? what : $"{what} \"{(words.Length > 40 ? string.Concat(words.AsSpan(0, 39), "…") : words)}\"";
    }

    /// <summary>Returns whether two handles name the same node.</summary>
    /// <param name="a">The first handle.</param>
    /// <param name="b">The second handle.</param>
    /// <returns><see langword="true"/> if both name the same node in the same store; otherwise,
    /// <see langword="false"/>.</returns>
    public static bool operator ==(Node a, Node b) => a.Equals(b);

    /// <summary>Returns whether two handles name different nodes.</summary>
    /// <param name="a">The first handle.</param>
    /// <param name="b">The second handle.</param>
    /// <returns><see langword="true"/> if the handles name different nodes; otherwise,
    /// <see langword="false"/>.</returns>
    public static bool operator !=(Node a, Node b) => !a.Equals(b);
}

/// <summary>
/// Something styled that is one node in the tree: a <see cref="CSUI.Node"/>, or a control built on one, such as a
/// <see cref="VirtualList{T}"/>. A style method that takes a value sets the style once; its twin that takes a function
/// or a signal binds it, and works on any of these: <c>.Bg(Rgba.Red)</c>, <c>.Bg(() => …)</c>, <c>.Bg(t => t.Surface)</c>.
/// </summary>
public interface IStyledNode : IStyled
{
    /// <summary>Gets the node in the tree that bindings write to.</summary>
    /// <value>The node.</value>
    Node Node { get; }
}
