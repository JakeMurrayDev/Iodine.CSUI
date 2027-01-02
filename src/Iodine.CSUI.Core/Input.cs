using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace Iodine.CSUI;

/// <summary>Specifies a mouse button.</summary>
public enum MouseButton : byte
{
    /// <summary>Specifies the left button.</summary>
    Left,

    /// <summary>Specifies the right button.</summary>
    Right,

    /// <summary>Specifies the middle button.</summary>
    Middle,

    /// <summary>Specifies the button at the side of a mouse that goes back.</summary>
    Back,

    /// <summary>Specifies the button at the side of a mouse that goes forward.</summary>
    Forward,
}

/// <summary>Specifies the modifier keys held during an input event.</summary>
[Flags]
public enum Modifiers : byte
{
    /// <summary>Specifies no modifier.</summary>
    None = 0,

    /// <summary>Specifies Shift.</summary>
    Shift = 1,

    /// <summary>Specifies Control.</summary>
    Control = 2,

    /// <summary>Specifies Alt, which is ⌥ (Option) on Apple's keyboards.</summary>
    Alt = 4,

    /// <summary>Specifies Super: ⌘ on Apple's keyboards, the Windows key elsewhere.</summary>
    Super = 8,
}

/// <summary>Provides the modifiers whose meaning depends on the platform.</summary>
public static class ModifierKeys
{
    /// <summary>Represents the command modifier for shortcuts such as copy and select all: ⌘ on macOS and iOS, Ctrl elsewhere.</summary>
    public static readonly Modifiers Primary = On(PlatformConventions.RunningPlatform).Primary;

    /// <summary>Represents the modifier that moves or deletes by word with the arrow and delete keys: ⌥ on macOS and iOS, Ctrl elsewhere.</summary>
    public static readonly Modifiers Word = On(PlatformConventions.RunningPlatform).Word;

    /// <summary>Represents the modifier that moves to the start or end of the line with the arrow keys: ⌘ on macOS and iOS.</summary>
    /// <remarks>Elsewhere Home and End do this, and no modifier does, so it is <see cref="Modifiers.None"/>.</remarks>
    public static readonly Modifiers Line = On(PlatformConventions.RunningPlatform).Line;

    /// <summary>What the three are on a platform.</summary>
    internal static (Modifiers Primary, Modifiers Word, Modifiers Line) On(PlatformKind platform) =>
        platform.IsApple() ? (Modifiers.Super, Modifiers.Alt, Modifiers.Super) : (Modifiers.Control, Modifiers.Control, Modifiers.None);

    /// <summary>Determines whether a set of modifiers includes every modifier of another.</summary>
    /// <param name="m">The modifiers held.</param>
    /// <param name="required">The modifiers to look for.</param>
    /// <returns>
    /// <see langword="true"/> if <paramref name="m"/> includes all of <paramref name="required"/> and
    /// <paramref name="required"/> isn't <see cref="Modifiers.None"/>; otherwise, <see langword="false"/>.
    /// </returns>
    public static bool Has(this Modifiers m, Modifiers required) => required != Modifiers.None && (m & required) == required;
}

/// <summary>Specifies a key on the keyboard, by its position in the US layout.</summary>
/// <remarks>What a key types arrives separately, as a <see cref="TextInputEvent"/>.</remarks>
public enum Key : ushort
{
    /// <summary>Specifies a key the framework has no name for.</summary>
    Unknown,

    /// <summary>Specifies the A key.</summary>
    A,

    /// <summary>Specifies the B key.</summary>
    B,

    /// <summary>Specifies the C key.</summary>
    C,

    /// <summary>Specifies the D key.</summary>
    D,

    /// <summary>Specifies the E key.</summary>
    E,

    /// <summary>Specifies the F key.</summary>
    F,

    /// <summary>Specifies the G key.</summary>
    G,

    /// <summary>Specifies the H key.</summary>
    H,

    /// <summary>Specifies the I key.</summary>
    I,

    /// <summary>Specifies the J key.</summary>
    J,

    /// <summary>Specifies the K key.</summary>
    K,

    /// <summary>Specifies the L key.</summary>
    L,

    /// <summary>Specifies the M key.</summary>
    M,

    /// <summary>Specifies the N key.</summary>
    N,

    /// <summary>Specifies the O key.</summary>
    O,

    /// <summary>Specifies the P key.</summary>
    P,

    /// <summary>Specifies the Q key.</summary>
    Q,

    /// <summary>Specifies the R key.</summary>
    R,

    /// <summary>Specifies the S key.</summary>
    S,

    /// <summary>Specifies the T key.</summary>
    T,

    /// <summary>Specifies the U key.</summary>
    U,

    /// <summary>Specifies the V key.</summary>
    V,

    /// <summary>Specifies the W key.</summary>
    W,

    /// <summary>Specifies the X key.</summary>
    X,

    /// <summary>Specifies the Y key.</summary>
    Y,

    /// <summary>Specifies the Z key.</summary>
    Z,

    /// <summary>Specifies the 0 key on the main row.</summary>
    D0,

    /// <summary>Specifies the 1 key on the main row.</summary>
    D1,

    /// <summary>Specifies the 2 key on the main row.</summary>
    D2,

    /// <summary>Specifies the 3 key on the main row.</summary>
    D3,

    /// <summary>Specifies the 4 key on the main row.</summary>
    D4,

    /// <summary>Specifies the 5 key on the main row.</summary>
    D5,

    /// <summary>Specifies the 6 key on the main row.</summary>
    D6,

    /// <summary>Specifies the 7 key on the main row.</summary>
    D7,

    /// <summary>Specifies the 8 key on the main row.</summary>
    D8,

    /// <summary>Specifies the 9 key on the main row.</summary>
    D9,

    /// <summary>Specifies the space bar.</summary>
    Space,

    /// <summary>Specifies the Enter (Return) key.</summary>
    Enter,

    /// <summary>Specifies the Escape key.</summary>
    Escape,

    /// <summary>Specifies the Tab key.</summary>
    Tab,

    /// <summary>Specifies the Backspace key, which deletes backward.</summary>
    Backspace,

    /// <summary>Specifies the Delete key, which deletes forward.</summary>
    Delete,

    /// <summary>Specifies the Insert key.</summary>
    Insert,

    /// <summary>Specifies the Left Arrow key.</summary>
    Left,

    /// <summary>Specifies the Right Arrow key.</summary>
    Right,

    /// <summary>Specifies the Up Arrow key.</summary>
    Up,

    /// <summary>Specifies the Down Arrow key.</summary>
    Down,

    /// <summary>Specifies the Home key.</summary>
    Home,

    /// <summary>Specifies the End key.</summary>
    End,

    /// <summary>Specifies the Page Up key.</summary>
    PageUp,

    /// <summary>Specifies the Page Down key.</summary>
    PageDown,

    /// <summary>Specifies the minus (-) key.</summary>
    Minus,

    /// <summary>Specifies the equals (=) key.</summary>
    Equal,

    /// <summary>Specifies the left bracket ([) key.</summary>
    LeftBracket,

    /// <summary>Specifies the right bracket (]) key.</summary>
    RightBracket,

    /// <summary>Specifies the backslash (\) key.</summary>
    Backslash,

    /// <summary>Specifies the semicolon (;) key.</summary>
    Semicolon,

    /// <summary>Specifies the apostrophe (') key.</summary>
    Apostrophe,

