using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace Iodine.CSUI;

public enum MouseButton : byte { Left, Right, Middle }

/// <summary>Modifier keys held during an input event.</summary>
[Flags]
public enum Modifiers : byte
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4,
    /// <summary>⌘ on macOS, the Windows key elsewhere.</summary>
    Super = 8,
}

/// <summary>The modifiers whose meaning depends on the platform.</summary>
public static class ModifierKeys
{
    /// <summary>The command modifier for shortcuts such as copy and select all: ⌘ on macOS, Ctrl elsewhere.</summary>
    public static readonly Modifiers Primary = OperatingSystem.IsMacOS() ? Modifiers.Super : Modifiers.Control;

    /// <summary>Moves or deletes by word with the arrow and delete keys: ⌥ on macOS, Ctrl elsewhere.</summary>
    public static readonly Modifiers Word = OperatingSystem.IsMacOS() ? Modifiers.Alt : Modifiers.Control;

    /// <summary>Moves to the start or end of the line with the arrow keys: ⌘ on macOS. Elsewhere Home and End do this, and no modifier does.</summary>
    public static readonly Modifiers Line = OperatingSystem.IsMacOS() ? Modifiers.Super : Modifiers.None;

    /// <summary>Whether <paramref name="m"/> includes <paramref name="required"/> (and <paramref name="required"/> is not empty).</summary>
    public static bool Has(this Modifiers m, Modifiers required) => required != Modifiers.None && (m & required) == required;
}

/// <summary>A key on the keyboard, by position in the US layout. What a key types arrives separately, as <see cref="TextInputEvent"/>.</summary>
public enum Key : ushort
{
    Unknown,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    Space, Enter, Escape, Tab, Backspace, Delete, Insert,
    Left, Right, Up, Down, Home, End, PageUp, PageDown,
    Minus, Equal, LeftBracket, RightBracket, Backslash, Semicolon, Apostrophe, Comma, Period, Slash, Grave,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    ShiftLeft, ShiftRight, ControlLeft, ControlRight, AltLeft, AltRight, SuperLeft, SuperRight,
    CapsLock, Menu,
    Numpad0, Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6, Numpad7, Numpad8, Numpad9,
    NumpadDecimal, NumpadDivide, NumpadMultiply, NumpadSubtract, NumpadAdd,
}

public static class KeyExtensions
{
    /// <summary>Whether the key is a modifier itself (shift, control, alt or super).</summary>
    public static bool IsModifier(this Key k) => k is >= Key.ShiftLeft and <= Key.SuperRight;
}

/// <summary>
/// What moved or pressed: a mouse (or trackpad), a finger, or a pen. A click also says <see cref="Keyboard"/> when a
/// key (Enter or Space) or an assistive technology pressed a control and no pointer was involved. Controls use it to
/// behave for touch: a finger has no hover, covers what it presses, and should not bring up a menu on its first touch.
/// </summary>
public enum PointerKind : byte { Mouse, Touch, Pen, Keyboard }

