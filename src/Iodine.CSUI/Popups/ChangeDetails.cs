
namespace Iodine.CSUI;

/// <summary>Specifies what caused a change a primitive asks to make.</summary>
public enum ChangeReason : byte
{
    /// <summary>
    /// Specifies that the control made the change and has nothing closer to say of why: a check box, switch, toggle, radio or
    /// tab was pressed, by a person, by assistive technology, or by its method that presses it from code; or a popup gave way to
    /// another of its group.
    /// </summary>
    /// <remarks>It never stands for the app's own change, which is <see cref="ImperativeAction"/>.</remarks>
    None,
    /// <summary>Specifies that the app made the change: it opened or closed a popup or a menu, or set, replaced or cleared a selection.</summary>
    /// <remarks>A handler that is to hear a person's changes alone leaves this one out.</remarks>
    ImperativeAction,
    /// <summary>Specifies that a trigger was pressed: a popup's trigger, a disclosure's, a context menu's press.</summary>
    TriggerPress,
    /// <summary>Specifies that the pointer came onto or left a trigger or popup that opens on hover.</summary>
    TriggerHover,
    /// <summary>Specifies that a trigger gained or lost focus from the keyboard.</summary>
    TriggerFocus,
    /// <summary>Specifies that a text input that opens a list was pressed.</summary>
    InputPress,
    /// <summary>Specifies that a press that opened a popup was let go outside the trigger and popup.</summary>
    CancelOpen,
    /// <summary>Specifies that a press landed outside the popup and its triggers.</summary>
    OutsidePress,
    /// <summary>Specifies that Escape was pressed.</summary>
    EscapeKey,
    /// <summary>Specifies that focus left the popup.</summary>
    FocusOut,
    /// <summary>Specifies that the platform asked to close: a back gesture or button.</summary>
    CloseWatcher,
    /// <summary>Specifies that a close part was pressed.</summary>
    ClosePress,
    /// <summary>Specifies that the window was resized while a popup was placed against its trigger.</summary>
    WindowResize,
    /// <summary>Specifies that a swipe opened, closed or moved a drawer.</summary>
    Swipe,
    /// <summary>Specifies that the control became disabled.</summary>
    Disabled,
    /// <summary>Specifies that a sibling submenu opened, so this one closes.</summary>
    SiblingOpen,
    /// <summary>Specifies that the popup closed, which reset its filter.</summary>
    PopupClose,
    /// <summary>Specifies that an item of a list or menu was pressed.</summary>
    ItemPress,
    /// <summary>Specifies that a link of a navigation menu was pressed.</summary>
    LinkPress,
    /// <summary>Specifies that a clear part was pressed.</summary>
    ClearPress,
    /// <summary>Specifies that a chip's remove part was pressed.</summary>
    ChipRemovePress,
    /// <summary>Specifies that a slider's track was pressed.</summary>
    TrackPress,
    /// <summary>Specifies that a slider's thumb was dragged.</summary>
    Drag,
    /// <summary>Specifies that a number field's increment part was pressed or held.</summary>
    IncrementPress,
    /// <summary>Specifies that a number field's decrement part was pressed or held.</summary>
    DecrementPress,
    /// <summary>Specifies that the wheel changed a number field's value.</summary>
    Wheel,
    /// <summary>Specifies that a number field's scrub area was dragged.</summary>
    Scrub,
    /// <summary>Specifies that a key changed a value or what is highlighted, other than moving through a list.</summary>
    Keyboard,
    /// <summary>Specifies that an arrow key opened a list from its trigger, or closed a submenu.</summary>
    ListNavigation,
    /// <summary>Specifies that the pointer moved what is highlighted.</summary>
    Pointer,
    /// <summary>Specifies that text was typed into the control's input.</summary>
    InputChange,
    /// <summary>Specifies that the control's input became empty.</summary>
    InputClear,
    /// <summary>Specifies that the control's input lost focus and its text was taken.</summary>
    InputBlur,
    /// <summary>Specifies that text was pasted into the control's input.</summary>
    InputPaste,
    /// <summary>Specifies a first choice made for the app, as nothing was chosen (tabs).</summary>
    Initial,
    /// <summary>
    /// Specifies that what was chosen is gone, so another was (tabs, and a list with
    /// <see cref="SelectableList{TKey}.SelectOnRemoval"/>), or that the node a popup was shown on by code is gone, so it closed.
    /// </summary>
    Missing,
    /// <summary>Specifies that what the popup is placed against went out of sight, scrolled away, hidden or removed.</summary>
    AnchorHidden,
}

