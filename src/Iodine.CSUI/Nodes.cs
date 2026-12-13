using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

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

    /// <summary>The store the node lives in. A default handle has none, and using it throws as a freed one does.</summary>
    internal UiStore Store
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var s = _store;
            if (s is null)
            {
                UiStore.ThrowFreed();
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
    public ref Style StyleRef => ref Store.MutableStyle(this);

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

    /// <summary>Adds a handler called when a mouse button, finger or pen presses the node.</summary>
    /// <param name="handler">The handler, given the press.</param>
    /// <returns>The node.</returns>
    /// <remarks>Handlers add up, the one added last running first.</remarks>
    public Node OnMouseDown(Action<MouseDownEvent> handler) { Store.SetMouseDown(this, handler); return this; }

    /// <summary>Adds a handler called when the pointer comes over the node or leaves it.</summary>
    /// <param name="handler">The handler, given <see langword="true"/> as the pointer comes over the node and
    /// <see langword="false"/> as it leaves.</param>
    /// <returns>The node.</returns>
    /// <remarks>Handlers add up, the one added last running first.</remarks>
    public Node OnHover(Action<bool> handler) { Store.SetHover(this, handler); return this; }

    /// <summary>
    /// Adds a handler called when the button that pressed the node, or a node inside it, comes up, wherever the pointer
    /// is then.
    /// </summary>
    /// <param name="handler">The handler, given the release.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It ends a press or a drag that began here (see <see cref="OnMouseMove"/>). Pressed nodes hear it innermost
    /// first, before any click. Handlers add up, the one added last running first.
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

    /// <summary>
    /// Adds a handler called when the pointer moves over the node, and wherever it moves while a press that began on
    /// the node is held.
    /// </summary>
    /// <param name="handler">The handler, given the move.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press on the node captures the pointer until the button is released. Handlers add up, the one added last
    /// running first.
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
    public Node OnTextInput(Func<TextInputEvent, bool> handler)
    {
        ref var h = ref Store.InputRef(this);
        h.TextInput = Before(handler, h.TextInput);
        return this;
    }

    /// <summary>Adds a handler called when the node gains focus or loses it.</summary>
    /// <param name="handler">The handler, given <see langword="true"/> as the node gains focus and
    /// <see langword="false"/> as it loses it.</param>
    /// <returns>The node.</returns>
    /// <remarks>Handlers add up, the one added last running first.</remarks>
    public Node OnFocus(Action<bool> handler)
    {
        ref var h = ref Store.InputRef(this);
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
    /// <remarks>A number field's stepper buttons keep the caret in their field this way.</remarks>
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
    /// node takes focus when pressed.
    /// </remarks>
    public Node Selectable(Rgba? highlight = null) { Store.MakeSelectable(this, highlight ?? UiStore.DefaultSelectionColor); return this; }

    /// <summary>Gives the node focus in its window.</summary>
    /// <remarks>Before the node is in a window, it takes focus when it is mounted.</remarks>
    public void Focus() => Store.RequestFocus(this);

    /// <summary>
    /// Clicks the node as a key press does: its click handlers run with the primary button at its centre and
    /// <see cref="PointerKind.Keyboard"/>.
    /// </summary>
    /// <remarks>Nothing happens when the node has no click handler or is disabled.</remarks>
    public void Click() => Store.Click(this);

    /// <summary>Gets a value indicating whether the node has focus in its window.</summary>
    /// <value><see langword="true"/> if the node is focused; otherwise, <see langword="false"/>.</value>
    public bool IsFocused => (Store.Ui[Store.Check(this)].Flags & UiFlags.Focused) != 0;

    /// <summary>Gets the states the node is in now, as its styles see them.</summary>
    /// <value>The states, such as hovered, focused, checked or open.</value>
    public NodeStates States => Store.StatesNow(Store.Check(this));

    /// <summary>Gets a value indicating whether the node, or a node holding it, is disabled.</summary>
    /// <value><see langword="true"/> if the node or an ancestor is disabled; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsDisabled => Store.IsDisabled(Store.Check(this));

    /// <summary>Gets a value indicating whether the node could take focus now.</summary>
    /// <value><see langword="true"/> if the node is focusable, neither it nor a node holding it is hidden, and it is
    /// not disabled (or is focusable when disabled); otherwise, <see langword="false"/>.</value>
    /// <remarks>A group moving focus with the arrow keys passes over the nodes that cannot.</remarks>
    public bool CanFocus => Store.CanFocus(Store.Check(this));

    /// <summary>Gets a text field's or selectable text's selection, as UTF-16 offsets into its text.</summary>
    /// <value><c>Anchor</c> where the selection began and <c>Caret</c> where it ends, where a field's caret blinks.
    /// They are equal when nothing is selected.</value>
    public (int Anchor, int Caret) Selection => Store.SelectionOf(this);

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
    /// Gets the node's border-box origin in its window, from the last layout and the current scroll offsets.
    /// </summary>
    /// <value>The origin, in logical pixels.</value>
    public Point WindowPosition => Store.WindowOrigin(Store.Check(this));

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
    /// a shared style.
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

    /// <summary>Sets the colour of the node's border.</summary>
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
    public Size ContentSize => Store.Tree.ContentSize(Store.Check(this));

    /// <summary>Gets or sets how far a scroll container's content is scrolled.</summary>
    /// <value>The offset, clamped to the content at the next paint.</value>
    public Point ScrollOffset
    {
        get
        {
            var store = Store;
            return store.ScrollOf(store.Check(this));
        }
        set
        {
            var store = Store;
            int id = store.Check(this);
            ref var s = ref store.ScrollRef(id);
            if (s == value)
            {
                return;
            }

            s = value;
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

[Flags]
internal enum UiFlags : uint
{
    None = 0,
    Text = 1,
    Click = 2,
    MouseDown = 4,
    Hover = 8,
    Plan = 16,
    Hovered = 32,
    PaintDirty = 64,
    OwnBackground = 128,
    BoxQueued = 256,
    Scroll = 512,
    Input = 1024,
    Focusable = 2048,
    Focused = 4096,
    Editor = 8192,
    Selectable = 16384,
    Effects = 32768,
    Content = 65536,
    StateStyled = 1 << 17,
    Disabled = 1 << 18,
    Actions = 1 << 19,
    Draggable = 1 << 20,
    DropTarget = 1 << 21,
    Access = 1 << 22,
    OwnTextColor = 1 << 23,
    Transitions = 1 << 24,
    RingShown = 1 << 25,
    NoFocusRing = 1 << 26,
    NotFocusable = 1 << 27,
    NotTabStop = 1 << 28,
    FocusableDisabled = 1 << 29,
    NoEnterActivation = 1 << 30,
    KeepsFocus = 1u << 31,
    Handlers = Click | MouseDown | Hover | Input | Draggable | DropTarget,
}

/// <summary>The handlers few nodes have, kept together in one side-table entry per node.</summary>
internal struct InputHandlers
{
    public Func<KeyDownEvent, bool>? KeyDown;
    public Func<KeyUpEvent, bool>? KeyUp;
    public Func<TextInputEvent, bool>? TextInput;
    public Action<bool>? Focus;
    public Action<MouseMoveEvent>? MouseMove;
    public bool PressOnKeyDown;
    public bool WindowDrag;
    public DialogButtonRole DialogRole;
    public char AccessKey;
}

/// <summary>What a button is to the dialog or window around it: the button Enter presses, or the one Escape presses.</summary>
internal enum DialogButtonRole : byte
{
    None,
    Default,
    Cancel,
}

/// <summary>Per-node data the signals model needs beyond layout, indexed by node id.</summary>
/// <summary>
/// What signals keeps per node beyond the layout record: 16 bytes. Data only some nodes need lives in
/// side tables: a bound background in the store's background table, a scroll offset in its scroll
/// table, handlers and child plans in theirs. No bounds are kept: a window's repaint leaves hitboxes
/// for the interactive nodes it draws, and hit testing reads those.
/// </summary>
internal struct UiRecord
{
    public int PaintStamp;
    public int Quad;
    public int Background;
    public int TextColor;
    public UiFlags Flags;
    public int Outline;
}


/// <summary>
/// A text node's paragraph: where its characters, shaped glyphs and wrapped lines sit in the store's
/// arenas, and what shaping and wrapping found. Found through the node's layout payload.
/// </summary>
internal struct TextRun
{
    public int Offset;
    public int Length;
    public int GlyphOffset;
    public int GlyphCount;
    public int EditStart, EditOldEnd, EditNewEnd;
    public int LineOffset;
    public int LineCount;
    public int MaxLines;
    public int SpriteFirst, SpriteCount;
    public int Rich;
    public float FontSize, LineHeight, Ascent;
    public float Width;
    public float WrapWidth;
    public float Widest;
    public byte Class, GlyphClass, LineClass;
    public byte PrimaryFont, BaseLevel;
    public bool HardBreaks, NoWrap, Truncated;
    public bool Edited;
    public bool ColorGlyphs;
    /// <summary>Whether some of its glyphs come from a fallback font that stands taller above or below the baseline than its own, so a line holding them grows.</summary>
    public bool Tall;

    public const byte NoSlot = 0xFF;
}

/// <summary>
/// A text node's characters, glyphs and lines, as views into the store's arenas. Lines are all
/// <c>lineHeight</c> tall, one under the other, unless the paragraph mixes sizes (rich text): then
/// <see cref="Boxes"/> says where each sits.
/// </summary>
internal readonly ref struct ParagraphView(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> glyphs, ReadOnlySpan<TextLine> lines, ReadOnlySpan<LineBox> boxes = default)
{
    public readonly ReadOnlySpan<char> Text = text;
    public readonly ReadOnlySpan<ShapedGlyph> Glyphs = glyphs;
    public readonly ReadOnlySpan<TextLine> Lines = lines;
    public readonly ReadOnlySpan<LineBox> Boxes = boxes;

    public float LineTop(int i, float lineHeight) => Boxes.IsEmpty ? i * lineHeight : Boxes[i].Top;
    public float LineHeightOf(int i, float lineHeight) => Boxes.IsEmpty ? lineHeight : Boxes[i].Height;
    public float Height(float lineHeight) => Boxes.IsEmpty ? Lines.Length * lineHeight : Boxes[^1].Top + Boxes[^1].Height;

    /// <summary>The line at <paramref name="y"/> down from the first's top, the first or last beyond them.</summary>
    public int LineAt(float y, float lineHeight)
    {
        if (Boxes.IsEmpty)
        {
            return lineHeight > 0 ? Math.Clamp((int)MathF.Floor(y / lineHeight), 0, Lines.Length - 1) : 0;
        }

        int lo = 0, hi = Boxes.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) >>> 1;
            if (Boxes[mid].Top <= y)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return lo;
    }
}

/// <summary>A run of children that is rebuilt as a unit (a For list or a Show branch).</summary>
internal abstract class Segment
{
    /// <summary>
    /// The segment's nodes, as slot and generation. They live in the parent's store, so the list keeps no
    /// store reference per row: half the bytes of a list of handles.
    /// </summary>
    public List<(int Id, int Gen)> Nodes = new();
}

/// <summary>The order of a node's children when some of them come from segments.</summary>
internal sealed class ChildPlan
{
    public readonly List<(int Static, Segment? Segment)> Entries = new();
}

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
    internal UiRecord[] Ui;

    Rgba[] _backgrounds = new Rgba[64];
    int[] _freeBackgrounds = new int[64];
    int _backgroundTop, _freeBackgroundCount, _liveBackgrounds;

    readonly Dictionary<int, Point> _scroll = new();
    internal Action<ClickEvent>?[] Clicks;

    internal readonly TextArena Arena = new();
    internal readonly SlotArena<ShapedGlyph> Glyphs = new(1024);
    internal readonly SlotArena<TextLine> Lines = new(64);
    TextLine[]? _lineScratch = new TextLine[16];
    internal TextRun[] Runs = new TextRun[256];
    int _runTop = 1, _freeRun, _liveRuns;
    char[] _scratch = new char[256];
    int _scratchLength;
    readonly Dictionary<int, Action<MouseDownEvent>> _mouseDown = new();
    Dictionary<int, Action<MouseUpEvent>>? _mouseUp;
    Dictionary<int, Func<ScrollWheelEvent, bool>>? _wheel;
    Dictionary<int, Func<PinchEvent, bool>>? _pinch;
    readonly Dictionary<int, Action<bool>> _hover = new();
    readonly Dictionary<int, InputHandlers> _input = new();
    readonly Dictionary<int, ChildPlan> _plans = new();
    readonly List<int> _freeStack = new();
    internal readonly List<(int Id, int Gen, int Root)> Restyles = new();

    /// <summary>Virtual lists on this thread; each window updates those in its tree every frame.</summary>
    internal readonly List<IVirtualList> VirtualLists = new();
    readonly Dictionary<int, SignalWindow> _windows = new();

    /// <summary>A node asked for focus before it was in a window; the window that mounts it gives it focus.</summary>
    internal Node PendingFocus;

    /// <summary>The text system of the window currently laying out or painting.</summary>
    internal TextSystem? Text;

    UiStore()
    {
        Graph = Graph.Current;
        Graph.Ui = this;
        HotReload.Register(this);
        Tree.Measurer = this;
        Tree.TrackInk = true;
        int n = Tree.Capacity;
        Ui = new UiRecord[n];
        Clicks = new Action<ClickEvent>?[n];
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
        _creationLog?.Add((id, node.Gen));
        return node;
    }

    /// <summary>Error boundaries by the root node of the content they show, for errors from event handlers.</summary>
    internal readonly Dictionary<int, BoundarySegment> Boundaries = new();

    List<(int Id, int Gen)>? _creationLog;
    readonly Stack<List<(int Id, int Gen)>> _spareLogs = new();

    /// <summary>Record every node made from now until <see cref="EndCreationLog"/>, so a failed build can free them.</summary>
    internal List<(int Id, int Gen)> BeginCreationLog(out List<(int Id, int Gen)>? outer)
    {
        outer = _creationLog;
        var log = _spareLogs.Count > 0 ? _spareLogs.Pop() : new List<(int Id, int Gen)>();
        _creationLog = log;
        return log;
    }

    internal void EndCreationLog(List<(int Id, int Gen)>? outer)
    {
        _creationLog = outer;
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
    /// built this way, so a builder that fails part way leaves nothing behind.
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
        outer?.AddRange(log);
        ReturnCreationLog(log);
        return node;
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
            if (Tree.IsLive(made.Id, made.Gen) && Tree.Parent(made.Id) == 0)
            {
                FreeSubtree(made.Id);
            }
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
                Array.Resize(ref Runs, Runs.Length + Runs.Length / 2);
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
            _richTexts[run.Rich - 1] = null;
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
        + (long)Ui.Length * Unsafe.SizeOf<UiRecord>() + (long)Clicks.Length * IntPtr.Size
        + (long)Runs.Length * Unsafe.SizeOf<TextRun>()
        + (long)_backgrounds.Length * Unsafe.SizeOf<Rgba>() + _freeBackgrounds.Length * 4L;

    void Grow()
    {
        int n = Tree.Capacity;
        Array.Resize(ref Ui, n);
        Array.Resize(ref Clicks, n);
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
            Array.Resize(ref Ui, Tree.Capacity);
            Array.Resize(ref Clicks, Tree.Capacity);
        }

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
            Array.Resize(ref Runs, Math.Max(256, top));
        }

        Arena.TrimExcess();
        Glyphs.TrimExcess();
        Lines.TrimExcess();

        Array.Sort(_freeBackgrounds, 0, _freeBackgroundCount);
        while (_freeBackgroundCount > 0 && _freeBackgrounds[_freeBackgroundCount - 1] == _backgroundTop - 1)
        {
            _freeBackgroundCount--;
            _backgroundTop--;
        }
        if (Math.Max(64, _backgroundTop) < _backgrounds.Length)
        {
            Array.Resize(ref _backgrounds, Math.Max(64, _backgroundTop));
        }

        if (Math.Max(64, _freeBackgroundCount) < _freeBackgrounds.Length)
        {
            Array.Resize(ref _freeBackgrounds, Math.Max(64, _freeBackgroundCount));
        }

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
                Clicks[id] = null;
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
                _mouseUp?.Remove(id);
                _wheel?.Remove(id);
                _pinch?.Remove(id);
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

            if ((f & UiFlags.Plan) != 0)
            {
                _plans.Remove(id);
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
            }

            if ((f & UiFlags.Transitions) != 0)
            {
                FreeTransitions(id);
            }

            if ((f & UiFlags.Focusable) != 0 && _ringThemes.Count > 0)
            {
                _ringThemes.Remove(id);
            }

            ui = default;
            Tree.Free(id);
        }

        TellFreed();
    }

    /// <summary>A handle to the live node <paramref name="id"/>.</summary>
    internal Node NodeOf(int id) => new(this, id, Tree.Generation(id));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Check(Node n)
    {
        if (!Tree.IsLive(n.Id, n.Gen))
        {
            ThrowFreed();
        }

        return n.Id;
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    internal static void ThrowFreed() => throw new ObjectDisposedException(nameof(Node), "This node has been freed.");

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
            ui.Background = AllocBackground();
            ui.Flags |= UiFlags.OwnBackground;
        }
        _backgrounds[ui.Background] = c;
        InvalidateBox(id);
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

    internal string GetText(Node n)
    {
        int node = Check(n);
        int id = TextNodeOf(node);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref readonly var run = ref Runs[Tree.Payload(id)];
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        if (id != node && EditorRef(node) is { Composing: true } ed)
        {
            return string.Concat(chars[..ed.ComposeStart], ed.Held.AsSpan(0, ed.HeldLength), chars[(ed.ComposeStart + ed.ComposeLength)..]);
        }

        return chars.ToString();
    }

    internal void SetText(Node n, ReadOnlySpan<char> value)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Editor) != 0) { SetFieldText(id, value); return; }
        SetTextOf(id, value);
    }

    /// <summary>The text node a node's text lives in: itself, or a text field's line.</summary>
    int TextNodeOf(int id) => (Ui[id].Flags & UiFlags.Editor) != 0 ? EditorRef(id).Line : id;

    void SetTextOf(int id, ReadOnlySpan<char> value)
    {
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Runs[Tree.Payload(id)];
        var old = Arena.Chars.AsSpan(run.Offset, run.Length);
        if (value.SequenceEqual(old))
        {
            return;
        }

        bool editorLine = IsEditorLine(id);
        if (run.GlyphCount >= 0 || editorLine)
        {
            int prefix = old.CommonPrefixLength(value);
            int room = Math.Min(old.Length, value.Length) - prefix, suffix = 0;
            while (suffix < room && old[^(suffix + 1)] == value[^(suffix + 1)])
            {
                suffix++;
            }

            if (run.GlyphCount >= 0)
            {
                NoteEdit(ref run, prefix, old.Length - suffix, value.Length - suffix);
            }

            if (editorLine)
            {
                EditorTextChanged(id, prefix, old.Length - suffix, value.Length - suffix);
            }
        }
        int cap = TextArena.CapacityOf(run.Class);
        if (value.Length > cap || (cap > TextArena.MinCapacity && value.Length <= cap / 4))
        {
            Arena.Free(run.Offset, run.Class);
            run.Offset = Arena.Alloc(value.Length, out int sizeClass);
            run.Class = (byte)sizeClass;
        }
        value.CopyTo(Arena.Chars.AsSpan(run.Offset));
        run.Length = value.Length;
        if ((Ui[id].Flags & UiFlags.Selectable) != 0)
        {
            ClampSelection(id, value.Length);
        }

        Tree.MarkDirty(id);
    }

    static void ThrowNotText() => throw new InvalidOperationException("Iodine: Not a text node.");

    /// <summary>
    /// Record that characters [start, oldEnd) became [start, newEnd). A second edit before the run is shaped
    /// again widens the range to cover both, still measured from the text that was shaped.
    /// </summary>
    static void NoteEdit(ref TextRun run, int start, int oldEnd, int newEnd)
    {
        if (!run.Edited)
        {
            run.Edited = true;
            (run.EditStart, run.EditOldEnd, run.EditNewEnd) = (start, oldEnd, newEnd);
            return;
        }
        int b = run.EditOldEnd, c = run.EditNewEnd;
        int end = Math.Max(c, oldEnd);
        run.EditStart = Math.Min(run.EditStart, start);
        run.EditOldEnd = end == c ? b : oldEnd - c + b;
        run.EditNewEnd = end + (newEnd - oldEnd);
    }

    /// <summary>The text node's run, shaped for its current characters (shaping it now if need be).</summary>
    ref TextRun Shaped(int id, int r)
    {
        ref var run = ref Runs[r];
        if (run.GlyphCount >= 0 && !run.Edited)
        {
            return ref run;
        }

        var ts = ResolveTextStyle(id);
        var text = Text!;
        var rich = run.Rich != 0 ? _richTexts[run.Rich - 1] : null;
        bool restyled = rich != null && rich.Resolve(ts, text);
        bool secret = IsPrivateLine(id);
        if (run.Edited && run.GlyphCount >= 0 && run.FontSize == ts.FontSize && !restyled && !secret)
        {
            Reshape(ref run, ts);
            return ref run;
        }
        run.Edited = false;
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        text.Shaper.Private = secret;
        var p = rich != null ? text.Shaper.Shape(chars, rich.FontRuns(0, run.Length), TextDirection.Auto) : text.Shaper.Shape(chars, ts.Font, ts.FontSize);
        text.Shaper.Private = false;
        int n = text.Shaper.GlyphCount;
        if (run.GlyphClass != TextRun.NoSlot)
        {
            int cap = SlotArena<ShapedGlyph>.CapacityOf(run.GlyphClass);
            if (n > cap || (cap > SlotArena<ShapedGlyph>.MinCapacity && n <= cap / 4))
            {
                if (run.Tall)
                {
                    _tall?.Remove(run.GlyphOffset);
                }

                Glyphs.Free(run.GlyphOffset, run.GlyphClass);
                run.GlyphClass = TextRun.NoSlot;
            }
        }
        if (run.GlyphClass == TextRun.NoSlot && n > 0)
        {
            run.GlyphOffset = Glyphs.Alloc(n, out int c);
            run.GlyphClass = (byte)c;
        }
        text.Shaper.Glyphs.AsSpan(0, n).CopyTo(Glyphs.Items.AsSpan(run.GlyphOffset));
        if (secret)
        {
            text.Shaper.ForgetPrivate();
        }
        run.GlyphCount = n;
        run.FontSize = ts.FontSize;
        run.LineHeight = ts.LineBoxHeight;
        run.Ascent = text.Metrics(p.PrimaryFont, ts.FontSize, p.Width, run.LineHeight).Ascent;
        run.Width = p.Width;
        run.PrimaryFont = p.PrimaryFont;
        run.BaseLevel = p.BaseLevel;
        run.Tall = rich == null && TallFallback(Glyphs.Items.AsSpan(run.GlyphOffset, n), p.PrimaryFont, ts.FontSize, run.LineHeight);
        run.HardBreaks = p.HasHardBreaks;
        run.NoWrap = ts.Wrap == TextWrap.NoWrap;
        run.MaxLines = ts.MaxLines;
        run.LineCount = 0;
        return ref run;
    }

    /// <summary>
    /// Shape again only the paragraphs an edit touched, and splice their glyphs in between the old glyphs
    /// before and after, which move by the change in length and in advance. The shaper starts each paragraph
    /// afresh, so this gives the glyphs shaping the whole text would. Typing into a long text costs what its
    /// paragraph costs, not what the text does.
    /// </summary>
    void Reshape(ref TextRun run, in TextStyle ts)
    {
        run.Edited = false;
        int lineCount = run.LineCount;
        run.LineCount = 0;
        var shaper = Text!.Shaper;
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        int delta = run.EditNewEnd - run.EditOldEnd;

        int p0 = 0;
        for (int i = Math.Min(run.EditStart, chars.Length) - 2; i >= 0; i--)
        {
            i = chars[..(i + 1)].LastIndexOfAny(ParagraphEnds);
            if (i < 0)
            {
                break;
            }

            if (TextShaper.EndsParagraph(chars, i)) { p0 = i + 1; break; }
        }
        int p1 = chars.Length;
        for (int i = run.EditNewEnd; i < chars.Length; i++)
        {
            int next = chars[i..].IndexOfAny(ParagraphEnds);
            if (next < 0)
            {
                break;
            }

            i += next;
            if (TextShaper.EndsParagraph(chars, i)) { p1 = i + 1; break; }
        }
        int p1Old = p1 - delta;

        var old = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        int g0 = FirstGlyphFrom(old, p0), g1 = FirstGlyphFrom(old, p1Old);
        float startPen = g0 < old.Length ? old[g0].X : run.Width;
        float endPen = g1 < old.Length ? old[g1].X : run.Width;

        var p = run.Rich != 0
            ? shaper.Shape(chars[p0..p1], _richTexts[run.Rich - 1]!.FontRuns(p0, p1), TextDirection.Auto)
            : shaper.Shape(chars[p0..p1], ts.Font, ts.FontSize);
        int m = shaper.GlyphCount, count = run.GlyphCount, after = count - g1;
        int n = g0 + m + after;
        float shift = startPen + p.Width - endPen;

        int cap = run.GlyphClass == TextRun.NoSlot ? 0 : SlotArena<ShapedGlyph>.CapacityOf(run.GlyphClass);
        bool move = n > cap || (cap > SlotArena<ShapedGlyph>.MinCapacity && n <= cap / 4);
        int from = run.GlyphOffset, to = from, toClass = run.GlyphClass;
        if (move)
        {
            if (n > 0) { to = Glyphs.Alloc(n, out int c); toClass = c; }
            else
            {
                toClass = TextRun.NoSlot;
            }
        }
        var items = Glyphs.Items;
        if (after > 0)
        {
            Array.Copy(items, from + g1, items, to + g0 + m, after);
        }

        if (move && g0 > 0)
        {
            Array.Copy(items, from, items, to, g0);
        }

        for (int g = to + g0 + m, end = to + n; g < end; g++)
        {
            items[g].Cluster += delta;
            items[g].X += shift;
        }
        var made = shaper.Glyphs.AsSpan(0, m);
        if (run.Rich == 0 && !run.Tall)
        {
            run.Tall = TallFallback(made, run.PrimaryFont, run.FontSize, run.LineHeight);
        }

        for (int g = 0; g < m; g++)
        {
            ref var o = ref items[to + g0 + g];
            o = made[g];
            o.Cluster += p0;
            o.X += startPen;
        }
        if (move)
        {
            if (run.Tall)
            {
                _tall?.Remove(from);
            }

            if (run.GlyphClass != TextRun.NoSlot)
            {
                Glyphs.Free(from, run.GlyphClass);
            }

            run.GlyphOffset = to;
            run.GlyphClass = (byte)toClass;
        }
        run.GlyphCount = n;
        run.Width += shift;
        if (p0 == 0)
        {
            run.BaseLevel = p.BaseLevel;
        }

        run.HardBreaks = p.HasHardBreaks
            || (run.HardBreaks && (chars[..p0].IndexOfAny(TextLayout.HardBreaks) >= 0 || chars[p1..].IndexOfAny(TextLayout.HardBreaks) >= 0));
        Rewrap(ref run, chars, p0, p1Old, delta, n - count, shift, lineCount);
    }

    /// <summary>
    /// After an edit, break into lines again only what it touched, if the run kept its lines: from the
    /// hard break before the reshaped paragraphs to the hard break after them. Lines restart after every hard
    /// break, so those before are as they were, and those after move by the edit's length and width.
    /// Otherwise the run is broken again whole when next laid out.
    /// </summary>
    void Rewrap(ref TextRun run, ReadOnlySpan<char> chars, int p0, int p1Old, int delta, int glyphDelta, float shift, int lineCount)
    {
        if (run.LineClass == TextRun.NoSlot || lineCount < 2 || run.Truncated || run.MaxLines > 0)
        {
            return;
        }

        var old = Lines.Items.AsSpan(run.LineOffset, lineCount);
        int l0 = TextLayout.LineOf(old, p0);
        while (l0 > 0 && !TextLayout.IsHardBreak(chars[old[l0].TextStart - 1]))
        {
            l0--;
        }

        int l1 = l0 + 1;
        while (l1 < lineCount && old[l1].TextStart < p1Old)
        {
            l1++;
        }

        while (l1 < lineCount && !(old[l1].TextStart + delta > 0 && TextLayout.IsHardBreak(chars[old[l1].TextStart + delta - 1])))
        {
            l1++;
        }

        int w1 = l1 < lineCount ? old[l1].TextStart + delta : chars.Length;
        int gw0 = old[l0].GlyphStart, gw1 = l1 < lineCount ? old[l1].GlyphStart + glyphDelta : run.GlyphCount;
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        float penEnd = gw1 < glyphs.Length ? glyphs[gw1].X : run.Width;
        int k = TextLayout.WrapPart(chars, glyphs[gw0..gw1], penEnd, w1, l1 == lineCount, run.WrapWidth, ref _lineScratch, out _);

        int count = lineCount - (l1 - l0) + k, tail = lineCount - l1;
        if (count < 2)
        {
            return;
        }

        int from = run.LineOffset, to = from, toClass = run.LineClass;
        if (count > SlotArena<TextLine>.CapacityOf(run.LineClass)) { to = Lines.Alloc(count, out toClass); }
        var items = Lines.Items;
        if (tail > 0)
        {
            Array.Copy(items, from + l1, items, to + l0 + k, tail);
        }

        if (to != from && l0 > 0)
        {
            Array.Copy(items, from, items, to, l0);
        }

        for (int i = to + l0 + k, end = to + count; i < end; i++)
        {
            ref var line = ref items[i];
            line.GlyphStart += glyphDelta;
            line.GlyphEnd += glyphDelta;
            line.TextStart += delta;
            line.TextEnd += delta;
            line.PenStart += shift;
            line.PenEnd += shift;
        }
        for (int i = 0; i < k; i++)
        {
            ref var line = ref items[to + l0 + i];
            line = _lineScratch![i];
            line.GlyphStart += gw0;
            line.GlyphEnd += gw0;
        }
        if (to != from)
        {
            Lines.Free(from, run.LineClass);
            run.LineOffset = to;
            run.LineClass = (byte)toClass;
        }
        float widest = 0;
        foreach (ref readonly var line in items.AsSpan(to, count))
        {
            widest = MathF.Max(widest, line.Width);
        }

        run.LineCount = count;
        run.Widest = widest;
        if (run.Rich != 0)
        {
            _richTexts[run.Rich - 1]!.BoxesStale = true;
        }
    }

    /// <summary>A text node's lines broken at <paramref name="width"/>, for tests and tools.</summary>
    internal TextLine[] WrappedLines(Node n, float width, out float widest)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Shaped(id, Tree.Payload(id));
        Wrap(ref run, width);
        widest = run.Widest;
        TextLine single = default;
        return Paragraph(ref run, ref single).Lines.ToArray();
    }

    /// <summary>A text node's glyphs as shaping left them (shaping it now if need be), for tests and tools.</summary>
    internal ReadOnlySpan<ShapedGlyph> ShapedGlyphs(Node n, out float width, out byte baseLevel)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Text) == 0)
        {
            ThrowNotText();
        }

        ref var run = ref Shaped(id, Tree.Payload(id));
        width = run.Width;
        baseLevel = run.BaseLevel;
        return Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
    }

    static readonly System.Buffers.SearchValues<char> ParagraphEnds = System.Buffers.SearchValues.Create("\n\r\u001C\u001D\u001E\u0085\u2029");

    /// <summary>The first glyph shaped from character <paramref name="index"/> or later, where a paragraph starts.</summary>
    static int FirstGlyphFrom(ReadOnlySpan<ShapedGlyph> glyphs, int index)
    {
        int lo = 0, hi = glyphs.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (glyphs[mid].Cluster < index)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }
        return lo;
    }

    /// <summary>
    /// Break the run's paragraph into lines for a box <paramref name="width"/> wide, unless the lines it has
    /// already are the ones that width gives. A paragraph that fits on one line keeps no line records.
    /// </summary>
    void Wrap(ref TextRun run, float width)
    {
        if (!run.HardBreaks && (run.NoWrap || !(width < run.Width)))
        {
            if (run.Rich != 0 && run.LineCount != 1)
            {
                _richTexts[run.Rich - 1]!.BoxesStale = true;
            }

            FreeLines(ref run);
            run.LineCount = 1;
            run.Widest = run.Width;
            run.WrapWidth = width;
            run.Truncated = false;
            return;
        }
        float max = run.NoWrap ? float.PositiveInfinity : width;
        if (run.LineCount > 0 && (run.LineClass != TextRun.NoSlot || run.Truncated) && max <= run.WrapWidth && max >= run.Widest)
        {
            return;
        }

        if (run.Rich != 0)
        {
            _richTexts[run.Rich - 1]!.BoxesStale = true;
        }

        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        int count = TextLayout.Wrap(chars, glyphs, run.Width, max, run.MaxLines, ref _lineScratch, out float widest, out bool truncated);
        if (count > 1 || truncated)
        {
            if (run.LineClass != TextRun.NoSlot && count > SlotArena<TextLine>.CapacityOf(run.LineClass))
            {
                FreeLines(ref run);
            }

            if (run.LineClass == TextRun.NoSlot)
            {
                run.LineOffset = Lines.Alloc(count, out int c);
                run.LineClass = (byte)c;
            }
            _lineScratch.AsSpan(0, count).CopyTo(Lines.Items.AsSpan(run.LineOffset));
        }
        else
        {
            FreeLines(ref run);
        }

        run.LineCount = count;
        run.Widest = widest;
        run.WrapWidth = max;
        run.Truncated = truncated;
    }

    void FreeLines(ref TextRun run)
    {
        if (run.LineClass == TextRun.NoSlot)
        {
            return;
        }

        Lines.Free(run.LineOffset, run.LineClass);
        run.LineClass = TextRun.NoSlot;
    }

    /// <summary>The run's characters, glyphs and lines (one line spanning everything when it keeps no line records).</summary>
    internal ParagraphView Paragraph(ref TextRun run, ref TextLine single)
    {
        var chars = Arena.Chars.AsSpan(run.Offset, run.Length);
        var glyphs = Glyphs.Items.AsSpan(run.GlyphOffset, run.GlyphCount);
        if (run.LineClass != TextRun.NoSlot)
        {
            var lines = Lines.Items.AsSpan(run.LineOffset, run.LineCount);
            return new(chars, glyphs, lines, run.Rich != 0 ? _richTexts[run.Rich - 1]!.Boxes(lines, chars) : run.Tall ? TallBoxes(ref run, lines, glyphs) : default);
        }
        single = TextLayout.SingleLine(chars, glyphs, run.Width);
        var one = new ReadOnlySpan<TextLine>(in single);
        return new(chars, glyphs, one, run.Rich != 0 ? _richTexts[run.Rich - 1]!.Boxes(one, chars) : run.Tall ? TallBoxes(ref run, one, glyphs) : default);
    }

    /// <summary>How tall a text node's wrapped lines stand together.</summary>
    float TextHeight(ref TextRun run)
    {
        if (run.Rich == 0 && !run.Tall)
        {
            return run.LineCount * run.LineHeight;
        }

        TextLine single = default;
        return Paragraph(ref run, ref single).Height(run.LineHeight);
    }

    /// <summary>Emit a text node's glyphs, its border box's top-left at <paramref name="origin"/>.</summary>
    internal void PaintText(int id, TextSystem text, Scene scene, Point origin, in TextStyle ts, in Bounds mask, float scale)
    {
        int r = Tree.Payload(id);
        ref var run = ref Shaped(id, r);
        ref readonly var st = ref Tree.StyleOf(id);
        float boxWidth = Tree.Box(id).Width - st.Padding.Horizontal - st.BorderWidths.Horizontal;
        Wrap(ref run, boxWidth);
        TextLine single = default;
        var view = Paragraph(ref run, ref single);
        var content = new Point(origin.X + st.Padding.Left + st.BorderWidths.Left, origin.Y + st.Padding.Top + st.BorderWidths.Top);
        if ((Ui[id].Flags & UiFlags.Selectable) != 0)
        {
            PaintSelection(id, ref run, view, boxWidth, ts.Align, content, scene, mask, scale);
        }

        int first = scene.SpriteCount, colorFirst = scene.ColorSpriteCount;
        if (run.Rich != 0)
        {
            var rich = _richTexts[run.Rich - 1]!;
            rich.Resolve(ts, text);
            var rp = new ParagraphPaint(run.FontSize, run.LineHeight, run.Ascent, run.Width, run.BaseLevel, run.PrimaryFont, ts.Align, boxWidth);
            text.PaintRichLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, rich.Starts.AsSpan(0, rich.Count),
                rich.Formats.AsSpan(0, rich.Count), rich.Paints(ts.Color), rp, content, mask, scale);
            run.SpriteFirst = first;
            run.SpriteCount = scene.SpriteCount - first;
            run.ColorGlyphs = true;
            return;
        }
        var p = new ParagraphPaint(run.FontSize, run.LineHeight, run.Ascent, run.Width, run.BaseLevel, run.PrimaryFont,
            ts.Align, boxWidth, ts.Overflow == TextOverflow.Ellipsis, run.Truncated);
        text.PaintLines(scene, view.Text, view.Glyphs, view.Lines, view.Boxes, p, content, ts.Color, mask, scale);
        run.SpriteFirst = first;
        run.SpriteCount = scene.SpriteCount - first;
        run.ColorGlyphs = scene.ColorSpriteCount != colorFirst;
    }

    /// <summary>
    /// The colour a text node paints with: the nearest set text colour from it up (its own, else its style's),
    /// as paint refines it down the tree.
    /// </summary>
    internal Rgba PaintedTextColor(int id)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if ((Ui[n].Flags & UiFlags.OwnTextColor) != 0)
            {
                return _backgrounds[Ui[n].TextColor];
            }

            if (Tree.StyleOf(n).TextColor is { } c)
            {
                return c;
            }
        }
        return TextStyle.Default.Color;
    }

    /// <summary>
    /// Recolour a text node's glyphs in the scene its window painted last; it paints all of them in one colour.
    /// False if it drew colour glyphs: their tiles can hold the text colour, so the text is painted again.
    /// </summary>
    internal bool RecolorText(int id, Scene scene)
    {
        ref var run = ref Runs[Tree.Payload(id)];
        if (run.ColorGlyphs)
        {
            return false;
        }

        if (run.SpriteCount > 0)
        {
            scene.RecolorSprites(run.SpriteFirst, run.SpriteCount, PaintedTextColor(id));
        }

        return true;
    }

    /// <summary>Run <paramref name="write"/> into the scratch buffer, then set the node's text from it.</summary>
    internal void WriteText(Node n, Action<TextBuilder> write)
    {
        int start = _scratchLength;
        try
        {
            write(new TextBuilder(this));
            if (Tree.IsLive(n.Id, n.Gen))
            {
                SetText(n, _scratch.AsSpan(start, _scratchLength - start));
            }
        }
        finally { _scratchLength = start; }
    }

    internal void ScratchAppend(ReadOnlySpan<char> text)
    {
        if (_scratchLength + text.Length > _scratch.Length)
        {
            GrowScratch(_scratchLength + text.Length);
        }

        text.CopyTo(_scratch.AsSpan(_scratchLength));
        _scratchLength += text.Length;
    }

    internal void ScratchFormat<T>(T value, string? format) where T : ISpanFormattable
    {
        int written;
        while (!value.TryFormat(_scratch.AsSpan(_scratchLength), out written, format, null))
        {
            GrowScratch(_scratch.Length * 2);
        }

        _scratchLength += written;
    }

    internal void ScratchReserve(int length)
    {
        if (_scratchLength + length > _scratch.Length)
        {
            GrowScratch(_scratchLength + length);
        }
    }

    void GrowScratch(int needed) =>
        Array.Resize(ref _scratch, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(needed, _scratch.Length * 2)));

    /// <summary>The text style a node inherits: each property from the nearest node (itself first) that sets it.</summary>
    const int InheritedSlots = 64;
    readonly int[] _inheritedNode = new int[InheritedSlots];
    readonly int[] _inheritedPass = new int[InheritedSlots];
    readonly TextStyle[] _inheritedStyle = new TextStyle[InheritedSlots];
    int _textPass;
    bool _inTextPass;

    /// <summary>Styles stay put until <see cref="EndTextPass"/>, so inherited text styles may be remembered.</summary>
    internal void BeginTextPass() { _textPass++; _inTextPass = true; }
    internal void EndTextPass() => _inTextPass = false;

    TextStyle ResolveTextStyle(int id) =>
        _inTextPass ? Inherited(Tree.Parent(id)).Refine(in Tree.StyleOf(id)) : WalkTextStyle(id);

    TextStyle Inherited(int n)
    {
        if (n == 0)
        {
            return TextStyle.Default;
        }

        int slot = n & (InheritedSlots - 1);
        if (_inheritedNode[slot] == n && _inheritedPass[slot] == _textPass)
        {
            return _inheritedStyle[slot];
        }

        var style = Inherited(Tree.Parent(n)).Refine(in Tree.StyleOf(n));
        _inheritedNode[slot] = n;
        _inheritedPass[slot] = _textPass;
        _inheritedStyle[slot] = style;
        return style;
    }

    TextStyle WalkTextStyle(int id)
    {
        Rgba? color = null; float? size = null; FontFamily? family = null; FontWeight? weight = null; bool? italic = null;
        float? lineHeight = null; TextAlign? align = null; TextWrap? wrap = null; int? maxLines = null; TextOverflow? overflow = null;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            ref readonly var st = ref Tree.StyleOf(n);
            color ??= st.TextColor; size ??= st.FontSize; family ??= st.FontFamily; weight ??= st.FontWeight; italic ??= st.Italic;
            lineHeight ??= st.LineHeight; align ??= st.TextAlign; wrap ??= st.TextWrap; maxLines ??= st.MaxLines; overflow ??= st.TextOverflow;
        }
        var d = TextStyle.Default;
        return new TextStyle(color ?? d.Color, size ?? d.FontSize, family ?? d.Family, weight ?? d.Weight, italic ?? d.Italic,
            lineHeight ?? d.LineHeight, align ?? d.Align, wrap ?? d.Wrap, maxLines ?? d.MaxLines, overflow ?? d.Overflow);
    }

    /// <summary>
    /// A paragraph that fits on one line is as wide as its advance; one that breaks is as wide as its widest
    /// line, and as tall as its lines.
    /// </summary>
    public Size Measure(LayoutTree tree, int node, int payload, float availableWidth)
    {
        if ((Ui[node].Flags & UiFlags.Content) != 0)
        {
            return MeasureContent(node, availableWidth);
        }

        ref var run = ref Shaped(node, payload);
        Wrap(ref run, availableWidth);
        return new Size(run.LineCount == 1 && !run.Truncated ? run.Width : run.Widest, TextHeight(ref run));
    }

    /// <summary>
    /// A text leaf draws its lines from its content box (see <see cref="PaintText"/>), wrapped for the box it was
    /// given. Glyphs can reach past their advance box (overhangs, accents), and a font size on every side is a
    /// generous bound; a right-to-left paragraph too long for its box overflows to the left.
    /// </summary>
    public Bounds Ink(LayoutTree tree, int node, int payload, float width, float height)
    {
        if ((Ui[node].Flags & UiFlags.Content) != 0)
        {
            return new Bounds(0, 0, width, height);
        }

        ref readonly var st = ref tree.StyleOf(node);
        ref var run = ref Shaped(node, payload);
        Wrap(ref run, width - st.Padding.Horizontal - st.BorderWidths.Horizontal);
        float fs = run.Rich != 0 ? MathF.Max(run.FontSize, _richTexts[run.Rich - 1]!.MaxSize) : run.FontSize;
        float w = MathF.Max(run.Width, run.Widest);
        float left = st.Padding.Left + st.BorderWidths.Left - fs, top = st.Padding.Top + st.BorderWidths.Top - fs;
        if ((run.BaseLevel & 1) != 0) { left -= w; w *= 2; }
        return new Bounds(left, top, w + 2 * fs, TextHeight(ref run) + 2 * fs);
    }

    internal void SetClick(Node n, Action<ClickEvent> handler)
    {
        int id = Check(n);
        Clicks[id] = Clicks[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, (Ui[id].Flags & UiFlags.NotFocusable) != 0 ? UiFlags.Click : UiFlags.Click | UiFlags.Focusable);
        Tree.MarkChanged(id);
    }

    internal void SetMouseDown(Node n, Action<MouseDownEvent> handler)
    {
        int id = Check(n);
        _mouseDown[id] = (Ui[id].Flags & UiFlags.MouseDown) != 0 && _mouseDown[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, UiFlags.MouseDown);
    }

    internal void SetMouseUp(Node n, Action<MouseUpEvent> handler)
    {
        int id = Check(n);
        var table = _mouseUp ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? handler + earlier : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Action<MouseUpEvent>? MouseUpHandler(int id) =>
        _mouseUp is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    internal void SetWheel(Node n, Func<ScrollWheelEvent, bool> handler)
    {
        int id = Check(n);
        var table = _wheel ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? Node.Before(handler, earlier) : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Func<ScrollWheelEvent, bool>? WheelHandler(int id) =>
        _wheel is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    internal void SetPinch(Node n, Func<PinchEvent, bool> handler)
    {
        int id = Check(n);
        var table = _pinch ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? Node.Before(handler, earlier) : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Func<PinchEvent, bool>? PinchHandler(int id) =>
        _pinch is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    internal void SetHover(Node n, Action<bool> handler)
    {
        int id = Check(n);
        _hover[id] = (Ui[id].Flags & UiFlags.Hover) != 0 && _hover[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, UiFlags.Hover);
    }

    internal ref InputHandlers InputRef(Node n)
    {
        int id = Check(n);
        GainHandler(id, UiFlags.Input);
        return ref CollectionsMarshal.GetValueRefOrAddDefault(_input, id, out _);
    }

    internal int DialogButtonIn(int scope, DialogButtonRole role) => FindInput(scope, role, '\0');

    internal int AccessKeyIn(int scope, char key) => FindInput(scope, DialogButtonRole.None, char.ToUpperInvariant(key));

    int FindInput(int scope, DialogButtonRole role, char key)
    {
        foreach (var (id, input) in _input)
        {
            if (role != DialogButtonRole.None ? input.DialogRole != role : input.AccessKey != key)
            {
                continue;
            }

            if (ShownWithin(id, scope) && !IsDisabled(id))
            {
                return id;
            }
        }

        return 0;
    }

    bool ShownWithin(int id, int scope)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || IsInert(n, Ui[n].Flags))
            {
                return false;
            }

            if (n == scope)
            {
                return true;
            }
        }

        return false;
    }

    internal ref InputHandlers InputOf(int id) =>
        ref (Ui[id].Flags & UiFlags.Input) != 0 ? ref CollectionsMarshal.GetValueRefOrNullRef(_input, id) : ref Unsafe.NullRef<InputHandlers>();

    internal void GainFlag(Node n, UiFlags flag) => GainHandler(Check(n), flag);

    internal void SetFlag(Node n, UiFlags flag, bool on)
    {
        int id = Check(n);
        if (on)
        {
            Ui[id].Flags |= flag;
        }
        else
        {
            Ui[id].Flags &= ~flag;
        }
    }

    internal bool CanFocus(int id)
    {
        if ((Ui[id].Flags & UiFlags.Focusable) == 0 || !CanHoldFocus(id))
        {
            return false;
        }

        for (int a = id; a != 0; a = Tree.Parent(a))
        {
            if (Tree.StyleOf(a).Hidden)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a node may hold focus now: not disabled, or disabled but focusable when disabled.</summary>
    internal bool CanHoldFocus(int id) => !IsDisabled(id) || (Ui[id].Flags & UiFlags.FocusableDisabled) != 0;

    internal void SetFocusable(Node n, bool focusable)
    {
        int id = Check(n);
        if (focusable)
        {
            Ui[id].Flags &= ~UiFlags.NotFocusable;
            GainHandler(id, UiFlags.Focusable);
        }
        else
        {
            Ui[id].Flags = Ui[id].Flags & ~UiFlags.Focusable | UiFlags.NotFocusable;
        }

        Tree.MarkChanged(id);
    }

    internal void RequestScrollIntoView(Node n, ScrollAlign align, bool animate)
    {
        int id = Check(n);
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.RequestScrollIntoView(n, align, animate);
        }
    }

    internal void Click(Node n)
    {
        int id = Check(n);
        if (Clicks[id] is null || IsDisabled(id))
        {
            return;
        }

        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.Press(n);
        }
        else
        {
            Clicks[id]!(new ClickEvent(default, MouseButton.Left, Pointer: PointerKind.Keyboard));
        }
    }

    internal void RequestFocus(Node n)
    {
        int id = Check(n);
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.SetFocus(n);
        }
        else
        {
            PendingFocus = n;
        }
    }

    /// <summary>Where the last layout put the node's border box in its window, after scrolling, as paint draws it.</summary>
    internal Point WindowOrigin(int id)
    {
        float x = 0, y = 0;
        for (int n = id; n != 0;)
        {
            ref readonly var box = ref Tree.Box(n);
            x += box.X; y += box.Y;
            if (Tree.StyleOf(n).Position == Position.Fixed)
            {
                break;
            }

            int p = Tree.Parent(n);
            if (p != 0 && (Ui[p].Flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(Tree.StyleOf(p)))
            {
                var s = _scroll[p];
                x -= s.X; y -= s.Y;
            }
            n = p;
        }
        return new Point(x, y);
    }

    void GainHandler(int id, UiFlags handler)
    {
        ref var ui = ref Ui[id];
        if (ui.PaintStamp != 0 && !IsInteractive(id, Tree.StyleOf(id)))
        {
            InvalidatePaint(id);
        }
        else if ((handler & ~ui.Flags & UiFlags.Focusable) != 0 && ui.PaintStamp != 0)
        {
            InvalidatePaint(id);
        }

        if ((handler & UiFlags.Focusable) != 0 && Themes.Provided.Value is { } theme)
        {
            _ringThemes[id] = theme;
        }

        ui.Flags |= handler;
    }

    internal Action<MouseDownEvent>? MouseDownHandler(int id) =>
        (Ui[id].Flags & UiFlags.MouseDown) != 0 ? _mouseDown[id] : null;

    internal Action<bool>? HoverHandler(int id) =>
        (Ui[id].Flags & UiFlags.Hover) != 0 ? _hover[id] : null;

    internal bool IsInteractive(int id, in Style st) =>
        (Ui[id].Flags & (UiFlags.Handlers | UiFlags.Focusable | UiFlags.KeepsFocus)) != 0
        || ((Ui[id].Flags & UiFlags.Effects) != 0 && _effects[id].DragScroll)
        || (Ui[id].Flags & UiFlags.StateStyled) != 0
        || st.HoverBackground.HasValue || st.OverflowY == Overflow.Scroll || st.OverflowX == Overflow.Scroll
        || st.Cursor != CursorStyle.Auto;

    internal void AddChild(Node parent, Node child)
    {
        int p = Check(parent), c = Check(child);
        if (Tree.Parent(c) != 0)
        {
            throw new InvalidOperationException("Iodine: This node already has a parent.");
        }

        Tree.ShareStyle(c);
        if ((Ui[p].Flags & UiFlags.Plan) != 0)
        {
            _plans[p].Entries.Add((c, null));
        }

        Tree.AppendChild(p, c);
        Tree.MarkLinked(c, joined: true);
        Tree.MarkDirty(p);
    }

    internal void AddSegment(Node parent, Segment segment)
    {
        int p = Check(parent);
        if ((Ui[p].Flags & UiFlags.Plan) == 0)
        {
            var plan = new ChildPlan();
            for (int c = Tree.FirstChild(p); c != 0; c = Tree.NextSibling(c))
            {
                plan.Entries.Add((c, null));
            }

            _plans[p] = plan;
            Ui[p].Flags |= UiFlags.Plan;
        }
        _plans[p].Entries.Add((0, segment));
    }

    internal IEnumerable<Node> ChildrenOf(Node parent)
    {
        for (int c = Tree.FirstChild(Check(parent)); c != 0; c = Tree.NextSibling(c))
        {
            yield return new Node(this, c, Tree.Generation(c));
        }
    }

    /// <summary>Relink a node's children from its plan.</summary>
    internal void RebuildChildren(int parent)
    {
        if (Tree.TracksMoves)
        {
            RebuildTracked(parent);
            return;
        }
        Tree.RemoveAllChildren(parent);
        foreach (var (single, segment) in _plans[parent].Entries)
        {
            if (segment == null)
            {
                Tree.AppendChild(parent, single);
                continue;
            }
            var nodes = segment.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                Tree.AppendChild(parent, nodes[i].Id);
            }
        }
        Tree.MarkDirty(parent);
    }

    /// <summary>As <see cref="RebuildChildren"/>, while something reads move marks: each child's marks are passed up, and one new to the parent is marked as joined.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void RebuildTracked(int parent)
    {
        Tree.RemoveAllChildren(parent);
        foreach (var (single, segment) in _plans[parent].Entries)
        {
            if (segment == null)
            {
                Link(parent, single);
                continue;
            }
            var nodes = segment.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                Link(parent, nodes[i].Id);
            }
        }
        Tree.MarkDirty(parent);

        void Link(int parent, int child)
        {
            bool joined = Tree.Parent(child) != parent;
            Tree.AppendChild(parent, child);
            Tree.MarkLinked(child, joined);
        }
    }
}