// Input events are values, not objects: a mouse move arrives every frame while the pointer moves,
// so delivering one must not allocate.
/// <param name="Pointer">What moved: the mouse, or a finger or pen the platform reports as a pointer.</param>
public readonly record struct MouseMoveEvent(Point Position, Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse);
/// <param name="ClickCount">1 for a single press, 2 for the second press of a double click, and so on.</param>
/// <param name="Pointer">What pressed: the mouse, a finger or a pen.</param>
public readonly record struct MouseDownEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, int ClickCount = 1, PointerKind Pointer = PointerKind.Mouse);
/// <param name="Pointer">What let go: the mouse, a finger or a pen.</param>
public readonly record struct MouseUpEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse);
/// <summary>
/// The wheel or trackpad scrolled: <paramref name="Delta"/> is how far content moves (logical px).
/// <paramref name="Precise"/> marks pixel-precise deltas from a trackpad, which arrive many to a gesture with
/// the system's momentum included; a mouse wheel's notches are not precise, and a scroll view eases through them.
/// </summary>
public readonly record struct ScrollWheelEvent(Point Position, Point Delta, Modifiers Modifiers = Modifiers.None, bool Precise = false);
/// <param name="IsRepeat">The key is held and this is an automatic repeat.</param>
public readonly record struct KeyDownEvent(Key Key, Modifiers Modifiers = Modifiers.None, bool IsRepeat = false);
public readonly record struct KeyUpEvent(Key Key, Modifiers Modifiers = Modifiers.None);
/// <summary>Text the keyboard typed: one Unicode scalar, after the layout, dead keys and shift are applied.</summary>
public readonly record struct TextInputEvent(Rune Text);
/// <summary>
/// An input method's text in progress (the "preedit"): typed but not yet committed, such as pinyin before a
/// character is chosen, or a dead key waiting for its letter. The committed text arrives later as
/// <see cref="TextInputEvent"/>s. Empty text ends the composition.
/// </summary>
/// <param name="SelectionStart">Where the input method's cursor or highlighted part begins, in UTF-16 units of <paramref name="Text"/>.</param>
/// <param name="SelectionLength">How long the highlighted part is (zero for a plain cursor).</param>
public readonly record struct CompositionEvent(string Text, int SelectionStart = 0, int SelectionLength = 0);
/// <summary>The pointer left the window.</summary>
public readonly record struct PointerLeaveEvent;
/// <summary>The window became the active window (<paramref name="Focused"/>) or stopped being it.</summary>
public readonly record struct WindowFocusEvent(bool Focused);
/// <summary>A file dragged in from outside the app and dropped on the window, one event per file.</summary>
public readonly record struct FileDropEvent(Point Position, string Path);
/// <summary>Text dragged in from outside the app (a selection in another app) and dropped on the window.</summary>
public readonly record struct TextDropEvent(Point Position, string Text);
/// <summary>
/// Something dragged from outside the app is held over the window at <paramref name="Position"/>; or, with
/// <paramref name="Ended"/>, it left the window or was dropped. The OS says what it is only as it is dropped.
/// </summary>
public readonly record struct DropHoverEvent(Point Position, bool Ended = false);
/// <summary>
/// A press and release of a button over the same node. <paramref name="Pointer"/> says what pressed it:
/// <see cref="PointerKind.Keyboard"/> for Enter or Space on a focused control, or an assistive technology's press,
/// which come with the control's centre as the position and a click count of 1.
/// </summary>
public readonly record struct ClickEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, int ClickCount = 1, PointerKind Pointer = PointerKind.Mouse);

public enum InputKind : byte { None, MouseMove, MouseDown, MouseUp, ScrollWheel, KeyDown, KeyUp, TextInput, Composition, PointerLeave, WindowFocus, FileDrop, TextDrop, DropHover }

