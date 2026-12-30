using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A wheel: a column of rows that turns under a finger and stops with one of them in the middle, which is the chosen one.
/// It suits a choice from a run of values: an hour, a day, a size.
/// <code>
/// var hour = Signal(9);
/// var wheel = new Wheel(hour, () => 24) { RowText = i => s_hours[i], Loops = true };
/// wheel.Root(wheel.Rows(Div().H(160).OverflowHidden().Label("Hour"), 7, row =>
///     Div().Absolute().Top(64).H(32).Transform(() => Transform.Translate(0, row.Place * 32)).Child(Text(() => row.Text))));
/// </code>
/// </summary>
/// <remarks>
/// <para>It holds as many nodes as rows show, whatever their number: a node that turns out of sight comes back as the row at
/// the other end. Turning allocates nothing, if <see cref="RowText"/> makes no strings.</para>
/// <para>A finger, a pen and a mouse drag the wheel; let go in motion, it coasts and stops on a row. A press on a row brings it
/// to the middle, and a press on a turning wheel stops it. Up and Down move a row, Page Up and Page Down five, Home and End to
/// the ends. A finger feels each row that passes the middle.</para>
/// <para>To assistive technology it is a spin button, which VoiceOver moves a row with a swipe up or down, whose value is the
/// text of its row.</para>
/// </remarks>
public sealed class Wheel
{
    /// <summary>How far a coast goes, in seconds at the speed it starts with: as far as a view of UIKit's that scrolls.</summary>
    const float Coast = 0.4995f;

    /// <summary>The same for a wheel let go at rest, which is on its row in a third of a second.</summary>
    const float Settle = 0.075f;

    /// <summary>
    /// The way left falls as this power of the time left. A coast of UIKit's falls off exponentially, which starts the same but
    /// creeps along the last row for two seconds before the row is chosen.
    /// </summary>
    const int Ease = 4;

    readonly Signal<int> _row, _middle;
    readonly Signal<float> _at;
    readonly Signal<bool> _turning = Signal(false);
    readonly Func<int> _count;
    readonly FrameCallback _frames;
    readonly Ticker _rest;
    readonly List<WheelRow> _rows = [];
    float _from, _target, _start, _time, _slow, _rolled;
    PointerKind? _hand;
    bool _pressed, _dragged, _stopped;
    int _set;

    /// <summary>Initializes a new instance of the <see cref="Wheel"/> class.</summary>
    /// <param name="row">The signal that holds the number of the chosen row, from 0; the wheel reads it, and sets it as it comes to rest.</param>
    /// <param name="count">A function that gives how many rows there are, read as a signal.</param>
    public Wheel(Signal<int> row, Func<int> count)
    {
        _row = row;
        _count = count;
        _set = row.Peek();
        _at = Signal((float)_set);
        _middle = Signal(_set);
        _frames = EveryFrame(Turn);
        _frames.Pause();
        _rest = Ticker(Rest);
        Effect(() =>
        {
            int to = _row.Value, rows = _count();
            using (UntrackScope())
            {
                Follow(to, rows);
            }
        });
    }

    /// <summary>Gets or initializes how high a row is, in logical pixels: a drag of that much turns the wheel by one.</summary>
    /// <value>The height. The default is 32.</value>
    public float RowHeight { get; init; } = 32;

    /// <summary>Gets or initializes a value indicating whether the first row comes after the last, as the hours of a clock do.</summary>
    /// <value><see langword="true"/> if the rows go round; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool Loops { get; init; }

    /// <summary>Gets or initializes the text of a row, which assistive technology says as the wheel's value.</summary>
    /// <value>A function from a row's number to its text, or <see langword="null"/> to say the number.</value>
    /// <remarks>It is called again for each row that comes into sight, so give it strings made ahead.</remarks>
    public Func<int, string>? RowText { get; init; }