    /// <summary>Specifies the comma (,) key.</summary>
    Comma,

    /// <summary>Specifies the period (.) key.</summary>
    Period,

    /// <summary>Specifies the slash (/) key.</summary>
    Slash,

    /// <summary>Specifies the grave accent (`) key.</summary>
    Grave,

    /// <summary>Specifies the F1 function key.</summary>
    F1,

    /// <summary>Specifies the F2 function key.</summary>
    F2,

    /// <summary>Specifies the F3 function key.</summary>
    F3,

    /// <summary>Specifies the F4 function key.</summary>
    F4,

    /// <summary>Specifies the F5 function key.</summary>
    F5,

    /// <summary>Specifies the F6 function key.</summary>
    F6,

    /// <summary>Specifies the F7 function key.</summary>
    F7,

    /// <summary>Specifies the F8 function key.</summary>
    F8,

    /// <summary>Specifies the F9 function key.</summary>
    F9,

    /// <summary>Specifies the F10 function key.</summary>
    F10,

    /// <summary>Specifies the F11 function key.</summary>
    F11,

    /// <summary>Specifies the F12 function key.</summary>
    F12,

    /// <summary>Specifies the left Shift key.</summary>
    ShiftLeft,

    /// <summary>Specifies the right Shift key.</summary>
    ShiftRight,

    /// <summary>Specifies the left Control key.</summary>
    ControlLeft,

    /// <summary>Specifies the right Control key.</summary>
    ControlRight,

    /// <summary>Specifies the left Alt (Option) key.</summary>
    AltLeft,

    /// <summary>Specifies the right Alt (Option) key.</summary>
    AltRight,

    /// <summary>Specifies the left Super key: ⌘ on Apple's keyboards, the Windows key elsewhere.</summary>
    SuperLeft,

    /// <summary>Specifies the right Super key: ⌘ on Apple's keyboards, the Windows key elsewhere.</summary>
    SuperRight,

    /// <summary>Specifies the Caps Lock key.</summary>
    CapsLock,

    /// <summary>Specifies the Menu (application) key.</summary>
    Menu,

    /// <summary>Specifies the 0 key on the numeric keypad.</summary>
    Numpad0,

    /// <summary>Specifies the 1 key on the numeric keypad.</summary>
    Numpad1,

    /// <summary>Specifies the 2 key on the numeric keypad.</summary>
    Numpad2,

    /// <summary>Specifies the 3 key on the numeric keypad.</summary>
    Numpad3,

    /// <summary>Specifies the 4 key on the numeric keypad.</summary>
    Numpad4,

    /// <summary>Specifies the 5 key on the numeric keypad.</summary>
    Numpad5,

    /// <summary>Specifies the 6 key on the numeric keypad.</summary>
    Numpad6,

    /// <summary>Specifies the 7 key on the numeric keypad.</summary>
    Numpad7,

    /// <summary>Specifies the 8 key on the numeric keypad.</summary>
    Numpad8,

    /// <summary>Specifies the 9 key on the numeric keypad.</summary>
    Numpad9,

    /// <summary>Specifies the decimal point key on the numeric keypad.</summary>
    NumpadDecimal,

    /// <summary>Specifies the divide (/) key on the numeric keypad.</summary>
    NumpadDivide,

    /// <summary>Specifies the multiply (*) key on the numeric keypad.</summary>
    NumpadMultiply,

    /// <summary>Specifies the subtract (-) key on the numeric keypad.</summary>
    NumpadSubtract,

    /// <summary>Specifies the add (+) key on the numeric keypad.</summary>
    NumpadAdd,
}

/// <summary>Provides methods for <see cref="Key"/> values.</summary>
public static class KeyExtensions
{
    /// <summary>Determines whether a key is a modifier itself: Shift, Control, Alt or Super.</summary>
    /// <param name="k">The key.</param>
    /// <returns><see langword="true"/> if <paramref name="k"/> is a modifier key; otherwise, <see langword="false"/>.</returns>
    public static bool IsModifier(this Key k) => k is >= Key.ShiftLeft and <= Key.SuperRight;
}

/// <summary>Specifies what moved or pressed: a mouse or trackpad, a finger, or a pen.</summary>
/// <remarks>
/// A click also says <see cref="Keyboard"/> when a key (Enter or Space) or an assistive technology pressed a control and
/// no pointer was involved. Controls use it to behave for touch: a finger has no hover, covers what it presses, and
/// shouldn't bring up a menu on its first touch.
/// </remarks>
public enum PointerKind : byte
{
    /// <summary>Specifies a mouse or a trackpad.</summary>
    Mouse,

    /// <summary>Specifies a finger on a touch screen.</summary>
    Touch,

    /// <summary>Specifies a pen.</summary>
    Pen,

    /// <summary>Specifies a press with no pointer: Enter or Space on a focused control, or an assistive technology's press.</summary>
    Keyboard,
}

/// <summary>Represents the pointer moving over the window.</summary>
/// <remarks>Input events are values, not objects: a mouse move arrives every frame while the pointer moves, so delivering one allocates nothing.</remarks>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="Pointer">What moved: the mouse, or a finger or pen the platform reports as a pointer.</param>
public readonly record struct MouseMoveEvent(Point Position, Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer moved, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }

    /// <summary>Gets or initializes what a pen says beyond its place: pressure, tilt, and where it was since the event before.</summary>
    /// <value>The pen's part of the event, or <see langword="null"/> for the mouse and fingers. It is the event's only until its handler returns: copy what is wanted.</value>
    public PenInput? Pen { get; init; }
}

/// <summary>Represents a button pressed over the window.</summary>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Button">The button pressed.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="ClickCount">1 for a single press, 2 for the second press of a double click, and so on.</param>
/// <param name="Pointer">What pressed: the mouse, a finger or a pen.</param>
public readonly record struct MouseDownEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, int ClickCount = 1, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer pressed, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }

    /// <summary>Gets or initializes what a pen says beyond its place: pressure, tilt, and where it was since the event before.</summary>
    /// <value>The pen's part of the event, or <see langword="null"/> for the mouse and fingers. It is the event's only until its handler returns: copy what is wanted.</value>
    public PenInput? Pen { get; init; }
}

/// <summary>Represents a button let go.</summary>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Button">The button let go.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="Pointer">What let go: the mouse, a finger or a pen.</param>
public readonly record struct MouseUpEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer let go, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }

    /// <summary>Gets or initializes what a pen says beyond its place: pressure, tilt, and where it was since the event before.</summary>
    /// <value>The pen's part of the event, or <see langword="null"/> for the mouse and fingers. It is the event's only until its handler returns: copy what is wanted.</value>
    public PenInput? Pen { get; init; }

    /// <summary>Gets or initializes a value indicating whether the press ended without the button coming up on it.</summary>
    /// <value><see langword="true"/> if the press became something else: a view scrolled, another node panned or took a long press, two fingers pinched, something was picked up, another button went down, the platform took the touch back, or the window lost focus; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    /// <remarks>
    /// End what the press began, and do none of what letting go would do. A platform that takes a touch back, as a phone
    /// does for a call or its own swipe from an edge, sends the release with this set: it clicks nothing, a pan hears
    /// <see cref="PanPhase.Canceled"/>, and a view that was scrolled doesn't coast.
    /// </remarks>
    public bool IsCanceled { get; init; }
}

