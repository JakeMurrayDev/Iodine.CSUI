namespace Iodine.CSUI;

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

    /// <summary>One of the <see cref="TextInput"/> handlers wants an on-screen keyboard.</summary>
    public bool TextKeyboard;
    public Action<bool>? Focus;
    public Action<MouseMoveEvent>? MouseMove;
    public bool PressOnKeyDown;
    public bool WindowDrag;
    public RowPart RowPart;
    public Size HitOutset;
    public PointerEffect PointerEffect;
    public Func<NativeMenu?>? Menu;
    public DialogButtonRole DialogRole;
    public char AccessKey;
}

/// <summary>
/// What a button is to the dialog, window or form around it: the button Enter presses there, or the one Escape presses.
/// </summary>
internal enum DialogButtonRole : byte
{
    None,
    Default,
    Cancel,
    Submit,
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

    /// <summary>
    /// With <see cref="UiFlags.OwnBackground"/>, the slot of the node's own background, which also holds the node's first
    /// declaration. Without, that declaration itself, or 0 for a node with none.
    /// </summary>
    public int Background;
    public int TextColor;
    public UiFlags Flags;
    public int Outline;
}
