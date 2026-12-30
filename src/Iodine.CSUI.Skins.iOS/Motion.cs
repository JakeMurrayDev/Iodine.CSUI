using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>How UIKit moves things, read from its layers frame by frame.</summary>
internal static class Motion
{
    /// <summary>The spring of a switch's knob and a segmented control's thumb: it settles in 350 ms and doesn't pass its place.</summary>
    public static readonly SpringOptions Slide = new(435, 41.7f);

    /// <summary>How an alert comes: UIKit's critically damped spring of stiffness 522, which is within 2% of this curve over 350 ms.</summary>
    public static readonly Easing Arrive = new(0.25f, 0.3f, 0.1f, 1);

    public const float ArriveMs = 350;

    /// <summary>A value that springs after another, or jumps to it for someone who asks for less motion.</summary>
    public static Animated<float> Follow(Func<float> target, SpringOptions spring)
    {
        var at = Animated(Untrack(target));
        Effect(() =>
        {
            float to = target();
            if (Preferences.ReduceMotion)
            {
                at.Set(to);
            }
            else
            {
                at.SpringTo(to, spring);
            }
        });
        return at;
    }

    /// <summary>Whether a pointer is down on a node, as a signal, from its press to its release wherever that is.</summary>
    public static Signal<bool> Held(Node node, Func<bool>? disabled)
    {
        var held = Signal(false);
        node.OnMouseDown(e => held.Value = e.Button == MouseButton.Left && !(disabled is not null && Untrack(disabled)));
        node.OnMouseUp(_ => held.Value = false);
        return held;
    }

    /// <summary>
    /// The knob of a switch or a slider, or a segmented control's thumb. Held, it grows and turns to clear glass, so that what it
    /// lies on shows through it bent, as iOS lifts one under a finger. For someone who asks for less motion it stays as it is.
    /// </summary>
    public static Node Lens(Node knob, Func<Theme, Rgba> color, Func<bool> held, float growX, float growY)
    {
        var lifted = Follow(() => held() && !Preferences.ReduceMotion ? 1 : 0, Slide);
        return knob.Bg(t => { var c = color(t); return c.WithAlpha(c.A * (1 - Math.Clamp(lifted.Value, 0, 1))); })
            .Glass(() => lifted.Value > 0.01f ? Iodine.CSUI.Glass.Clear : null)
            .Transform(() =>
            {
                float up = lifted.Value;
                if (up == 0)
                {
                    return Transform.Identity;
                }

                var box = knob.BoundsIn(knob);
                return box.Width <= 0 ? Transform.Identity : Transform.Scale(1 + up * growX / box.Width, 1 + up * growY / box.Height);
            });
    }
}