    /// <summary>Gets or initializes a function, read as a signal, that says whether the wheel is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the wheel is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>A disabled wheel doesn't turn or take focus.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before another row is chosen, with its number.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details turns the wheel back.</remarks>
    public ChangeHandler<int>? OnChange { get; init; }

    /// <summary>Gets where the wheel is, in rows, read as a signal.</summary>
    /// <value>The number of the row in the middle, and between two rows a value between theirs. Of a wheel that <see cref="Loops"/> it goes on past the last row.</value>
    public float Position => _at.Value;

    /// <summary>Gets a value indicating whether the wheel is held or turning, read as a signal.</summary>
    /// <value><see langword="true"/> until it has come to rest on a row; otherwise, <see langword="false"/>.</value>
    public bool Turning => _turning.Value;

    /// <summary>Makes a node the wheel, which takes the drags, presses and keys.</summary>
    /// <param name="node">The node, which should clip what it holds.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        node.Role(Role.SpinButton).Focusable()
            .AccessValue(text => Say(text, _row.Value))
            .OnAccessAction(AccessAction.Increment, _ => Step(1, ChangeReason.None, null)).OnAccessAction(AccessAction.Decrement, _ => Step(-1, ChangeReason.None, null));
        if (Disabled is not null)
        {
            node.Disabled(Disabled);
        }

