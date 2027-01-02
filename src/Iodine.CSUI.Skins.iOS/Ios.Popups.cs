using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Gives a node a popover: a panel of glass beside the node while it is open, as a <c>UIPopoverPresentationController</c> shows one.</summary>
    /// <remarks>
    /// Pressing the trigger opens it; a press outside, Escape and focus leaving close it. It has no arrow, which UIKit makes
    /// out of the panel's own glass.
    /// </remarks>
    /// <param name="trigger">The node that opens the popover.</param>
    /// <param name="content">Builds what the popover holds, each time it opens. The panel adds no space around it.</param>
    /// <param name="side">Which side of the trigger the popover opens on, where there is room.</param>
    /// <param name="open">The signal that holds whether the popover is open; <see langword="null"/> for one of its own.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node Popover(Node trigger, Func<Node> content, Side side = Side.Bottom, Signal<bool>? open = null) =>
        PopoverAt(trigger, content, side, 8, 34, open);

    static Node PopoverAt(Node trigger, Func<Node> content, Side side, float gap, float radius, Signal<bool>? open, ChangeHandler<bool>? onChange = null)
    {
        var popover = new HL.Popover(open ?? Signal(false)) { OnChange = onChange };
        return popover.Trigger(trigger).FollowedBy(
            popover.Portal(() => popover.Positioner(Div(), new PositionerOptions { Side = side, SideOffset = gap, CollisionPadding = Edges.All(16) }).Child(
                Opened(popover.Popup(Panel(Div().FlexCol().TextColor(static t => t.Text), radius).MaxW(() => popover.Placement.Available.Width).MaxH(() => popover.Placement.Available.Height).OverflowYScroll().Child(content())), () => popover.Status, () => popover.Placement))));
    }

    /// <summary>Gives a node a hint that shows while a pointer rests on it, as a <c>UIToolTipInteraction</c> does on an iPad. A finger never opens it.</summary>
    /// <param name="trigger">The node the hint is about.</param>
    /// <param name="text">The hint, which describes the node to assistive technology.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node Tooltip(Node trigger, string text) => trigger.Tooltip(s_tooltip, text);

    static readonly TooltipStyle s_tooltip = new(static tip =>
        Opened(Corners(Font(Div(), IosTextStyle.Footnote), 8).MaxW(300).Px(9).Py(5).Bg(IosColors.TertiarySystemBackground).TextColor(static t => t.Text)
            .Border(1).BorderColor(IosColors.Separator).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 2), 10, 0))
            .Child(Text(() => tip.Text)), () => tip.Status, () => tip.Placement))
    {
        Place = new PositionerOptions { Side = Side.Bottom, SideOffset = 6 },
    };

    /// <summary>Builds an alert, as a <c>UIAlertController</c> draws one: a panel in the middle of the screen with a title, a message and buttons that answer it.</summary>
    /// <remarks>
    /// The alert holds the window while it is open. Any of its buttons does what it says and closes it; Return presses the
    /// primary button, whichever has focus, and Escape the cancel button. Two buttons sit side by side where their titles fit, with the cancel
    /// button first; more stack, with the cancel button last.
    /// </remarks>
    /// <param name="open">The signal that holds whether the alert shows; set it to show the alert.</param>
    /// <param name="title">The alert's title, which names it to assistive technology.</param>
    /// <param name="message">What the alert says under its title; <see langword="null"/> for nothing.</param>
    /// <param name="buttons">The alert's buttons.</param>
    /// <returns>The alert's node, to place anywhere in the window; it takes no space.</returns>
    public static Node Alert(Signal<bool> open, string title, string? message, ReadOnlySpan<IosAlertButton> buttons) =>
        Asking(open, _ => Text(title), message is null ? null : _ => Text(message), CancelAt(buttons, last: buttons.Length != 2), stacked: buttons.Length != 2, null);

    /// <summary>Builds an alert whose message is worked out while it is open, or that asks for something, such as a name.</summary>
    /// <remarks>
    /// It is otherwise the alert <see cref="Alert(Signal{bool}, string, string, ReadOnlySpan{IosAlertButton})"/> builds. As it
    /// closes it keeps the message it had.
    /// </remarks>
    /// <param name="open">The signal that holds whether the alert shows; set it to show the alert.</param>
    /// <param name="title">The alert's title, which names it to assistive technology.</param>
    /// <param name="message">A function that gives what the alert says under its title, read as a signal.</param>
    /// <param name="buttons">The alert's buttons.</param>
    /// <param name="fields">Builds what goes between the message and the buttons, such as an <see cref="AlertField"/>; <see langword="null"/> for nothing.</param>
    /// <returns>The alert's node, to place anywhere in the window; it takes no space.</returns>
    public static Node Alert(Signal<bool> open, string title, Func<string> message, ReadOnlySpan<IosAlertButton> buttons, Func<Node>? fields = null)
    {
        Func<string>? said = null;
        return Asking(open, _ => Text(title), alert => Text(said ??= alert.WhileOpen(message)), CancelAt(buttons, last: buttons.Length != 2), stacked: buttons.Length != 2, fields);
    }

    /// <summary>Builds an alert that is open while there is something for it to be about, such as an error or the photos to delete.</summary>
    /// <remarks>
    /// <para>The app keeps the value alone, and no flag beside it. Setting the signal shows the alert, and the signal is cleared
    /// as the alert closes, just before its button does what it does with the value. Clearing the signal closes the alert. As
    /// it closes, the alert keeps the words it had. Where a button sets a value, as one that tries again and fails does, the
    /// alert stays open with that, even if it equals the one before.</para>
    /// <code>
    /// Ios.Alert(deleting, photos =&gt; $"Delete {photos.Count} photos?", _ =&gt; "You can't undo this.", [
    ///     new("Delete", IosButtonRole.Destructive, photos =&gt; library.Delete(photos)),
    ///     new("Cancel", IosButtonRole.Cancel)])
    /// </code>
    /// <para>It is otherwise the alert <see cref="Alert(Signal{bool}, string, string, ReadOnlySpan{IosAlertButton})"/> builds.
    /// For a sheet, a popover or an alert with fields, see <see cref="PopupSubject{T}"/>.</para>
    /// </remarks>
    /// <typeparam name="T">The type of what the alert is about.</typeparam>
    /// <param name="about">The signal that holds what the alert is about; <see langword="null"/> while it is closed.</param>
    /// <param name="title">Gives the alert's title, which names it to assistive technology; read as a signal.</param>
    /// <param name="message">Gives what the alert says under its title, read as a signal; <see langword="null"/> for nothing.</param>
    /// <param name="buttons">The alert's buttons.</param>
    /// <returns>The alert's node, to place anywhere in the window; it takes no space.</returns>
    public static Node Alert<T>(Signal<T?> about, Func<T, string> title, Func<T, string>? message, ReadOnlySpan<IosAlertButton<T>> buttons)
        where T : class =>
        Alert(PopupSubject.Of(about), title, message, buttons);

    /// <inheritdoc cref="Alert{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{IosAlertButton{T}})"/>
    public static Node Alert<T>(Signal<T?> about, Func<T, string> title, Func<T, string>? message, ReadOnlySpan<IosAlertButton<T>> buttons)
        where T : struct =>
        Alert(PopupSubject.Of(about), title, message, buttons);

    static Node Alert<T>(PopupSubject<T> about, Func<T, string> title, Func<T, string>? message, ReadOnlySpan<IosAlertButton<T>> buttons)
        where T : notnull
    {
        var answers = new IosAlertButton[buttons.Length];
        for (int i = 0; i < answers.Length; i++)
        {
            var (name, role, pressed) = buttons[i];
            answers[i] = new(name, role, pressed is null ? null : () => about.Answer(pressed));
        }

        Func<string>? named = null, said = null;
        return Asking(about.Open, alert => Text(named ??= alert.WhileOpen(() => title(about.Value))),
            message is null ? null : alert => Text(said ??= alert.WhileOpen(() => message(about.Value))),
            CancelAt(answers, last: answers.Length != 2), stacked: answers.Length != 2, null);
    }

    /// <summary>Builds a text field for an alert, as <c>UIAlertController</c> draws its own.</summary>
    /// <param name="value">The signal that holds the field's text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology.</param>
    /// <param name="secure">Whether the field hides what is typed, for a password.</param>
    /// <returns>The field's node, to give the alert as its fields.</returns>
    public static Node AlertField(Signal<string> value, string placeholder, bool secure = false) =>
        Capsule(Font(Bare(secure ? UI.SecureField(value, placeholder) : UI.TextField(value, placeholder)), IosTextStyle.Body).Px(14).Py(6.667f).MinH(48).Mx(-1))
            .Label(placeholder).Bg(static t => GlassFill(t, 1));

    /// <summary>Builds an action sheet: buttons to choose from about something the person has just done, as a <c>UIAlertController</c> of that style shows them.</summary>
    /// <remarks>It is drawn as an alert whose buttons always stack, as UIKit draws one that comes from nowhere in particular. Where a button opens it, use the other one.</remarks>
    /// <param name="open">The signal that holds whether the sheet shows; set it to show the sheet.</param>
    /// <param name="title">The sheet's title, which names it to assistive technology.</param>
    /// <param name="message">What the sheet says under its title; <see langword="null"/> for nothing.</param>
    /// <param name="buttons">The sheet's buttons, in order. The cancel button goes last.</param>
    /// <returns>The sheet's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ActionSheet(Signal<bool> open, string title, string? message, ReadOnlySpan<IosAlertButton> buttons) =>
        Asking(open, _ => Text(title), message is null ? null : _ => Text(message), CancelAt(buttons, last: true), stacked: true, null);

    /// <summary>Gives a button an action sheet, which opens beside it as a <c>UIAlertController</c>'s does from its source view.</summary>
    /// <remarks>It has no cancel button, as in UIKit: a press outside it, or Escape, closes it and does what the cancel button would have.</remarks>
    /// <param name="source">The button that opens the sheet.</param>
    /// <param name="title">The sheet's title; <see langword="null"/> for none.</param>
    /// <param name="message">What the sheet says under its title; <see langword="null"/> for nothing.</param>
    /// <param name="buttons">The sheet's buttons, in order.</param>
    /// <returns>A node holding the button and its sheet, to place where the button goes.</returns>
    public static Node ActionSheet(Node source, string? title, string? message, ReadOnlySpan<IosAlertButton> buttons)
    {
        var answers = CancelAt(buttons, last: true);
        var cancel = Array.Find(answers, static b => b.Role == IosButtonRole.Cancel);
        var open = Signal(false);
        return PopoverAt(source, () =>
        {
            var list = Div().FlexCol().Gap(8);
            foreach (var answer in answers)
            {
                if (answer.Role != IosButtonRole.Cancel)
                {
                    list.Child(AlertButton(answer).OnClick(_ =>
                    {
                        open.Value = false;
                        answer.Pressed?.Invoke();
                    }));
                }
            }

            var sheet = Div().FlexCol().W(240).P(16);
            return title is null ? sheet.Child(list) : sheet.Children(
                Div().FlexCol().Px(8).Pt(6).Pb(20).Children(AskingText(Div(), Div(), Text(title), message is null ? default : Text(message))), list);
        }, Side.Bottom, 8, 34, open, (show, ref _) =>
        {
            if (!show)
            {
                cancel?.Pressed?.Invoke();
            }
        });
    }

    const float AlertWidth = 320, AlertPadding = 16;

    /// <summary>A window with less height than this for an alert, such as a phone's on its side with the keyboard up, has it closer together.</summary>
    const float LowRoom = 250;

    static Node Asking(Signal<bool> open, Func<HL.AlertDialog, Node> title, Func<HL.AlertDialog, Node>? message, IosAlertButton[] answers, bool stacked, Func<Node>? fields)
    {
        var cancel = Array.Find(answers, static b => b.Role == IosButtonRole.Cancel);
        bool primary = Array.Exists(answers, static b => b.Role == IosButtonRole.Primary);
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
            var row = (stacked ? Div().FlexCol() : Div().FlexRow().FlexWrapReverse()).FlexNone().Gap(8);
            foreach (var answer in answers)
            {
                var button = AlertButton(answer).ActivateOnEnter(!primary);
                if (answer.Pressed is { } pressed)
                {
                    button.OnClick(_ => pressed());
                }

                row.Child(alert.Close(stacked ? button.FlexNone() : button.MinW((AlertWidth - 2 * AlertPadding - 8) / 2).FlexGrow()));
            }

            var over = Div();
            bool Low() => AlertRoom(over) < LowRoom;
            var asked = Div().FlexCol().FlexNone().MaxH(() => MostAsked(AlertRoom(over), stacked ? answers.Length : 1)).Px(AlertPadding).Pt(() => Low() ? 4.667f : 21.167f + 45.8f * (Grown - 1)).Pb(3.333f).Gap(() => Low() ? 4.333f : 16.333f).OverflowYScroll()
                .Child(Div().FlexCol().FlexNone().Px(14).Children(AskingText(alert.Title(Div()), message is null ? Div() : alert.Description(Div()), title(alert), message?.Invoke(alert) ?? default, Low)));
            if (fields is not null)
            {
                asked.Child(fields().FlexNone());
                Effect(() =>
                {
                    AlertRoom(over);
                    using var _ = UntrackScope();
                    if (over.FocusedInWindow() is { IsAlive: true } field && asked.Contains(field))
                    {
                        field.ScrollIntoView();
                    }
                });
            }

            var panel = Panel(Div().FlexCol().W(AlertWidth).MaxH(Length.Fraction(1)).TextColor(static t => t.Text), 34).Children(
                asked, Div().FlexCol().MinH(0).P(AlertPadding).OverflowYScroll().Child(row));
            return over.Children(
                alert.Backdrop(Div().Bg(static t => Rgba.Black.WithAlpha(t.IsDark ? 0.48f : 0.2f)))
                    .Opacity(() => alert.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, Motion.ArriveMs, Motion.Arrive),
                alert.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().Px(16).Py(() => AlertMargin(AlertRoom(over))).Child(
                    alert.Popup(panel)
                        .Opacity(() => alert.Status is TransitionStatus.None ? 1 : 0)
                        .Transform(() => alert.Status is TransitionStatus.Starting && !Preferences.ReduceMotion ? Transform.Scale(1.2f) : Transform.Identity)
                        .Transition(StyleProps.Opacity | StyleProps.Transform, Motion.ArriveMs, Motion.Arrive))));
        });
    }

    /// <summary>The height a window has for an alert: what its insets leave, the keyboard's among them.</summary>
    static float AlertRoom(Node node)
    {
        var at = node.WindowBounds();
        return at.Window.Height - at.Insets.SafeArea.Top - Math.Max(at.Insets.SafeArea.Bottom, at.Insets.Keyboard);
    }

    /// <summary>What stays free above and below an alert, at the least.</summary>
    static float AlertMargin(float room) => room < LowRoom ? 4 : 8;

    /// <summary>
    /// How high what an alert asks may be before it scrolls. As in UIKit, its answers keep about what they take at the usual
    /// text size, but no more than half of the alert.
    /// </summary>
    static float MostAsked(float room, int rows)
    {
        float most = room - 2 * AlertMargin(room);
        return most - Math.Min(rows > 1 ? 24 + 56 * rows : Huge ? 80 : 64, most / 2);
    }

    static Node[] AskingText(Node title, Node description, Node text, Node message, Func<bool>? low = null)
    {
        Font(title, message == default ? IosTextStyle.Body : IosTextStyle.Headline).Child(text);
        return message == default ? [title.TextCenter()] : [title, Font(description.Pt(() => low?.Invoke() == true ? 0 : 5.5f + 28.6f * (Grown - 1)), IosTextStyle.Subheadline).TextColor(static t => t.TextMuted).Child(message)];
    }

    static Node AlertButton(IosAlertButton answer)
    {
        bool main = answer.Role == IosButtonRole.Primary;
        var node = Corners(Font(Div().FlexRow().ItemsCenter().JustifyCenter().Px(14).Py(static () => Huge ? 12 : 4).MinH(48), IosTextStyle.Body).Weight(main ? FontWeight.SemiBold : FontWeight.Medium)
            .Child(Text(answer.Title).MinW(0).TextCenter()), 32);
        if (main)
        {
            node.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).DefaultButton()
                .Active(static s => s.Bg(static t => Themed.Pressed(t, t.Accent)));
        }
        else
        {
            node.Bg(static t => GlassFill(t, 1)).Active(static s => s.Bg(static t => GlassFill(t, 1.6f)));
            if (answer.Role == IosButtonRole.Destructive)
            {
                node.TextColor(static t => Themed.Readable(t, IosColors.SystemRed(t), GlassFill(t, 1.7f)));
            }
        }

        return new HL.Button().Root(answer.Role == IosButtonRole.Cancel ? node.CancelButton() : node);
    }

    /// <summary>What lies on an alert's glass. UIKit's fill mixes with the glass in a way of its own; this is what comes of it over white and black.</summary>
    static Rgba GlassFill(Theme theme, float strength) => theme.IsDark ? Rgba.White.WithAlpha(0.12f * strength) : Rgba.Black.WithAlpha(0.13f * strength);

    static IosAlertButton[] CancelAt(ReadOnlySpan<IosAlertButton> buttons, bool last)
    {
        var ordered = new IosAlertButton[buttons.Length];
        int at = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var button in buttons)
            {
                if (button.Role == IosButtonRole.Cancel == (pass == 0 ^ last))
                {
                    ordered[at++] = button;
                }
            }
        }

        return ordered;
    }

    /// <summary>The glass that a menu, a popover or an alert is made of.</summary>
    static Node Panel(Node node, float radius = 34) => Corners(node, radius).Glass().OverflowHidden();

    /// <summary>Grows a popup out of what opened it, and lets it fade as it goes.</summary>
    static Node Opened(Node node, Func<TransitionStatus> status, Func<AnchorPlacement> placement) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0)
            .Transform(() =>
            {
                if (status() is not TransitionStatus.Starting || Preferences.ReduceMotion)
                {
                    return Transform.Identity;
                }

                var box = node.BoundsIn();
                (float x, float y) = placement().OriginFraction(new Size(box.Width, box.Height));
                return Transform.Scale(0.4f).About(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
            })
            .Transition(StyleProps.Opacity | StyleProps.Transform, Motion.ArriveMs, Motion.Arrive);
}
