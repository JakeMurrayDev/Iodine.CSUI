using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    UIKitScroll? _scroll;

    /// <summary>Has a window on iOS hear what UIKit says beyond SDL: a trackpad's and a wheel's scrolling.</summary>
    void HearUIKit(IntPtr uiWindow)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var view = ObjC.Send(ObjC.Send(uiWindow, "rootViewController"), "view");
            _scroll = new UIKitScroll(this, view);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>A place UIKit gives in a window's view, in logical pixels.</summary>
    Point ToLogical(ObjC.CGPoint at) => ToLogical((float)at.X, (float)at.Y);

    /// <summary>A trackpad or a wheel scrolled, as UIKit tells it. A wheel's notch says nothing when it ends.</summary>
    /// <param name="at">
    /// Where the pointer is, in UIKit's points, or null if that isn't known. UIKit's own answer is off by the first few points
    /// of the scroll, so the pointer's last place is taken where it is as near.
    /// </param>
    /// <param name="by">How far the content moves.</param>
    /// <param name="speed">How fast it moves as the fingers lift, in points a second.</param>
    /// <param name="phase">Where in the gesture it comes.</param>
    /// <param name="precise">Whether it comes from a trackpad.</param>
    internal void Scrolled(ObjC.CGPoint? at, ObjC.CGPoint by, ObjC.CGPoint speed, ScrollPhase phase, bool precise)
    {
        var delta = ToLogical(by);
        if (!precise && delta == default)
        {
            return;
        }

        const float Near = 24;
        float x, y;
        SDL_GetMouseState(&x, &y);
        var position = at is { } told && (Math.Abs(told.X - x) > Near || Math.Abs(told.Y - y) > Near) ? ToLogical(told) : ToLogical(x, y);
        _link?.Touched(Clock.Now);
        var mods = SdlInput.Mods(SDL_GetModState());
        if (phase == ScrollPhase.Ended && precise && delta != default)
        {
            Raise(new ScrollWheelEvent(position, delta, mods, precise) { Phase = ScrollPhase.Changed });
            delta = default;
        }

        Raise(new ScrollWheelEvent(position, delta, mods, precise) { Phase = precise ? phase : ScrollPhase.None, Velocity = ToLogical(speed) });
        MainRunLoop.Wake();
    }
}
