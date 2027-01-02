using System.Numerics;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Provides what fields for a number share, whatever kind of number they hold: their parts, and how they step.</summary>
/// <remarks>
/// <see cref="NumberField"/> holds a <see cref="double"/> and <see cref="DecimalField"/> a <see cref="decimal"/>. Code that
/// builds a field's look takes this type, and serves both.
/// </remarks>
public abstract class NumberFieldBase
{
    private protected enum Outcome : byte { Unchanged, Applied, Canceled }

    static readonly TimeSpan HoldDelay = TimeSpan.FromMilliseconds(400), HoldPeriod = TimeSpan.FromMilliseconds(60),
        TouchSettle = TimeSpan.FromMilliseconds(50);

    readonly Signal<bool> _scrubbing = Signal(false);
    Signal<bool>? _unreadable;
    bool _reads = true;
    Node _input;
    readonly Signal<Node> _inputShown = Signal<Node>(default);
    string _symbols = "";

    Ticker? _hold;
    bool _holding, _holdTicked, _pressed;
    int _holdDirection;
    Modifiers _holdModifiers;
    PointerKind _holdPointer;
    byte _holdFinger, _scrubFinger;
    Node _holdButton;

    float _scrubbed;
    float _scrubAt, _scrubFelt;

    /// <summary>How far a finger scrubs between two steps it feels, in logical pixels: a step can be as small as a pixel.</summary>
    const float FeltTravel = 12;

    /// <summary>How little short of a pixel still counts as one: what is left of it after turning and scaling the pointer's way.</summary>
    const float ScrubSlack = 0.02f;

    double _wheeled;

    private protected NumberFieldBase() { }

    /// <summary>Gets a value indicating whether the scrub area is being dragged, read as a signal.</summary>
    /// <value><see langword="true"/> if the scrub area is being dragged; otherwise, <see langword="false"/>.</value>
    public bool Scrubbing => _scrubbing.Value;

    /// <summary>Gets a value indicating whether the field holds text that isn't a number, such as a lone minus, read as a signal.</summary>
    /// <value>
    /// <see langword="true"/> if there is text in the field and it can't be read as a number; otherwise,
    /// <see langword="false"/>, as for an empty field.
    /// </value>
    /// <remarks>
    /// The value stays the last one read meanwhile. A form that needs a number asks for this before it looks at the value,
    /// which is <see langword="null"/> in an empty field too:
    /// <code>
    /// new FormField("amount")
    /// {
    ///     Validate = () => amount.IsUnreadable ? "Enter a number, such as 42.50" : amount.Value is null ? "Enter an amount" : null,
    /// };
    /// </code>
    /// </remarks>
    public bool IsUnreadable => (_unreadable ??= Signal(!_reads)).Value;

    /// <summary>Gets or initializes a value indicating whether a step lands on a multiple of the step from the least value (or 0).</summary>
    /// <value>
    /// <see langword="true"/> if a step lands on a multiple of the step; otherwise, <see langword="false"/>, and a step
    /// adds the step to what is there. The default is <see langword="false"/>.
    /// </value>
    /// <remarks>
    /// A snapped step goes to the next multiple in its direction: from 5.5, up goes to 6 and down to 5.
    /// </remarks>
    public bool SnapOnStep { get; init; }

