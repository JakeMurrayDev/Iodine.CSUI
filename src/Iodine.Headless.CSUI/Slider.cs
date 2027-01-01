using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies what a dragged thumb of a range slider does when it meets another.</summary>
public enum ThumbCollision : byte
{
    /// <summary>Specifies that it pushes the other along, which goes back toward where it was as the drag returns.</summary>
    Push,

    /// <summary>
    /// Specifies that it passes the other, and the two trade places: the dragged one becomes the other thumb, with focus.
    /// </summary>
    Swap,

    /// <summary>Specifies that it stops at the other.</summary>
    None,
}

/// <summary>Specifies where a slider's thumbs sit at the ends of the track.</summary>
public enum ThumbAlignment : byte
{
    /// <summary>Specifies a thumb centered on its value: at the ends, half a thumb hangs past the track.</summary>
    Center,

    /// <summary>Specifies a thumb kept inside the track: at the ends, the thumb's edge meets the track's.</summary>
    Edge,
}

/// <summary>
/// A slider: one value, or several (a range), chosen by dragging thumbs along a track, pressing the track, or the keys
/// on a focused thumb.
/// <code>
/// var volume = new Slider(50);
/// volume.Root(Div().Children(
///     volume.Control(Div().H(20).Child(
///         volume.Track(Div().H(4).Children(
///             volume.Indicator(Div().H(4)),
///             volume.Thumb(Div().W(16).H(16))))))));
/// </code>
/// </summary>
/// <remarks>
/// <para>On a focused thumb the arrows step, Shift with an arrow and Page Up and Down step by <see cref="LargeStep"/>,
/// and Home and End go to the ends. Each thumb is a Tab stop and a slider to assistive technology.</para>
/// <para>Each value is a signal of its own, so dragging allocates nothing. Values are shown clamped to the range and in
/// order, whatever their signals hold. <see cref="OnChange"/> is asked of every change with all the values it would
/// leave, and can refuse it; <see cref="OnCommit"/> hears the values a drag ends on, and each key's.</para>
/// <para>Thumbs and the indicator are placed inside the track (or the control, without one): each thumb is moved along
/// it by a translation, which needs no layout; the indicator spans from the start, or between a range's thumbs.</para>
/// </remarks>
public sealed class Slider
{
    readonly Signal<double>[] _values;
    readonly double[] _shown, _candidate, _baseline;
    readonly Node[] _thumbs;
    readonly Func<bool>?[] _thumbDisabled;
    readonly Signal<Node> _frame = Signal<Node>(default);
    readonly Signal<bool> _dragging = Signal(false);
    readonly Signal<int> _active = Signal(-1);
    readonly TextDirection _direction;
    readonly double? _largeStep;
    Node _track, _control, _label;
    int _thumbCount;

    int _pressed = -1;
    int _pressedThumb = -1;

    /// <summary>The number of the pointer that has the slider, or -1. Another finger does nothing to it meanwhile.</summary>
    int _hand = -1;
    MouseDownEvent? _touched;
    float _grab;
    bool _changed;
    ChangeReason _lastReason;

    /// <summary>Initializes a new instance of the <see cref="Slider"/> class.</summary>
    /// <param name="value">The value the slider starts at.</param>
    /// <remarks>The slider has one value, which it keeps itself.</remarks>
    public Slider(double value = 0) : this(Signal(value)) { }

    /// <summary>Initializes a new instance of the <see cref="Slider"/> class.</summary>
    /// <param name="values">The signals holding the values, one thumb for each, in order; the slider reads and sets them.</param>
    /// <remarks>Give two signals for a range: <c>new Slider(low, high)</c>.</remarks>
    /// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
    public Slider(params Signal<double>[] values)
    {
        if (values.Length == 0)
        {
            throw new ArgumentException("Iodine: A slider needs at least one value.", nameof(values));
        }

        _values = values;
        _shown = new double[values.Length];
        _candidate = new double[values.Length];
        _baseline = new double[values.Length];
        _thumbs = new Node[values.Length];
        _thumbDisabled = new Func<bool>?[values.Length];
        _direction = ReadingDirection.Value;
    }

