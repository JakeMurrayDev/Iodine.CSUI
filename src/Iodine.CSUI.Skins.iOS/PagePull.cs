using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>
/// A pull at a page's top that loads it again, as a <c>UIRefreshControl</c> has it. The spinner stands still under the bar and comes
/// out spoke by spoke as the page is pulled off it. Past the threshold the work begins under the finger: the page is given
/// <see cref="Room"/> at its top without moving, so that letting go it springs back to under the spinner.
/// </summary>
internal sealed class PagePull
{
    /// <summary>How high the spinner's zone is, and how far a finger pulls the page before the work begins.</summary>
    public const float Zone = 60, Threshold = 100;

    /// <summary>UIKit's spinner: eight spokes, from 5 points from its middle to 15.</summary>
    const float Across = 30.33f, Spoke = 3.67f, Long = 10.04f, EndMs = 250;

    static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(50);

    readonly Node _scroller;
    readonly Signal<int> _turns = Signal(0);
    readonly Signal<bool> _busy = Signal(false);

    /// <summary>Whether the pull has done its work, and nothing more comes of it until the page is back at its top.</summary>
    readonly Signal<bool> _spent = Signal(false);
    readonly Animated<float> _left = Animated(0f), _swell = Animated(1f);

    public PagePull(Node scroller, Func<Task> work)
    {
        _scroller = scroller;
        Effect(() =>
        {
            var s = scroller.ScrollState();
            if (_spent.Value)
            {
                if (!_busy.Value && s.PulledBy is null && s.Past.Y > -1)
                {
                    _spent.Value = false;
                }
            }
            else if (s.PulledBy is { } by && s.Past.Y <= -Threshold)
            {
                Begin(by);
            }
        });
        Effect(() =>
        {
            if (_turns.Value > 0)
            {
                Spawn(async _ =>
                {
                    try
                    {
                        await work();
                    }
                    finally
                    {
                        End();
                    }
                });
            }
        });
    }

    /// <summary>What the page has at its top while the work goes on, above everything in it.</summary>
    public float Room => _busy.Value ? Zone : 0;

    /// <summary>Begins the work, if it isn't going on: from a pull, a key or VoiceOver.</summary>
    public void Begin(PointerKind? by) => Untrack(() =>
    {
        if (_busy.Peek())
        {
            return;
        }

        bool atTop = _scroller.ScrollOffset.Y <= 0;
        _scroller.KeepShown(Zone);
        (_busy.Value, _spent.Value) = (true, true);
        if (by is null && atTop)
        {
            _scroller.ScrollTo(default, animate: true);
        }

        if (!Preferences.ReduceMotion)
        {
            _swell.SpringOn(1, 14.5f, new(196, 28, 1, 0.002f));
        }

        Haptics.Answer(by, Haptic.LightImpact);
        _scroller.Announce(IosStrings.Refresh);
        _turns.Value++;
    });

    void End()
    {
        if (!_scroller.IsAlive)
        {
            return;
        }

        _scroller.KeepShown(-Zone);
        _busy.Value = false;
        _left.Set(1);
        _left.AnimateTo(0, TimeSpan.FromMilliseconds(EndMs));
    }

    /// <summary>Lets VoiceOver begin the work from a title, and a keyboard with Command-R.</summary>
    public Node Reach(Node title) => title.OnAccessAction(IosStrings.Refresh, () => Begin(null));

    /// <summary>UIKit's opacity at each point of a pull, read from its layers: nothing for 13 points, all of it from 105.</summary>
    static float Seen(float pulled)
    {
        float t = Math.Clamp((pulled - 13) / 92, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>How many spokes are out: one at 20 points, two at 40, four at 60 and all from 80.</summary>
    static float Spokes(float pulled) => pulled <= 0 ? 0 : MathF.Pow(2, (pulled - 20) / 20);

    public Node Spinner()
    {
        var head = Signal(0);
        var ticker = Ticker(() => head.Value = (head.Peek() + 1) & 15);
        bool Turns() => _busy.Value || _left.Value > 0;
        float Pulled() => _spent.Value ? 0 : Math.Max(0, -_scroller.ScrollState().Past.Y);
        Effect(() =>
        {
            if (Turns())
            {
                ticker.Start(s_step, s_step);
            }
            else
            {
                ticker.Stop();
                head.Value = 0;
            }
        });
        var wheel = Div().Relative().FlexNone().Size(Across).Transform(() => Transform.Rotate(head.Value * 22.5f));
        for (int i = 0; i < 8; i++)
        {
            int spoke = i;
            wheel.Child(Ios.Capsule(Div().Absolute().Left((Across - Spoke) / 2).Top(0).W(Spoke).H(Long)).Bg(static t => t.Text.WithAlpha(0.64f))
                .Transform(Transform.Rotate(spoke * 45).About(0.5f, Across / 2 / Long))
                .Opacity(() => Turns() ? 1 - 0.7f * ((8 - spoke) & 7) / 7 : Math.Clamp(Spokes(Pulled()) - spoke, 0, 1)));
        }

        return Div().FlexNone().H(Zone).FlexRow().ItemsCenter().JustifyCenter()
            .Opacity(() => _busy.Value ? 1 : _left.Value > 0 ? _left.Value : Seen(Pulled()))
            .Transform(() => Transform.Scale(_busy.Value ? _swell.Value : _left.Value > 0 ? _left.Value : 1)
                .Then(Transform.Translate(0, _busy.Value ? -_scroller.ScrollState().Offset.Y : 0)))
            .Child(wheel).Hidden(() => !Turns() && Pulled() == 0).Role(Role.ProgressBar).Label(static () => IosStrings.Refresh);
    }
}
