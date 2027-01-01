using Iodine.Headless.CSUI;

using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The app's messages, in a column over the window's corner. The Windows skin has no toast, so the look is the app's.</summary>
static class Toaster
{
    public static Node Build(Toasts toasts) =>
        toasts.Viewport(Div().Fixed().Right(16).Bottom(16).W(340).FlexCol().Gap(8), t => Shown(toasts, t));

    static Node Shown(Toasts toasts, Toast t) => toasts.Root(t, Div().FlexCol().Rounded(8).Border(1).ShadowLg()
            .BorderColor(static th => th.Border).Bg(static th => th.SurfaceRaised).TextColor(static th => th.Text).TextSize(14)
            .When(NodeStates.Starting, static s => s.Opacity(0))
            .When(NodeStates.Ending, static s => s.Opacity(0))
            .Transform(() => Transform.Translate(t.SwipeMovement.X, t.SwipeMovement.Y))
            .Transition(StyleProps.Opacity, 167)).Child(
        toasts.Content(t, Div().FlexRow().ItemsStart().Gap(10).Ps(14).Pe(8).Py(10)).Children(
            Div().Size(8).RoundedFull().FlexNone().Mt(12).Bg(th => t.Type switch { "success" => th.Success, "warning" => th.Warning, "error" => th.Danger, _ => th.Accent }),
            Div().FlexCol().Gap(2).Flex1().MinW(0).Py(6).Children(
                toasts.Title(t).SemiBold(),
                Look.Muted(toasts.Description(t))),
            toasts.Action(t, Win.Button(Text(() => t.Action?.Label ?? ""), WinButtonStyle.Standard, null)).Hidden(() => t.Action is null),
            toasts.Close(t, Look.Icon(Look.Cross).AccessibilityHidden(false).P(10).Size(32).Rounded(4).Label("Close").Hover(static s => s.Bg(static th => th.Border)))));
}
