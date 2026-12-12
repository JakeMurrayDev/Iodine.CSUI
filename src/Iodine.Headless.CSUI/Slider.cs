using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>What a dragged thumb of a range slider does when it meets another.</summary>
public enum ThumbCollision : byte
{
    /// <summary>It pushes the other along, which goes back toward where it was as the drag returns.</summary>
    Push,
    /// <summary>It passes the other, and the two trade places: the dragged one becomes the other thumb, with focus.</summary>
    Swap,
    /// <summary>It stops at the other.</summary>
    None,
}

/// <summary>Where a slider's thumbs sit at the ends of the track.</summary>
public enum ThumbAlignment : byte
{
    /// <summary>Centred on the value: at the ends, half a thumb hangs past the track.</summary>
    Center,
    /// <summary>Inside the track: at the ends, the thumb's edge meets the track's.</summary>
    Edge,
}

/// <summary>
/// A slider: one value, or several (a range), chosen by dragging thumbs along a track, pressing the track, or the
/// keys on a focused thumb (arrows step, Shift and Page Up and Down step by <see cref="LargeStep"/>, Home and End go
/// to the ends). Each thumb is a Tab stop and a slider to assistive technology.
/// <para>Each value is a signal of its own, so dragging allocates nothing. Values are shown clamped to the range and in
/// order, whatever their signals hold. <see cref="OnChange"/> is asked of every change with all the values it would
/// leave, and can refuse it; <see cref="OnCommit"/> hears the values a drag ends on, and each key's.</para>
/// <para>Thumbs and the indicator are placed inside the track (or the control, without one): each thumb is moved along
/// it by a translation, which needs no layout; the indicator spans from the start, or between a range's thumbs.</para>
/// <code>
/// var volume = new Slider(50);
/// volume.Root(Div().Children(
///     volume.Control(Div().H(20).Child(
///         volume.Track(Div().H(4).Children(
///             volume.Indicator(Div().H(4)),
///             volume.Thumb(Div().W(16).H(16))))))));
/// </code>
/// </summary>
public sealed class Slider
{
    readonly Signal<double>[] _values;
    readonly double[] _shown, _candidate, _baseline;   // reused: values in order, a change's values, a push's start
    readonly Node[] _thumbs;
    readonly Func<bool>?[] _thumbDisabled;
    readonly Signal<Node> _frame = Signal<Node>(default);   // what thumbs are placed in: the track, else the control
    readonly Signal<bool> _dragging = Signal(false);
    readonly Signal<int> _active = Signal(-1);
    readonly TextDirection _direction;
    Node _track, _control, _label;
    int _thumbCount;

    int _pressed = -1;          // the thumb being dragged
    int _pressedThumb = -1;     // the thumb a press landed on, told by the thumb before the control hears it
    float _grab;                // where on the thumb it was pressed, from its centre, along the axis
    bool _changed;              // the gesture changed the values
    ChangeReason _lastReason;

    /// <summary>A slider of one value that it keeps itself, starting at <paramref name="value"/>.</summary>
    public Slider(double value = 0) : this(Signal(value)) { }

    /// <summary>
    /// A slider of one value or several: one thumb for each signal, in order. It reads and sets them; give two for a
    /// range: <c>new Slider(low, high)</c>.
    /// </summary>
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

    /// <summary>
    /// A slider of several values that it keeps itself, starting at <paramref name="values"/>; two make a range:
    /// <c>new Slider(20, 80) { MinStepsBetweenValues = 5 }</c>.
    /// </summary>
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

    /// <summary>The first value, as shown: clamped to the range. Read as a signal.</summary>
    public double Value => this[0];

    /// <summary>The value of thumb <paramref name="thumb"/>, as shown: clamped to the range and in order. Read as a signal.</summary>
    public double this[int thumb]
    {
        get
        {
            foreach (var v in _values)
            {
                _ = v.Value;   // order depends on them all
            }

            return Shown()[thumb];
        }
    }

    /// <summary>How many values (and thumbs) it has.</summary>
    public int Count => _values.Length;

    /// <summary>Whether a thumb is being dragged. Read as a signal.</summary>
    public bool Dragging => _dragging.Value;

    /// <summary>Which thumb has focus, or -1. Read as a signal.</summary>
    public int ActiveThumb => _active.Value;

    /// <summary>The least value: 0 unless set.</summary>
    public double Min { get; init; }

    /// <summary>The greatest value: 100 unless set.</summary>
    public double Max { get; init; } = 100;

    /// <summary>The values it lands on, counted from <see cref="Min"/>: 1 unless set.</summary>
    public double Step { get; init; } = 1;

    /// <summary>What Shift with an arrow, and Page Up and Down, move by: 10 unless set.</summary>
    public double LargeStep { get; init; } = 10;

    /// <summary>The fewest steps a range's thumbs keep between them: 0 unless set.</summary>
    public int MinStepsBetweenValues { get; init; }