    /// <summary>Initializes a new instance of the <see cref="Slider"/> class.</summary>
    /// <param name="values">The values the slider starts at, one thumb for each.</param>
    /// <remarks>
    /// The slider keeps the values itself. Two make a range: <c>new Slider(20, 80) { MinStepsBetweenValues = 5 }</c>.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
    public Slider(params ReadOnlySpan<double> values) : this(Signals(values)) { }

    static Signal<double>[] Signals(ReadOnlySpan<double> values)
    {
        var signals = new Signal<double>[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            signals[i] = Signal(values[i]);
        }

        return signals;
    }

    /// <summary>Gets the first value, as shown, read as a signal.</summary>
    /// <value>The first value, clamped to the range.</value>
    public double Value => this[0];

    /// <summary>Gets the value of a thumb, as shown, read as a signal.</summary>
    /// <param name="thumb">The thumb's index.</param>
    /// <value>The thumb's value, clamped to the range and in order.</value>
    public double this[int thumb]
    {
        get
        {
            foreach (var v in _values)
            {
                _ = v.Value;
            }

            return Shown()[thumb];
        }
    }

    /// <summary>Gets how many values (and thumbs) the slider has.</summary>
    /// <value>The number of values.</value>
    public int Count => _values.Length;

    /// <summary>Gets a value indicating whether a thumb is being dragged, read as a signal.</summary>
    /// <value><see langword="true"/> if a thumb is being dragged; otherwise, <see langword="false"/>.</value>
    public bool Dragging => _dragging.Value;

    /// <summary>Gets which thumb has focus, read as a signal.</summary>
    /// <value>The index of the thumb with focus, or -1 if none has it.</value>
    public int ActiveThumb => _active.Value;

    /// <summary>Gets or initializes the least value.</summary>
    /// <value>The least value. The default is 0.</value>
    public double Min { get; init; }

    /// <summary>Gets or initializes the greatest value.</summary>
    /// <value>The greatest value. The default is 100.</value>
    public double Max { get; init; } = 100;

    /// <summary>Gets or initializes the step between the values the slider lands on, counted from <see cref="Min"/>.</summary>
    /// <value>The step. The default is 1.</value>
    public double Step { get; init; } = 1;

    /// <summary>Gets or initializes what Shift with an arrow, and Page Up and Down, move by.</summary>
    /// <value>The step. The default is a tenth of the range, rounded to steps of <see cref="Step"/>, and one of them at the least.</value>
    /// <remarks>
    /// A key steps from the value on the grid of <see cref="Step"/>, by an amount that need not be on it: Page Up from 20
    /// by 5, with a step of 2, goes to 25. A screen reader moves a thumb by it too, as a hundred swipes would be too many to
    /// cross a slider.
    /// </remarks>
    public double LargeStep { get => _largeStep ?? TenthOf(Min, Max, Step); init => _largeStep = value; }

    /// <summary>Gets or initializes the fewest steps a range's thumbs keep between them.</summary>
    /// <value>The number of steps. The default is 0.</value>
    public int MinStepsBetweenValues { get; init; }

    /// <summary>Gets or initializes which way the slider runs: across (from the start of the reading direction) or up.</summary>
    /// <value>The orientation. The default is <see cref="Orientation.Horizontal"/>.</value>
    public Orientation Orientation { get; init; } = Orientation.Horizontal;

    /// <summary>Gets or initializes what a dragged thumb does when it meets another.</summary>
    /// <value>The behavior. The default is <see cref="ThumbCollision.Push"/>.</value>
    public ThumbCollision Collision { get; init; }

    /// <summary>Gets or initializes where thumbs sit at the ends of the track.</summary>
    /// <value>The alignment. The default is <see cref="ThumbAlignment.Center"/>.</value>
    public ThumbAlignment Alignment { get; init; }

    /// <summary>Gets or initializes how <see cref="ValueText"/> shows the values, and screen readers say them.</summary>
    /// <value>The format. The default is <see cref="NumberFormat.Decimal"/>.</value>
    /// <remarks>
    /// Given another format, a thumb tells screen readers its value in it ("25%", "$1,000"), as they otherwise read the
    /// bare number. A range of two thumbs always does, saying which end each is ("20 start range", "80 end range").
    /// </remarks>
    public NumberFormat Format { get; init; } = NumberFormat.Decimal;