/// <summary>Represents the wheel or the trackpad scrolling.</summary>
/// <remarks>
/// A trackpad sends pixel-precise deltas, many to a gesture. On macOS the system's momentum comes with them; on iOS the
/// gesture ends as the fingers lift, and a scroll view coasts by itself. A mouse wheel's notches aren't precise, and a
/// scroll view eases through them.
/// </remarks>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Delta">How far content moves, in logical pixels.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="Precise"><see langword="true"/> for a pixel-precise delta from a trackpad; <see langword="false"/> for a mouse wheel's notch.</param>
public readonly record struct ScrollWheelEvent(Point Position, Point Delta, Modifiers Modifiers = Modifiers.None, bool Precise = false)
{
    /// <summary>Gets or initializes where in a trackpad gesture the scroll comes, where the platform says.</summary>
    /// <value>The phase: fingers on the trackpad, their lifting, the momentum after it, or <see cref="ScrollPhase.None"/> where the platform doesn't say.</value>
    public ScrollPhase Phase { get; init; }

    /// <summary>Gets or initializes how fast the fingers were moving the content as they lifted.</summary>
    /// <value>The speed, in logical pixels a second, with <see cref="ScrollPhase.Ended"/>; otherwise zero.</value>
    public Point Velocity { get; init; }

    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }
}

/// <summary>Specifies where in a trackpad gesture a scroll comes.</summary>
/// <remarks>macOS and iOS say; elsewhere scrolls come with <see cref="None"/>.</remarks>
public enum ScrollPhase : byte
{
    /// <summary>Specifies a scroll the platform says nothing about: a wheel, or a trackpad elsewhere.</summary>
    None,

    /// <summary>Specifies fingers laid on the trackpad, or their first scroll: on iOS it may come before they move, with no delta.</summary>
    Began,

    /// <summary>Specifies fingers moving on the trackpad.</summary>
    Changed,

    /// <summary>Specifies the momentum the system adds once the fingers lift, which macOS does.</summary>
    Momentum,

    /// <summary>Specifies the fingers lifting, on iOS, where the system adds no momentum: what they scrolled coasts from <see cref="ScrollWheelEvent.Velocity"/>.</summary>
    Ended,
}

/// <summary>Represents two fingers pinching or spreading on a trackpad or a touch screen.</summary>
/// <remarks>Each update scales by the factor since the one before; multiply them for the scale since the pinch began.</remarks>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Scale">The factor since the last event: above 1 as the fingers spread, below 1 as they pinch; 1 as the pinch begins and ends.</param>
/// <param name="Phase">Whether the pinch begins, goes on or ends.</param>
/// <param name="Modifiers">The modifier keys held.</param>
public readonly record struct PinchEvent(Point Position, float Scale, PinchPhase Phase, Modifiers Modifiers = Modifiers.None)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }
}

/// <summary>Specifies where in a pinch an event comes.</summary>
public enum PinchPhase : byte
{
    /// <summary>Specifies the fingers touching to pinch.</summary>
    Began,

    /// <summary>Specifies the fingers moving.</summary>
    Changed,

    /// <summary>Specifies the fingers lifting.</summary>
    Ended,
}

/// <summary>Represents a key pressed.</summary>
/// <param name="Key">The key, by its position in the US layout.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="IsRepeat"><see langword="true"/> if the key is held and this is an automatic repeat; otherwise, <see langword="false"/>.</param>
public readonly record struct KeyDownEvent(Key Key, Modifiers Modifiers = Modifiers.None, bool IsRepeat = false);

/// <summary>Represents a key let go.</summary>
/// <param name="Key">The key, by its position in the US layout.</param>
/// <param name="Modifiers">The modifier keys held.</param>
public readonly record struct KeyUpEvent(Key Key, Modifiers Modifiers = Modifiers.None);

/// <summary>Represents text the keyboard typed.</summary>
/// <param name="Text">One Unicode scalar, after the layout, dead keys and Shift are applied.</param>
public readonly record struct TextInputEvent(Rune Text);

/// <summary>Represents an input method's text in progress: typed, but not yet committed.</summary>
/// <remarks>
/// Such text is pinyin before a character is chosen, say, or a dead key waiting for its letter. The committed text
/// arrives later as <see cref="TextInputEvent"/>s. Empty text ends the composition.
/// </remarks>
/// <param name="Text">The text in progress; empty when the composition ends.</param>
/// <param name="SelectionStart">Where the input method's cursor or highlighted part begins, in UTF-16 units of <paramref name="Text"/>.</param>
/// <param name="SelectionLength">How long the highlighted part is, or zero for a plain cursor.</param>
public readonly record struct CompositionEvent(string Text, int SelectionStart = 0, int SelectionLength = 0);

/// <summary>Represents the pointer leaving the window.</summary>
public readonly record struct PointerLeaveEvent;

/// <summary>Represents the window becoming the active window, or ceasing to be it.</summary>
/// <param name="Focused"><see langword="true"/> if the window became the active one; <see langword="false"/> if it stopped being it.</param>
public readonly record struct WindowFocusEvent(bool Focused);

/// <summary>Represents a file dragged in from outside the app and dropped on the window.</summary>
/// <remarks>Each file dropped arrives as an event of its own.</remarks>
/// <param name="Position">Where the file was dropped, in logical pixels.</param>
/// <param name="Path">The file's path.</param>
public readonly record struct FileDropEvent(Point Position, string Path);

/// <summary>Represents text dragged in from outside the app, such as a selection in another app, and dropped on the window.</summary>
/// <param name="Position">Where the text was dropped, in logical pixels.</param>
/// <param name="Text">The text.</param>
public readonly record struct TextDropEvent(Point Position, string Text);

/// <summary>Represents something dragged from outside the app held over the window, or leaving it.</summary>
/// <remarks>The OS says what is dragged only as it is dropped.</remarks>
/// <param name="Position">Where it is held, in logical pixels.</param>
/// <param name="Ended"><see langword="true"/> if it left the window or was dropped; otherwise, <see langword="false"/>.</param>
public readonly record struct DropHoverEvent(Point Position, bool Ended = false);

/// <summary>Represents a button pressed and let go over the same node.</summary>
/// <remarks>
/// Enter or Space on a focused control, and an assistive technology's press, come with
/// <see cref="PointerKind.Keyboard"/> as their <paramref name="Pointer"/>, the control's center as their position and a
/// click count of 1.
/// </remarks>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Button">The button pressed.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="ClickCount">1 for a single click, 2 for the second click of a double click, and so on.</param>
/// <param name="Pointer">What pressed: the mouse, a finger, a pen, or <see cref="PointerKind.Keyboard"/> for a key or an assistive technology.</param>
public readonly record struct ClickEvent(Point Position, MouseButton Button, Modifiers Modifiers = Modifiers.None, int ClickCount = 1, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer clicked, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }
}

/// <summary>Represents a drag a node has taken, from where it takes it until the button comes up.</summary>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Phase">Where in the pan the event comes.</param>
/// <param name="Modifiers">The modifier keys held.</param>
/// <param name="Pointer">What drags: the mouse, a finger or a pen.</param>
public readonly record struct PanEvent(Point Position, PanPhase Phase, Modifiers Modifiers = Modifiers.None, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer drags, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }

    /// <summary>Gets or initializes how far the pointer has moved since the press.</summary>
    /// <value>The distance, in the node's own logical pixels: a node shown at half size moves twice as far to stay under the pointer. It stays the pointer's even when the node moves with it. The default is <see cref="Point.Zero"/>.</value>
    public Point Moved { get; init; }

    /// <summary>Gets or initializes how fast the pointer is moving.</summary>
    /// <value>The speed over the last 80 ms, in the node's own logical pixels a second. The default is <see cref="Point.Zero"/>, as it is for a pointer that rested before it let go.</value>
    public Point Velocity { get; init; }

    /// <summary>Gets or initializes what a pen says beyond its place: pressure, tilt, and where it was since the event before.</summary>
    /// <value>The pen's part of the event, or <see langword="null"/> for the mouse and fingers. It is the event's only until its handler returns: copy what is wanted.</value>
    public PenInput? Pen { get; init; }
}

