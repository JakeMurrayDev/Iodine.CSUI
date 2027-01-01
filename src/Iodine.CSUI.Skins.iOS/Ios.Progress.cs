using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a progress bar, as a <c>UIProgressView</c> draws one: a share of a track filled with the tint.</summary>
    /// <remarks>For work whose length is not known, UIKit has an <see cref="ActivityIndicator"/>.</remarks>
    /// <param name="value">A function that gives the progress, read as a signal.</param>
    /// <param name="min">The value at which nothing is done.</param>
    /// <param name="max">The value at which everything is done.</param>
    /// <returns>The bar's node. It fills a column as any box does, and is 160 points wide where nothing sizes it.</returns>
    public static Node ProgressBar(Func<double> value, double min = 0, double max = 100)
    {
        const float height = 4;
        var progress = new HL.Progress(() => value()) { Min = min, Max = max };
        return progress.Root(progress.Track(Capsule(Div().MinW(160).H(height)).Bg(IosColors.SystemFill).OverflowHidden().Child(
            progress.Indicator(Capsule(Div().H(height)).Bg(static t => t.Accent)))));
    }

    /// <summary>Builds an indicator that turns while work goes on, as a <c>UIActivityIndicatorView</c> draws one.</summary>
    /// <remarks>
    /// It moves twenty times a second on a timer, so it wakes the window only then, and it rests while it is hidden or out of
    /// view. It goes on turning for someone who asks for less motion, as UIKit's does.
    /// </remarks>
    /// <param name="size">The indicator's size: 18, 20 or 37 points across.</param>
    /// <param name="label">What it says to assistive technology.</param>
    /// <returns>The indicator's node.</returns>
    public static Node ActivityIndicator(IosControlSize size = IosControlSize.Medium, string label = "In progress") =>
        Turning(size switch { IosControlSize.Small => 18, IosControlSize.Large => 37, _ => 20 }).TextColor(static t => t.TextMuted)
            .Role(Role.ProgressBar).Label(label);

    /// <summary>Eight spokes in the text's color, in sixteen steps of 50 ms: the odd ones are the second picture, half a spoke on.</summary>
    static Node Turning(float across)
    {
        float picture = across > 30 ? across - 2 : across;
        var step = Signal(0);
        var ticker = Ticker(() => step.Value = (step.Peek() + 1) & 15);
        Node Picture(SvgDocument spokes, int half) => Svg(spokes).Absolute().Left(0).Top(0).Size(picture).AccessibilityHidden()
            .Opacity(() => (step.Value & 1) == half ? 1 : 0).Transform(() => Transform.Rotate((step.Value >> 1) * 45));
        var node = Div().FlexNone().Size(across).Children(Picture(Glyphs.Spokes, 0), Picture(Glyphs.HalfSpokes, 1));
        Effect(() =>
        {
            if (node.IsShowing())
            {
                ticker.Start(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
            }
            else
            {
                ticker.Stop();
            }
        });
        return node;
    }

    /// <summary>Builds a row of dots, one for each page, with the page that shows filled, as a <c>UIPageControl</c> draws one.</summary>
    /// <remarks>
    /// A press beside the filled dot turns one page that way, and a finger that slides along the dots goes through the pages.
    /// Where there is no room for a dot for every page, it shows those around the current one, smaller towards an end that has more.
    /// The dots are white, for a picture under them; over anything else ask for the background.
    /// </remarks>
    /// <param name="page">The signal that holds the current page, from 0. A page there isn't shows the nearest and stays as it is until a person turns one.</param>
    /// <param name="pages">A function that gives how many pages there are, read as a signal. With none the control doesn't show.</param>
    /// <param name="background">Whether the dots lie on a rounded background of their own.</param>
    /// <returns>The control's node, as wide as its dots.</returns>
    public static Node PageControl(Signal<int> page, Func<int> pages, bool background = false)
    {
        const float height = 25.667f, dot = 7.667f, pitch = 17.667f, padding = 19 - dot / 2;
        var control = Capsule(Div().H(height).W(() => pitch * (Pages() - 1) + 2 * padding + dot).MaxW(Length.Fraction(1)).PartHidden(() => pages() <= 0).OverflowHidden()
            .HitOutset(0, (Metrics.Touch - height) / 2));
        if (background)
        {
            control.Bg(static t => IosColors.Theirs ? t.SurfaceRaised : Rgba.Hex(t.IsDark ? 0x1F1F1Fu : 0xF6F6F6u));
        }

        int Pages() => Math.Max(1, pages());
        int Current() => Math.Clamp(page.Value, 0, Pages() - 1);
        int Fits() => Math.Clamp((int)((control.BoundsIn().Width - 2 * padding - dot) / pitch + 1.01f), 1, Pages());
        float Lead() => Math.Max(0, (control.BoundsIn().Width - dot - pitch * (Fits() - 1)) / 2);
        int first = 0, fitted = 0;
        var start = Animated(0f);
        Effect(() =>
        {
            int fits = Fits(), at = Current(), near = Math.Min(2, (fits - 1) / 2);
            if (fits != fitted)
            {
                first = 0;
            }

            first = Math.Clamp(Math.Clamp(first, at - fits + 1 + near, at - near), 0, Pages() - fits);
            if (fits != fitted || Preferences.ReduceMotion)
            {
                fitted = fits;
                start.Set(first);
            }
            else
            {
                start.SpringTo(first, Motion.Slide);
            }
        });
        int onward = Mirrored ? -1 : 1;
        control.For(() => (int[])[.. Enumerable.Range(0, Pages())], index => Div().Absolute().Start(0).Top((height - dot) / 2).Size(dot).Rounded(dot / 2)
            .Bg(t => PageDot(t, index == Current(), background))
            .Transform(() =>
            {
                float place = index - start.Value;
                return Transform.Scale(DotScale(place, Fits(), start.Value > 0.5f, start.Value + Fits() < Pages() - 0.5f)).Then(Transform.Translate(onward * (Lead() + place * pitch), 0));
            }));

        int Last() => Math.Max(1, Untrack(pages)) - 1;

        int Shown() => Math.Clamp(page.Peek(), 0, Last());

        void Turn(int to, PointerKind? pointer)
        {
            to = Math.Clamp(to, 0, Last());
            if (to != page.Peek())
            {
                page.Value = to;
                Haptics.Answer(pointer, Haptic.Selection);
            }
        }

        control.OnClick(e => Turn(Shown() + ((e.LocalPosition.X - Untrack(() => control.BoundsIn().Width) / 2) * onward > 0 ? 1 : -1), e.Pointer));
        control.OnPan(e =>
        {
            if (e.Phase is PanPhase.Began or PanPhase.Changed)
            {
                float x = onward > 0 ? e.LocalPosition.X : Untrack(() => control.BoundsIn().Width) - e.LocalPosition.X;
                Turn((int)MathF.Round((x - Untrack(Lead) - dot / 2) / pitch + start.Peek()), e.Pointer);
            }

            return true;
        }, Orientation.Horizontal);
        control.OnKeyDown(e =>
        {
            int by = e.Key switch { Key.Right => onward, Key.Left => -onward, Key.Up => 1, Key.Down => -1, _ => 0 };
            if (by == 0 || e.Modifiers != Modifiers.None)
            {
                return false;
            }

            Turn(Shown() + by, PointerKind.Keyboard);
            return true;
        });
        return control.Role(Role.Slider).Range(() => new AccessRange(Current() + 1, 1, Pages())).Focusable()
            .OnAccessAction(AccessAction.Increment, _ => Turn(Shown() + 1, null)).OnAccessAction(AccessAction.Decrement, _ => Turn(Shown() - 1, null))
            .AccessValue(text => { text.Append("page "); text.Append(Current() + 1); text.Append(" of "); text.Append(Pages()); });
    }

    /// <summary>UIKit's current dot is white even on its own light background, where it hardly shows: for more contrast it is the text's color there.</summary>
    static Rgba PageDot(Theme theme, bool current, bool background)
    {
        bool strong = IosColors.Strong;
        if (current)
        {
            return background && strong ? theme.Text : Rgba.White;
        }

        return !background ? Rgba.White.WithAlpha(strong ? 0.55f : 0.45f)
            : theme.IsDark ? Rgba.White.WithAlpha(strong ? 0.45f : 0.25f) : Rgba.Black.WithAlpha(strong ? 0.45f : 0.25f);
    }

    /// <summary>A dot's size by its place among those that fit, where there are more beyond: the last is under half as large, the one before it three quarters.</summary>
    static float DotScale(float place, int fits, bool before, bool after)
    {
        float edge = Math.Min(before ? place : float.MaxValue, after ? fits - 1 - place : float.MaxValue);
        return edge >= 2 ? 1 : edge >= 1 ? float.Lerp(0.76f, 1, edge - 1) : edge >= 0 ? float.Lerp(0.446f, 0.76f, edge) : Math.Max(0, 0.446f * (1 + edge));
    }

    /// <summary>Builds a badge: a count or a word on a red capsule, as a tab bar's item has one.</summary>
    /// <remarks>Its text is not read by itself. Say it in the label of what it is on: "Messages, 3 unread".</remarks>
    /// <param name="text">A function that gives the badge's text, read as a signal; while it is empty the badge doesn't show.</param>
    /// <returns>The badge's node.</returns>
    public static Node Badge(Func<string> text) =>
        Capsule(Div().FlexNone().FlexRow().ItemsCenter().JustifyCenter().H(18.333f).MinW(18.333f).Px(4).FixedTextSize().TextSize(12).Tracking(TextSizes.Tracking(12)).Medium())
            .Bg(static t => IosColors.SystemRed(t)).TextColor(static t => Themed.On(IosColors.SystemRed(t))).AccessibilityHidden().Hidden(() => text().Length == 0)
            .Child(Text(text).NoWrap());
}