/// <summary>
/// Scratch space for keyed-list diffs: one set per thread and item type, shared by every list of that
/// type. A diff rents it and gives it back, so a thread keeps one set however many lists it shows, and a
/// new window's first reorder finds it already grown.
/// <para>A diff runs inside an effect, and the graph runs effects one at a time (a write from a map
/// function is queued until the running effect ends), so two diffs never overlap today. Renting keeps
/// that from mattering if one ever does: a second diff would find no spare and make its own.</para>
/// </summary>
/// <summary>The thread's list-diff buffers of every item type, so a trim can let them all go.</summary>
internal static class ForScratch
{
    [ThreadStatic] static List<IDroppable>? t_made;

    internal interface IDroppable { void Drop(); }

    internal static void Made(IDroppable s) => (t_made ??= new()).Add(s);

    /// <summary>Forget every spare buffer on this thread; the next list diff of each type makes a new one.</summary>
    internal static void TrimAll()
    {
        if (t_made == null)
        {
            return;
        }

        foreach (var s in t_made)
        {
            s.Drop();
        }

        t_made = null;
    }
}

internal sealed class ForScratch<T> : ForScratch.IDroppable where T : notnull
{
    [ThreadStatic] static ForScratch<T>? t_spare;

    public void Drop()
    {
        if (t_spare == this)
        {
            t_spare = null;
        }
    }