    /// <summary>Gets or initializes what screen readers hear as a thumb's value, written in place of the default text.</summary>
    /// <value>
    /// An action given a builder to write into, the thumb's value and its index, or <see langword="null"/> for the
    /// default: the value in <see cref="Format"/>, as <see cref="Format"/> says.
    /// </value>
    /// <remarks>It runs again as the value changes; a value written the same changes nothing, and none makes a string
    /// until a screen reader asks for it.</remarks>
    public Action<TextBuilder, double, int>? ThumbValueText { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the slider is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the slider is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>No thumb of a disabled slider takes focus, keys or drags.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>
    /// Gets or initializes the handler asked before the values change, with all of them as they would be, in order, and
    /// why.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// The details say whether a drag, a press on the track or a key made the change, and
    /// <see cref="ChangeDetails.Trigger"/> is the thumb that moved. Canceling them keeps the values.
    /// </remarks>
    public ChangeHandler<ReadOnlySpan<double>>? OnChange { get; init; }

    /// <summary>
    /// Gets or initializes the handler told of the values a drag ended on (with the reason of its last change), and of
    /// each key's change.
    /// </summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    public CommitHandler<ReadOnlySpan<double>>? OnCommit { get; init; }

    bool Vertical => Orientation == Orientation.Vertical;
    bool Rtl => !Vertical && _direction == TextDirection.RightToLeft;
    double MinGap => Step * MinStepsBetweenValues;

    /// <summary>Makes a node the slider's root: a group, with the slider's states.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        node.Role(Role.Group);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return Mirror(node);
    }

    /// <summary>Makes a node the slider's label: it names the slider, and pressing it focuses a lone thumb.</summary>
    /// <param name="node">The label.</param>
    /// <returns>The node.</returns>
    public Node Label(Node node)
    {
        _label = node;
        return Parts.Label(node, () => _values.Length == 1 ? _thumbs[0] : default, static _ => { });
    }

    /// <summary>Makes a text node showing the values in <see cref="Format"/>, with the slider's states.</summary>
    /// <returns>The text node.</returns>
    /// <remarks>
    /// A range's values are joined by " – ". The text is written in place, so a drag makes no strings. Screen readers
    /// skip it: the thumbs say their values.
    /// </remarks>
    public Node ValueText()
    {
        var text = Text("").AccessibilityHidden();
        text.Bind(() =>
        {
            foreach (var v in _values)
            {
                _ = v.Value;
            }

            return 0;
        }, (n, _) => WriteValues(n));
        return Mirror(text);
    }

    /// <summary>Makes a node the part that takes presses and drags.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Pressing a thumb drags it from where it was pressed, so it doesn't jump; of thumbs stacked at the maximum, the
    /// lowest is taken, so they can be pulled apart. Pressing elsewhere moves the nearest enabled thumb there (the later
    /// one, of two as near), gives it focus, and drags it. Without a control, the slider takes only keys.
    /// </remarks>
    public Node Control(Node node)
    {
        _control = node;
        if (!_track.IsAlive)
        {
            _frame.Set(node);
        }

        node.OnMouseDown(e =>
        {
            if (!InHand(e.PointerId))
            {
                return;
            }

            _hand = e.PointerId;
            if (Pointers.Taps(e.Pointer))
            {
                _touched = e;
            }
            else
            {
                Press(e);
            }
        });
        node.OnPan(Pan, Orientation);
        node.OnMouseUp(u =>
        {
            if (_hand != u.PointerId)
            {
                return;
            }

            _hand = -1;
            if (u.IsCanceled)
            {
                _touched = null;
                _pressedThumb = -1;
            }

            Touched();
            Release();
        });
        return Mirror(node);
    }

    /// <summary>Makes a node the track, inside the control: thumbs and the indicator are placed in it.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Track(Node node)
    {
        _track = node;
        _frame.Set(node);
        return Mirror(node);
    }