/// <summary>
/// Any platform input event: a C# 15 union of the event types above, written out by hand.
/// <para>
/// A <c>union</c> declaration would store its case in an <c>object</c>, boxing every event. This one keeps
/// the fields of every case side by side (40 bytes, passed by value) and gives C# the non-boxing access
/// pattern: <c>HasValue</c> and one <c>TryGetValue</c> per case. A <c>switch</c> or <c>is</c> over it calls
/// those and never reads <see cref="Value"/>:
/// </para>
/// <code>
/// switch (e)
/// {
///     case KeyDownEvent k: ...
///     case MouseMoveEvent m: ...
/// }
/// </code>
/// Each case converts to it implicitly. <see cref="Kind"/> gives the case as an enum for a jump table.
/// </summary>
[Union]
public readonly struct InputEvent : IUnion, IEquatable<InputEvent>
{
    readonly string? _text;       // Composition: the preedit. FileDrop: the path. TextDrop: the text.
    readonly Point _position;
    readonly Point _delta;        // Composition: X holds the selection length (exact as a float far past any real length).
    readonly int _value;          // MouseDown: click count. TextInput: the scalar. Composition: selection start. WindowFocus: 1 when focused. DropHover: 1 when ended.
    readonly Key _key;
    readonly InputKind _kind;
    readonly MouseButton _button;
    readonly Modifiers _modifiers;
    readonly bool _repeat;
    readonly PointerKind _pointer;  // MouseMove, MouseDown, MouseUp (fits the padding: still 40 bytes)

    InputEvent(InputKind kind, Point position, Modifiers modifiers, Point delta = default, MouseButton button = default, Key key = default, int value = 0, bool repeat = false, string? text = null, PointerKind pointer = default)
    {
        _kind = kind; _position = position; _modifiers = modifiers; _delta = delta; _button = button; _key = key; _value = value; _repeat = repeat; _text = text; _pointer = pointer;
    }

    public InputEvent(MouseMoveEvent e) : this(InputKind.MouseMove, e.Position, e.Modifiers, pointer: e.Pointer) { }
    public InputEvent(MouseDownEvent e) : this(InputKind.MouseDown, e.Position, e.Modifiers, button: e.Button, value: e.ClickCount, pointer: e.Pointer) { }
    public InputEvent(MouseUpEvent e) : this(InputKind.MouseUp, e.Position, e.Modifiers, button: e.Button, pointer: e.Pointer) { }
    public InputEvent(ScrollWheelEvent e) : this(InputKind.ScrollWheel, e.Position, e.Modifiers, delta: e.Delta, repeat: e.Precise) { }
    public InputEvent(KeyDownEvent e) : this(InputKind.KeyDown, default, e.Modifiers, key: e.Key, repeat: e.IsRepeat) { }
    public InputEvent(KeyUpEvent e) : this(InputKind.KeyUp, default, e.Modifiers, key: e.Key) { }
    public InputEvent(TextInputEvent e) : this(InputKind.TextInput, default, Modifiers.None, value: e.Text.Value) { }
    public InputEvent(CompositionEvent e) : this(InputKind.Composition, default, Modifiers.None, delta: new Point(e.SelectionLength, 0), value: e.SelectionStart, text: e.Text ?? "") { }
    public InputEvent(PointerLeaveEvent e) : this(InputKind.PointerLeave, default, Modifiers.None) { }
    public InputEvent(WindowFocusEvent e) : this(InputKind.WindowFocus, default, Modifiers.None, value: e.Focused ? 1 : 0) { }
    public InputEvent(FileDropEvent e) : this(InputKind.FileDrop, e.Position, Modifiers.None, text: e.Path ?? "") { }
    public InputEvent(TextDropEvent e) : this(InputKind.TextDrop, e.Position, Modifiers.None, text: e.Text ?? "") { }
    public InputEvent(DropHoverEvent e) : this(InputKind.DropHover, e.Position, Modifiers.None, value: e.Ended ? 1 : 0) { }

    // C# 15 converts each case to the union by its constructor. These say the same for older compilers.
    public static implicit operator InputEvent(MouseMoveEvent e) => new(e);
    public static implicit operator InputEvent(MouseDownEvent e) => new(e);
    public static implicit operator InputEvent(MouseUpEvent e) => new(e);
    public static implicit operator InputEvent(ScrollWheelEvent e) => new(e);
    public static implicit operator InputEvent(KeyDownEvent e) => new(e);
    public static implicit operator InputEvent(KeyUpEvent e) => new(e);
    public static implicit operator InputEvent(TextInputEvent e) => new(e);
    public static implicit operator InputEvent(CompositionEvent e) => new(e);
    public static implicit operator InputEvent(PointerLeaveEvent e) => new(e);
    public static implicit operator InputEvent(WindowFocusEvent e) => new(e);
    public static implicit operator InputEvent(FileDropEvent e) => new(e);
    public static implicit operator InputEvent(TextDropEvent e) => new(e);
    public static implicit operator InputEvent(DropHoverEvent e) => new(e);

    /// <summary>Which case this is; <see cref="InputKind.None"/> for <c>default</c>.</summary>
    public InputKind Kind => _kind;
    public bool HasValue => _kind != InputKind.None;
    public Modifiers Modifiers => _modifiers;
    public bool IsPointer => _kind is InputKind.MouseMove or InputKind.MouseDown or InputKind.MouseUp or InputKind.ScrollWheel;
    /// <summary>Pointer position (logical px); zero for keyboard and window events.</summary>
    public Point Position => _position;
    /// <summary>What moved or pressed, for mouse moves, presses and releases; <see cref="PointerKind.Mouse"/> otherwise.</summary>
    public PointerKind Pointer => _pointer;

    public bool TryGetValue(out MouseMoveEvent e) { e = new(_position, _modifiers, _pointer); return _kind == InputKind.MouseMove; }
    public bool TryGetValue(out MouseDownEvent e) { e = new(_position, _button, _modifiers, _value, _pointer); return _kind == InputKind.MouseDown; }
    public bool TryGetValue(out MouseUpEvent e) { e = new(_position, _button, _modifiers, _pointer); return _kind == InputKind.MouseUp; }
    public bool TryGetValue(out ScrollWheelEvent e) { e = new(_position, _delta, _modifiers, _repeat); return _kind == InputKind.ScrollWheel; }
    public bool TryGetValue(out KeyDownEvent e) { e = new(_key, _modifiers, _repeat); return _kind == InputKind.KeyDown; }
    public bool TryGetValue(out KeyUpEvent e) { e = new(_key, _modifiers); return _kind == InputKind.KeyUp; }
    public bool TryGetValue(out TextInputEvent e)
    {
        bool ok = _kind == InputKind.TextInput;
        e = new(ok ? new Rune(_value) : default);
        return ok;
    }
    public bool TryGetValue(out CompositionEvent e)
    {
        bool ok = _kind == InputKind.Composition;
        e = ok ? new(_text!, _value, (int)_delta.X) : default;
        return ok;
    }
    public bool TryGetValue(out PointerLeaveEvent e) { e = default; return _kind == InputKind.PointerLeave; }
    public bool TryGetValue(out WindowFocusEvent e) { e = new(_value != 0); return _kind == InputKind.WindowFocus; }
    public bool TryGetValue(out FileDropEvent e)
    {
        bool ok = _kind == InputKind.FileDrop;
        e = ok ? new(_position, _text!) : default;
        return ok;
    }
    public bool TryGetValue(out TextDropEvent e)
    {
        bool ok = _kind == InputKind.TextDrop;
        e = ok ? new(_position, _text!) : default;
        return ok;
    }
    public bool TryGetValue(out DropHoverEvent e) { e = new(_position, _value != 0); return _kind == InputKind.DropHover; }

    /// <summary>
    /// The case as an object, for code that only knows <c>IUnion</c>. It boxes: <c>switch</c>, <c>is</c> and
    /// <c>TryGetValue</c> don't use it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Value => _kind switch
    {
        InputKind.MouseMove => TryGetValue(out MouseMoveEvent m) ? m : null,
        InputKind.MouseDown => TryGetValue(out MouseDownEvent d) ? d : null,
        InputKind.MouseUp => TryGetValue(out MouseUpEvent u) ? u : null,
        InputKind.ScrollWheel => TryGetValue(out ScrollWheelEvent s) ? s : null,
        InputKind.KeyDown => TryGetValue(out KeyDownEvent k) ? k : null,
        InputKind.KeyUp => TryGetValue(out KeyUpEvent ku) ? ku : null,
        InputKind.TextInput => TryGetValue(out TextInputEvent t) ? t : null,
        InputKind.Composition => TryGetValue(out CompositionEvent c) ? c : null,
        InputKind.PointerLeave => TryGetValue(out PointerLeaveEvent l) ? l : null,
        InputKind.WindowFocus => TryGetValue(out WindowFocusEvent f) ? f : null,
        InputKind.FileDrop => TryGetValue(out FileDropEvent fd) ? fd : null,
        InputKind.TextDrop => TryGetValue(out TextDropEvent td) ? td : null,
        InputKind.DropHover => TryGetValue(out DropHoverEvent dh) ? dh : null,
        _ => null,
    };

    public bool Equals(InputEvent o) =>
        _kind == o._kind && _position == o._position && _delta == o._delta && _value == o._value
        && _key == o._key && _button == o._button && _modifiers == o._modifiers && _repeat == o._repeat && _pointer == o._pointer
        && string.Equals(_text, o._text);
    public override bool Equals(object? obj) => obj is InputEvent o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(HashCode.Combine(_kind, _position, _delta, _value, _key, _button, _modifiers, _repeat), _pointer, _text);
    public static bool operator ==(InputEvent a, InputEvent b) => a.Equals(b);
    public static bool operator !=(InputEvent a, InputEvent b) => !a.Equals(b);
    public override string ToString() => Value?.ToString() ?? "(no event)";
}

