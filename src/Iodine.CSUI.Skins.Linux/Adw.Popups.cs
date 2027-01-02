using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Gives a node a tooltip, as libadwaita draws one: a small dark label under it after the pointer rests on it.</summary>
    /// <remarks>
    /// It opens after the platform's delay, or at once when the node takes focus from the keyboard, and closes as the
    /// pointer leaves. The tooltip adds nothing for assistive technology: name the node itself.
    /// </remarks>
    /// <param name="trigger">The node the tooltip is for.</param>
    /// <param name="text">What the tooltip says.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node Tooltip(Node trigger, string text) => trigger.Tooltip(s_tooltip, text);

    static readonly TooltipStyle s_tooltip = new(static tip =>
        Div().MaxW(320).Px(10).Py(6).Rounded(9).TextSize(TextSize).TextColor(Rgba.White).Bg(AdwColors.Tooltip)
            .Border(1).BorderColor(Rgba.White.WithAlpha(0.1f)).Child(Text(() => tip.Text)))
    {
        Place = new PositionerOptions { Side = Side.Bottom, SideOffset = 6 },
    };

    /// <summary>Gives a node a popover, as libadwaita draws one: a rounded panel with an arrow, beside the node while it is open.</summary>
    /// <remarks>
    /// Pressing the trigger opens and closes it. Open, it takes focus, and gives it back to the trigger as it closes;
    /// Escape, a click outside and focus leaving close it.
    /// </remarks>
    /// <param name="trigger">The node that opens the popover.</param>
    /// <param name="content">Builds what the popover holds, each time it opens.</param>
    /// <param name="side">Which side of the trigger the popover opens on, where it has room.</param>
    /// <param name="open">The signal that holds whether the popover is open; <see langword="null"/> for one of its own.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node Popover(Node trigger, Func<Node> content, Side side = Side.Bottom, Signal<bool>? open = null)
    {
        var popover = open is null ? new HL.Popover() : new HL.Popover(open);
        return popover.Trigger(trigger).FollowedBy(
            popover.Portal(() => popover.Positioner(Div(), new PositionerOptions { Side = side, SideOffset = ArrowRoom }).Child(
                popover.Popup(PopupSurface().P(8).Children(Outside(popover.Arrow(Arrow()), () => popover.Placement), content())))));
    }

    /// <summary>Builds an alert dialog that says something, as libadwaita draws one: a panel over the dimmed window with a centered heading, its message, and buttons that answer it.</summary>
    /// <remarks>
    /// The dialog holds the window while it is open: focus stays in it, and the rest of the window takes no pointer input.
    /// Pressing any of its buttons runs what the response does and closes it. Enter gives the default response, which has
    /// focus as the dialog opens; Escape gives the first one. A click outside does nothing. The buttons are side by side
    /// where their titles have room, and otherwise one over the other, the last response at the top.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="heading">The dialog's heading, which names it to assistive technology.</param>
    /// <param name="body">What the dialog says under its heading, which describes it to assistive technology.</param>
    /// <param name="responses">The ways to answer, in the order GNOME shows them: the one that leaves things as they are first, and what the dialog is for last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node AlertDialog(Signal<bool> open, string heading, string body, ReadOnlySpan<AdwResponse> responses) =>
        Dialog(open, _ => Text(heading), dialog => dialog.Description(Body(Text(body))), responses, defaultFirst: true);

    /// <summary>Builds an alert dialog whose message is worked out while it is open, such as one that says what went wrong or names what will be deleted.</summary>
    /// <remarks>
    /// It behaves and looks as the dialog <see cref="AlertDialog(Signal{bool}, string, string, ReadOnlySpan{AdwResponse})"/>
    /// builds. As it closes it keeps the message it had.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="heading">The dialog's heading, which names it to assistive technology.</param>
    /// <param name="body">A function that gives what the dialog says under its heading, read as a signal.</param>
    /// <param name="responses">The ways to answer, in the order GNOME shows them: the one that leaves things as they are first, and what the dialog is for last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node AlertDialog(Signal<bool> open, string heading, Func<string> body, ReadOnlySpan<AdwResponse> responses)
    {
        Func<string>? said = null;
        return Dialog(open, _ => Text(heading), dialog => dialog.Description(Body(Text(said ??= dialog.WhileOpen(body)))), responses, defaultFirst: true);
    }

    /// <summary>Builds an alert dialog that is open while there is something for it to be about, such as an error or the files to delete.</summary>
    /// <remarks>
    /// <para>The app keeps the value alone, and no flag beside it. Setting the signal shows the dialog, and the signal is
    /// cleared as the dialog closes, just before its response does what it does with the value. Clearing the signal closes the
    /// dialog. As it closes, the dialog keeps the words it had. Where a response sets a value, as one that tries again and
    /// fails does, the dialog stays open with that, even if it equals the one before.</para>
    /// <code>
    /// Adw.AlertDialog(discarding, files =&gt; $"Discard {files.Count} changes?", _ =&gt; "You can't undo this.", [
    ///     new("Cancel"),
    ///     new("Discard", files =&gt; repository.Discard(files), AdwButtonStyle.Destructive)])
    /// </code>
    /// <para>It otherwise behaves and looks as the dialog
    /// <see cref="AlertDialog(Signal{bool}, string, string, ReadOnlySpan{AdwResponse})"/> builds. For a popover, or a dialog
    /// with content of the app's own, see <see cref="PopupSubject{T}"/>.</para>
    /// </remarks>
    /// <typeparam name="T">The type of what the dialog is about.</typeparam>
    /// <param name="about">The signal that holds what the dialog is about; <see langword="null"/> while it is closed.</param>
    /// <param name="heading">Gives the dialog's heading, which names it to assistive technology; read as a signal.</param>
    /// <param name="body">Gives what the dialog says under its heading; read as a signal.</param>
    /// <param name="responses">The ways to answer, in the order GNOME shows them: the one that leaves things as they are first, and what the dialog is for last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node AlertDialog<T>(Signal<T?> about, Func<T, string> heading, Func<T, string> body, ReadOnlySpan<AdwResponse<T>> responses)
        where T : class =>
        AlertDialog(PopupSubject.Of(about), heading, body, responses);

    /// <inheritdoc cref="AlertDialog{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{AdwResponse{T}})"/>
    public static Node AlertDialog<T>(Signal<T?> about, Func<T, string> heading, Func<T, string> body, ReadOnlySpan<AdwResponse<T>> responses)
        where T : struct =>
        AlertDialog(PopupSubject.Of(about), heading, body, responses);

    static Node AlertDialog<T>(PopupSubject<T> about, Func<T, string> heading, Func<T, string> body, ReadOnlySpan<AdwResponse<T>> responses)
        where T : notnull
    {
        var answers = new AdwResponse[responses.Length];
        for (int i = 0; i < answers.Length; i++)
        {
            var (title, pressed, style, isDefault) = responses[i];
            answers[i] = new(title, pressed is null ? null : () => about.Answer(pressed), style, isDefault);
        }

        Func<string>? named = null, said = null;
        return Dialog(about.Open, dialog => Text(named ??= dialog.WhileOpen(() => heading(about.Value))),
            dialog => dialog.Description(Body(Text(said ??= dialog.WhileOpen(() => body(about.Value))))), answers, defaultFirst: true);
    }

    /// <summary>Builds an alert dialog that asks for something, holding whatever the app puts in it, as libadwaita draws one.</summary>
    /// <remarks>
    /// It behaves and looks as the dialog <see cref="AlertDialog(Signal{bool}, string, string, ReadOnlySpan{AdwResponse})"/>
    /// builds, but opens with focus on the first thing in its content that takes it.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="heading">The dialog's heading, which names it to assistive technology.</param>
    /// <param name="content">Builds what the dialog holds under its heading, each time it opens.</param>
    /// <param name="responses">The ways to answer, in the order GNOME shows them: the one that leaves things as they are first, and what the dialog is for last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node AlertDialog(Signal<bool> open, string heading, Func<Node> content, ReadOnlySpan<AdwResponse> responses) =>
        Dialog(open, _ => Text(heading), _ => content(), responses, defaultFirst: false);

    static Node Body(Node text) => text.Leading(1.4f).TextCenter();

    const float DialogWidth = 372;

    static Node Dialog(Signal<bool> open, Func<HL.AlertDialog, Node> heading, Func<HL.AlertDialog, Node> content, ReadOnlySpan<AdwResponse> responses, bool defaultFirst)
    {
        if (responses.IsEmpty)
        {
            throw new ArgumentException("Iodine: An alert dialog has at least one response.", nameof(responses));
        }

        var answers = responses.ToArray();
        Node first = default;
        var dialog = new HL.AlertDialog(open)
        {
            InitialFocus = defaultFirst && Array.Exists(answers, static a => a.IsDefault) ? _ => first : null,
            OnChange = (show, ref details) =>
            {
                if (!show && details.Reason == ChangeReason.EscapeKey)
                {
                    answers[0].Pressed?.Invoke();
                }
            },
        };
        return dialog.Portal(() =>
        {
            bool stacked = !FitSideBySide(answers);
            var area = (stacked ? Div().FlexCol() : Div().FlexRow()).FlexNone().Gap(12).Px(24).Pt(12).Pb(24);
            for (int i = 0; i < answers.Length; i++)
            {
                var answer = answers[stacked ? answers.Length - 1 - i : i];
                var button = Button(answer.Title, answer.Style).MinH(44).MinW(60).Px(19).Rounded(12);
                if (!stacked)
                {
                    button.Flex1();
                }

                if (answer.IsDefault)
                {
                    first = button.DefaultButton();
                }

                if (answer.Pressed is { } pressed)
                {
                    button.OnClick(_ => pressed());
                }

                area.Child(dialog.Close(button));
            }

            return Div().Children(
                dialog.Backdrop(Fades(Div().Bg(static t => t.Overlay), () => dialog.Status)),
                dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().P(24).Child(
                    Springs(dialog.Popup(Div().MinW(300).MaxW(DialogWidth).FlexCol().Rounded(18).Bg(AdwColors.Dialog)
                        .TextColor(static t => t.Text).TextSize(TextSize)
                        .Bind(static () => AdwColors.PopoverEdge(Themes.Current), static (n, edge) => n.Shadow(
                            new BoxShadow(AdwColors.Ink.WithAlpha(0.03f), default, 14, 2),
                            new BoxShadow(AdwColors.Ink.WithAlpha(0.1f), default, 5, 2),
                            new BoxShadow(edge, default, 0, 1)))
                        .Children(
                            Div().FlexCol().FlexGrow().FlexShrink(1).MinH(0).Px(24).Pt(32).Pb(9).Gap(10).OverflowYScroll().Children(
                                dialog.Title(Styled(heading(dialog), AdwTextStyle.Title2).TextCenter()),
                                content(dialog)),
                            area)), () => dialog.Status))));
        });
    }

    /// <summary>Whether the buttons' titles have room beside each other in a dialog, at about the width bold letters take.</summary>
    static bool FitSideBySide(AdwResponse[] answers)
    {
        float room = DialogWidth - 2 * 24 - 12 * (answers.Length - 1), widest = 0;
        foreach (var answer in answers)
        {
            widest = MathF.Max(widest, 40 + answer.Title.Length * 0.62f * Preferences.TextSizeOf(TextSize));
        }

        return widest * answers.Length <= room;
    }

    /// <summary>Builds a banner, as libadwaita draws one: a message across the top of a page, with a button, that stays until what it says no longer holds.</summary>
    /// <remarks>It is read out as it appears, once the person is idle. Where the title and the button have no room beside each other, the button is under the title.</remarks>
    /// <param name="open">The signal that holds whether the banner shows.</param>
    /// <param name="title">What the banner says.</param>
    /// <param name="button">The title of the button at its end; <see langword="null"/> for no button.</param>
    /// <param name="pressed">What the button does; <see langword="null"/> to close the banner.</param>
    /// <returns>A node holding the banner while it shows, which fills a column.</returns>
    public static Node Banner(Signal<bool> open, string title, string? button = null, Action? pressed = null) =>
        Div().FlexCol().Show(() => open.Value, () =>
        {
            var bar = Div().FlexRow().FlexWrap().ItemsCenter().JustifyCenter().Gap(6).MinH(46).P(6).Bg(AdwColors.Banner).TextColor(static t => t.Text)
                .Child(Text(title).Bold().FlexGrow().FlexShrink(1).MinW(0).Px(6).TextCenter());
            if (button is not null)
            {
                bar.Child(Button(button).FlexNone().OnClick(_ =>
                {
                    if (pressed is null)
                    {
                        open.Value = false;
                    }
                    else
                    {
                        pressed();
                    }
                }));
            }

            return bar.Live(LiveRegion.Polite);
        });

    static Node Fades(Node node, Func<TransitionStatus> status) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, Change, s_ease);

    /// <summary>Opens as libadwaita's dialogs do, on a spring that carries them a little past their size, drawn here as a curve of the same time and reach.</summary>
    static Node Springs(Node node, Func<TransitionStatus> status) =>
        Fades(node, status)
            .Transform(() => status() is TransitionStatus.None ? Transform.Identity : Transform.Scale(0.8f))
            .Transition(StyleProps.Transform, 300, s_spring);

    static readonly Easing s_spring = new(0.34f, 1.45f, 0.64f, 1);
}
