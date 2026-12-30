namespace Iodine.CSUI;

/// <summary>
/// Turns what a tablet's driver says of its pen, a place, a pressure and a lean each on its own, into a window's events:
/// what it says at one moment is one sample, and the samples of moves between two frames come with one move. SDL sends the
/// parts of a moment in an order of their own on each platform, so the touch may come before the pressure it has.
/// </summary>
/// <param name="raise">Delivers an event, with when it happened in stopwatch ticks.</param>
internal sealed class PenTracker(Action<InputEvent, long> raise)
{
    private const float Unsaid = 0.5f;

    private readonly PenInput _input = new();
    private TapCounter _taps;
    private PenSample _now = new(default, 0);
    private float _tiltX, _tiltY;
    private float _pressure = -1;
    private ulong _moment;
    private long _when;
    private bool _changed, _touches, _touched, _near;
    private int _pressed = -1;

    /// <summary>Gets or sets the modifier keys held, for the events to come.</summary>
    /// <value>The modifiers.</value>
    public Modifiers Modifiers { get; set; }

    /// <summary>Gets a value indicating whether something said has not been delivered yet.</summary>
    /// <value><see langword="true"/> until <see cref="Flush"/>.</value>
    public bool Waits => _changed || _input.Samples.Length > 0;

    /// <summary>The driver says something of a moment. The moments before it are over.</summary>
    /// <param name="moment">The driver's own time of it, which what belongs together shares.</param>
    /// <param name="when">When it was, in stopwatch ticks.</param>
    public void At(ulong moment, long when)
    {
        if (_changed && moment != _moment)
        {
            Settle();
        }

        (_moment, _when) = (moment, when);
    }

    /// <summary>The pen is at a place.</summary>
    public void Move(Point at)
    {
        _now = _now with { Position = at };
        _near = _changed = true;
    }

    /// <summary>The pen presses this hard, from 0 to 1.</summary>
    public void Press(float pressure)
    {
        _pressure = Math.Clamp(pressure, 0, 1);
        _changed = true;
    }

    /// <summary>The pen leans this far to the right, or toward the bottom, in degrees.</summary>
    public void Lean(float? x, float? y)
    {
        (_tiltX, _tiltY) = (x ?? _tiltX, y ?? _tiltY);
        var (altitude, azimuth) = PenAngles.FromTilt(_tiltX, _tiltY);
        _now = _now with { Altitude = altitude, Azimuth = azimuth };
        _changed = true;
    }

    /// <summary>The pen is turned this far about its length, in degrees.</summary>
    public void Roll(float degrees)
    {
        _now = _now with { Roll = degrees };
        _changed = true;
    }

    /// <summary>The pen is this far from the tablet, from 0 to 1.</summary>
    public void Hover(float distance)
    {
        _now = _now with { Distance = Math.Clamp(distance, 0, 1) };
        _changed = true;
    }

    /// <summary>The pen touches the tablet, or lifts.</summary>
    /// <param name="down">Whether it touches.</param>
    /// <param name="eraser">Whether with its other end.</param>
    public void Touch(bool down, bool eraser)
    {
        if (down == _touched)
        {
            return;
        }

        if (down)
        {
            Flush();
            _near = true;
            _input.IsEraser = eraser;
        }
        else
        {
            Moved();
        }

        (_touched, _changed) = (down, true);
    }

    /// <summary>A button on the pen's side goes down or comes up: it is the mouse's button, where the pen is.</summary>
    public void Button(MouseButton button, bool down)
    {
        Flush();
        _input.Add(Sample());
        Deliver(down
            ? new MouseDownEvent(_now.Position, button, Modifiers, 1, PointerKind.Pen) { Pen = _input }
            : new MouseUpEvent(_now.Position, button, Modifiers, PointerKind.Pen) { Pen = _input });
        _pressed = down ? (int)button : -1;
    }

    /// <summary>The pen goes too far from the tablet to be seen.</summary>
    public void Leave()
    {
        Flush();
        if (_touches)
        {
            _touched = false;
            Lift(canceled: true);
        }

        if (_pressed >= 0)
        {
            Button((MouseButton)_pressed, down: false);
        }

        _near = _changed = false;
        _input.IsEraser = false;
        raise(new PointerLeaveEvent(), _when);
    }

    /// <summary>Delivers what has been said so far.</summary>
    public void Flush()
    {
        if (_changed)
        {
            Settle();
        }

        Moved();
    }

    private void Moved()
    {
        if (_input.Samples.Length > 0)
        {
            Deliver(new MouseMoveEvent(_input.Latest.Position, Modifiers, PointerKind.Pen) { Pen = _input });
        }
    }

    /// <summary>A moment is over: it is a sample of a move, or the pen touched or lifted there.</summary>
    private void Settle()
    {
        _changed = false;
        if (_touched == _touches)
        {
            if (_near)
            {
                _input.Add(Sample());
            }

            return;
        }

        Moved();
        if (!_touched)
        {
            Lift(canceled: false);
            return;
        }

        _touches = true;
        int count = _taps.Down(1, _now.Position, _when);
        _input.Add(Sample());
        Deliver(new MouseDownEvent(_now.Position, MouseButton.Left, Modifiers, count, PointerKind.Pen) { Pen = _input });
    }

    private void Lift(bool canceled)
    {
        _touches = false;
        _taps.Up(1, _now.Position, _when, canceled);
        _input.Add(Sample());
        Deliver(new MouseUpEvent(_now.Position, MouseButton.Left, Modifiers, PointerKind.Pen) { Pen = _input, IsCanceled = canceled });
    }

    private PenSample Sample() => _now with
    {
        Pressure = !_touches ? 0 : _pressure < 0 ? Unsaid : _pressure,
        Distance = _touches ? 0 : _now.Distance,
        Timestamp = _when,
    };

    private void Deliver(InputEvent e)
    {
        try { raise(e, _when); }
        finally { _input.Clear(); }
    }
}