/// <summary>The pointer's shape over a node. <see cref="Auto"/> leaves it to the framework: an I-beam over text fields, the arrow elsewhere.</summary>
public enum CursorStyle : byte
{
    Auto, Arrow, Text, Pointer, Crosshair, Move, NotAllowed, Wait, Progress,
    ResizeEW, ResizeNS, ResizeNWSE, ResizeNESW, Grab, Grabbing,
}

/// <summary>Whether the OS is in light or dark mode.</summary>
public enum SystemTheme : byte { Unknown, Light, Dark }

/// <summary>
/// What a window on screen offers a framework window beyond drawing. A host without these (offscreen,
/// tests) simply doesn't implement it.
/// </summary>
public interface IWindowHost
{
    /// <summary>Set the pointer's shape while it is over the window.</summary>
    void SetCursor(CursorStyle cursor);
    /// <summary>
    /// Deliver typed text and input-method composition, with the input method's candidate window placed
    /// by <paramref name="area"/> (logical px: the line being edited) and <paramref name="cursor"/> (the
    /// caret's x from the area's left). Called again to move them.
    /// </summary>
    void StartTextInput(Bounds area, float cursor = 0);
    /// <summary>Stop text input: keys still arrive, but no text, and no input method pops up.</summary>
    void StopTextInput();
    /// <summary>Run another frame soon even if no input arrives, for animation.</summary>
    void RequestFrame();
    /// <summary>
    /// Hand the drag under way (its button still held) to the OS, carrying <paramref name="data"/> to whatever app
    /// it is dropped on. Returns whether the OS took it; a host that can't says no, and the drag stays in the app.
    /// </summary>
    bool StartSystemDrag(DragData data) => false;
}

/// <summary>The system clipboard as text. A host that has one implements this.</summary>
public interface IClipboard
{
    string? GetText();
    void SetText(string text);
}

/// <summary>A clipboard private to the process, for hosts without a system one.</summary>
public sealed class LocalClipboard : IClipboard
{
    string? _text;
    public string? GetText() => _text;
    public void SetText(string text) => _text = text;
}