/// <summary>Specifies where in a pan an event comes.</summary>
public enum PanPhase : byte
{
    /// <summary>Specifies the pointer having moved far enough to drag.</summary>
    Began,

    /// <summary>Specifies the pointer moving.</summary>
    Changed,

    /// <summary>Specifies the button coming up.</summary>
    Ended,

    /// <summary>Specifies the pan ending without the button coming up: the window lost focus, another button went down, two fingers pinched, the platform took the touch back, or the node was disabled.</summary>
    Canceled,
}

/// <summary>Represents the button held down on a node for half a second without moving.</summary>
/// <param name="Position">The pointer's position, in logical pixels.</param>
/// <param name="Pointer">What presses: the mouse, a finger or a pen.</param>
public readonly record struct LongPressEvent(Point Position, PointerKind Pointer = PointerKind.Mouse)
{
    /// <summary>Gets or initializes the pointer's position in the node whose handler hears the event.</summary>
    /// <value>The position, in logical pixels from the top-left corner of the node's border box, before any transform on it or around it: a quarter of the way along the node is a quarter of its laid-out width, however it is scaled or turned. The default is <see cref="Point.Zero"/>, outside a node's handler.</value>
    public Point LocalPosition { get; init; }

    /// <summary>Gets or initializes which pointer presses, so that several fingers can be told apart.</summary>
    /// <value>0 for the mouse, a pen, and the one touch a platform reports as a pointer. The fingers of a platform that tracks each touch count from 1, and a finger that lifts gives its number to the next to land. The default is 0.</value>
    public byte PointerId { get; init; }
}

/// <summary>Specifies which case an <see cref="InputEvent"/> holds.</summary>
public enum InputKind : byte
{
    /// <summary>Specifies no event: the default value.</summary>
    None,

    /// <summary>Specifies a <see cref="MouseMoveEvent"/>.</summary>
    MouseMove,

    /// <summary>Specifies a <see cref="MouseDownEvent"/>.</summary>
    MouseDown,

    /// <summary>Specifies a <see cref="MouseUpEvent"/>.</summary>
    MouseUp,

    /// <summary>Specifies a <see cref="ScrollWheelEvent"/>.</summary>
    ScrollWheel,

    /// <summary>Specifies a <see cref="KeyDownEvent"/>.</summary>
    KeyDown,

    /// <summary>Specifies a <see cref="KeyUpEvent"/>.</summary>
    KeyUp,

    /// <summary>Specifies a <see cref="TextInputEvent"/>.</summary>
    TextInput,

    /// <summary>Specifies a <see cref="CompositionEvent"/>.</summary>
    Composition,

    /// <summary>Specifies a <see cref="PointerLeaveEvent"/>.</summary>
    PointerLeave,

    /// <summary>Specifies a <see cref="WindowFocusEvent"/>.</summary>
    WindowFocus,

    /// <summary>Specifies a <see cref="FileDropEvent"/>.</summary>
    FileDrop,

    /// <summary>Specifies a <see cref="TextDropEvent"/>.</summary>
    TextDrop,

    /// <summary>Specifies a <see cref="DropHoverEvent"/>.</summary>
    DropHover,

    /// <summary>Specifies a <see cref="PinchEvent"/>.</summary>
    Pinch,

    /// <summary>Specifies a <see cref="PenGestureEvent"/>.</summary>
    PenGesture,
}

