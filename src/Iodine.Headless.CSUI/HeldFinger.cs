using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// What a finger does that stays down on what opens a menu, where <see cref="PlatformConventions.MenuHoldDelay"/> has it: the
/// menu opens under the finger, which slides to an item and chooses it by lifting there.
/// </summary>
internal sealed class HeldFinger
{
    /// <summary>How far a finger may stray and still rest, as UIKit has it.</summary>
    const float Slop = 10;

    readonly Action<PointerKind> _open;
    readonly Ticker _timer;
    Node _on;
    int _id;
    Point _from;
    PointerKind _kind;
    bool _down, _slid, _spent;

    /// <summary>Initializes a finger that rests nowhere yet.</summary>
    /// <param name="open">Opens the menu, given what holds it: called once the finger has rested long enough.</param>
    public HeldFinger(Action<PointerKind> open)
    {
        _open = open;
        _timer = Ticker(Rested);
    }

    /// <summary>Whether the finger that opened the menu is still down.</summary>
    public bool Holds { get; private set; }

    /// <summary>
    /// Has a menu's button keep a finger that holds its menu, so that what is around the button does nothing of its own for
    /// a long press.
    /// </summary>
    public void Keep(Node button)
    {
        if (PlatformConventions.Current.MenuHoldDelay <= TimeSpan.Zero)
        {
            return;
        }

        button.OnLongPress(e =>
        {
            if (!Holds || e.PointerId != _id)
            {
                return false;
            }

            Haptics.Answer(e.Pointer, Haptic.MediumImpact, strength: 0);
            return true;
        });
    }

    /// <summary>A pointer went down on the button: a finger that comes back has done with the menu it held before.</summary>
    public void Lands(int id) => _spent &= id != _id;

    /// <summary>
    /// Whether a click on the button does nothing to the menu: its finger holds the menu, or held one that closed before it
    /// lifted.
    /// </summary>
    public bool Takes(in ClickEvent e) => Holds || _spent && Pointers.Taps(e.Pointer);

    /// <summary>A finger went down on <paramref name="on"/>, which opens the menu.</summary>
    public void Press(Node on, in MouseDownEvent d)
    {
        var wait = PlatformConventions.Current.MenuHoldDelay;
        if (_down || wait <= TimeSpan.Zero)
        {
            return;
        }

        (_on, _id, _from, _kind) = (on, d.PointerId, d.Position, d.Pointer);
        (_down, _slid) = (true, false);
        _timer.Start(InScrollView(on) ? 2 * wait : wait);
    }

    /// <summary>The finger <paramref name="id"/> opened the menu in a way of its own, at <paramref name="at"/>.</summary>
    public void Opened(int id, Point at)
    {
        if (PlatformConventions.Current.MenuHoldDelay <= TimeSpan.Zero)
        {
            return;
        }

        _timer.Stop();
        (_id, _from) = (id, at);
        _slid = false;
        _down = Holds = true;
    }

    /// <summary>A pointer moved. Returns whether it is the finger that opened the menu, and has left where it did.</summary>
    public bool Slides(in WindowPointerEvent e)
    {
        if (!_down || e.PointerId != _id)
        {
            return false;
        }

        if (MathF.Max(MathF.Abs(e.Position.X - _from.X), MathF.Abs(e.Position.Y - _from.Y)) > Slop)
        {
            _timer.Stop();
            _slid = true;
        }

        return Holds && _slid;
    }

    /// <summary>A pointer lifted. Returns whether it chooses what it is over: the finger that opened the menu, after a slide.</summary>
    public bool Lifts(in WindowPointerEvent e)
    {
        if (!_down || e.PointerId != _id)
        {
            return false;
        }

        bool chooses = Holds && _slid && !e.IsCanceled;
        LetGo();
        return chooses;
    }

    /// <summary>Forgets the finger: the menu closed.</summary>
    public void LetGo()
    {
        _timer.Stop();
        _spent |= Holds;
        _down = Holds = false;
        _on = default;
    }

    void Rested()
    {
        if (!_down || !_on.IsAlive || (_on.States & NodeStates.Active) == 0)
        {
            return;
        }

        Holds = true;
        _open(_kind);
    }

    static bool InScrollView(Node node)
    {
        for (var n = node.Parent; n.IsAlive; n = n.Parent)
        {
            ref readonly var style = ref n.Style;
            if (style.OverflowX == Overflow.Scroll || style.OverflowY == Overflow.Scroll)
            {
                return true;
            }
        }

        return false;
    }
}