    public readonly List<T> Items = new();
    public readonly List<Owner> Owners = new();
    public readonly List<(int Id, int Gen)> Nodes = new();
    public readonly List<(int Id, int Gen)> Dropped = new();
    public readonly List<Owner> Made = new();
    public readonly List<(int Id, int Gen)> MadeNodes = new();
    public readonly Dictionary<T, int> Head = new(EqualityComparer<T>.Default);
    public int[] Chain = [];
    public bool[] Used = [];

    public static ForScratch<T> Rent()
    {
        var s = t_spare;
        if (s == null)
        {
            ForScratch.Made(s = new ForScratch<T>());
        }

        t_spare = null;
        return s;
    }

    public static void Return(ForScratch<T> s)
    {
        s.Items.Clear();
        s.Owners.Clear();
        s.Nodes.Clear();
        s.Dropped.Clear();
        s.Made.Clear();
        s.MadeNodes.Clear();
        s.Head.Clear();
        t_spare = s;
    }
}

/// <summary>
/// Keyed list rendering (Solid's <c>&lt;For&gt;</c> / <c>mapArray</c>): one owner per item, created once
/// per item and moved or disposed as the list changes. A diff works in the thread's shared
/// <see cref="ForScratch{T}"/> and copies the result back, so a list keeps only its current items, and
/// reordering or removing rows allocates nothing once that scratch has grown.
/// The segment owns the nodes its map function returns: a removed item's subtree is freed.
/// </summary>
internal sealed class ForSegment<T> : Segment where T : notnull
{
    readonly UiStore _store;
    readonly int _parent;
    readonly Func<T, Node> _map;
    static readonly EqualityComparer<T> Eq = EqualityComparer<T>.Default;