/// <summary>
/// Describes a change a primitive is about to make: what caused it, and the chance to refuse it.
/// </summary>
/// <remarks>
/// <para>It is passed by reference, so <see cref="Cancel"/> reaches the primitive and nothing is allocated:
/// <c>OnChange = (open, ref d) => { if (d.Reason == ChangeReason.OutsidePress) d.Cancel(); }</c>.</para>
/// <para>A grouped control passes the same details to its own handler and then to its group's: either can cancel,
/// and a cancel stops the group's handler being asked.</para>
/// </remarks>
public struct ChangeDetails : IEquatable<ChangeDetails>
{
    /// <summary>Initializes a new instance of the <see cref="ChangeDetails"/> structure.</summary>
    /// <param name="reason">What caused the change.</param>
    /// <param name="pointer">What pressed or moved, or <see langword="null"/> when the app or a timer caused it.</param>
    /// <param name="modifiers">The modifier keys held as it happened.</param>
    /// <param name="trigger">The part that started it, or <see langword="default"/> for none.</param>
    /// <param name="direction">For a change by a step, its direction: only its sign is kept (1 up, -1 down, 0 none).</param>
    public ChangeDetails(ChangeReason reason, PointerKind? pointer = null, Modifiers modifiers = Modifiers.None, Node trigger = default,
        int direction = 0)
    {
        Reason = reason;
        Pointer = pointer;
        Modifiers = modifiers;
        Trigger = trigger;
        _direction = (sbyte)Math.Sign(direction);
    }

    readonly sbyte _direction;

    /// <summary>Returns the details for a change a click caused, with its pointer (or the keyboard) and modifier keys.</summary>
    /// <param name="click">The click that caused the change.</param>
    /// <param name="reason">What caused the change.</param>
    /// <param name="trigger">The part that started it, or <see langword="default"/> for none.</param>
    /// <returns>The details.</returns>
    public static ChangeDetails From(in ClickEvent click, ChangeReason reason = ChangeReason.None, Node trigger = default) =>
        new(reason, click.Pointer, click.Modifiers, trigger);

    /// <summary>Returns the details for a change a key caused.</summary>
    /// <param name="key">The key press that caused the change.</param>
    /// <param name="reason">What caused the change.</param>
    /// <param name="trigger">The part that started it, or <see langword="default"/> for none.</param>
    /// <returns>The details, with <see cref="PointerKind.Keyboard"/> as the pointer.</returns>
    public static ChangeDetails From(in KeyDownEvent key, ChangeReason reason, Node trigger = default) =>
        new(reason, PointerKind.Keyboard, key.Modifiers, trigger);

    /// <summary>Gets what caused the change.</summary>
    /// <value>The reason for the change.</value>
    public readonly ChangeReason Reason { get; }

    /// <summary>Gets what pressed or moved, when input caused the change.</summary>
    /// <value>A mouse, finger or pen, or the keyboard; <see langword="null"/> when the app or a timer caused it.</value>
    public readonly PointerKind? Pointer { get; }

    /// <summary>Gets the modifier keys held as the change happened.</summary>
    /// <value>The modifier keys.</value>
    public readonly Modifiers Modifiers { get; }

