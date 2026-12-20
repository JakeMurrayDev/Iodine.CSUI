using Iodine.Headless.CSUI.Components;

using SwipeDirection = Iodine.Headless.CSUI.SwipeDirection;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// The app's toasts, stacked as Base UI's and Sonner's are: the newest in front, those behind it smaller and showing an
/// edge above, all fanned out while the pointer or focus is on them. A toast rises from below the window, and each change
/// of the stack glides from wherever the last one had got to.
/// </summary>
static class Toaster
{
    const float Width = 340, Gap = 10, Peek = 12, Shrink = 0.06f;

    /// <summary>How far below its place a toast starts, and ends: past the window's edge.</summary>
    const float Below = 140;

    /// <summary>Starts at full speed and takes most of its time to settle.</summary>
    static readonly Easing Settle = new(0.22f, 1, 0.36f, 1);

    public static Node Build() => Toast.Viewport(Div().Fixed().Right(16).Bottom(40).W(Width).H(HeightOf), Shown);

    /// <summary>
    /// The newest is first in the list and drawn above the rest. Toasts added together are built newest first, so the order
    /// they are built in doesn't say which is in front.
    /// </summary>
    static int LayerOf()
    {
        var toasts = Toast.Manager!;
        var t = Toast.Current!;
        var list = toasts.List;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == t)
            {
                return list.Count - i;
            }
        }

        return 0;
    }

    /// <summary>
    /// How tall the stack stands: while it is fanned out it holds the gaps too, so a pointer crossing one doesn't fold it.
    /// </summary>
    static Length HeightOf()
    {
        var toasts = Toast.Manager!;
        float tall = 0;
        int count = 0;
        foreach (var t in toasts.List)
        {
            if (!t.Limited && t.Status != TransitionStatus.Ending)
            {
                tall += t.Height;
                count++;
            }
        }

        return count == 0 ? 0 : toasts.Expanded ? tall + (count - 1) * Gap : toasts.FrontmostHeight + (count - 1) * Peek;
    }

    static Node Shown()
    {
        var toasts = Toast.Manager!;
        var t = Toast.Current!;
        bool Folded() => t.Index > 0 && !toasts.Expanded;
        float tall = 0;
        Length Tall()
        {
            float now = Folded() ? toasts.FrontmostHeight : t.Height;
            return tall = now > 0 ? now : tall;
        }

        return Toast.Root(Div().Absolute().Right(0).Bottom(0).W(Width).Rounded(10)
            .Bind(LayerOf, static (n, layer) => n.Overlay(layer, snapToWindow: false))
            .Transform(Place)
            .Opacity(() => t.Status is TransitionStatus.None && !t.Limited ? 1 : 0)
            .Transition(StyleProps.Transform, 500, Settle)
            .Transition(StyleProps.Opacity, 300, Easing.EaseOut)
            .Children(
                Div().Absolute().Left(0).Right(0).Bottom(0).H(Tall).Rounded(10).Border(1).ShadowLg()
                    .Bg(static th => th.SurfaceRaised)
                    .BorderColor(() => t.Swiping ? Themes.Current.Accent : Themes.Current.Border)
                    .Transition(StyleProps.Height, 200, Settle),
                Toast.Content(Div().P(14).FlexCol().Gap(6)
                    .Opacity(() => Folded() ? 0 : 1)
                    .Transition(StyleProps.Opacity, 250, Easing.EaseOut)
                    .Children(
                        Div().Flex().ItemsCenter().Gap(8).Children(
                            Div().Size(8).Rounded(4).Bg(() => TypeColor(t.Type)),
                            Toast.Title().SemiBold().TextSm().Flex1(),
                            Toast.Close(Div().Size(22).Rounded(4).Flex().ItemsCenter().JustifyCenter().Label("Close")
                                .Hover(static s => s.Bg(static th => th.Border)).Child(Text("×").FixedTextSize()))),
                        Toast.Description().TextSm().TextColor(static th => th.TextMuted),
                        Toast.Action().SelfStart().Px(10).MinH(26).Flex().ItemsCenter().Rounded(5).TextSm().Medium()
                            .Bg(static th => th.Accent).TextColor(static th => th.TextOnAccent)))));
    }

    /// <summary>
    /// Where a toast is from the stack's foot. A folded one is up by an edge for each in front of it, and by what it lost
    /// in shrinking about its own foot. One that leaves goes on the way it was swiped, sinks from the front, and fades
    /// where it is from further back.
    /// </summary>
    static Transform Place()
    {
        var toasts = Toast.Manager!;
        var t = Toast.Current!;
        var swipe = t.SwipeMovement;
        if (t.Status == TransitionStatus.Starting)
        {
            return Transform.Translate(0, Below);
        }

        if (t.Status == TransitionStatus.Ending && t.SwipeDirection is null && t.Index == 0)
        {
            return Transform.Translate(0, Below);
        }

        if (t.Status == TransitionStatus.Ending)
        {
            swipe += t.SwipeDirection switch
            {
                SwipeDirection.Right => new Point(Width, 0),
                SwipeDirection.Left => new Point(-Width, 0),
                SwipeDirection.Down => new Point(0, Below),
                SwipeDirection.Up => new Point(0, -Below),
                _ => default,
            };
        }

        if (toasts.Expanded)
        {
            return Transform.Translate(swipe.X, swipe.Y - t.OffsetY - t.Index * Gap);
        }

        float scale = MathF.Max(0, 1 - t.Index * Shrink);
        float up = t.Index * Peek + (1 - scale) * toasts.FrontmostHeight;
        return Transform.Scale(scale).About(0.5f, 1).Then(Transform.Translate(swipe.X, swipe.Y - up));
    }

    static Rgba TypeColor(string? type) => type switch
    {
        "success" => Themes.Current.Success,
        "error" => Themes.Current.Danger,
        "warning" => Themes.Current.Warning,
        "loading" => Themes.Current.TextMuted,
        _ => Themes.Current.Accent,
    };
}