        node.OnMouseDown(e =>
        {
            if (e.Button != MouseButton.Left || IsDisabled())
            {
                return;
            }

            Haptics.Expect(e.Pointer, Haptic.Selection);
            _pressed = true;
            _dragged = false;
            _stopped = _frames.IsRunning;
            _hand = e.Pointer;
            _frames.Pause();
            _from = _at.Peek();
        });
        node.OnMouseUp(_ =>
        {
            if (_pressed && !_dragged)
            {
                _pressed = false;
                if (_stopped || _at.Peek() != MathF.Round(_at.Peek()))
                {
                    Release(0);
                }
            }

            _pressed = false;
        });
        node.OnPan(Pan, Orientation.Vertical);
        node.OnWheel(Roll);
        node.OnKeyDown(e =>
        {
            int count = Untrack(_count);
            int? to = e.Modifiers != Modifiers.None ? null : e.Key switch
            {
                Key.Up => -1,
                Key.Down => 1,
                Key.PageUp => -5,
                Key.PageDown => 5,
                Key.Home => -_row.Peek(),
                Key.End => count - 1 - _row.Peek(),
                _ => null,
            };
            if (to is not { } by || IsDisabled())
            {
                return false;
            }

            Step(by, ChangeReason.Keyboard, PointerKind.Keyboard);
            return true;
        });
        return node;
    }

    /// <summary>Adds the rows to a node: as many nodes as show at a time, each of which is one row after another as the wheel turns.</summary>
    /// <param name="into">The node to add the rows to.</param>
    /// <param name="shown">How many rows show at once, an odd number: those out of sight of it aren't made.</param>
    /// <param name="build">Builds a node for a row, whose number, text and place it reads as signals.</param>
    /// <returns><paramref name="into"/>.</returns>
    public Node Rows(Node into, int shown, Func<WheelRow, Node> build)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(shown, 1);
        ArgumentNullException.ThrowIfNull(build);
        for (int k = 0; k < shown; k++)
        {
            var row = new WheelRow(this, k, shown);
            _rows.Add(row);
            into.Child(build(row).AccessibilityHidden().PartHidden(() => row.Index < 0)
                .OnClick(e =>
                {
                    if (!_stopped && !IsDisabled())
                    {
                        _hand = e.Pointer;
                        Go(row.Number, 0);
                    }
                }));
        }

        return into;
    }

    internal int Middle => _middle.Value;

    /// <summary>A row's number among those there are, or -1 for one before the first or after the last.</summary>
    internal int Index(int number)
    {
        int count = _count();
        return count <= 0 ? -1 : Loops ? Mod(number, count) : number >= 0 && number < count ? number : -1;
    }

    static int Mod(int a, int n) => ((a % n) + n) % n;

    bool IsDisabled() => Disabled is { } d && Untrack(d);

    void Say(TextBuilder text, int row)
    {
        int count = _count();
        if (row < 0 || row >= count)
        {
            return;
        }

        if (RowText is { } name)
        {
            text.Append(name(row));
        }
        else
        {
            text.Append(row);
        }
    }

    /// <summary>The app chose a row, or there are fewer: the wheel turns there by the shorter way.</summary>
    void Follow(int row, int count)
    {
        if (count <= 0 || _pressed || _set == row && Index((int)MathF.Round(_target)) == row && _target >= 0)
        {
            return;
        }

        bool first = !_turning.Peek() && _rows.Count == 0;
        _set = row;
        _hand = null;
        row = Math.Clamp(row, 0, count - 1);
        int from = (int)MathF.Round(_at.Peek()), to = row;
        if (Loops)
        {
            int by = Mod(row - from, count);
            to = from + (by > count / 2 ? by - count : by);
        }

        if (first || Preferences.ReduceMotion)
        {
            _frames.Pause();
            _target = to;
            _turning.Value = false;
            Place(to);
        }
        else
        {
            Go(to, 0);
        }
    }

    bool Pan(PanEvent e)
    {
        switch (e.Phase)
        {
            case PanPhase.Began:
                if (IsDisabled())
                {
                    return false;
                }

                _hand = e.Pointer;
                _dragged = true;
                _turning.Value = true;
                _frames.Pause();
                Place(Held(_from - e.Moved.Y / RowHeight));
                break;
            case PanPhase.Changed:
                Place(Held(_from - e.Moved.Y / RowHeight));
                break;
            default:
                _pressed = false;
                Release(e.Phase == PanPhase.Ended ? -e.Velocity.Y / RowHeight : 0);
                break;
        }

        return true;
    }

    /// <summary>A place past an end gives way less and less, as UIKit's does.</summary>
    float Held(float at)
    {
        int count = Untrack(_count);
        float inside = Loops ? at : Math.Clamp(at, 0, Math.Max(0, count - 1)), past = MathF.Abs(at - inside);
        const float room = 3.5f;
        return past == 0 ? at : inside + MathF.CopySign((1 - 1 / (past * 0.55f / room + 1)) * room, at - inside);
    }

    /// <summary>A mouse's wheel turns a row a notch. A trackpad turns the wheel with it, and leaves it on a row when it rests.</summary>
    bool Roll(ScrollWheelEvent e)
    {
        if (IsDisabled() || e.Modifiers != Modifiers.None || e.Delta.Y == 0)
        {
            return false;
        }

        if (!e.Precise)
        {
            Step(e.Delta.Y < 0 ? 1 : -1, ChangeReason.Wheel, PointerKind.Mouse);
            return true;
        }

        if (!_rest.IsRunning)
        {
            _rolled = _at.Peek();
            _frames.Pause();
        }

        int last = Untrack(_count) - 1;
        _rolled -= e.Delta.Y / RowHeight;
        if (!Loops)
        {
            _rolled = Math.Clamp(_rolled, 0, Math.Max(0, last));
        }

        _hand = PointerKind.Mouse;
        _turning.Value = true;
        Place(_rolled);
        _rest.Start(TimeSpan.FromMilliseconds(120), TimeSpan.FromMilliseconds(120));
        return true;
    }

    void Rest()
    {
        _rest.Stop();
        Release(0);
    }

    void Step(int by, ChangeReason reason, PointerKind? pointer)
    {
        if (IsDisabled())
        {
            return;
        }

        int count = Untrack(_count), to = _row.Peek() + by;
        if (count > 0)
        {
            Choose(Loops ? Mod(to, count) : Math.Clamp(to, 0, count - 1), reason, pointer, moved: false);
        }
    }

    int Bounded(int row) => Loops ? row : Math.Clamp(row, 0, Math.Max(0, Untrack(_count) - 1));

    /// <summary>Let go at a speed, in rows a second: it coasts as far as a view of UIKit's would, and to the row nearest to that.</summary>
    void Release(float speed)
    {
        float at = _at.Peek();
        Go(Bounded((int)MathF.Round(at + speed * Coast)), speed);
    }

    void Go(int to, float speed)
    {
        to = Bounded(to);
        _start = _at.Peek();
        _target = to;
        _time = 0;
        float way = to - _start;
        _slow = speed != 0 && way / speed is > 0 and var time ? Math.Clamp(time, Settle, Coast * 1.2f) : Settle;
        if (Preferences.ReduceMotion && speed == 0 || way == 0)
        {
            Arrive();
            return;
        }

        _turning.Value = true;
        _frames.Resume();
    }

    void Turn(TimeSpan passed)
    {
        _time += (float)passed.TotalSeconds;
        float left = (_target - _start) * MathF.Pow(Math.Max(0, 1 - _time / (_slow * Ease)), Ease);
        if (MathF.Abs(left) < 0.01f)
        {
            Arrive();
        }
        else
        {
            Place(_target - left);
        }
    }

    void Arrive()
    {
        _frames.Pause();
        Place(_target);
        _turning.Value = false;
        int row = Index((int)_target);
        if (row >= 0 && row != _row.Peek())
        {
            Choose(row, _hand is null ? ChangeReason.None : ChangeReason.Drag, _hand, moved: true);
        }

        _hand = null;
    }

    /// <summary>Asks for a row and takes it. The wheel turns there after, unless it is there already.</summary>
    void Choose(int row, ChangeReason reason, PointerKind? pointer, bool moved)
    {
        if (row < 0 || row == _row.Peek())
        {
            return;
        }

        var details = new ChangeDetails(reason, pointer);
        OnChange?.Invoke(row, ref details);
        if (details.IsCanceled)
        {
            _set = -1;
            Follow(_row.Peek(), Untrack(_count));
            return;
        }

        if (moved)
        {
            _set = row;
        }

        _row.Value = row;
    }

    void Place(float at)
    {
        _at.Value = at;
        int middle = (int)MathF.Round(at);
        if (middle != _middle.Peek())
        {
            _middle.Value = middle;
            using (UntrackScope())
            {
                if (Index(middle) >= 0)
                {
                    Haptics.Answer(_hand, Haptic.Selection);
                }
            }
        }
    }
}