    /// <summary>Which way it runs: across (from the start of the reading direction) or up.</summary>
    public Orientation Orientation { get; init; } = Orientation.Horizontal;

    /// <summary>What a dragged thumb does when it meets another: <see cref="ThumbCollision.Push"/> unless set.</summary>
    public ThumbCollision Collision { get; init; }

    /// <summary>Where thumbs sit at the ends: <see cref="ThumbAlignment.Center"/> unless set.</summary>
    public ThumbAlignment Alignment { get; init; }

    /// <summary>How <see cref="ValueText"/> shows the values: <see cref="NumberFormat.Decimal"/> unless set.</summary>
    public NumberFormat Format { get; init; } = NumberFormat.Decimal;

    /// <summary>Whether it is disabled: no thumb takes focus, keys or drags. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>
    /// Asked before the values change, with all of them as they would be, in order, and why: a drag, a press on the
    /// track, a key. <see cref="ChangeDetails.Trigger"/> is the thumb that moved. Cancel to keep them.
    /// </summary>
    public ChangeHandler<ReadOnlySpan<double>>? OnChange { get; init; }

    /// <summary>Told of the values a drag ended on (with the reason of its last change), and of each key's change.</summary>
    public CommitHandler<ReadOnlySpan<double>>? OnCommit { get; init; }

    bool Vertical => Orientation == Orientation.Vertical;
    bool Rtl => !Vertical && _direction == TextDirection.RightToLeft;
    double MinGap => Step * MinStepsBetweenValues;

    // ---------------------------------------------------------------- parts

    /// <summary>Make <paramref name="node"/> the slider's root: a group, with the slider's states.</summary>
    public Node Root(Node node)
    {
        node.Role(Role.Group);
        if (_label.IsAlive)
        {
            node.LabelledBy(_label);
        }

        return Mirror(node);
    }

    /// <summary>Make <paramref name="node"/> the slider's label: it names the slider, and pressing it focuses a lone thumb.</summary>
    public Node Label(Node node)
    {
        _label = node;
        return Parts.Label(node, () => _values.Length == 1 ? _thumbs[0] : default, static _ => { });
    }

    /// <summary>
    /// A text node showing the values in <see cref="Format"/>, a range's joined by " – ", with the slider's states. It is
    /// written in place, so a drag makes no strings. Screen readers skip it: the thumbs say their values.
    /// </summary>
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

    /// <summary>
    /// Make <paramref name="node"/> the part that takes presses and drags: pressing a thumb drags it from where it was
    /// pressed; pressing elsewhere moves the nearest thumb there, and drags it. Without it, the slider takes only keys.
    /// </summary>
    public Node Control(Node node)
    {
        _control = node;
        if (!_track.IsAlive)
        {
            _frame.Set(node);
        }

        node.OnMouseDown(e => Press(e));
        node.OnMouseMove(m => Drag(m));
        node.OnMouseUp(_ => Release());
        return Mirror(node);
    }

    /// <summary>Make <paramref name="node"/> the track, inside the control: thumbs and the indicator are placed in it.</summary>
    public Node Track(Node node)
    {
        _track = node;
        _frame.Set(node);
        return Mirror(node);
    }

