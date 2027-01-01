using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    const float ToastWidth = 364, ToastGap = 12, ToastMargin = 16;

    /// <summary>Builds the place an app's messages show in, drawn as Windows 11 draws its notifications: a stack of panels in the window's bottom corner, the newest at the bottom.</summary>
    /// <remarks>
    /// <para>Put it anywhere in the window once; it takes no space. Then show a message from any code on the UI thread:</para>
    /// <code>
    /// var toasts = new Toasts();
    /// Div().Children(Page(), Win.Toasts(toasts));
    /// toasts.Add(new ToastOptions { Title = "Saved", Type = "success", Action = new ToastAction("Undo", Undo) });
    /// </code>
    /// <para>The toast's <see cref="HL.ToastOptions.Type"/> picks the mark before its title, as an <see cref="InfoBar"/>'s
    /// severity does: <c>"success"</c>, <c>"warning"</c>, <c>"error"</c>, a turning ring for <c>"loading"</c>, and the
    /// informational one for any other. A toast has a button for its action and one that closes it, and is swiped toward
    /// the window's edge to close it. How long it stays and how many show at once are the manager's
    /// <see cref="HL.Toasts.Timeout"/> and <see cref="HL.Toasts.Limit"/>.</para>
    /// <para>It slides in from the window's edge and out again, and the others glide to their new place. Where the person
    /// asked for less motion (<see cref="Preferences.ReduceMotion"/>), it fades where it is.</para>
    /// </remarks>
    /// <param name="toasts">The manager that holds the messages.</param>
    /// <returns>The node the messages show in.</returns>
    public static Node Toasts(HL.Toasts toasts) =>
        toasts.Viewport(Div().Fixed().End(ToastMargin).Bottom(ToastMargin).W(ToastWidth).H(() => HeightOf(toasts)), toast => Toast(toasts, toast));

    /// <summary>How tall the stack is with the gaps in it, so that a pointer that crosses one is still on the stack.</summary>
    static Length HeightOf(HL.Toasts toasts)
    {
        float tall = 0;
        var list = toasts.List;
        for (int i = 0; i < list.Count; i++)
        {
            if (!list[i].Limited && list[i].Status != TransitionStatus.Ending)
            {
                tall += list[i].Height + (tall > 0 ? ToastGap : 0);
            }
        }

        return tall;
    }

    static Node Toast(HL.Toasts toasts, HL.Toast toast)
    {
        bool mirrored = Mirrored;
        var panel = PopupSurface().Absolute().Start(0).Bottom(0).W(ToastWidth)
            .Opacity(() => toast.Status is TransitionStatus.None && !toast.Limited ? 1 : 0)
            .Transform(() => PlaceOf(toast, mirrored))
            .Transition(StyleProps.Opacity, 167, Easing.Linear)
            .Transition(StyleProps.Transform, 333, s_settle);
        return toasts.Root(toast, panel, mirrored ? s_toLeft : s_toRight).Child(
            toasts.Content(toast, Div().FlexRow().ItemsStart().Ps(15)).Children(
                Div().H(46).W(16).FlexNone().Me(14).FlexRow().ItemsCenter()
                    .Show(() => toast.Type ?? "", static type => type == "loading" ? ProgressRing(size: 16) : Mark(SeverityOf(type))),
                Div().FlexCol().Flex1().MinW(0).Gap(2).Py(13).Children(
                    toasts.Title(toast).SemiBold(),
                    toasts.Description(toast),
                    toasts.Action(toast, Button(Text(() => toast.Action?.Label ?? ""), WinButtonStyle.Standard, null)).SelfStart().Mt(10)),
                toasts.Close(toast, Button(Glyph(Glyphs.Close), WinButtonStyle.Subtle, null).Label("Close").Size(38).Px(0).M(4).FlexNone())));
    }

    static readonly HL.SwipeDirection[] s_toLeft = [HL.SwipeDirection.Left], s_toRight = [HL.SwipeDirection.Right];

    /// <summary>A toast's place over those in front of it: past the window's edge as it comes and goes, and where a swipe has it.</summary>
    static Transform PlaceOf(HL.Toast toast, bool mirrored)
    {
        float aside = toast.SwipeMovement.X;
        if (toast.Status != TransitionStatus.None && !Preferences.ReduceMotion)
        {
            aside = mirrored ? -ToastWidth - ToastMargin : ToastWidth + ToastMargin;
        }

        return Transform.Translate(aside, -toast.OffsetY - toast.Index * ToastGap);
    }

    static WinSeverity SeverityOf(string type) => type switch
    {
        "success" => WinSeverity.Success,
        "warning" => WinSeverity.Warning,
        "error" => WinSeverity.Error,
        _ => WinSeverity.Informational,
    };
}