    readonly List<T> _items = new();
    readonly List<Owner> _owners = new();

    public ForSegment(Node parent, Func<T, Node> map)
    {
        _store = parent.Store;
        _parent = parent.Id;
        _map = map;
    }

    /// <summary>Start tracking once the segment is attached to its parent.</summary>
    public void Start(Func<IReadOnlyList<T>> each)
    {
        Reactive.OnCleanup(this, static s => ((ForSegment<T>)s).DisposeAll());
        Reactive.Bind(this, each, static (seg, list) => seg.ReconcileUntracked(list));
    }

    public void Start(Signal<IReadOnlyList<T>> each)
    {
        Reactive.OnCleanup(this, static s => ((ForSegment<T>)s).DisposeAll());
        Reactive.Bind(this, each, static (seg, list) => seg.ReconcileUntracked(list));
    }

    void ReconcileUntracked(IReadOnlyList<T> list) =>
        Reactive.Untrack((this, list), static s => s.Item1.Reconcile(s.Item2));

    /// <summary>Teardown: the parent is going away and frees its subtree, rows included.</summary>
    void DisposeAll()
    {
        var g = _store.Graph;
        foreach (var o in _owners)
        {
            g.Dispose(o.Id, o.Gen);
        }

        _owners.Clear();
        _items.Clear();
        Nodes.Clear();
    }