    /// <summary>
    /// Makes a node the indicator, inside the track: placed absolutely, from the start to the thumb, or between a range's
    /// first and last thumbs, along the slider's axis.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>Give it its size across the other axis yourself.</remarks>
    public Node Indicator(Node node)
    {
        ref var st = ref node.StyleRef;
        st.Position = Position.Absolute;
        if (Vertical)
        {
            st.Inset.Bottom = 0;
        }
        else if (Rtl)
        {
            st.Inset.Right = 0;
        }
        else
        {
            st.Inset.Left = 0;
        }

        node.Bind(() => IndicatorSpan(), (n, span) =>
        {
            ref var s = ref n.StyleRef;
            if (Vertical)
            {
                s.Height = Length.Px(span.Length);
            }
            else
            {
                s.Width = Length.Px(span.Length);
            }

            n.Transform(Vertical ? Transform.Translate(0, -span.Start) : Transform.Translate(Rtl ? -span.Start : span.Start, 0));
        });
        node.PartHidden(() => !float.IsFinite(IndicatorSpan().Length));
        return Mirror(node);
    }

    /// <summary>
    /// Makes a node a thumb, inside the track: placed absolutely and moved along the track to its value.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="index">The index of the value the thumb shows, or -1 for the next value.</param>
    /// <param name="disabled">
    /// A function, read as a signal, that disables this thumb alone, or <see langword="null"/>; a press on the track
    /// passes a disabled thumb by.
    /// </param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A thumb is a Tab stop, a slider to assistive technology, and moves with the keys, which never take it past its
    /// neighbors. A thumb past the last value is hidden.
    /// </remarks>
    public Node Thumb(Node node, int index = -1, Func<bool>? disabled = null)
    {
        int i = index >= 0 ? index : _thumbCount;
        _thumbCount = Math.Max(_thumbCount, i + 1);
        if (i >= _values.Length)
        {
            return node.PartHidden(static () => true);
        }

        _thumbs[i] = node;
        _thumbDisabled[i] = disabled;
        ref var st = ref node.StyleRef;
        st.Position = Position.Absolute;
        if (Vertical)
        {
            st.Inset.Top = 0;
        }
        else
        {
            st.Inset.Left = 0;
        }

        node.Role(Role.Slider).Range(() => this[i], Min, Max).Focusable()
            .OnAccessAction(AccessAction.Increment, _ => Adjust(i, 1)).OnAccessAction(AccessAction.Decrement, _ => Adjust(i, -1));
        if (ThumbValueText is not null || _values.Length == 2 || !Format.Equals(NumberFormat.Decimal))
        {
            node.AccessValue(t => WriteThumbText(t, i));
        }

        if (Vertical)
        {
            node.AccessOrientation(Orientation.Vertical);
        }

        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        node.OnFocus(focused => _active.Set(focused ? i : -1));
        node.OnKeyDown(k => Key(i, k));
        node.OnMouseDown(e => { if (e.Button == MouseButton.Left && InHand(e.PointerId)) { _pressedThumb = i; } });
        node.Bind(() => ThumbCentre(i, node), (n, c) =>
        {
            float size = Vertical ? n.Layout.Height : n.Layout.Width;
            n.Transform(Vertical ? Transform.Translate(0, c - size / 2) : Transform.Translate(c - size / 2, 0));
        });
        node.PartHidden(() => !float.IsFinite(ThumbCentre(i, node)));
        Mirror(node);
        if (disabled is not null)
        {
            node.Disabled(() => disabled() || IsDisabled());
        }

        return node;
    }

    Node Mirror(Node part)
    {
        part.State(NodeStates.Dragging, () => _dragging.Value);
        if (Disabled is not null)
        {
            part.Disabled(Disabled);
        }

        return part;
    }

    bool IsDisabled() => Disabled is { } d && d();

    bool ThumbDisabled(int i)
    {
        using (UntrackScope())
        {
            return IsDisabled() || (_thumbDisabled[i] is { } d && d());
        }
    }

