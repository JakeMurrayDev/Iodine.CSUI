using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>What caused a change a primitive asks to make.</summary>
public enum ChangeReason : byte
{
    /// <summary>No interaction of its own: a control's value changed by its press (check box, switch, toggle, radio, tab), or the app or the platform changed it.</summary>
    None,
    /// <summary>The app asked through the primitive's methods (open, close).</summary>
    ImperativeAction,
    /// <summary>A trigger was pressed: a popup's trigger, a disclosure's, a context menu's press.</summary>
    TriggerPress,
    /// <summary>The pointer came onto or left a trigger or popup that opens on hover.</summary>
    TriggerHover,
    /// <summary>A trigger gained or lost focus from the keyboard.</summary>
    TriggerFocus,
    /// <summary>A text input that opens a list was pressed.</summary>
    InputPress,
    /// <summary>A press that opened a popup was let go outside the trigger and popup.</summary>
    CancelOpen,
    /// <summary>A press landed outside the popup and its triggers.</summary>
    OutsidePress,
    /// <summary>Escape was pressed.</summary>
    EscapeKey,
    /// <summary>Focus left the popup.</summary>
    FocusOut,
    /// <summary>The platform asked to close: a back gesture or button.</summary>
    CloseWatcher,
    /// <summary>A close part was pressed.</summary>
    ClosePress,
    /// <summary>The window was resized while a popup was placed against its trigger.</summary>
    WindowResize,
    /// <summary>A swipe opened, closed or moved a drawer.</summary>
    Swipe,
    /// <summary>The control became disabled.</summary>
    Disabled,
    /// <summary>A sibling submenu opened, so this one closes.</summary>
    SiblingOpen,
    /// <summary>The popup closed, which reset its filter.</summary>
    PopupClose,
    /// <summary>An item of a list or menu was pressed.</summary>
    ItemPress,
    /// <summary>A link of a navigation menu was pressed.</summary>
    LinkPress,
    /// <summary>A clear part was pressed.</summary>
    ClearPress,
    /// <summary>A chip's remove part was pressed.</summary>
    ChipRemovePress,
    /// <summary>A slider's track was pressed.</summary>
    TrackPress,
    /// <summary>A slider's thumb was dragged.</summary>
    Drag,
    /// <summary>A number field's increment part was pressed or held.</summary>
    IncrementPress,
    /// <summary>A number field's decrement part was pressed or held.</summary>
    DecrementPress,
    /// <summary>The wheel changed a number field's value.</summary>
    Wheel,
    /// <summary>A number field's scrub area was dragged.</summary>
    Scrub,
    /// <summary>A key changed a value or what is highlighted, other than moving through a list.</summary>
    Keyboard,
    /// <summary>An arrow key opened a list from its trigger, or closed a submenu.</summary>
    ListNavigation,
    /// <summary>The pointer moved what is highlighted.</summary>
    Pointer,
    /// <summary>Text was typed into the control's input.</summary>
    InputChange,
    /// <summary>The control's input became empty.</summary>
    InputClear,
    /// <summary>The control's input lost focus and its text was taken.</summary>
    InputBlur,
    /// <summary>Text was pasted into the control's input.</summary>
    InputPaste,
    /// <summary>A first choice made for the app, as nothing was chosen (tabs).</summary>
    Initial,
    /// <summary>What was chosen is gone, so another was (tabs).</summary>
    Missing,
}

/// <summary>
/// Asked before a primitive changes a value: what caused the change, and the chance to refuse it. Passed by
/// reference, so <see cref="Cancel"/> reaches the primitive and nothing is allocated:
/// <c>OnChange = (open, ref d) => { if (d.Reason == ChangeReason.OutsidePress) d.Cancel(); }</c>.
/// <para>A grouped control passes the same details to its own handler and then to its group's: either can cancel,
/// and a cancel stops the group's handler being asked.</para>
/// </summary>
public struct ChangeDetails : IEquatable<ChangeDetails>
{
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

    /// <summary>Details for a change a click caused: its pointer (or the keyboard) and modifier keys.</summary>
    public static ChangeDetails From(in ClickEvent click, ChangeReason reason = ChangeReason.None, Node trigger = default) =>
        new(reason, click.Pointer, click.Modifiers, trigger);

    /// <summary>Details for a change a key caused.</summary>
    public static ChangeDetails From(in KeyDownEvent key, ChangeReason reason, Node trigger = default) =>
        new(reason, PointerKind.Keyboard, key.Modifiers, trigger);

    /// <summary>What caused it.</summary>
    public readonly ChangeReason Reason { get; }

    /// <summary>What pressed or moved, when input caused it: a mouse, finger or pen, or the keyboard. Null when the app or a timer did.</summary>
    public readonly PointerKind? Pointer { get; }

    /// <summary>The modifier keys held as it happened.</summary>
    public readonly Modifiers Modifiers { get; }

    /// <summary>The part that started it, such as the trigger of a popup that opened; <c>default</c> when none.</summary>
    public readonly Node Trigger { get; }

    /// <summary>
    /// For a change by a step (an arrow key, a stepper button, the wheel, a scrub): 1 for up, -1 for down. 0 for any other
    /// change, a value typed or set to an end.
    /// </summary>
    public readonly int Direction => _direction;

    /// <summary>Whether a handler refused the change.</summary>
    public bool IsCanceled { readonly get; private set; }

    /// <summary>Whether a handler let the key or press go on to the nodes around the control.</summary>
    public bool IsPropagationAllowed { readonly get; private set; }

    /// <summary>Refuse the change: the primitive leaves its value as it is, and a group's handler is not asked.</summary>
    public void Cancel() => IsCanceled = true;

    /// <summary>
    /// Let the key or press that caused the change go on to the nodes around the control, which it otherwise stops:
    /// Escape closing a popup inside another closes only the inner one, unless its handler allows this.
    /// </summary>
    public void AllowPropagation() => IsPropagationAllowed = true;

    public readonly bool Equals(ChangeDetails o) =>
        Reason == o.Reason && Pointer == o.Pointer && Modifiers == o.Modifiers && Trigger == o.Trigger && _direction == o._direction
        && IsCanceled == o.IsCanceled && IsPropagationAllowed == o.IsPropagationAllowed;
    public override readonly bool Equals(object? obj) => obj is ChangeDetails o && Equals(o);
    public override readonly int GetHashCode() => HashCode.Combine(Reason, Pointer, Modifiers, Trigger, _direction, IsCanceled, IsPropagationAllowed);
    public static bool operator ==(ChangeDetails a, ChangeDetails b) => a.Equals(b);
    public static bool operator !=(ChangeDetails a, ChangeDetails b) => !a.Equals(b);
}

/// <summary>
/// Told of a change a primitive is about to make, before it makes it: <paramref name="value"/> is the value it would
/// take. Call <see cref="ChangeDetails.Cancel"/> on <paramref name="details"/> to refuse it.
/// </summary>
public delegate void ChangeHandler<T>(T value, ref ChangeDetails details) where T : allows ref struct;

/// <summary>
/// Told of a value a primitive settled on, once an interaction ends (a drag released, a field left, a key's step taken):
/// the moment to save or send it, where <see cref="ChangeHandler{T}"/> hears every value on the way. It cannot be refused.
/// </summary>
public delegate void CommitHandler<T>(T value, in ChangeDetails details) where T : allows ref struct;