    /// <summary>
    /// Make <paramref name="node"/> the indicator, inside the track: placed absolutely, from the start to the thumb, or
    /// between a range's first and last thumbs, along the slider's axis. Give it the other axis yourself.
    /// </summary>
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
        node.Hidden(() => !float.IsFinite(IndicatorSpan().Length));
        return Mirror(node);
    }

    /// <summary>
    /// Make <paramref name="node"/> a thumb, inside the track: the next value's (or <paramref name="index"/>'s), placed
    /// absolutely and moved along the track to its value. It is a Tab stop, a slider to assistive technology, and moves
    /// with the keys. <paramref name="disabled"/> disables it alone: a press on the track passes it by.
    /// </summary>
    public Node Thumb(Node node, int index = -1, Func<bool>? disabled = null)
    {
        int i = index >= 0 ? index : _thumbCount;
        _thumbCount = Math.Max(_thumbCount, i + 1);
        if (i >= _values.Length)
        {
            return node.Hidden(true);   // more thumbs than values: the extras stay out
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

        node.Role(Role.Slider).Range(() => this[i], Min, Max).Focusable();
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
        node.OnMouseDown(e => { if (e.Button == MouseButton.Left) { _pressedThumb = i; } });
        node.Bind(() => ThumbCentre(i, node), (n, c) =>
        {
            float size = Vertical ? n.Layout.Height : n.Layout.Width;
            n.Transform(Vertical ? Transform.Translate(0, c - size / 2) : Transform.Translate(c - size / 2, 0));
        });
        node.Hidden(() => !float.IsFinite(ThumbCentre(i, node)));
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

    // ---------------------------------------------------------------- placement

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

    // An insertion sort, for the few values of a slider's thumbs. Span.Sort allocates 48 bytes a call under Native AOT
    // (none under JIT), and the values are sorted on every read: a range dragged under AOT allocated 576 bytes a frame.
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

    // The frame's inner length along the axis (inside its borders, where absolute children are placed), as a signal.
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

    // Where a value's thumb centre sits along the frame, from its start edge (left, right in RTL, the bottom).
    float Along(double fraction, float length, float thumb) =>
        (float)(Alignment == ThumbAlignment.Edge ? thumb / 2 + (length - thumb) * fraction : length * fraction);

    // The thumb's centre from the frame's top-left along the axis: what its translation puts it at.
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

    // ---------------------------------------------------------------- values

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

    // How many decimals a number has as written: 0.05 has 2, 5e-8 has 8.
    static int Decimals(double value)
    {
        if (value == 0 || !double.IsFinite(value) || Math.Abs(value) > 7.9e27 || Math.Abs(value) < 1e-28)
        {
            return 0;
        }

        decimal d = (decimal)value / 1.000000000000000000000000000000000m;   // drops trailing zeros
        return Math.Min((int)d.Scale, 15);
    }

    // ---------------------------------------------------------------- keys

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

        var shown = Shown();
        shown.CopyTo(_candidate);
        // Keys never pass a neighbour.
        double low = i > 0 ? shown[i - 1] : double.NegativeInfinity, high = i < shown.Length - 1 ? shown[i + 1] : double.PositiveInfinity;
        _candidate[i] = Math.Clamp(value, low, Math.Max(low, high));
        if (Propose(ChangeReason.Keyboard, i, PointerKind.Keyboard, k.Modifiers))
        {
            Commit(ChangeReason.Keyboard, PointerKind.Keyboard);
        }

        return true;
    }

    // A key's step: from the value on the grid, by an amount that need not be on it (Page Up from 20 by 5 with step 2 is 25).
    double Stepped(int i, double amount)
    {
        double current = Shown()[i];
        double next = RoundToStep(current) + amount;
        next = Math.Round(next, Math.Max(Decimals(current), Math.Max(Decimals(amount), Decimals(Min))));
        return Math.Clamp(next, Min, Math.Max(Min, Max));
    }

    // ---------------------------------------------------------------- pointer

    // The value under a pointer position, snapped to the step and clamped; NaN without a laid-out control.
    double ValueAt(Point position, float thumbSize)
    {
        if (!_control.IsAlive)
        {
            return double.NaN;
        }

        var origin = _control.WindowPosition;
        var box = _control.Layout;
        ref readonly var st = ref _control.Style;
        float inset = Alignment == ThumbAlignment.Edge ? thumbSize / 2 : 0;
        float pos, start, size;
        if (Vertical)
        {
            size = box.Height - st.Padding.Top - st.Padding.Bottom - st.BorderWidths.Vertical - 2 * inset;
            start = origin.Y + st.BorderWidths.Top + st.Padding.Top + inset;
            pos = start + size - (position.Y - _grab);   // up is more
        }
        else
        {
            size = box.Width - st.Padding.Left - st.Padding.Right - st.BorderWidths.Horizontal - 2 * inset;
            start = origin.X + st.BorderWidths.Left + st.Padding.Left + inset;
            pos = Rtl ? start + size - (position.X - _grab) : position.X - _grab - start;
        }
        if (size <= 0)
        {
            return double.NaN;
        }

        double fraction = Math.Clamp(pos / size, 0, 1);
        return Math.Clamp(RoundToStep((Max - Min) * fraction + Min), Min, Math.Max(Min, Max));
    }

    float ThumbSize(int i) => !_thumbs[i].IsAlive ? 0 : Vertical ? _thumbs[i].Layout.Height : _thumbs[i].Layout.Width;

    // The pointer's offset from a thumb's centre along the axis, so pressing it off-centre doesn't move it. The centre
    // is where its translation draws it, in the frame.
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

        var at = frame.WindowPosition;
        ref readonly var st = ref frame.Style;
        return Vertical ? position.Y - (at.Y + st.BorderWidths.Top + centre) : position.X - (at.X + st.BorderWidths.Left + centre);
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
            // Of thumbs stacked at the top, the lowest is taken, so they can be pulled apart.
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
        // On the track: the nearest enabled thumb comes to the press, and is dragged from there.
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
            if (distance <= best) { best = distance; nearest = i; }   // ties go to the later thumb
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

    void Drag(in MouseMoveEvent m)
    {
        if (_pressed < 0)
        {
            return;
        }

        if (IsDisabled()) { Drop(); return; }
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

    // Move the pressed thumb toward value, meeting the others as Collision says.
    void Move(double value, ChangeReason reason, PointerKind pointer, Modifiers modifiers)
    {
        int i = _pressed;
        var shown = Shown();
        if (i >= shown.Length)
        {
            return;
        }

        shown.CopyTo(_candidate);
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
            // Those ahead are pushed on and those behind back, each returning toward where it was when pressed.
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
                // Past the next: the dragged one becomes it, and the one passed takes the place left.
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