    /// <summary>The values as shown, untracked: each clamped to the range, in order.</summary>
    ReadOnlySpan<double> Shown()
    {
        var shown = _shown;
        for (int i = 0; i < shown.Length; i++)
        {
            double v = _values[i].Peek();
            shown[i] = double.IsNaN(v) ? Min : Math.Clamp(v, Min, Math.Max(Min, Max));
        }
        if (shown.Length > 1)
        {
            SortFew(shown);
        }

        return shown;
    }

    static void SortFew(Span<double> values)
    {
        for (int i = 1; i < values.Length; i++)
        {
            double v = values[i];
            int j = i - 1;
            for (; j >= 0 && values[j] > v; j--)
            {
                values[j + 1] = values[j];
            }

            values[j + 1] = v;
        }
    }

    double Fraction(double value) => Max > Min ? (value - Min) / (Max - Min) : double.NaN;

    float FrameLength()
    {
        var frame = _frame.Value;
        if (!frame.IsAlive)
        {
            return float.NaN;
        }

        var b = frame.BoundsIn();
        ref readonly var st = ref frame.Style;
        return Vertical ? b.Height - st.BorderWidths.Vertical : b.Width - st.BorderWidths.Horizontal;
    }

    float Along(double fraction, float length, float thumb) =>
        (float)(Alignment == ThumbAlignment.Edge ? thumb / 2 + (length - thumb) * fraction : length * fraction);

    float ThumbCentre(int i, Node node)
    {
        float length = FrameLength();
        double f = Fraction(this[i]);
        if (!float.IsFinite(length) || !double.IsFinite(f))
        {
            return float.NaN;
        }

        var self = node.BoundsIn(_frame.Value);
        float along = Along(f, length, Vertical ? self.Height : self.Width);
        return Vertical || Rtl ? length - along : along;
    }

    (float Start, float Length) IndicatorSpan()
    {
        float length = FrameLength();
        if (!float.IsFinite(length))
        {
            return (0, float.NaN);
        }

        double first = Fraction(this[0]), last = Fraction(this[_values.Length - 1]);
        if (!double.IsFinite(first))
        {
            return (0, float.NaN);
        }

        float thumb = 0;
        if (Alignment == ThumbAlignment.Edge && _thumbs[0].IsAlive)
        {
            var self = _thumbs[0].BoundsIn(_frame.Value);
            thumb = Vertical ? self.Height : self.Width;
        }
        if (_values.Length == 1)
        {
            return (0, Along(first, length, thumb));
        }

        float start = Along(first, length, thumb);
        return (start, Along(last, length, thumb) - start);
    }

    void WriteThumbText(TextBuilder t, int i)
    {
        double value = this[i];
        if (ThumbValueText is { } custom)
        {
            custom(t, value, i);
            return;
        }

        Span<char> chars = stackalloc char[64];
        if (Format.TryFormat(value, chars, out int written))
        {
            t.Append(chars[..written]);
        }

        if (_values.Length == 2)
        {
            t.Append(i == 0 ? " start range" : " end range");
        }
    }

    void WriteValues(Node text)
    {
        var shown = Shown();
        Span<char> chars = stackalloc char[64 * Math.Min(shown.Length, 8)];
        int n = 0;
        for (int i = 0; i < shown.Length && i < 8; i++)
        {
            if (i > 0) { " – ".CopyTo(chars[n..]); n += 3; }
            if (Format.TryFormat(shown[i], chars[n..], out int w))
            {
                n += w;
            }
        }
        text.SetText(chars[..n]);
    }

    /// <summary>
    /// Ask for <see cref="_candidate"/>, sorted: refused if two values come closer than the gap; dropped if nothing
    /// changes. True if applied.
    /// </summary>
    bool Propose(ChangeReason reason, int thumb, PointerKind? pointer, Modifiers modifiers)
    {
        var candidate = _candidate.AsSpan();
        if (candidate.Length > 1)
        {
            SortFew(candidate);
        }

        double gap = MinGap;
        for (int i = 0; i < candidate.Length; i++)
        {
            if (double.IsNaN(candidate[i]))
            {
                return false;
            }

            if (i > 0 && candidate[i] - candidate[i - 1] < gap - 1e-9)
            {
                return false;
            }
        }
        bool same = true;
        for (int i = 0; i < candidate.Length; i++)
        {
            same &= candidate[i] == _values[i].Peek();
        }

        if (same)
        {
            return false;
        }

        if (OnChange is { } handler)
        {
            var details = new ChangeDetails(reason, pointer, modifiers, thumb >= 0 ? _thumbs[thumb] : default);
            handler(candidate, ref details);
            if (details.IsCanceled)
            {
                return false;
            }
        }
        using (BatchScope())
        {
            for (int i = 0; i < candidate.Length; i++)
            {
                _values[i].Set(candidate[i]);
            }
        }

        return true;
    }

