using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Gives a node a tooltip, as AppKit draws one: a small label under it after the pointer rests on it.</summary>
    /// <remarks>
    /// It opens after the platform's delay, or at once when the node takes focus from the keyboard, and closes as the
    /// pointer leaves. The tooltip adds nothing for assistive technology: name the node itself.
    /// </remarks>
    /// <param name="trigger">The node the tooltip is for.</param>
    /// <param name="text">What the tooltip says.</param>
    /// <returns>A node holding the trigger and its tooltip, to place where the trigger would go.</returns>
    public static Node Tooltip(Node trigger, string text)
    {
        var tip = new HL.Tooltip();
        return Div().FlexRow().Children(
            tip.Trigger(trigger),
            tip.Portal(() => tip.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, SideOffset = 4 }).Child(
                Appear(tip.Popup(Div().MaxW(300).Px(7).Py(3).Rounded(5).FixedTextSize().TextSize(11).Bg(MacColors.Tooltip).Border(1)
                    .BorderColor(static t => t.Border).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.18f), new Point(0, 2), 6, 0))
                    .Child(Text(text))), () => tip.Status, 0.98f))));
    }

    /// <summary>Gives a node a popover, as AppKit draws one: a rounded panel with an arrow, beside the node while it is open.</summary>
    /// <remarks>
    /// Pressing the trigger opens and closes it. Open, it takes focus, and gives it back to the trigger as it closes;
    /// Escape, a click outside and focus leaving close it.
    /// </remarks>
    /// <param name="trigger">The node that opens the popover.</param>
    /// <param name="content">Builds what the popover holds, the first time it opens.</param>
    /// <param name="side">Which side of the trigger the popover opens on.</param>
    /// <param name="open">The signal that holds whether the popover is open; <see langword="null"/> for one of its own.</param>
    /// <returns>A node holding the trigger and its popover, to place where the trigger would go.</returns>
    public static Node Popover(Node trigger, Func<Node> content, Side side = Side.Bottom, Signal<bool>? open = null)
    {
        var popover = open is null ? new HL.Popover() : new HL.Popover(open);
        return Div().FlexRow().Children(
            popover.Trigger(trigger),
            popover.Portal(() => popover.Positioner(Div(), new PositionerOptions { Side = side, SideOffset = 10, ArrowPadding = 15 }).Child(
                Appear(popover.Popup(Div().FlexCol().P(14).Rounded(12).Bg(MacColors.Popover).Border(1).BorderColor(static t => t.Border)
                    .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.22f), new Point(0, 6), 18, 0))
                    .Children(
                        Outside(popover.Arrow(Div().Size(ArrowSize).Bg(MacColors.Popover).BorderT(1).BorderL(1).BorderColor(static t => t.Border)), () => popover.Placement),
                        content())), () => popover.Status, 0.95f))));
    }

    /// <summary>Builds an alert, as AppKit draws one: a panel over the window with a bold title, its message, and buttons that answer it.</summary>
    /// <remarks>
    /// The alert holds the window while it is open: focus stays in it, and the rest of the window takes no pointer
    /// input. Pressing any of its buttons runs what the button does and closes it; Return presses its default button,
    /// Escape its cancel button, and without a cancel button Escape does nothing, as in AppKit. Two buttons sit side by
    /// side, more stack, as AppKit lays them out.
    /// </remarks>
    /// <param name="open">The signal that holds whether the alert shows; set it to show the alert.</param>
    /// <param name="title">The alert's title, which names it to assistive technology.</param>
    /// <param name="message">What the alert says under its title, which describes it to assistive technology.</param>
    /// <param name="buttons">The alert's buttons, in the order AppKit shows them: the default button first.</param>
    /// <returns>The alert's node, to place anywhere in the window; it takes no space.</returns>
    public static Node Alert(Signal<bool> open, string title, string message, ReadOnlySpan<MacAlertButton> buttons) =>
        Alert(open, title, () => message, buttons);

    /// <summary>Builds an alert whose message is worked out as it opens, such as one that says what went wrong or names what will be deleted.</summary>
    /// <remarks>It behaves and looks as the alert <see cref="Alert(Signal{bool}, string, string, ReadOnlySpan{MacAlertButton})"/> builds.</remarks>
    /// <param name="open">The signal that holds whether the alert shows; set it to show the alert.</param>
    /// <param name="title">The alert's title, which names it to assistive technology.</param>
    /// <param name="message">A function that gives what the alert says under its title, read as a signal.</param>
    /// <param name="buttons">The alert's buttons, in the order AppKit shows them: the default button first.</param>
    /// <returns>The alert's node, to place anywhere in the window; it takes no space.</returns>
    public static Node Alert(Signal<bool> open, string title, Func<string> message, ReadOnlySpan<MacAlertButton> buttons)
    {
        var answers = buttons.ToArray();
        MacAlertButton? cancel = null;
        foreach (var answer in answers)
        {
            if (answer.Role == MacButtonRole.Cancel)
            {
                cancel = answer;
            }
        }

        var alert = new HL.AlertDialog(open)
        {
            OnChange = (show, ref details) =>
            {
                if (show || details.Reason != ChangeReason.EscapeKey)
                {
                    return;
                }

                if (cancel is null)
                {
                    details.Cancel();
                }
                else
                {
                    cancel.Pressed?.Invoke();
                }
            },
        };
        return alert.Portal(() =>
        {
            var row = answers.Length > 2 ? Div().FlexCol().Gap(8) : Div().FlexRow().Gap(8);
            for (int i = answers.Length - 1; i >= 0; i--)
            {
                var answer = answers[answers.Length > 2 ? answers.Length - 1 - i : i];
                var button = Button(answer.Title, answer.Role).Flex1();
                if (answer.Pressed is { } pressed)
                {
                    button.OnClick(_ => pressed());
                }

                row.Child(alert.Close(button));
            }

            return Div().Children(
                alert.Backdrop(Div().Bg(static t => t.Overlay)),
                alert.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().Child(
                    Appear(alert.Popup(Div().W(260).FixedTextSize().FlexCol().ItemsCenter().Gap(6).P(18).Rounded(16).Bg(MacColors.Panel)
                        .Border(1).BorderColor(static t => t.Border).TextColor(static t => t.Text)
                        .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.3f), new Point(0, 10), 30, 0))
                        .Children(
                            alert.Title(Text(title).TextSize(13).Bold().TextCenter()),
                            alert.Description(Text(message).TextSize(11).TextCenter()),
                            Div().H(10),
                            row.WFull())), () => alert.Status, 0.96f))));
        });
    }

    const float ArrowSize = 12;

    /// <summary>
    /// Puts a popover's arrow, a square whose top and left sides have the panel's border, half out of the edge facing the
    /// trigger, turned so that the corner between them points at it; the popover places it along the edge.
    /// </summary>
    static Node Outside(Node arrow, Func<AnchorPlacement> placement) => arrow.Bind(placement, static (n, at) =>
    {
        const float across = -ArrowSize / 2 - 1;
        var side = at.PhysicalSide;
        n.Bottom(side == Side.Top ? across : float.NaN).Right(side == Side.Left ? across : float.NaN);
        if (side == Side.Bottom)
        {
            n.Top(across);
        }
        else if (side == Side.Right)
        {
            n.Left(across);
        }

        n.Transform(Transform.Rotate(side switch { Side.Top => 225, Side.Left => 135, Side.Right => -45, _ => 45 }));
    });

    static Node Appear(Node node, Func<TransitionStatus> status, float scale) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0)
            .Transform(() => status() is TransitionStatus.None ? Transform.Identity : Transform.Scale(scale))
            .Transition(StyleProps.Opacity | StyleProps.Transform, 120, Easing.EaseOut);
}
