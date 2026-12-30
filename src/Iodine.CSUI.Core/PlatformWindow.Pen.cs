using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    PenTracker? _pen;

    /// <summary>Whether a pen has said something its window hasn't heard, on any window.</summary>
    internal static bool PenWaits { get; set; }

    /// <summary>
    /// Takes an event a tablet's pen makes on a desktop, and has what the pen said before any other event delivered ahead
    /// of it. On iOS UIKit says more of a Pencil than SDL passes on (<see cref="UIKitPen"/>), so SDL's are left there.
    /// </summary>
    /// <returns>Whether the event was a pen's.</returns>
    bool PenSaid(SDL_Event* e)
    {
        if (e->type is < (uint)SDL_EventType.SDL_EVENT_PEN_FIRST or > (uint)SDL_EventType.SDL_EVENT_PEN_LAST)
        {
            FlushPen();
            return false;
        }

        if (OperatingSystem.IsIOS())
        {
            return true;
        }

        var pen = _pen ??= new PenTracker(PenMade);
        pen.Modifiers = SdlInput.Mods(SDL_GetModState());
        ulong moment = e->common.timestamp;
        pen.At(moment, HappenedAt(moment, SDL_GetTicksNS(), Clock.Now));
        switch ((SDL_EventType)e->type)
        {
            case SDL_EventType.SDL_EVENT_PEN_MOTION:
                pen.Move(ToLogical(e->pmotion.x, e->pmotion.y));
                break;
            case SDL_EventType.SDL_EVENT_PEN_AXIS:
                PenAxis(pen, e->paxis.axis, e->paxis.value);
                break;
            case SDL_EventType.SDL_EVENT_PEN_DOWN:
            case SDL_EventType.SDL_EVENT_PEN_UP:
                pen.Move(ToLogical(e->ptouch.x, e->ptouch.y));
                pen.Touch(e->ptouch.down, e->ptouch.eraser);
                break;
            case SDL_EventType.SDL_EVENT_PEN_BUTTON_DOWN:
            case SDL_EventType.SDL_EVENT_PEN_BUTTON_UP:
                pen.Button(e->pbutton.button == 1 ? MouseButton.Right : MouseButton.Middle, e->pbutton.down);
                break;
            case SDL_EventType.SDL_EVENT_PEN_PROXIMITY_OUT:
                pen.Leave();
                break;
        }

        PenWaits |= pen.Waits;
        return true;
    }

    static void PenAxis(PenTracker pen, SDL_PenAxis axis, float value)
    {
        switch (axis)
        {
            case SDL_PenAxis.SDL_PEN_AXIS_PRESSURE:
                pen.Press(value);
                break;
            case SDL_PenAxis.SDL_PEN_AXIS_XTILT:
                pen.Lean(value, null);
                break;
            case SDL_PenAxis.SDL_PEN_AXIS_YTILT:
                pen.Lean(null, value);
                break;
            case SDL_PenAxis.SDL_PEN_AXIS_ROTATION:
                pen.Roll(value);
                break;
            case SDL_PenAxis.SDL_PEN_AXIS_DISTANCE:
                pen.Hover(value);
                break;
        }
    }

    void PenMade(InputEvent e, long when)
    {
        using var time = InputTime.At(when);
        Raise(e);
    }

    internal void FlushPen()
    {
        if (_pen is { Waits: true } pen)
        {
            pen.Flush();
        }
    }

    /// <summary>A Pencil moved, touched, lifted or left, as UIKit tells it.</summary>
    /// <param name="e">The event; a press's click count is counted here.</param>
    /// <param name="when">When it happened, in stopwatch ticks.</param>
    internal void PenCame(InputEvent e, long when)
    {
        _link?.Touched(Clock.Now);
        if (e is MouseDownEvent down)
        {
            e = down with { ClickCount = _penTaps.Down(1, down.Position, when) };
        }
        else if (e is MouseUpEvent up)
        {
            _penTaps.Up(1, up.Position, when, up.IsCanceled);
        }

        PenMade(e, when);
        MainRunLoop.Wake();
    }

    TapCounter _penTaps;

    /// <summary>The modifier keys held now.</summary>
    internal static Modifiers ModifiersNow => SdlInput.Mods(SDL_GetModState());
}