    /// <summary>Gets the part that started the change, such as the trigger of a popup that opened.</summary>
    /// <value>The part, or <see langword="default"/> when none did.</value>
    public readonly Node Trigger { get; }

    /// <summary>Gets the direction of a change by a step: an arrow key, a stepper button, the wheel or a scrub.</summary>
    /// <value>1 for up, -1 for down, and 0 for any other change, such as a value typed or set to an end.</value>
    public readonly int Direction => _direction;

    /// <summary>Gets a value indicating whether a handler refused the change.</summary>
    /// <value><see langword="true"/> if a handler called <see cref="Cancel"/>; otherwise, <see langword="false"/>.</value>
    public bool IsCanceled { readonly get; private set; }

    /// <summary>Gets a value indicating whether a handler let the key or press go on to the nodes around the control.</summary>
    /// <value><see langword="true"/> if a handler called <see cref="AllowPropagation"/>; otherwise, <see langword="false"/>.</value>
    public bool IsPropagationAllowed { readonly get; private set; }

    /// <summary>Refuses the change: the primitive leaves its value as it is, and a group's handler is not asked.</summary>
    public void Cancel() => IsCanceled = true;

    /// <summary>Lets the key or press that caused the change go on to the nodes around the control, which it otherwise stops.</summary>
    /// <remarks>Escape closing a popup inside another closes only the inner one, unless its handler allows this.</remarks>
    public void AllowPropagation() => IsPropagationAllowed = true;

    /// <inheritdoc />
    public readonly bool Equals(ChangeDetails o) =>
        Reason == o.Reason && Pointer == o.Pointer && Modifiers == o.Modifiers && Trigger == o.Trigger && _direction == o._direction
        && IsCanceled == o.IsCanceled && IsPropagationAllowed == o.IsPropagationAllowed;

    /// <inheritdoc />
    public override readonly bool Equals(object? obj) => obj is ChangeDetails o && Equals(o);

    /// <inheritdoc />
    public override readonly int GetHashCode() => HashCode.Combine(Reason, Pointer, Modifiers, Trigger, _direction, IsCanceled, IsPropagationAllowed);

    /// <summary>Returns whether two sets of details are equal.</summary>
    /// <param name="a">The first details.</param>
    /// <param name="b">The second details.</param>
    /// <returns><see langword="true"/> if every field of <paramref name="a"/> equals that of <paramref name="b"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator ==(ChangeDetails a, ChangeDetails b) => a.Equals(b);

    /// <summary>Returns whether two sets of details differ.</summary>
    /// <param name="a">The first details.</param>
    /// <param name="b">The second details.</param>
    /// <returns><see langword="true"/> if any field of <paramref name="a"/> differs from that of <paramref name="b"/>; otherwise, <see langword="false"/>.</returns>
    public static bool operator !=(ChangeDetails a, ChangeDetails b) => !a.Equals(b);
}

/// <summary>
/// Represents a handler told of a change a primitive is about to make, before it makes it.
/// </summary>
/// <remarks>Call <see cref="ChangeDetails.Cancel"/> on the details to refuse the change.</remarks>
/// <typeparam name="T">The type of the value that changes.</typeparam>
/// <param name="value">The value the primitive would take.</param>
/// <param name="details">What caused the change; cancel through it to refuse the change.</param>
public delegate void ChangeHandler<T>(T value, ref ChangeDetails details) where T : allows ref struct;

/// <summary>
/// Represents a handler told of a value a primitive settled on, once an interaction ends (a drag released, a field
/// left, a key's step taken).
/// </summary>
/// <remarks>
/// It is the moment to save or send the value, where <see cref="ChangeHandler{T}"/> hears every value on the way. It
/// cannot be refused.
/// </remarks>
/// <typeparam name="T">The type of the value that changes.</typeparam>
/// <param name="value">The value the primitive settled on.</param>
/// <param name="details">What ended the interaction.</param>
public delegate void CommitHandler<T>(T value, in ChangeDetails details) where T : allows ref struct;