    void Commit(ChangeReason reason, PointerKind? pointer)
    {
        if (OnCommit is not { } handler)
        {
            return;
        }

        var details = new ChangeDetails(reason, pointer);
        Span<double> values = stackalloc double[_values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = _values[i].Peek();
        }

        handler(values, in details);
    }

    double RoundToStep(double value)
    {
        if (Step <= 0)
        {
            return value;
        }

        double steps = Math.Floor((value - Min) / Step + 0.5);
        return Math.Round(steps * Step + Min, Math.Max(Decimals(Step), Decimals(Min)));
    }

    /// <summary>A tenth of a range, rounded to steps, and one step at the least.</summary>
    internal static double TenthOf(double min, double max, double step)
    {
        double tenth = (max - min) / 10;
        return step <= 0 ? tenth : Math.Max(1, Math.Round(tenth / step, MidpointRounding.AwayFromZero)) * step;
    }

    static int Decimals(double value)
    {
        if (value == 0 || !double.IsFinite(value) || Math.Abs(value) > 7.9e27 || Math.Abs(value) < 1e-28)
        {
            return 0;
        }

        decimal d = NumberFormat.AsWritten(value) / 1.000000000000000000000000000000000m;
        return Math.Min((int)d.Scale, 15);
    }

    bool Key(int i, in KeyDownEvent k)
    {
        if (ThumbDisabled(i))
        {
            return false;
        }

        bool shift = (k.Modifiers & Modifiers.Shift) != 0;
        double amount = shift ? LargeStep : Step;
        double? to = k.Key switch
        {
            Iodine.CSUI.Key.Up => Stepped(i, amount),
            Iodine.CSUI.Key.Down => Stepped(i, -amount),
            Iodine.CSUI.Key.Right => Stepped(i, Rtl ? -amount : amount),
            Iodine.CSUI.Key.Left => Stepped(i, Rtl ? amount : -amount),
            Iodine.CSUI.Key.PageUp => Stepped(i, LargeStep),
            Iodine.CSUI.Key.PageDown => Stepped(i, -LargeStep),
            Iodine.CSUI.Key.Home => i == 0 ? Min : Shown()[i - 1] + MinGap,
            Iodine.CSUI.Key.End => i == _values.Length - 1 ? Max : Shown()[i + 1] - MinGap,
            _ => null,
        };
        if (to is not { } value)
        {
            return false;
        }

        Move(i, value, ChangeReason.Keyboard, PointerKind.Keyboard, k.Modifiers);
        return true;
    }

    /// <summary>A step as a screen reader asks for one: the large one.</summary>
    void Adjust(int i, int direction)
    {
        if (!ThumbDisabled(i))
        {
            Move(i, Stepped(i, direction * Math.Max(Step, LargeStep)), ChangeReason.None, null, Modifiers.None);
        }
    }

    void Move(int i, double value, ChangeReason reason, PointerKind? pointer, Modifiers modifiers)
    {
        var shown = Shown();
        shown.CopyTo(_candidate);
        double low = i > 0 ? shown[i - 1] : double.NegativeInfinity, high = i < shown.Length - 1 ? shown[i + 1] : double.PositiveInfinity;
        _candidate[i] = Math.Clamp(value, low, Math.Max(low, high));
        if (Propose(reason, i, pointer, modifiers))
        {
            Commit(reason, pointer);
        }
    }

    double Stepped(int i, double amount)
    {
        double current = Shown()[i];
        double next = RoundToStep(current) + amount;
        next = Math.Round(next, Math.Max(Decimals(current), Math.Max(Decimals(amount), Decimals(Min))));
        return Math.Clamp(next, Min, Math.Max(Min, Max));
    }