    /// <summary>Gets or initializes a value indicating whether a typed value may lie outside the least and the greatest value.</summary>
    /// <value><see langword="true"/> if a typed value may lie outside the range; otherwise, <see langword="false"/>.</value>
    /// <remarks>It stays as the field is left. Steps still stop at them.</remarks>
    public bool AllowOutOfRange { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the wheel steps the value while the field has focus and the pointer
    /// is over it.
    /// </summary>
    /// <value>
    /// <see langword="true"/> if the wheel steps the value; otherwise, <see langword="false"/>. The default is
    /// <see langword="false"/>.
    /// </value>
    /// <remarks>A trackpad steps once for each 16 px it moves.</remarks>
    public bool AllowWheelScrub { get; init; }

    /// <summary>Gets or initializes how the value is shown and typed.</summary>
    /// <value>The format. The default is <see cref="NumberFormat.Decimal"/>.</value>
    public NumberFormat Format { get; init; } = NumberFormat.Decimal;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the field is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the field is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled field takes no focus, typing, steps or scrubbing.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the field is read-only.</summary>
    /// <value>A function returning <see langword="true"/> while the field is read-only, or <see langword="null"/> if it never is.</value>
    /// <remarks>A read-only field's text can be focused and selected, but nothing changes it.</remarks>
    public Func<bool>? ReadOnly { get; init; }

    /// <summary>
    /// Gets or initializes a function, read as a signal, that says whether a value must be given before the field's form
    /// is sent.
    /// </summary>
    /// <value>A function returning <see langword="true"/> while a value is required, or <see langword="null"/> if it never is.</value>
    /// <remarks>It is said to assistive technology.</remarks>
    public Func<bool>? Required { get; init; }

    /// <summary>Makes a node the field's root: it has the field's states, for its styles.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node) => Mirror(node);

    /// <summary>Makes a node the group holding the field's input and buttons.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Group(Node node) => Mirror(node.Role(Role.Group));

    /// <summary>
    /// Makes a text field the input: it shows the value in the format, takes only what could be a number, and steps with
    /// the arrow keys.
    /// </summary>
    /// <param name="field">The text field, made without a value of its own (<c>TextField()</c>).</param>
    /// <returns>The field.</returns>
    /// <remarks>
    /// <para>The input is the field's only Tab stop. Up and Down step; Home and End go to the least and the
    /// greatest value when there are such.</para>
    /// <para>Typed characters must be digits or the format's symbols, and a sign, decimal point, percent or currency
    /// symbol can't be typed twice, unless the one there is typed over. Pasted text that isn't a number is refused.</para>
    /// <para>Leaving the field takes what was typed (rounded, if the format rounds), commits it, and shows the value
    /// formatted. Text left that isn't a number stays as it is, nothing is asked or committed, and
    /// <see cref="IsUnreadable"/> says so.</para>
    /// <para>On a phone it brings up a number pad, or, since a number pad has no minus, the keyboard's digits where the number
    /// can be negative: set the least value to 0 for one that can't. <c>Traits</c> on the returned field asks for another.</para>
    /// </remarks>
    public Node Input(Node field)
    {
        _input = field;
        _inputShown.Value = field;
        bool negatives = AllowsNegative || AllowOutOfRange;
        _symbols = Format.TypableSymbols(negatives);
        field.Traits(keyboard: negatives ? TextKeyboard.Punctuation : Format.MaximumFractionDigits == 0 ? TextKeyboard.Digits : TextKeyboard.Decimal);
        Show(field);
        field.FilterEdits(Accepts);
        field.OnTextChange(Typed);
        field.PassKeys((in KeyDownEvent k, int _, int _, int _) =>
            k.Key is Key.Up or Key.Down || (k.Key == Key.Home && HasMin) || (k.Key == Key.End && HasMax));
        field.OnKeyDown(KeyDown);
        field.OnFocus(focused => { if (!focused) { Left(); } });
        if (AllowWheelScrub)
        {
            field.OnWheel(Wheel);
        }

        if (Disabled is not null)
        {
            field.Disabled(Disabled);
        }

        return Mirror(field);
    }

    /// <summary>Makes a node the button that steps up: pressed, it steps once; held, it repeats.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>Held, the button steps at once, again after 400 ms and then every 60 ms; the pointer leaving it pauses the
    /// hold, and coming back resumes it. A hold that reaches an end, or whose step is refused, stops stepping, and still
    /// commits when let go. A touch settles for 50 ms first, so a tap is one step.</para>
    /// <para>The button takes no focus. Pressed with a mouse, it puts the caret at the end of the field. Before it steps,
    /// what was typed becomes the value (clamped, not snapped), so the step starts from it. The button is disabled at
    /// the greatest value.</para>
    /// </remarks>
    public Node Increment(Node node) => Stepper(node, 1);

    /// <summary>Makes a node the button that steps down: pressed, it steps once; held, it repeats.</summary>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The button behaves as <see cref="Increment"/>'s does, the other way, and is disabled at the least value.
    /// </remarks>
    public Node Decrement(Node node) => Stepper(node, -1);

    /// <summary>Makes a node an area that scrubs the value: dragging across it steps the value.</summary>
    /// <param name="node">The area.</param>
    /// <param name="direction">The axis the pointer moves along: right, or up on a vertical area, is more.</param>
    /// <param name="pixelSensitivity">How many pixels the pointer must move before the value steps.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Once the pointer has moved <paramref name="pixelSensitivity"/> pixels, the value moves a step for each whole pixel of
    /// it. The area carries <see cref="NodeStates.Dragging"/> while it scrubs, and a label inside it may make it the
    /// field's handle.
    /// </remarks>
    public Node ScrubArea(Node node, Orientation direction = Orientation.Horizontal, float pixelSensitivity = 2)
    {
        node.Role(Role.Generic);
        node.OnMouseDown(e => ScrubStart(e));
        node.OnPan(e => ScrubMove(e, direction == Orientation.Vertical, pixelSensitivity), direction);
        node.OnMouseUp(ScrubEnd);
        node.State(NodeStates.Dragging, () => _scrubbing.Value);
        return Mirror(node);
    }

    /// <summary>Steps up from code, as a press of the increment button would.</summary>
    /// <param name="modifiers">The modifier keys to step as if held: Shift for the large step, Alt for the small one.</param>
    /// <remarks>The field's change handler is asked, and can cancel.</remarks>
    public void Increase(Modifiers modifiers = Modifiers.None) => Click(1, modifiers, null);

    /// <summary>Steps down from code, as a press of the decrement button would.</summary>
    /// <param name="modifiers">The modifier keys to step as if held: Shift for the large step, Alt for the small one.</param>
    /// <remarks>The field's change handler is asked, and can cancel.</remarks>
    public void Decrease(Modifiers modifiers = Modifiers.None) => Click(-1, modifiers, null);

    Node Mirror(Node part)
    {
        if (ReadOnly is not null || Required is not null)
        {
            part.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        if (Disabled is not null && part != _input)
        {
            part.Disabled(Disabled);
        }

        return part;
    }

    bool IsDisabled() => Disabled is { } d && d();

    private protected bool Inert()
    {
        using (UntrackScope())
        {
            return IsDisabled() || (ReadOnly is { } r && r());
        }
    }

    private protected Node Field => _input;

    /// <summary>Says whether the field's text can be read: asked for after each edit, and once the field writes it again.</summary>
    private protected void Reads(bool reads)
    {
        _reads = reads;
        _unreadable?.Set(!reads);
    }

    private protected abstract bool HasMin { get; }
    private protected abstract bool HasMax { get; }
    private protected abstract bool AllowsNegative { get; }

    /// <summary>Keeps the field's text showing the value, but for text being typed.</summary>
    private protected abstract void Show(Node field);

    /// <summary>Whether the field takes the text an edit would leave, which also becomes the value when it reads as a number.</summary>
    private protected abstract bool TryTake(ReadOnlySpan<char> next, EditSource source);

    private protected abstract void Typed(ReadOnlySpan<char> text);

    /// <summary>Takes what was typed as the field is left, and shows it in the format.</summary>
    private protected abstract void Left();

    /// <summary>Takes what was typed before a stepper steps from it.</summary>
    private protected abstract void TakeTyped(ChangeReason reason, PointerKind? pointer);

    /// <summary>Steps by <paramref name="steps"/> steps (a scrub's may be several), from the typed value if there is one.</summary>
    private protected abstract Outcome StepBy(int steps, Modifiers modifiers, ChangeReason reason, PointerKind? pointer);

    private protected abstract void ToEnd(bool greatest, Modifiers modifiers);

    /// <summary>Whether the value, read as a signal, is at the end a step that way would pass.</summary>
    private protected abstract bool AtEnd(int direction);

    /// <summary>Tells the handler of the value there.</summary>
    private protected abstract void Commit(ChangeReason reason, PointerKind? pointer);

    /// <summary>A hold or a scrub begins: nothing has changed in it yet.</summary>
    private protected abstract void Begin();

    /// <summary>A hold or a scrub ends: tells the handler of the last value it came to, or of the one there when it changed nothing.</summary>
    private protected abstract void Finish(ChangeReason reason, PointerKind? pointer);

    /// <summary>Whether the value changed since <see cref="Begin"/>.</summary>
    private protected abstract bool HasChanged { get; }

    bool Accepts(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert, EditSource source)
    {
        if (Inert())
        {
            return false;
        }

        int length = text.Length - (end - start) + insert.Length;
        if (length > NumberFormat.MaxTyped)
        {
            return false;
        }

        if (source is EditSource.Typing or EditSource.Composition && !Typable(text, start, end, insert))
        {
            return false;
        }

        Span<char> next = stackalloc char[length];
        text[..start].CopyTo(next);
        insert.CopyTo(next[start..]);
        text[end..].CopyTo(next[(start + insert.Length)..]);
        return TryTake(next, source);
    }

    /// <summary>The <see cref="Kind"/> of the currency symbol's characters.</summary>
    const int Money = 4;

    bool Typable(ReadOnlySpan<char> text, int start, int end, ReadOnlySpan<char> insert)
    {
        foreach (char c in insert)
        {
            if (NumberFormat.DigitOf(c) >= 0)
            {
                continue;
            }

            if (!_symbols.Contains(c))
            {
                return false;
            }

            int kind = Kind(c);
            if (kind == 0)
            {
                continue;
            }

            if (Holds(text[..start], kind) || Holds(text[end..], kind))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether a text has a character of a kind already. A point or a sign in the currency's symbol, as in <c>Rs.</c>, is the symbol's.</summary>
    bool Holds(ReadOnlySpan<char> text, int kind)
    {
        var symbol = Format.Symbol;
        for (int i = 0; i < text.Length; i++)
        {
            if (!symbol.IsEmpty && text[i..].StartsWith(symbol, StringComparison.Ordinal))
            {
                if (kind == Money)
                {
                    return true;
                }

                i += symbol.Length - 1;
            }
            else if (Kind(text[i]) == kind)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Which characters a number has only one of, by what they are, or 0 for one it may have several of, such as a group separator.</summary>
    int Kind(char c)
    {
        if (c is '-' or '+' or '−' or '－' or '‒' or '–' or '—' or '﹣' or '＋' or '﹢')
        {
            return 1;
        }

        if (Format.Point is [var point] && c == point || c is '．' or '٫')
        {
            return 2;
        }

        if (c is '%' or '٪' or '％' or '﹪')
        {
            return 3;
        }

        if (Format.Symbol.Contains(c) && !Format.Groups(c))
        {
            return Money;
        }

        return c switch { '(' => 5, ')' => 6, _ => 0 };
    }

    bool KeyDown(KeyDownEvent k)
    {
        if (Inert())
        {
            return false;
        }

        switch (k.Key)
        {
            case Key.Up or Key.Down:
                if (StepBy(k.Key == Key.Up ? 1 : -1, k.Modifiers, ChangeReason.Keyboard, PointerKind.Keyboard) == Outcome.Applied)
                {
                    Commit(ChangeReason.Keyboard, PointerKind.Keyboard);
                }

                return true;
            case Key.Home when HasMin:
                ToEnd(greatest: false, k.Modifiers);
                return true;
            case Key.End when HasMax:
                ToEnd(greatest: true, k.Modifiers);
                return true;
        }
        return false;
    }

    bool Wheel(ScrollWheelEvent e)
    {
        if (!_input.IsAlive || !_input.IsFocused || Inert() || (e.Modifiers & Modifiers.Control) != 0)
        {
            return false;
        }

        bool sideways = (e.Modifiers & Modifiers.Shift) != 0 && Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y);
        double delta = sideways ? e.Delta.X : e.Delta.Y;
        if (delta == 0 || (!sideways && Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)))
        {
            return false;
        }

        if (e.Precise)
        {
            _wheeled += delta;
            if (Math.Abs(_wheeled) < 16)
            {
                return true;
            }

            delta = _wheeled;
            _wheeled = 0;
        }
        if (StepBy(Math.Sign(delta), e.Modifiers, ChangeReason.Wheel, PointerKind.Mouse) == Outcome.Applied)
        {
            Commit(ChangeReason.Wheel, PointerKind.Mouse);
        }

        return true;
    }

    Node Stepper(Node node, int direction)
    {
        node.Role(Role.Button).DefaultLabel(direction > 0 ? "Increase" : "Decrease").Controls(() => _inputShown.Value);
        node.OnClick(e => Clicked(direction, e));
        node.Focusable(false).KeepsFocus();
        node.Disabled(() => StepperDisabled(direction));
        node.OnMouseDown(e => HoldStart(node, direction, e));
        node.OnMouseUp(e => HoldEnd(e.PointerId));
        node.OnHover(over => HoldOver(node, over));
        node.OnPan(e => HoldMoved(node, e));
        if (ReadOnly is not null || Required is not null)
        {
            node.State(NodeStates.ReadOnly | NodeStates.Required, () => Parts.Flags(ReadOnly, Required));
        }

        return node;
    }

    bool StepperDisabled(int direction) =>
        IsDisabled() || AtEnd(direction);

    static ChangeReason PressReason(int direction) => direction > 0 ? ChangeReason.IncrementPress : ChangeReason.DecrementPress;

    void Clicked(int direction, in ClickEvent e)
    {
        bool pressed = _pressed;
        _pressed = false;
        if (pressed && _holdTicked)
        {
            return;
        }

        Click(direction, e.Modifiers, e.Pointer);
    }

    void Click(int direction, Modifiers modifiers, PointerKind? pointer)
    {
        if (Inert())
        {
            return;
        }

        var reason = PressReason(direction);
        TakeTyped(reason, pointer);
        if (StepBy(direction, modifiers, reason, pointer) == Outcome.Applied)
        {
            Commit(reason, pointer);
        }
    }

    void HoldStart(Node button, int direction, in MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left || _holding && e.PointerId != _holdFinger || Inert())
        {
            return;
        }

        _pressed = true;
        _holdTicked = false;
        var reason = PressReason(direction);
        TakeTyped(reason, e.Pointer);
        Begin();
        _holding = true;
        _holdDirection = direction;
        _holdModifiers = e.Modifiers;
        _holdPointer = e.Pointer;
        _holdFinger = e.PointerId;
        _holdButton = button;
        _hold ??= Ticker(HoldTick);
        if (e.Pointer == PointerKind.Mouse)
        {
            if (_input.IsAlive && _input.CanFocus)
            {
                if (!_input.IsFocused)
                {
                    _input.Focus();
                }

                _input.Select(int.MaxValue, int.MaxValue);
            }
            HoldTick();
        }
        else
        {
            _hold.Start(TouchSettle);
        }
    }

    void HoldTick()
    {
        if (!_holding)
        {
            return;
        }

        bool first = !_holdTicked;
        _holdTicked = true;
        if (StepBy(_holdDirection, _holdModifiers, PressReason(_holdDirection), _holdPointer) != Outcome.Applied)
        {
            _hold?.Stop();
            return;
        }
        if (first)
        {
            _hold!.Start(HoldDelay, HoldPeriod);
        }
    }

    void HoldEnd(byte pointer)
    {
        if (!_holding || pointer != _holdFinger)
        {
            return;
        }

        _holding = false;
        _hold?.Stop();
        if (_holdTicked)
        {
            Finish(PressReason(_holdDirection), _holdPointer);
        }
    }

    /// <summary>A finger hovers nothing, so its moves say whether it is still on the button. It drags nothing here.</summary>
    bool HoldMoved(Node button, in PanEvent e)
    {
        if (!Pointers.Taps(e.Pointer) || !_holding || e.PointerId != _holdFinger || e.Phase != PanPhase.Began)
        {
            return false;
        }

        if (!button.WindowBounds().Box.Contains(e.Position))
        {
            _hold!.Stop();
        }
        else if (!_hold!.IsRunning)
        {
            _hold.Start(_holdTicked ? HoldDelay : TouchSettle, _holdTicked ? HoldPeriod : default);
        }

        return false;
    }

    void HoldOver(Node button, bool over)
    {
        if (!_holding || !_holdTicked || button != _holdButton)
        {
            return;
        }

        if (!over)
        {
            _hold?.Stop();
        }
        else
        {
            _hold?.Start(HoldDelay, HoldPeriod);
        }
    }

    void ScrubStart(in MouseDownEvent e)
    {
        if (e.Button != MouseButton.Left || _scrubbing.Peek() && e.PointerId != _scrubFinger || Inert())
        {
            return;
        }

        _scrubFinger = e.PointerId;
        if (e.Pointer == PointerKind.Mouse && _input.IsAlive && _input.CanFocus)
        {
            if (!_input.IsFocused)
            {
                _input.Focus();
            }

            _input.Select(int.MaxValue, int.MaxValue);
        }
        _scrubAt = 0;
        _scrubbed = 0;
        _scrubFelt = 0;
        Begin();
        _scrubbing.Set(true);
        Haptics.Expect(e.Pointer, Haptic.Selection);
    }

    bool ScrubMove(in PanEvent m, bool vertical, float sensitivity)
    {
        if (!_scrubbing.Peek() || m.PointerId != _scrubFinger)
        {
            return false;
        }

        float at = vertical ? -m.Moved.Y : m.Moved.X;
        _scrubbed += at - _scrubAt;
        _scrubAt = at;
        if (Math.Abs(_scrubbed) < Math.Max(sensitivity, 0.001f) || Inert())
        {
            return true;
        }

        int steps = (int)(_scrubbed + MathF.CopySign(ScrubSlack, _scrubbed));
        if (steps == 0)
        {
            return true;
        }

        _scrubbed -= steps;
        if (StepBy(steps, m.Modifiers, ChangeReason.Scrub, m.Pointer) == Outcome.Applied && MathF.Abs(at - _scrubFelt) >= FeltTravel)
        {
            _scrubFelt = at;
            Haptics.Answer(m.Pointer, Haptic.Selection);
        }

        return true;
    }

    void ScrubEnd(MouseUpEvent e)
    {
        if (!_scrubbing.Peek() || e.PointerId != _scrubFinger)
        {
            return;
        }

        _scrubbing.Set(false);
        if (e.IsCanceled && !HasChanged)
        {
            return;
        }

        Finish(ChangeReason.Scrub, PointerKind.Mouse);
    }
}

/// <summary>Provides what fields for a number share: a value of one kind, its range and steps, and who is asked before it changes.</summary>
/// <typeparam name="T">The type of the numbers.</typeparam>
/// <remarks>See <see cref="NumberField"/> and <see cref="DecimalField"/>.</remarks>
public abstract class NumberFieldBase<T> : NumberFieldBase where T : struct, INumber<T>
{
    readonly Signal<T?> _value;
    bool _textDirty;
    bool _pending;
    T? _typed;
    bool _typedEmpty;
    T? _lastChanged;

    private protected NumberFieldBase(Signal<T?> value) => _value = value;

    /// <summary>Gets the value, read as a signal.</summary>
    /// <value>The value, or <see langword="null"/> when the field is empty.</value>
    public T? Value => _value.Value;

    /// <summary>Gets or initializes the least value; steps and typing stop there.</summary>
    /// <value>The least value, or <see langword="null"/> for none.</value>
    public T? Min { get; init; }

    /// <summary>Gets or initializes the greatest value; steps and typing stop there.</summary>
    /// <value>The greatest value, or <see langword="null"/> for none.</value>
    public T? Max { get; init; }

    /// <summary>Gets or initializes what a step adds or takes away.</summary>
    /// <value>The step. The default is 1.</value>
    public T Step { get; init; } = T.One;

    /// <summary>Gets or initializes the step taken with Alt (Option) held.</summary>
    /// <value>The step. The default is 0.1.</value>
    public T SmallStep { get; init; } = T.One / T.CreateChecked(10);

    /// <summary>Gets or initializes the step taken with Shift held.</summary>
    /// <value>The step. The default is 10.</value>
    public T LargeStep { get; init; } = T.CreateChecked(10);

    /// <summary>
    /// Gets or initializes the handler asked before the value changes, with the value it would take (already clamped and
    /// rounded) and why.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The details say whether the value was typed (<see cref="ChangeReason.InputChange"/>,
    /// <see cref="ChangeReason.InputPaste"/>, <see cref="ChangeReason.InputClear"/>), taken as the field was left
    /// (<see cref="ChangeReason.InputBlur"/>), or stepped by a key, a stepper, the wheel or a scrub. A step's
    /// <see cref="ChangeDetails.Direction"/> says which way. Canceling the details keeps the value; refusing a typed
    /// change refuses the edit. A typed value is asked about even when it comes to the value there, as 1000 typed into a
    /// field held at its maximum.
    /// </remarks>
    public ChangeHandler<T?>? OnChange { get; init; }

    /// <summary>Gets or initializes the handler told of the value an interaction settled on.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// It is told when the field is left, after a key's or a click's step, and when a hold or a scrub is let go; never
    /// while typing.
    /// </remarks>
    public CommitHandler<T?>? OnCommit { get; init; }

    /// <summary>The value the field takes for one it is given: in the range if it must be, and as the format rounds it.</summary>
    private protected abstract T Validate(T value, bool clamp);

    /// <summary>The value <paramref name="steps"/> steps of <paramref name="amount"/> away, on a multiple of it if steps snap.</summary>
    private protected abstract T Next(T value, int steps, T amount);

    private protected abstract bool TryFormat(T value, Span<char> text, out int written);

    private protected abstract bool TryParse(ReadOnlySpan<char> text, out T value);

    private protected sealed override bool HasMin => Min is not null;

    private protected sealed override bool HasMax => Max is not null;

    private protected sealed override bool AllowsNegative => Min is not { } min || min < T.Zero;

    private protected sealed override bool HasChanged => _lastChanged is not null;

    private protected sealed override void Begin() => _lastChanged = null;

    private protected sealed override bool AtEnd(int direction) =>
        _value.Value is { } v && (direction > 0 ? Max is { } max && v >= max : Min is { } min && v <= min);

    private protected sealed override void Show(Node field) => field.Bind(() => _value.Value, (f, v) =>
    {
        bool left = _textDirty && _typed is null && !_typedEmpty && !f.IsFocused;
        if (!_textDirty || left)
        {
            _textDirty = false;
            WriteText(v);
        }
    });

    /// <summary>Sets the value, in the range and rounded, unless the handler refuses it.</summary>
    /// <remarks>
    /// <paramref name="typed"/> is for an edit, and <paramref name="taken"/> for what was typed before, as the field is left or stepped
    /// from: both may lie outside the range where the field allows that.
    /// </remarks>
    Outcome Request(T? requested, ChangeReason reason, PointerKind? pointer, Modifiers modifiers = Modifiers.None,
        int direction = 0, bool typed = false, bool wasDirty = false, bool taken = false)
    {
        T? current = _value.Peek();
        T? next = requested is { } r ? Validate(r, clamp: !((typed || taken) && AllowOutOfRange)) : null;
        if (Nullable.Equals(next, current) && !(typed && (!Nullable.Equals(requested, current) || wasDirty)))
        {
            return Outcome.Unchanged;
        }

        if (OnChange is { } handler)
        {
            var details = new ChangeDetails(reason, pointer, modifiers, direction: direction);
            handler(next, ref details);
            if (details.IsCanceled)
            {
                return Outcome.Canceled;
            }
        }
        _pending = true;
        _lastChanged = next;
        _value.Set(next);
        return Outcome.Applied;
    }

    private protected sealed override void Commit(ChangeReason reason, PointerKind? pointer) => Commit(reason, _value.Peek(), pointer);

    private protected sealed override void Finish(ChangeReason reason, PointerKind? pointer) => Commit(reason, _lastChanged ?? _value.Peek(), pointer);

    void Commit(ChangeReason reason, T? value, PointerKind? pointer)
    {
        _pending = false;
        if (OnCommit is not { } handler)
        {
            return;
        }

        var details = new ChangeDetails(reason, pointer);
        handler(value, in details);
    }

    private protected sealed override Outcome StepBy(int steps, Modifiers modifiers, ChangeReason reason, PointerKind? pointer)
    {
        T amount = (modifiers & Modifiers.Alt) != 0 ? SmallStep : (modifiers & Modifiers.Shift) != 0 ? LargeStep : Step;
        var from = _textDirty && _typed is not null ? _typed : _value.Peek();
        bool wasDirty = _textDirty;
        _textDirty = false;
        var outcome = from is { } start
            ? Request(Next(start, steps, amount), reason, pointer, modifiers, Math.Sign(steps))
            : Request(Validate(T.Zero, clamp: true), reason, pointer, modifiers);
        if (outcome == Outcome.Canceled)
        {
            _textDirty = wasDirty;
        }
        else if (outcome == Outcome.Unchanged && wasDirty)
        {
            WriteText(_value.Peek());
        }

        return outcome;
    }

    void WriteText(T? value)
    {
        Reads(true);
        if (!Field.IsAlive)
        {
            return;
        }

        if (value is not { } v) { Field.SetText(default); return; }
        Span<char> text = stackalloc char[NumberFormat.MaxTyped];
        if (TryFormat(v, text, out int n))
        {
            Field.SetText(text[..n]);
        }
    }

    private protected sealed override bool TryTake(ReadOnlySpan<char> next, EditSource source)
    {
        bool wasDirty = _textDirty;
        _textDirty = true;
        Outcome outcome;
        if (next.Trim().IsEmpty)
        {
            outcome = Request(null, ChangeReason.InputClear, PointerKind.Keyboard, typed: true, wasDirty: wasDirty);
        }
        else if (TryParse(next, out var number))
        {
            outcome = Request(number, source == EditSource.Paste ? ChangeReason.InputPaste : ChangeReason.InputChange,
                source == EditSource.Assistive ? null : PointerKind.Keyboard, typed: true, wasDirty: wasDirty);
        }
        else if (source is EditSource.Paste or EditSource.Assistive)
        {
            outcome = Outcome.Canceled;
        }
        else
        {
            return true;
        }

        if (outcome != Outcome.Canceled)
        {
            return true;
        }

        _textDirty = wasDirty;
        return false;
    }

    private protected sealed override void Typed(ReadOnlySpan<char> text)
    {
        _typedEmpty = text.Trim().IsEmpty;
        _typed = TryParse(text, out var number) ? number : null;
        Reads(_typedEmpty || _typed is not null);
    }

    private protected sealed override void ToEnd(bool greatest, Modifiers modifiers)
    {
        bool wasDirty = _textDirty;
        _textDirty = false;
        var outcome = Request(greatest ? Max : Min, ChangeReason.Keyboard, PointerKind.Keyboard, modifiers);
        if (outcome == Outcome.Applied)
        {
            Commit(ChangeReason.Keyboard, PointerKind.Keyboard);
        }
        else if (outcome == Outcome.Canceled)
        {
            _textDirty = wasDirty;
        }
        else if (wasDirty)
        {
            WriteText(_value.Peek());
        }
    }

    private protected sealed override void Left()
    {
        if (Inert())
        {
            return;
        }

        bool edited = _textDirty;
        if (!edited && !_pending)
        {
            return;
        }

        T? current = _value.Peek();
        Outcome outcome;
        if (edited && _typedEmpty)
        {
            outcome = Request(null, ChangeReason.InputClear, null);
        }
        else if (edited && _typed is null)
        {
            return;
        }
        else if (edited || Format.Rounds)
        {
            outcome = Request(edited ? _typed : current, ChangeReason.InputBlur, null, taken: true);
        }
        else
        {
            outcome = Outcome.Unchanged;
        }

        if (outcome == Outcome.Canceled)
        {
            return;
        }

        _textDirty = false;
        if (edited || outcome == Outcome.Applied || _pending)
        {
            Commit(edited && _typedEmpty ? ChangeReason.InputClear : ChangeReason.InputBlur, _value.Peek(), null);
        }

        WriteText(_value.Peek());
    }

    private protected sealed override void TakeTyped(ChangeReason reason, PointerKind? pointer)
    {
        if (!_textDirty)
        {
            return;
        }

        _textDirty = false;
        if ((_typed is not null ? Request(_typed, reason, pointer, taken: true) : Outcome.Unchanged) != Outcome.Applied)
        {
            WriteText(_value.Peek());
        }
    }
}