    (Node, Owner) Create(T item)
    {
        var owner = _store.Graph.CreateOwner(parent: 0);
        var node = _store.Build(owner, (this, item), static s => s.Item1._map(s.Item2));
        _store.Share(node);
        return (node, owner);
    }

    /// <summary>A map threw part way through a pass: undo the rows this pass made, which nothing else holds.</summary>
    void Undo(List<Owner> owners, List<(int Id, int Gen)> nodes, int from)
    {
        var store = _store;
        for (int i = from; i < owners.Count; i++)
        {
            store.Graph.Dispose(owners[i].Id, owners[i].Gen);
            var (id, gen) = nodes[i];
            if (store.Tree.IsLive(id, gen) && store.Tree.Parent(id) == 0)
            {
                store.FreeSubtree(id);
            }
        }
    }

    void Reconcile(IReadOnlyList<T> next)
    {
        var store = _store;
        int newLen = next.Count, oldLen = _items.Count;
        if (newLen == 0)
        {
            if (oldLen == 0)
            {
                return;
            }

            var g = store.Graph;
            foreach (var o in _owners)
            {
                g.Dispose(o.Id, o.Gen);
            }

            _owners.Clear(); _items.Clear();
            var s = ForScratch<T>.Rent();
            try
            {
                s.Dropped.AddRange(Nodes);
                Nodes.Clear();
                store.RebuildChildren(_parent);
                foreach (var n in s.Dropped)
                {
                    store.FreeSubtree(n.Id);
                }
            }
            finally { ForScratch<T>.Return(s); }
            return;
        }
        if (oldLen == 0)
        {
            _items.EnsureCapacity(newLen); Nodes.EnsureCapacity(newLen); _owners.EnsureCapacity(newLen);
            try
            {
                for (int i = 0; i < newLen; i++)
                {
                    var (n, o) = Create(next[i]);
                    _items.Add(next[i]); Nodes.Add((n.Id, n.Gen)); _owners.Add(o);
                }
            }
            catch
            {
                Undo(_owners, Nodes, 0);
                _items.Clear(); _owners.Clear(); Nodes.Clear();
                throw;
            }

            store.RebuildChildren(_parent);
            return;
        }

        int start = 0, min = Math.Min(oldLen, newLen);
        while (start < min && Eq.Equals(_items[start], next[start]))
        {
            start++;
        }

        if (start == oldLen && start == newLen)
        {
            return;
        }

        int endOld = oldLen - 1, endNew = newLen - 1;
        while (endOld >= start && endNew >= start && Eq.Equals(_items[endOld], next[endNew])) { endOld--; endNew--; }

        var scratch = ForScratch<T>.Rent();
        try { Diff(store, next, scratch, start, endOld, endNew); }
        finally { ForScratch<T>.Return(scratch); }
    }