    double ValueAt(Point position, float thumbSize)
    {
        if (!_control.IsAlive)
        {
            return double.NaN;
        }

        position = _control.ToLocal(position);
        var box = _control.Layout;
        ref readonly var st = ref _control.Style;
        float inset = Alignment == ThumbAlignment.Edge ? thumbSize / 2 : 0;
        float pos, start, size;
        if (Vertical)
        {
            size = box.Height - st.Padding.Top - st.Padding.Bottom - st.BorderWidths.Vertical - 2 * inset;
            start = st.BorderWidths.Top + st.Padding.Top + inset;
            pos = start + size - (position.Y - _grab);
        }
        else
        {
            size = box.Width - st.Padding.Left - st.Padding.Right - st.BorderWidths.Horizontal - 2 * inset;
            start = st.BorderWidths.Left + st.Padding.Left + inset;
            pos = Rtl ? start + size - (position.X - _grab) : position.X - _grab - start;
        }
        if (size <= 0)
        {
            return double.NaN;
        }

        double fraction = Math.Clamp(pos / size, 0, 1);
        return Math.Clamp(RoundToStep((Max - Min) * fraction + Min), Min, Math.Max(Min, Max));
    }

    /// <summary>How far apart steps are, in logical pixels, for each to be felt: closer ones would run into a buzz.</summary>
    const double FeltStep = 24;

    /// <summary>A finger feels the slider reach an end, and each step of one with few.</summary>
    void Feel(double was, double now, PointerKind pointer)
    {
        if (was == now)
        {
            return;
        }

        if (now <= Min || now >= Max)
        {
            Haptics.Answer(pointer, Haptic.LightImpact);
        }
        else if (Step > 0 && Step / (Max - Min) * (Vertical ? _control.Layout.Height : _control.Layout.Width) >= FeltStep)
        {
            Haptics.Answer(pointer, Haptic.Selection);
        }
    }

    float ThumbSize(int i) => !_thumbs[i].IsAlive ? 0 : Vertical ? _thumbs[i].Layout.Height : _thumbs[i].Layout.Width;

    float GrabOffset(int i, Point position)
    {
        var frame = _frame.Peek();
        if (!_thumbs[i].IsAlive || !frame.IsAlive)
        {
            return 0;
        }

        float centre;
        using (UntrackScope())
        {
            centre = ThumbCentre(i, _thumbs[i]);
        }

        if (!float.IsFinite(centre))
        {
            return 0;
        }

        position = frame.ToLocal(position);
        ref readonly var st = ref frame.Style;
        return Vertical ? position.Y - st.BorderWidths.Top - centre : position.X - st.BorderWidths.Left - centre;
    }

    void Press(in MouseDownEvent e)
    {
        int onThumb = _pressedThumb;
        _pressedThumb = -1;
        if (e.Button != MouseButton.Left || IsDisabled())
        {
            return;
        }

        _grab = 0;
        _changed = false;
        var shown = Shown();
        shown.CopyTo(_baseline);
        if (onThumb >= 0 && !ThumbDisabled(onThumb))
        {
            if (shown[onThumb] >= Max)
            {
                while (onThumb > 0 && shown[onThumb - 1] >= Max && !ThumbDisabled(onThumb - 1))
                {
                    onThumb--;
                }
            }

            _pressed = onThumb;
            _grab = GrabOffset(onThumb, e.Position);
            _dragging.Set(true);
            return;
        }
        int nearest = -1;
        double best = double.PositiveInfinity;
        double pressed = ValueAt(e.Position, ThumbSize(0));
        if (double.IsNaN(pressed))
        {
            return;
        }

        for (int i = 0; i < shown.Length; i++)
        {
            if (ThumbDisabled(i))
            {
                continue;
            }

            double distance = Math.Abs(shown[i] - pressed);
            if (distance <= best) { best = distance; nearest = i; }
        }
        if (nearest < 0)
        {
            return;
        }

        _pressed = nearest;
        _dragging.Set(true);
        if (_thumbs[nearest].IsAlive && !_thumbs[nearest].IsFocused)
        {
            _thumbs[nearest].Focus();
        }

        Move(pressed, ChangeReason.TrackPress, e.Pointer, e.Modifiers);
    }