/// <summary>Represents any platform input event: a union of the event types, written out by hand.</summary>
/// <remarks>
/// <para>
/// A C# 15 <c>union</c> declaration would store its case in an <c>object</c>, boxing every event. This one keeps the
/// fields of every case side by side (40 bytes, passed by value) and gives C# the access pattern that doesn't box:
/// <see cref="HasValue"/> and one <c>TryGetValue</c> per case. A <c>switch</c> or <c>is</c> over it calls those and never
/// reads <see cref="Value"/>:
/// </para>
/// <code>
/// switch (e)
/// {
///     case KeyDownEvent k: ...
///     case MouseMoveEvent m: ...
/// }
/// </code>
/// <para>Each case converts to it implicitly. <see cref="Kind"/> gives the case as an enum, for a jump table.</para>
/// </remarks>
[Union]
public readonly struct InputEvent : IUnion, IEquatable<InputEvent>
{
    readonly object? _held;
    readonly Point _position;
    readonly Point _delta;
    readonly int _value;
    readonly Key _key;
    readonly InputKind _kind;
    readonly MouseButton _button;
    readonly Modifiers _modifiers;
    readonly bool _repeat;
    readonly PointerKind _pointer;
    readonly byte _pointerId;

    InputEvent(InputKind kind, Point position, Modifiers modifiers, Point delta = default, MouseButton button = default, Key key = default, int value = 0, bool repeat = false, object? held = null, PointerKind pointer = default, byte pointerId = 0)
    {
        _kind = kind; _position = position; _modifiers = modifiers; _delta = delta; _button = button; _key = key; _value = value; _repeat = repeat; _held = held; _pointer = pointer; _pointerId = pointerId;
    }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a mouse move.</param>
    public InputEvent(MouseMoveEvent e) : this(InputKind.MouseMove, e.Position, e.Modifiers, pointer: e.Pointer, pointerId: e.PointerId, held: e.Pen) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a press.</param>
    public InputEvent(MouseDownEvent e) : this(InputKind.MouseDown, e.Position, e.Modifiers, button: e.Button, value: e.ClickCount, pointer: e.Pointer, pointerId: e.PointerId, held: e.Pen) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a release.</param>
    public InputEvent(MouseUpEvent e) : this(InputKind.MouseUp, e.Position, e.Modifiers, button: e.Button, repeat: e.IsCanceled, pointer: e.Pointer, pointerId: e.PointerId, held: e.Pen) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a scroll.</param>
    public InputEvent(ScrollWheelEvent e) : this(InputKind.ScrollWheel, e.Position, e.Modifiers, delta: e.Phase == ScrollPhase.Ended ? e.Velocity : e.Delta, repeat: e.Precise, value: (int)e.Phase) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a key press.</param>
    public InputEvent(KeyDownEvent e) : this(InputKind.KeyDown, default, e.Modifiers, key: e.Key, repeat: e.IsRepeat) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a key release.</param>
    public InputEvent(KeyUpEvent e) : this(InputKind.KeyUp, default, e.Modifiers, key: e.Key) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: typed text.</param>
    public InputEvent(TextInputEvent e) : this(InputKind.TextInput, default, Modifiers.None, value: e.Text.Value) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: an input method's composition.</param>
    public InputEvent(CompositionEvent e) : this(InputKind.Composition, default, Modifiers.None, delta: new Point(e.SelectionLength, 0), value: e.SelectionStart, held: e.Text ?? "") { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: the pointer leaving the window.</param>
    public InputEvent(PointerLeaveEvent e) : this(InputKind.PointerLeave, default, Modifiers.None) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a change of the active window.</param>
    public InputEvent(WindowFocusEvent e) : this(InputKind.WindowFocus, default, Modifiers.None, value: e.Focused ? 1 : 0) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a dropped file.</param>
    public InputEvent(FileDropEvent e) : this(InputKind.FileDrop, e.Position, Modifiers.None, held: e.Path ?? "") { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: dropped text.</param>
    public InputEvent(TextDropEvent e) : this(InputKind.TextDrop, e.Position, Modifiers.None, held: e.Text ?? "") { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a drag held over the window.</param>
    public InputEvent(DropHoverEvent e) : this(InputKind.DropHover, e.Position, Modifiers.None, value: e.Ended ? 1 : 0) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a pinch.</param>
    public InputEvent(PinchEvent e) : this(InputKind.Pinch, e.Position, e.Modifiers, delta: new Point(e.Scale, 0), value: (int)e.Phase) { }

    /// <summary>Initializes a new instance of the <see cref="InputEvent"/> structure.</summary>
    /// <param name="e">The event it holds: a gesture on a pen.</param>
    public InputEvent(PenGestureEvent e) : this(InputKind.PenGesture, e.Pen?.Latest.Position ?? default, Modifiers.None, value: (int)e.Gesture | (int)e.Action << 8 | (int)e.Phase << 16, held: e.Pen) { }

    /// <summary>Converts a mouse move to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(MouseMoveEvent e) => new(e);

    /// <summary>Converts a press to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(MouseDownEvent e) => new(e);

    /// <summary>Converts a release to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(MouseUpEvent e) => new(e);

    /// <summary>Converts a scroll to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(ScrollWheelEvent e) => new(e);

    /// <summary>Converts a pinch to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(PinchEvent e) => new(e);

    /// <summary>Converts a key press to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(KeyDownEvent e) => new(e);

    /// <summary>Converts a key release to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(KeyUpEvent e) => new(e);

    /// <summary>Converts typed text to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(TextInputEvent e) => new(e);

    /// <summary>Converts an input method's composition to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(CompositionEvent e) => new(e);

    /// <summary>Converts the pointer leaving the window to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(PointerLeaveEvent e) => new(e);

    /// <summary>Converts a change of the active window to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(WindowFocusEvent e) => new(e);

    /// <summary>Converts a dropped file to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(FileDropEvent e) => new(e);

    /// <summary>Converts dropped text to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(TextDropEvent e) => new(e);

    /// <summary>Converts a drag held over the window to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(DropHoverEvent e) => new(e);

    /// <summary>Converts a gesture on a pen to an input event.</summary>
    /// <remarks>C# 15 converts each case to the union through its constructor; this operator does the same for older compilers.</remarks>
    /// <param name="e">The event.</param>
    /// <returns>The input event holding <paramref name="e"/>.</returns>
    public static implicit operator InputEvent(PenGestureEvent e) => new(e);

    /// <summary>Gets which case the event holds.</summary>
    /// <value>The case, or <see cref="InputKind.None"/> for <c>default</c>.</value>
    public InputKind Kind => _kind;

    /// <summary>Gets a value indicating whether the event holds a case.</summary>
    /// <value><see langword="true"/> if it holds one; <see langword="false"/> for <c>default</c>.</value>
    public bool HasValue => _kind != InputKind.None;

    /// <summary>Gets the modifier keys held.</summary>
    /// <value>The modifiers, or <see cref="Iodine.CSUI.Modifiers.None"/> for text, composition, focus and drop events.</value>
    public Modifiers Modifiers => _modifiers;

    /// <summary>Gets a value indicating whether the event comes from the pointer.</summary>
    /// <value><see langword="true"/> for a move, a press, a release, a scroll or a pinch; otherwise, <see langword="false"/>.</value>
    public bool IsPointer => _kind is InputKind.MouseMove or InputKind.MouseDown or InputKind.MouseUp or InputKind.ScrollWheel or InputKind.Pinch;

    /// <summary>Gets the pointer's position, in logical pixels.</summary>
    /// <value>The position, or zero for key, text and focus events.</value>
    public Point Position => _position;

    /// <summary>Gets what moved or pressed.</summary>
    /// <value>What moved or pressed, for a mouse move, press or release; <see cref="PointerKind.Mouse"/> otherwise.</value>
    public PointerKind Pointer => _pointer;

    /// <summary>Gets which pointer moved or pressed.</summary>
    /// <value>The pointer's number, for a mouse move, press or release: 0 for the mouse, 1 and up for fingers the platform tracks; 0 otherwise.</value>
    public byte PointerId => _pointerId;

    /// <summary>Gets the event as a mouse move, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a mouse move, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a mouse move; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out MouseMoveEvent e) { e = new(_position, _modifiers, _pointer) { PointerId = _pointerId, Pen = _held as PenInput }; return _kind == InputKind.MouseMove; }

    /// <summary>Gets the event as a press, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a press, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a press; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out MouseDownEvent e) { e = new(_position, _button, _modifiers, _value, _pointer) { PointerId = _pointerId, Pen = _held as PenInput }; return _kind == InputKind.MouseDown; }

    /// <summary>Gets the event as a release, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a release, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a release; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out MouseUpEvent e) { e = new(_position, _button, _modifiers, _pointer) { PointerId = _pointerId, IsCanceled = _repeat, Pen = _held as PenInput }; return _kind == InputKind.MouseUp; }

    /// <summary>Gets the event as a scroll, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a scroll, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a scroll; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out ScrollWheelEvent e)
    {
        bool ended = (ScrollPhase)_value == ScrollPhase.Ended;
        e = new(_position, ended ? default : _delta, _modifiers, _repeat) { Phase = (ScrollPhase)_value, Velocity = ended ? _delta : default };
        return _kind == InputKind.ScrollWheel;
    }

    /// <summary>Gets the event as a pinch, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a pinch, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a pinch; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out PinchEvent e) { e = new(_position, _delta.X, (PinchPhase)_value, _modifiers); return _kind == InputKind.Pinch; }

    /// <summary>Gets the event as a key press, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a key press, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a key press; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out KeyDownEvent e) { e = new(_key, _modifiers, _repeat); return _kind == InputKind.KeyDown; }

    /// <summary>Gets the event as a key release, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a key release, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a key release; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out KeyUpEvent e) { e = new(_key, _modifiers); return _kind == InputKind.KeyUp; }

    /// <summary>Gets the event as typed text, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as typed text, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds typed text; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out TextInputEvent e)
    {
        bool ok = _kind == InputKind.TextInput;
        e = new(ok ? new Rune(_value) : default);
        return ok;
    }

    /// <summary>Gets the event as an input method's composition, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as an input method's composition, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds an input method's composition; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out CompositionEvent e)
    {
        bool ok = _kind == InputKind.Composition;
        e = ok ? new((string)_held!, _value, (int)_delta.X) : default;
        return ok;
    }

    /// <summary>Gets the event as the pointer leaving the window, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as the pointer leaving the window, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds the pointer leaving the window; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out PointerLeaveEvent e) { e = default; return _kind == InputKind.PointerLeave; }

    /// <summary>Gets the event as a change of the active window, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a change of the active window, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a change of the active window; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out WindowFocusEvent e) { e = new(_value != 0); return _kind == InputKind.WindowFocus; }

    /// <summary>Gets the event as a dropped file, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a dropped file, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a dropped file; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out FileDropEvent e)
    {
        bool ok = _kind == InputKind.FileDrop;
        e = ok ? new(_position, (string)_held!) : default;
        return ok;
    }

    /// <summary>Gets the event as dropped text, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as dropped text, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds dropped text; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out TextDropEvent e)
    {
        bool ok = _kind == InputKind.TextDrop;
        e = ok ? new(_position, (string)_held!) : default;
        return ok;
    }

    /// <summary>Gets the event as a drag held over the window, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a drag held over the window, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a drag held over the window; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out DropHoverEvent e) { e = new(_position, _value != 0); return _kind == InputKind.DropHover; }

    /// <summary>Gets the event as a gesture on a pen, if that is the case it holds.</summary>
    /// <param name="e">When this method returns, the event as a gesture on a pen, if it is one.</param>
    /// <returns><see langword="true"/> if the event holds a gesture on a pen; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(out PenGestureEvent e)
    {
        e = new((PenGesture)(byte)_value, (PenAction)(byte)(_value >> 8), (PenGesturePhase)(byte)(_value >> 16)) { Pen = _held as PenInput };
        return _kind == InputKind.PenGesture;
    }

    /// <inheritdoc />
    /// <remarks>
    /// It gives the case as an object, for code that only knows <c>IUnion</c>. It boxes: <c>switch</c>, <c>is</c> and
    /// <c>TryGetValue</c> don't use it.
    /// </remarks>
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
        InputKind.Pinch => TryGetValue(out PinchEvent p) ? p : null,
        InputKind.PenGesture => TryGetValue(out PenGestureEvent g) ? g : null,
        _ => null,
    };

    /// <inheritdoc />
    public bool Equals(InputEvent o) =>
        _kind == o._kind && _position == o._position && _delta == o._delta && _value == o._value
        && _key == o._key && _button == o._button && _modifiers == o._modifiers && _repeat == o._repeat && _pointer == o._pointer && _pointerId == o._pointerId
        && Equals(_held, o._held);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is InputEvent o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(HashCode.Combine(_kind, _position, _delta, _value, _key, _button, _modifiers, _repeat), _pointer, _pointerId, _held);

    /// <summary>Determines whether two input events are equal.</summary>
    /// <param name="a">The first event.</param>
    /// <param name="b">The second event.</param>
    /// <returns><see langword="true"/> if the events hold the same case with the same values; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(InputEvent a, InputEvent b) => a.Equals(b);

    /// <summary>Determines whether two input events differ.</summary>
    /// <param name="a">The first event.</param>
    /// <param name="b">The second event.</param>
    /// <returns><see langword="true"/> if the events hold different cases or values; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(InputEvent a, InputEvent b) => !a.Equals(b);

    /// <inheritdoc />
    public override string ToString() => Value?.ToString() ?? "(no event)";
}

/// <summary>Specifies the pointer's shape over a node.</summary>
/// <remarks><see cref="Auto"/> leaves it to the framework: an I-beam over text fields, the arrow elsewhere.</remarks>
public enum CursorStyle : byte
{
    /// <summary>Specifies the framework's choice: an I-beam over text fields, the arrow elsewhere.</summary>
    Auto,

    /// <summary>Specifies the arrow.</summary>
    Arrow,

    /// <summary>Specifies the I-beam, over text.</summary>
    Text,

    /// <summary>Specifies the pointing hand, over links and buttons.</summary>
    Pointer,

    /// <summary>Specifies a crosshair.</summary>
    Crosshair,

    /// <summary>Specifies the four-way arrow, over something that moves.</summary>
    Move,

    /// <summary>Specifies the sign that what is under the pointer can't be done.</summary>
    NotAllowed,

    /// <summary>Specifies the busy cursor, while the app can't take input.</summary>
    Wait,

    /// <summary>Specifies the arrow with a busy sign, while work goes on and the app still takes input.</summary>
    Progress,

    /// <summary>Specifies the arrow for resizing left and right.</summary>
    ResizeEW,

    /// <summary>Specifies the arrow for resizing up and down.</summary>
    ResizeNS,

    /// <summary>Specifies the diagonal arrow for resizing from the top-left or bottom-right corner.</summary>
    ResizeNWSE,

    /// <summary>Specifies the diagonal arrow for resizing from the top-right or bottom-left corner.</summary>
    ResizeNESW,

    /// <summary>Specifies the open hand, over something that can be dragged.</summary>
    Grab,

    /// <summary>Specifies the closed hand, while something is dragged.</summary>
    Grabbing,
}

/// <summary>Specifies what an iPad's pointer does with a node it comes onto.</summary>
/// <remarks>The other platforms' pointers stay as they are, so show what a press would do with a hover style as well.</remarks>
public enum PointerEffect : byte
{
    /// <summary>Specifies that the pointer stays over the node as it is, with the shape its <see cref="CursorStyle"/> asks for.</summary>
    None,

    /// <summary>Specifies the system's choice by the node's size: a highlight for a small one, a lift or a hover for larger ones.</summary>
    Automatic,

    /// <summary>Specifies that the pointer becomes a highlight behind the node, with its shape: for buttons with no background of their own.</summary>
    Highlight,

    /// <summary>Specifies that the pointer goes under the node, which rises with a shadow: for small nodes that are filled.</summary>
    Lift,

    /// <summary>Specifies that the pointer stays and the node grows a little: for large nodes, such as cards.</summary>
    Hover,
}

/// <summary>Specifies whether the OS is in light or dark mode.</summary>
public enum SystemTheme : byte
{
    /// <summary>Specifies that the mode isn't known.</summary>
    Unknown,

    /// <summary>Specifies light mode.</summary>
    Light,

    /// <summary>Specifies dark mode.</summary>
    Dark,
}

/// <summary>Specifies what text a window takes, which decides how the OS helps with typing it.</summary>
public enum TextInputKind : byte
{
    /// <summary>Specifies plain text: input methods, suggestions and corrections as the OS offers them.</summary>
    Text,

    /// <summary>Specifies a password: no input method, suggestion or correction, and on macOS secure keyboard entry.</summary>
    Password,
}

/// <summary>Represents where text is being typed, which places an input method's candidate window or an on-screen keyboard.</summary>
/// <param name="Line">The line being edited, in the window's logical pixels.</param>
/// <param name="CaretX">The caret's x, from the left edge of <paramref name="Line"/>.</param>
/// <param name="Kind">What the text is.</param>
public readonly record struct TextInputArea(Bounds Line, float CaretX, TextInputKind Kind)
{
    /// <summary>Gets or initializes what the field said of its text, with what follows from that filled in.</summary>
    /// <value>The traits, which choose an on-screen keyboard and what the system offers beside it.</value>
    public TextTraits Traits { get; init; }
}

/// <summary>Defines what a window's host does for it beyond drawing.</summary>
internal interface IWindowHost
{
    /// <summary>Sets the pointer's shape while it is over the window.</summary>
    /// <param name="cursor">The shape.</param>
    void SetCursor(CursorStyle cursor);

    /// <summary>Gets a value indicating whether the system's pointer takes the shape of nodes, and asks which as it moves.</summary>
    /// <value><see langword="true"/> on an iPad; other hosts keep the default, <see langword="false"/>.</value>
    bool AsksPointer => false;

    /// <summary>Has the system ask again how its pointer looks: a frame changed what is under it without the pointer having moved.</summary>
    void PointerStale() { }

    /// <summary>Says whether something the window shows needs the screen to stay on.</summary>
    /// <remarks>The host keeps it on only while the person can see the window. One with no say in it keeps the default, which does nothing.</remarks>
    /// <param name="on"><see langword="true"/> if something does; otherwise, <see langword="false"/>, as until the window says so.</param>
    void KeepScreenOn(bool on) { }

    /// <summary>Starts delivering typed text and input method composition, or moves the input method's candidate window.</summary>
    /// <param name="area">The line being edited, in logical pixels, which places the candidate window.</param>
    /// <param name="cursor">The caret's x, from the left edge of <paramref name="area"/>.</param>
    void StartTextInput(Bounds area, float cursor = 0);

    /// <summary>
    /// Starts delivering typed text of a kind, or moves the input method's candidate window: a password's text comes
    /// with input methods and the OS's text suggestions off.
    /// </summary>
    /// <remarks>A host that tells kinds of text apart implements it; the default starts plain text input.</remarks>
    /// <param name="area">The line being edited, in logical pixels, which places the candidate window.</param>
    /// <param name="cursor">The caret's x, from the left edge of <paramref name="area"/>.</param>
    /// <param name="kind">What the text is.</param>
    void StartTextInput(Bounds area, float cursor, TextInputKind kind) => StartTextInput(area, cursor);

    /// <summary>
    /// Starts delivering typed text of a kind, or moves the input method's candidate window, and says what the field said of
    /// its text, for an on-screen keyboard.
    /// </summary>
    /// <remarks>A host with an on-screen keyboard implements it; the default leaves the traits out.</remarks>
    /// <param name="area">The line, the caret, the kind and the traits.</param>
    void StartTextInput(in TextInputArea area) => StartTextInput(area.Line, area.CaretX, area.Kind);

    /// <summary>
    /// Gets a value indicating whether the host edits text itself, as the keyboards of phones do: it reads the text that has the
    /// focus and says what to replace, instead of being sent where the caret is and sending what was typed.
    /// </summary>
    /// <value><see langword="true"/> if it does; the default is <see langword="false"/>.</value>
    bool EditsText => false;

    /// <summary>
    /// Gets a value indicating whether a host that edits text itself also lies over it, as UIKit does: it draws the caret and the
    /// selection, and has the touches there.
    /// </summary>
    /// <value>The default is <see cref="EditsText"/>.</value>
    bool CoversText => EditsText;

    /// <summary>Follows the text that has the focus, on a host that edits text itself. The window calls it after each frame while there is one.</summary>
    /// <param name="client">The text, or <see langword="null"/> once nothing that takes any has the focus.</param>
    void EditText(ITextInputClient? client) { }

    /// <summary>The person tapped what has the focus, on a host that edits text itself and doesn't lie over it.</summary>
    /// <remarks>The keyboard comes back then if they put it away. It is of no use to every such node, which the host knows.</remarks>
    void TextTapped() { }

    /// <summary>Shows the system's menu for the selection, with Copy and what else applies, on a host that edits text itself.</summary>
    void ShowEditMenu() { }

    /// <summary>Makes a paste button of the system's own, for a node to have over it.</summary>
    /// <param name="mimeTypes">What it takes, the best first.</param>
    /// <param name="label">What it shows.</param>
    /// <param name="pasted">Gets what was pasted.</param>
    /// <returns>The button, or <see langword="null"/> on a system that has none, which is the default.</returns>
    IPasteControl? NewPasteControl(IReadOnlyList<string> mimeTypes, PasteButtonLabel label, Action<ClipboardItem> pasted) => null;

    /// <summary>Stops text input.</summary>
    /// <remarks>Keys still arrive, but no text, and no input method pops up.</remarks>
    void StopTextInput();

    /// <summary>Asks for another frame soon, even if no input arrives, for animation.</summary>
    void RequestFrame();

    /// <summary>Hands the drag under way, its button still held, to the OS.</summary>
    /// <remarks>A host that can't hand a drag over keeps the default, which says no.</remarks>
    /// <param name="data">What the drag carries to the app it is dropped on.</param>
    /// <returns>
    /// <see langword="true"/> if the OS took the drag; <see langword="false"/> if it didn't, or gave it back as the pointer
    /// returned to the window, and the drag goes on in the app.
    /// </returns>
    bool StartSystemDrag(DragData data) => false;

    /// <summary>
    /// Gets a value indicating whether the system itself picks up what can leave the app, and shows nodes' native menus, once a
    /// finger holds still: the window then leaves such a hold alone, and the system asks what is there.
    /// </summary>
    /// <value><see langword="true"/> on iOS; other hosts keep the default, <see langword="false"/>.</value>
    bool TakesHolds => false;

    /// <summary>Gets a value indicating whether <see cref="ShowMenu"/> shows menus here.</summary>
    /// <value><see langword="true"/> on macOS and Windows; other hosts keep the default, <see langword="false"/>.</value>
    bool ShowsMenus => false;

    /// <summary>Shows a node's native menu for a right click, on hosts whose system doesn't ask for it.</summary>
    /// <param name="menu">The menu.</param>
    /// <param name="at">Where it opens, in logical pixels.</param>
    /// <returns><see langword="true"/> if it is shown, now or once the events waiting are handled; <see langword="false"/> where the host has no such menus, and the app may draw it.</returns>
    bool ShowMenu(SystemMenu menu, Point at) => false;

    /// <summary>
    /// Sets what the window asks about a point the pointer presses or moves over in the window: whether a press there
    /// drags the window, as on a title bar, or goes to the content.
    /// </summary>
    /// <remarks>
    /// The OS asks, through the host, before the press reaches the content: a press on a region that drags moves the
    /// window and never reaches it. A host that can't move its window keeps the default, which does nothing.
    /// </remarks>
    /// <param name="test">What to ask, or <see langword="null"/> to stop asking, every press going to the content.</param>
    void SetHitTest(Func<Point, WindowRegion>? test) { }

    /// <summary>Gets the window's title, which a screen reader reads as the window's name.</summary>
    /// <remarks>A host with no title keeps the default, an empty one.</remarks>
    /// <value>The title as it is now.</value>
    string Title => "";

    /// <summary>Has what the system draws of the window, such as its title bar, be light or dark.</summary>
    /// <remarks>A host with nothing of the system's keeps the default, which does nothing.</remarks>
    /// <param name="appearance">Which, or <see cref="SystemTheme.Unknown"/> to go by the system's mode, as until the window says so.</param>
    void SetAppearance(SystemTheme appearance) { }

    /// <summary>Gets what the system covers of the window.</summary>
    /// <remarks>
    /// The window looks at it at each frame, so a host that changes it asks for one, as at each step of a keyboard sliding
    /// in. A host nothing covers keeps the default, no insets.
    /// </remarks>
    /// <value>The insets as they are now, in logical pixels.</value>
    WindowInsets Insets => default;

    /// <summary>Gets what of the window's colors its screen can show.</summary>
    /// <remarks>The window looks at it at each frame. A host that shows sRGB's colors keeps the default.</remarks>
    /// <value>The colors as they are now.</value>
    ScreenColors ScreenColors => ScreenColors.Standard;

    /// <summary>Gets a value indicating whether the window can show the system's own glass.</summary>
    /// <remarks>A host that draws everything itself keeps the default.</remarks>
    /// <value><see langword="true"/> if it can; otherwise, <see langword="false"/>.</value>
    bool HasNativeGlass => false;

    /// <summary>Takes the keyboard back from one of the system's own views the window shows, because the focus moves to something of the window's.</summary>
    /// <param name="toEdit">
    /// <see langword="true"/> if <see cref="EditText"/> follows with the text that gets the focus. The view may keep the keyboard
    /// until then, so that one on the screen doesn't go down and come up again.
    /// </param>
    /// <returns><see langword="true"/> if such a view had it; otherwise, <see langword="false"/>.</returns>
    bool TakeKeyboard(bool toEdit) => false;

    /// <summary>
    /// Says whether assistive technology may find one of the system's own views the window shows, which answers for itself then
    /// in place of the node that shows it.
    /// </summary>
    /// <param name="item">The view's item.</param>
    /// <param name="heard"><see langword="false"/> if the app hides the node, or something modal lies over it.</param>
    /// <param name="label">What the app calls the node, for a view that has no name, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if it finds the view; <see langword="false"/> if not, or while the window doesn't show it.</returns>
    bool HearNative(NativeItem item, bool heard, string? label) => false;
}

/// <summary>Specifies what a press at a point of a window does.</summary>
public enum WindowRegion : byte
{
    /// <summary>Specifies a press that goes to the window's content.</summary>
    Client,

    /// <summary>Specifies a press that drags the window, as a title bar does, and a double click that zooms or minimizes it as the platform's title bars do.</summary>
    Drag,
}

/// <summary>Defines the system clipboard: text, and data of other kinds by MIME type.</summary>
/// <remarks>
/// A host that has a clipboard implements it. One that keeps only text implements <see cref="GetText"/> and
/// <see cref="SetText"/>, and the other members keep a text item and give it back.
/// </remarks>
public interface IClipboard
{
    /// <summary>Gets the text on the clipboard.</summary>
    /// <returns>The text, or <see langword="null"/> if the clipboard holds none.</returns>
    string? GetText();

    /// <summary>Gets a value indicating whether the clipboard holds text.</summary>
    /// <remarks>
    /// Reading the text to find out would have iOS ask the person whether the app may paste. A clipboard that can tell without
    /// reading implements it; the default reads.
    /// </remarks>
    /// <value><see langword="true"/> if there is text to paste; otherwise, <see langword="false"/>.</value>
    bool HasText => GetText() is { Length: > 0 };

    /// <summary>Puts text on the clipboard.</summary>
    /// <param name="text">The text.</param>
    void SetText(string text);

    /// <summary>Puts several kinds of one thing on the clipboard at once, replacing what it held: an app pasting takes the kind it reads best.</summary>
    /// <param name="items">The kinds, by MIME type; text, then richer kinds, is the usual order.</param>
    void Set(params ReadOnlySpan<ClipboardItem> items)
    {
        foreach (var item in items)
        {
            if (ClipboardItem.IsText(item.MimeType))
            {
                SetText(item.GetString());
                return;
            }
        }
    }

    /// <summary>Gets what the clipboard holds of one kind.</summary>
    /// <param name="mimeType">The MIME type, such as <c>text/html</c> or <c>image/png</c>.</param>
    /// <returns>The data, or <see langword="null"/> if the clipboard holds nothing of that kind.</returns>
    byte[]? Get(string mimeType) => ClipboardItem.IsText(mimeType) && GetText() is { } text ? System.Text.Encoding.UTF8.GetBytes(text) : null;

    /// <summary>Gets the kinds the clipboard holds.</summary>
    /// <value>Their MIME types, as the platform gives them.</value>
    IReadOnlyList<string> Formats => GetText() is null ? [] : ClipboardItem.TextOnly;
}

/// <summary>Represents one kind of what is on the clipboard: data and its MIME type.</summary>
/// <param name="MimeType">The MIME type, such as <c>text/html</c>, <c>image/png</c> or one of the app's own.</param>
/// <param name="Data">The data.</param>
public readonly record struct ClipboardItem(string MimeType, ReadOnlyMemory<byte> Data)
{
    /// <summary>Gets the MIME type of plain text, as the platform's clipboard names it.</summary>
    /// <value><c>text/plain;charset=utf-8</c>.</value>
    public static string TextType => "text/plain;charset=utf-8";

    internal static readonly System.Collections.ObjectModel.ReadOnlyCollection<string> TextOnly = new([TextType]);

    /// <summary>Makes plain text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, in UTF-8.</returns>
    public static ClipboardItem Text(string text) => new(TextType, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>Makes HTML, which word processors, mail and browsers paste with its formatting.</summary>
    /// <param name="html">The HTML: a fragment, or a whole document.</param>
    /// <returns>The HTML, in UTF-8.</returns>
    public static ClipboardItem Html(string html) => new("text/html", System.Text.Encoding.UTF8.GetBytes(html));

    /// <summary>Makes an image from a PNG file's bytes.</summary>
    /// <param name="png">The PNG.</param>
    /// <returns>The image.</returns>
    public static ClipboardItem Png(ReadOnlyMemory<byte> png) => new("image/png", png);

    /// <summary>Makes a list of files, as a <c>text/uri-list</c> of <c>file://</c> URLs.</summary>
    /// <param name="paths">The files' full paths.</param>
    /// <returns>The list.</returns>
    public static ClipboardItem Files(params ReadOnlySpan<string> paths)
    {
        var list = new System.Text.StringBuilder();
        foreach (var path in paths)
        {
            list.Append(new Uri(Path.GetFullPath(path)).AbsoluteUri).Append("\r\n");
        }

        return new("text/uri-list", System.Text.Encoding.UTF8.GetBytes(list.ToString()));
    }

    /// <summary>Reads the data as UTF-8 text.</summary>
    /// <returns>The text.</returns>
    public string GetString() => System.Text.Encoding.UTF8.GetString(Data.Span);

    /// <summary>Determines whether a MIME type names plain text.</summary>
    /// <param name="mimeType">The MIME type.</param>
    /// <returns><see langword="true"/> for <c>text/plain</c>, with or without a charset; otherwise, <see langword="false"/>.</returns>
    public static bool IsText(string mimeType) =>
        mimeType.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Represents a clipboard private to the process, for hosts without a system one.</summary>
public sealed class LocalClipboard : IClipboard
{
    ClipboardItem[] _items = [];

    /// <summary>Initializes a new instance of the <see cref="LocalClipboard"/> class.</summary>
    /// <remarks>The new clipboard is empty.</remarks>
    public LocalClipboard() { }

    /// <inheritdoc />
    public string? GetText()
    {
        foreach (var item in _items)
        {
            if (ClipboardItem.IsText(item.MimeType))
            {
                return item.GetString();
            }
        }

        return null;
    }

    /// <inheritdoc />
    public void SetText(string text) => _items = [ClipboardItem.Text(text)];

    /// <inheritdoc />
    public void Set(params ReadOnlySpan<ClipboardItem> items) => _items = items.ToArray();

    /// <inheritdoc />
    public byte[]? Get(string mimeType)
    {
        foreach (var item in _items)
        {
            if (string.Equals(item.MimeType, mimeType, StringComparison.OrdinalIgnoreCase) || (ClipboardItem.IsText(mimeType) && ClipboardItem.IsText(item.MimeType)))
            {
                return item.Data.ToArray();
            }
        }

        return null;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Formats => Array.ConvertAll(_items, static i => i.MimeType);
}