    void Diff(UiStore store, IReadOnlyList<T> next, ForScratch<T> s, int start, int endOld, int endNew)
    {
        int newLen = next.Count, oldLen = _items.Count;
        var items = s.Items; var nodes = s.Nodes; var owners = s.Owners;
        items.EnsureCapacity(newLen); nodes.EnsureCapacity(newLen); owners.EnsureCapacity(newLen);
        for (int i = 0; i < start; i++) { items.Add(_items[i]); nodes.Add(Nodes[i]); owners.Add(_owners[i]); }

        int midOld = endOld - start + 1;
        var head = s.Head;
        if (midOld > 0)
        {
            head.EnsureCapacity(midOld);
            if (s.Chain.Length < midOld) { s.Chain = new int[Math.Max(midOld, s.Chain.Length * 2)]; s.Used = new bool[s.Chain.Length]; }
            Array.Clear(s.Used, 0, midOld);
            for (int i = endOld; i >= start; i--)
            {
                s.Chain[i - start] = head.TryGetValue(_items[i], out var h) ? h : -1;
                head[_items[i]] = i;
            }
        }
        var made = s.Made; var madeNodes = s.MadeNodes;
        try
        {
            for (int j = start; j <= endNew; j++)
            {
                var item = next[j];
                if (midOld > 0 && head.TryGetValue(item, out var i) && i >= 0)
                {
                    head[item] = s.Chain[i - start];
                    s.Used[i - start] = true;
                    items.Add(item); nodes.Add(Nodes[i]); owners.Add(_owners[i]);
                }
                else
                {
                    var (n, o) = Create(item);
                    items.Add(item); nodes.Add((n.Id, n.Gen)); owners.Add(o);
                    made.Add(o); madeNodes.Add((n.Id, n.Gen));
                }
            }
        }
        catch
        {
            Undo(made, madeNodes, 0);
            throw;
        }
        for (int i = 0; i < midOld; i++)
        {
            if (s.Used[i])
            {
                continue;
            }

            store.Graph.Dispose(_owners[start + i].Id, _owners[start + i].Gen);
            s.Dropped.Add(Nodes[start + i]);
        }
        for (int i = endOld + 1; i < oldLen; i++)
        {
            items.Add(_items[i]); nodes.Add(Nodes[i]); owners.Add(_owners[i]);
        }

        _items.Clear(); _items.EnsureCapacity(newLen); _items.AddRange(items);
        _owners.Clear(); _owners.EnsureCapacity(newLen); _owners.AddRange(owners);
        Nodes.Clear(); Nodes.EnsureCapacity(newLen); Nodes.AddRange(nodes);
        store.RebuildChildren(_parent);
        foreach (var n in s.Dropped)
        {
            store.FreeSubtree(n.Id);
        }
    }
}