    /// <summary>A finger's press waits until it is let go or drags along the slider: it may yet scroll what is around it.</summary>
    void Touched()
    {
        if (_touched is { } press)
        {
            _touched = null;
            Press(press);
        }
    }

    bool InHand(byte pointer) => _hand < 0 || _hand == pointer;

    bool Pan(PanEvent m)
    {
        if (m.PointerId != _hand)
        {
            return false;
        }

        if (m.Phase == PanPhase.Began)
        {
            Touched();
        }

        if (_pressed < 0)
        {
            return false;
        }

        if (m.Phase is PanPhase.Began or PanPhase.Changed)
        {
            Drag(m);
        }

        return true;
    }

    void Drag(in PanEvent m)
    {
        if (IsDisabled()) { Drop(); return; }
        Haptics.Expect(m.Pointer, Haptic.LightImpact);
        double value = ValueAt(m.Position, ThumbSize(_pressed));
        if (!double.IsNaN(value))
        {
            Move(value, ChangeReason.Drag, m.Pointer, m.Modifiers);
        }
    }

    void Release()
    {
        if (_pressed < 0)
        {
            return;
        }

        bool changed = _changed && !IsDisabled();
        Drop();
        if (changed)
        {
            Commit(_lastReason, PointerKind.Mouse);
        }
    }

    void Drop()
    {
        _pressed = -1;
        _changed = false;
        _dragging.Set(false);
    }

    void Move(double value, ChangeReason reason, PointerKind pointer, Modifiers modifiers)
    {
        int i = _pressed;
        var shown = Shown();
        if (i >= shown.Length)
        {
            return;
        }

        shown.CopyTo(_candidate);
        double was = shown[i];
        double gap = MinGap;
        int last = shown.Length - 1;
        int moved = i;
        if (shown.Length == 1)
        {
            _candidate[0] = value;
        }
        else if (Collision == ThumbCollision.Push)
        {
            double v = Math.Clamp(value, Min + i * gap, Math.Max(Min + i * gap, Max - (last - i) * gap));
            _candidate[i] = v;
            for (int j = i + 1; j <= last; j++)
            {
                _candidate[j] = Math.Round(Math.Min(Math.Max(_baseline[j], _candidate[j - 1] + gap), Max - (last - j) * gap), 12);
            }

            for (int j = i - 1; j >= 0; j--)
            {
                _candidate[j] = Math.Round(Math.Max(Math.Min(_baseline[j], _candidate[j + 1] - gap), Min + j * gap), 12);
            }
        }
        else
        {
            double low = i > 0 ? shown[i - 1] + gap : Min, high = i < last ? shown[i + 1] - gap : Max;
            if (Collision == ThumbCollision.Swap && i < last && value >= shown[i + 1] - 1e-7 && value > shown[i])
            {
                moved = i + 1;
                double to = Math.Min(value, i + 1 < last ? shown[i + 2] - gap : Max);
                _candidate[i + 1] = to;
                _candidate[i] = Math.Min(shown[i + 1], to - gap);
            }
            else if (Collision == ThumbCollision.Swap && i > 0 && value <= shown[i - 1] + 1e-7 && value < shown[i])
            {
                moved = i - 1;
                double to = Math.Max(value, i - 1 > 0 ? shown[i - 2] + gap : Min);
                _candidate[i - 1] = to;
                _candidate[i] = Math.Max(shown[i - 1], to + gap);
            }
            else
            {
                _candidate[i] = Math.Clamp(value, low, Math.Max(low, high));
            }
        }
        if (!Propose(reason, moved, pointer, modifiers))
        {
            return;
        }

        if (reason == ChangeReason.Drag)
        {
            Feel(was, _candidate[moved], pointer);
        }

        _changed = true;
        _lastReason = reason;
        if (moved != i)
        {
            _pressed = moved;
            if (_thumbs[moved].IsAlive)
            {
                _thumbs[moved].Focus();
            }
        }
    }
}
