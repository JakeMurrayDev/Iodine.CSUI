using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Gives a node a tooltip, as WinUI draws one: a small label over it after the pointer rests on it.</summary>
    /// <remarks>
    /// It opens after the platform's delay, or at once when the node takes focus from the keyboard, and closes as the
    /// pointer leaves. The tooltip adds nothing for assistive technology: name the node itself.
    /// </remarks>
    /// <param name="trigger">The node the tooltip is for.</param>
    /// <param name="text">What the tooltip says.</param>
    /// <returns>A node holding the trigger and its tooltip, to place where the trigger would go.</returns>
    public static Node ToolTip(Node trigger, string text)
    {
        var tip = new HL.Tooltip();
        return Div().FlexRow().Children(
            tip.Trigger(trigger),
            tip.Portal(() => tip.Positioner(Div(), new PositionerOptions { Side = Side.Top, SideOffset = 6 }).Child(
                Appear(tip.Popup(Div().MaxW(320).Px(9).Pt(6).Pb(8).Rounded(4).TextSize(12).TextColor(static t => t.Text).Bg(WinColors.Popup).Border(1)
                    .BorderColor(WinColors.PopupEdge).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 4), 8, 0))
                    .Child(Text(text))), () => tip.Status, 1))));
    }

    /// <summary>Gives a node a flyout, as WinUI draws one: a rounded panel beside the node while it is open.</summary>
    /// <remarks>
    /// Pressing the trigger opens and closes it. Open, it takes focus, and gives it back to the trigger as it closes;
    /// Escape, a click outside and focus leaving close it.
    /// </remarks>
    /// <param name="trigger">The node that opens the flyout.</param>
    /// <param name="content">Builds what the flyout holds, the first time it opens.</param>
    /// <param name="side">Which side of the trigger the flyout opens on, where it has room.</param>
    /// <param name="open">The signal that holds whether the flyout is open; <see langword="null"/> for one of its own.</param>
    /// <returns>A node holding the trigger and its flyout, to place where the trigger would go.</returns>
    public static Node Flyout(Node trigger, Func<Node> content, Side side = Side.Top, Signal<bool>? open = null)
    {
        var popover = open is null ? new HL.Popover() : new HL.Popover(open);
        return Div().FlexRow().Children(
            popover.Trigger(trigger),
            popover.Portal(() => popover.Positioner(Div(), new PositionerOptions { Side = side, SideOffset = 4 }).Child(
                Appear(popover.Popup(PopupSurface().MinW(96).MaxW(456).Px(16).Pt(15).Pb(17).Child(content())), () => popover.Status, 0.98f))));
    }

    /// <summary>Builds a content dialog that says something, as WinUI draws one: a panel over the dimmed window with a title, its message, and buttons of one width that answer it.</summary>
    /// <remarks>
    /// The dialog holds the window while it is open: focus stays in it, and the rest of the window takes no pointer input.
    /// Pressing any of its buttons runs what the button does and closes it. Enter presses the default button, which has
    /// focus as the dialog opens; Escape does what the last button does. A click outside does nothing.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="message">What the dialog says under its title, which describes it to assistive technology.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, string message, ReadOnlySpan<WinDialogButton> buttons) =>
        ContentDialog(open, title, () => message, buttons);

    /// <summary>Builds a content dialog whose message is worked out as it opens, such as one that says what went wrong or names what will be deleted.</summary>
    /// <remarks>It behaves and looks as the dialog <see cref="ContentDialog(Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/> builds.</remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="message">A function that gives what the dialog says under its title, read as a signal.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, Func<string> message, ReadOnlySpan<WinDialogButton> buttons) =>
        Dialog(open, title, dialog => dialog.Description(Text(message)), buttons, defaultFirst: true);

    /// <summary>Builds a content dialog that asks for something, holding whatever the app puts in it, as WinUI draws one.</summary>
    /// <remarks>
    /// It behaves and looks as the dialog <see cref="ContentDialog(Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/>
    /// builds, but opens with focus on the first thing in its content that takes it.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="content">Builds what the dialog holds under its title, each time it opens.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, Func<Node> content, ReadOnlySpan<WinDialogButton> buttons) =>
        Dialog(open, title, _ => content(), buttons, defaultFirst: false);

    static Node Dialog(Signal<bool> open, string title, Func<HL.Dialog, Node> content, ReadOnlySpan<WinDialogButton> buttons, bool defaultFirst)
    {
        if (buttons.Length is 0 or > 3)
        {
            throw new ArgumentException("Iodine: A content dialog has from one to three buttons.", nameof(buttons));
        }

        var answers = buttons.ToArray();
        Node first = default;
        var dialog = new HL.Dialog(open)
        {
            DisablePointerDismissal = true,
            InitialFocus = defaultFirst && Array.Exists(answers, static a => a.IsDefault) ? _ => first : null,
            OnChange = (show, ref details) =>
            {
                if (!show && details.Reason == ChangeReason.EscapeKey)
                {
                    answers[^1].Pressed?.Invoke();
                }
            },
        };
        return dialog.Portal(() =>
        {
            var row = Div().FlexRow().Gap(8).P(24).BorderT(1).BorderColor(WinColors.CardEdge);
            if (answers.Length == 1)
            {
                row.Child(Div().Flex1());
            }

            foreach (var answer in answers)
            {
                var button = Button(answer.Title, answer.IsDefault ? WinButtonStyle.Accent : WinButtonStyle.Standard).Flex1().MinW(0);
                if (answer.IsDefault)
                {
                    first = button.DefaultButton();
                }

                if (answer.Pressed is { } pressed)
                {
                    button.OnClick(_ => pressed());
                }

                row.Child(dialog.Close(button));
            }

            return Div().Children(
                dialog.Backdrop(Div().Bg(static t => t.Overlay)),
                dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().P(24).Child(
                    Appear(dialog.Popup(Div().MinW(320).MaxW(548).MinH(184).MaxH(756).FlexCol().Rounded(8).OverflowHidden()
                        .Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(14)
                        .Border(1).BorderColor(WinColors.DialogEdge).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 32), 64, 0))
                        .Children(
                            Div().FlexCol().FlexGrow().FlexShrink(1).MinH(0).P(24).Gap(12).OverflowYScroll().Bg(WinColors.DialogTop).Children(
                                dialog.Title(Text(title).TextSize(20).Leading(1.4f).SemiBold()),
                                content(dialog)),
                            row.FlexNone())), () => dialog.Status, 1.05f))));
        });
    }

    /// <summary>Builds an info bar, as WinUI draws one: a message across the page, tinted by what kind it is, that stays until it is closed.</summary>
    /// <remarks>It is read out as it appears: at once for a warning or an error, and when the person is idle otherwise.</remarks>
    /// <param name="open">The signal that holds whether the bar shows; its close button turns it off.</param>
    /// <param name="title">What the bar is about, in bold.</param>
    /// <param name="message">What it says.</param>
    /// <param name="severity">What kind of thing it says.</param>
    /// <param name="action">Builds a button or a link beside the message; <see langword="null"/> for none.</param>
    /// <param name="closable">Whether the bar has a close button.</param>
    /// <returns>A node holding the bar while it shows, which fills a column.</returns>
    public static Node InfoBar(Signal<bool> open, string title, string message, WinSeverity severity = WinSeverity.Informational,
        Func<Node>? action = null, bool closable = true) =>
        Div().FlexCol().Show(() => open.Value, () =>
        {
            var said = Div().FlexRow().FlexWrap().ItemsCenter().Flex1().MinW(0).GapX(12).GapY(4).Py(13).Children(
                Text(title).SemiBold().FlexShrink(1), Text(message).FlexShrink(1));
            if (action is not null)
            {
                said.Child(Div().FlexNone().My(-6).Child(action()));
            }

            var bar = Div().FlexRow().ItemsStart().MinH(48).Ps(15).Rounded(4).Border(1).BorderColor(WinColors.CardEdge)
                .Bg(t => WinColors.Severity(t, severity)).TextColor(static t => t.Text)
                .Children(
                    Div().H(46).FlexNone().Me(14).FlexRow().ItemsCenter().Child(Div().Size(16).RoundedFull().FlexRow().ItemsCenter().JustifyCenter()
                        .Bg(t => WinColors.SeverityIcon(t, severity)).TextColor(WinColors.Inverse)
                        .Child(Glyph(severity switch
                        {
                            WinSeverity.Success => Glyphs.Check,
                            WinSeverity.Warning => Glyphs.Alert,
                            WinSeverity.Error => Glyphs.Close,
                            _ => Glyphs.Info,
                        }, 10))),
                    said);
            if (closable)
            {
                bar.Child(Button(Glyph(Glyphs.Close), WinButtonStyle.Subtle, null).Label("Close").Size(38).Px(0).M(4).FlexNone()
                    .OnClick(_ => open.Value = false));
            }

            return bar.Live(severity is WinSeverity.Warning or WinSeverity.Error ? LiveRegion.Assertive : LiveRegion.Polite);
        });

    static Node Appear(Node node, Func<TransitionStatus> status, float scale) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0)
            .Transform(() => status() is TransitionStatus.None ? Transform.Identity : Transform.Scale(scale))
            .Transition(StyleProps.Opacity, 83, Easing.Linear)
            .Transition(StyleProps.Transform, 167, s_settle);
}