/// <summary>Conditional rendering (Solid's <c>&lt;Show&gt;</c>). The segment owns the branch's nodes.</summary>
internal sealed class ShowSegment : Segment
{
    Owner _branch;
    readonly UiStore _store;
    readonly int _parent;
    readonly Func<Node> _then;
    readonly Func<Node>? _otherwise;
    bool? _last;

    public ShowSegment(Node parent, Func<Node> then, Func<Node>? otherwise)
    {
        (_store, _parent, _then, _otherwise) = (parent.Store, parent.Id, then, otherwise);
    }

    public void Start(Func<bool> when)
    {
        Reactive.OnCleanup(this, static s => { var seg = (ShowSegment)s; seg._store.Graph.Dispose(seg._branch.Id, seg._branch.Gen); });
        Reactive.Bind(this, when, static (seg, cond) => seg.Switch(cond));
    }

    /// <summary>
    /// Show the branch for <paramref name="cond"/>: the old branch goes, then the new one is built. A builder that throws
    /// leaves nothing shown, and the next run builds again, even for the same condition.
    /// </summary>
    void Switch(bool cond)
    {
        if (cond == _last)
        {
            return;
        }

        _last = null;
        var store = _store;
        store.Graph.Dispose(_branch.Id, _branch.Gen);
        var old = Nodes.Count > 0 ? Nodes[0] : default;
        Nodes.Clear();
        try
        {
            var build = cond ? _then : _otherwise;
            if (build != null)
            {
                _branch = store.Graph.CreateOwner(parent: 0);
                var node = store.Build(_branch, build, static b => b());
                store.Share(node);
                Nodes.Add((node.Id, node.Gen));
            }

            _last = cond;
        }
        finally
        {
            store.RebuildChildren(_parent);
            if (store.Tree.IsLive(old.Id, old.Gen))
            {
                store.FreeSubtree(old.Id);
            }
        }
    }
}

/// <summary>Provides the factories for nodes and controls, and the reactive helpers components use.</summary>
/// <remarks>
/// Import it with <c>using static Iodine.CSUI.UI;</c>. It repeats what components use from <see cref="Reactive"/>, which
/// has the rest.
/// </remarks>
public static partial class UI
{
    /// <summary>Creates a box node with the default style and no children.</summary>
    /// <returns>The new node.</returns>
    public static Node Div() => UiStore.Current.NewNode();

    /// <summary>Creates a text node showing <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(string text) => UiStore.Current.NewText(text);

    /// <summary>
    /// Creates a text node showing <paramref name="value"/>, formatted straight into the node: <c>Text(row.Id)</c>
    /// makes no string.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to show.</param>
    /// <param name="format">The format, or <see langword="null"/> for the value's default.</param>
    /// <returns>The new node.</returns>
    public static Node Text<T>(T value, string? format = null) where T : ISpanFormattable => UiStore.Current.NewText(value, format);

    /// <summary>
    /// Creates a text node written by <paramref name="write"/>, now and whenever anything it reads changes:
    /// <c>Text(t => t.Append($"Clicks: {count.Value}"))</c>.
    /// </summary>
    /// <param name="write">Writes the text into the builder it is given.</param>
    /// <returns>The new node.</returns>
    /// <remarks>
    /// The characters go straight into the node's storage, so a change makes no string, and text that comes out the
    /// same changes nothing.
    /// </remarks>
    public static Node Text(Action<TextBuilder> write)
    {
        var node = UiStore.Current.NewText("");
        Reactive.BindText(node, write);
        return node;
    }

    /// <summary>
    /// Creates a text node bound to <paramref name="text"/>, now and whenever anything it reads changes.
    /// </summary>
    /// <param name="text">Computes the text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(Func<string> text)
    {
        var node = UiStore.Current.NewText("");
        Reactive.Bind(node, text, static (n, s) => n.Text = s);
        return node;
    }