/// <summary>One of the nodes of a <see cref="Wheel"/>, which is one row after another as the wheel turns.</summary>
public sealed class WheelRow
{
    readonly Wheel _wheel;
    readonly int _slot, _shown;

    internal WheelRow(Wheel wheel, int slot, int shown) => (_wheel, _slot, _shown) = (wheel, slot, shown);

    /// <summary>The row's number before a wheel that goes round takes it back into those there are.</summary>
    internal int Number
    {
        get
        {
            int first = _wheel.Middle - _shown / 2;
            return first + ((_slot - first) % _shown + _shown) % _shown;
        }
    }

    /// <summary>Gets the number of the row, read as a signal.</summary>
    /// <value>The number, from 0, or -1 while there is none at the node's place, before the first and after the last.</value>
    public int Index => _wheel.Index(Number);

    /// <summary>Gets how far the row is from the middle, in rows, read as a signal.</summary>
    /// <value>0 in the middle, less above it and more below.</value>
    public float Place => Number - _wheel.Position;

    /// <summary>Gets the row's text, read as a signal.</summary>
    /// <value>What <see cref="Wheel.RowText"/> gives for the row, its number if that is <see langword="null"/>, and an empty string while there is no row.</value>
    public string Text => Index is >= 0 and var i ? _wheel.RowText?.Invoke(i) ?? i.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
}