    /// <summary>Creates a text node bound to a signal, with no closure.</summary>
    /// <param name="text">The signal holding the text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(Signal<string> text)
    {
        var node = UiStore.Current.NewText(text.Peek());
        Reactive.Bind(node, text, static (n, s) => n.Text = s);
        return node;
    }

    /// <inheritdoc cref="Reactive.Signal{T}(T, IEqualityComparer{T}, string, int)"/>
    public static Signal<T> Signal<T>(T initial, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => new(initial, eq, file, line);
    /// <inheritdoc cref="Reactive.Memo{T}(Func{T}, IEqualityComparer{T}, string, int)"/>
    public static Memo<T> Memo<T>(Func<T> fn, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => Reactive.Memo(fn, eq, file, line);
    /// <inheritdoc cref="Reactive.Effect(Action, string, int)"/>
    public static Effect Effect(Action fn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        Reactive.Effect(fn, file, line);
    /// <inheritdoc cref="Reactive.Batch"/>
    public static void Batch(Action fn) => Reactive.Batch(fn);

    /// <inheritdoc cref="Reactive.BatchScope"/>
    public static Reactive.BatchHandle BatchScope() => Reactive.BatchScope();

    /// <inheritdoc cref="Reactive.UntrackScope"/>
    public static Reactive.UntrackHandle UntrackScope() => Reactive.UntrackScope();

    /// <inheritdoc cref="Reactive.Untrack{T}(Func{T})"/>
    public static T Untrack<T>(Func<T> fn) => Reactive.Untrack(fn);

    /// <inheritdoc cref="Reactive.Untrack(Action)"/>
    public static void Untrack(Action fn) => Reactive.Untrack(fn);

    /// <inheritdoc cref="Reactive.OnCleanup(Action)"/>
    public static void OnCleanup(Action fn) => Reactive.OnCleanup(fn);

    /// <inheritdoc cref="Reactive.Root{T}(Func{Owner, T})"/>
    public static T Root<T>(Func<Owner, T> fn) => Reactive.Root(fn);

    /// <summary>
    /// Gives back the memory this thread keeps for UI it no longer has: node, text and binding records above the
    /// highest live one, and the arena past the last text in use.
    /// </summary>
    /// <remarks>
    /// <para>After the last window on a thread closes, that is all of it. Live nodes and bindings keep their slots, so
    /// their handles stay valid, and handles to slots given back stay stale.</para>
    /// <para>Closing a window does not do this by itself. The arrays for a window of any size are on the large object
    /// heap; giving them back and growing them again when a similar window opens costs gen-2 collections, which is
    /// exactly what keeping them avoids. Call it when the UI has shrunk for good: after closing a large window that
    /// will not come back soon, or when the app goes idle.</para>
    /// <para>Call it between updates on the UI thread, not inside an effect or a batch.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is called inside an effect, a computation or a batch.</exception>
    public static void TrimExcess()
    {
        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0)
        {
            throw new InvalidOperationException("Iodine: UI.TrimExcess cannot run inside an effect, a computation or a batch.");
        }

        UiStore.Current.TrimExcess();
        g.TrimExcess();
        ForScratch.TrimAll();
    }

    /// <summary>Gets the bytes in this thread's UI and reactive graph arrays, used or not.</summary>
    /// <value>What the thread keeps for its windows, not counting the objects (handlers, closures, signals) those
    /// arrays point to.</value>
    public static long ReservedBytes => UiStore.Current.ReservedBytes + Graph.Current.ReservedBytes;

    /// <summary>Gets the live UI nodes, style entries, text runs and bound backgrounds on this thread.</summary>
    /// <value>The counts, for leak checks.</value>
    public static (int Nodes, int Styles, int TextRuns, int Backgrounds) LiveCounts => UiStore.Current.LiveCounts;
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Binds any property: <paramref name="apply"/> runs now and whenever <paramref name="compute"/>'s inputs change.
    /// </summary>
    /// <typeparam name="T">The type of the computed value.</typeparam>
    /// <param name="node">The node the value is applied to.</param>
    /// <param name="compute">Computes the value; what it reads is tracked.</param>
    /// <param name="apply">Applies the value to the node it is given. Make it a <c>static</c> lambda.</param>
    /// <returns>The node.</returns>
    public static Node Bind<T>(this Node node, Func<T> compute, Action<Node, T> apply)
    {
        Reactive.Bind(node, compute, apply);
        return node;
    }

    /// <summary>
    /// Binds a property straight to a signal: <paramref name="apply"/> runs now and whenever the signal changes.
    /// </summary>
    /// <typeparam name="T">The type of the signal's value.</typeparam>
    /// <param name="node">The node the value is applied to.</param>
    /// <param name="source">The signal to follow.</param>
    /// <param name="apply">Applies the value to the node it is given. Make it a <c>static</c> lambda.</param>
    /// <returns>The node.</returns>
    public static Node Bind<T>(this Node node, Signal<T> source, Action<Node, T> apply)
    {
        Reactive.Bind(node, source, apply);
        return node;
    }

    /// <summary>
    /// Binds the node's background to <paramref name="color"/>: <c>.Bg(() => selected.Value ? accent : surface)</c>.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the background colour.</param>
    /// <returns>The node.</returns>
    /// <remarks>A bound background lives on the node, so changing it never copies a shared style.</remarks>
    public static T Bg<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Bind(color, static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>Binds the node's background to a signal.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">The signal holding the background colour.</param>
    /// <returns>The node.</returns>
    /// <remarks>A bound background lives on the node, so changing it never copies a shared style.</remarks>
    public static T Bg<T>(this T node, Signal<Rgba> color) where T : IStyledNode
    {
        node.Node.Bind(color, static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>Binds the node's text colour to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the text colour, which the text under the node draws with.</param>
    /// <returns>The node.</returns>
    /// <remarks>A bound text colour lives on the node, so changing it never copies a shared style.</remarks>
    public static T TextColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Bind(color, static (n, c) => n.SetTextColor(c));
        return node;
    }

    /// <summary>Binds the node's border colour to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the border colour.</param>
    /// <returns>The node.</returns>
    public static T BorderColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Bind(color, static (n, c) => n.SetBorderColor(c));
        return node;
    }

    /// <summary>
    /// Hides the node while <paramref name="hidden"/> is <see langword="true"/>: no space, no paint, no events, and out
    /// of the accessibility tree.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to hide.</param>
    /// <param name="hidden">Computes whether the node is hidden.</param>
    /// <returns>The node.</returns>
    public static T Hidden<T>(this T node, Func<bool> hidden) where T : IStyledNode
    {
        node.Node.Bind(hidden, static (n, h) => n.SetHidden(h));
        return node;
    }

    /// <summary>
    /// Hides the node while a signal holds <see langword="true"/>: no space, no paint, no events, and out of the
    /// accessibility tree.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to hide.</param>
    /// <param name="hidden">The signal holding whether the node is hidden.</param>
    /// <returns>The node.</returns>
    public static T Hidden<T>(this T node, Signal<bool> hidden) where T : IStyledNode
    {
        node.Node.Bind(hidden, static (n, h) => n.SetHidden(h));
        return node;
    }

    /// <summary>
    /// Gives the node one child per item of a keyed list, made once per item and moved or freed as the list changes.
    /// </summary>
    /// <typeparam name="T">The type of the items, each its own key.</typeparam>
    /// <param name="node">The node holding the children.</param>
    /// <param name="each">Computes the list; the children follow it as it changes.</param>
    /// <param name="map">Builds an item's child. It runs once per item, under an owner of its own that is disposed when
    /// the item leaves.</param>
    /// <returns>The node.</returns>
    /// <remarks>Children added before or after keep their place around the list's.</remarks>
    public static Node For<T>(this Node node, Func<IReadOnlyList<T>> each, Func<T, Node> map) where T : notnull
    {
        var seg = new ForSegment<T>(node, map);
        node.Store.AddSegment(node, seg);
        seg.Start(each);
        return node;
    }

    /// <summary>
    /// Gives the node one child per item of a keyed list held in a signal, made once per item and moved or freed as the
    /// list changes.
    /// </summary>
    /// <typeparam name="T">The type of the items, each its own key.</typeparam>
    /// <param name="node">The node holding the children.</param>
    /// <param name="each">The signal holding the list.</param>
    /// <param name="map">Builds an item's child. It runs once per item, under an owner of its own that is disposed when
    /// the item leaves.</param>
    /// <returns>The node.</returns>
    public static Node For<T>(this Node node, Signal<IReadOnlyList<T>> each, Func<T, Node> map) where T : notnull
    {
        var seg = new ForSegment<T>(node, map);
        node.Store.AddSegment(node, seg);
        seg.Start(each);
        return node;
    }

    /// <summary>
    /// Gives the node a child built by <paramref name="then"/> while <paramref name="when"/> is <see langword="true"/>,
    /// and one built by <paramref name="otherwise"/> while it is <see langword="false"/>.
    /// </summary>
    /// <param name="node">The node holding the child.</param>
    /// <param name="when">Computes which branch shows.</param>
    /// <param name="then">Builds the branch shown while <paramref name="when"/> is <see langword="true"/>.</param>
    /// <param name="otherwise">Builds the branch shown while it is <see langword="false"/>, or <see langword="null"/>
    /// for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Each time the condition changes, the branch shown is built again under an owner of its own, and the one it
    /// replaces is disposed and freed.
    /// </remarks>
    public static Node Show(this Node node, Func<bool> when, Func<Node> then, Func<Node>? otherwise = null)
    {
        var seg = new ShowSegment(node, then, otherwise);
        node.Store.AddSegment(node, seg);
        seg.Start(when);
        return node;
    }
}
