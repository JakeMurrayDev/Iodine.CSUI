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
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node ToolTip(Node trigger, string text) => trigger.Tooltip(s_tooltip, text);

    /// <summary>Gives a node a tooltip whose words are worked out while it shows.</summary>
    /// <remarks><inheritdoc cref="ToolTip(Node, string)" path="/remarks/node()"/></remarks>
    /// <param name="trigger">The node the tooltip is for.</param>
    /// <param name="text">Computes what the tooltip says, read as a signal while it is open and not before. An empty text shows none.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node ToolTip(Node trigger, Func<string> text) => trigger.Tooltip(s_tooltip, text);

    /// <summary>Gives a node a tooltip that ends with the keys that do the same, as Windows apps write it: "Save (Ctrl+S)".</summary>
    /// <remarks>
    /// The keys are those the window's keymap has for the action now, the newest first, as a menu shows them: bind them
    /// otherwise, and the tooltip says so. An action with no keys leaves the words alone.
    /// </remarks>
    /// <param name="trigger">The node the tooltip is for.</param>
    /// <param name="text">What the tooltip says before the keys; empty for the keys alone.</param>
    /// <param name="action">The action the node dispatches, equal to the one the keys are bound to.</param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node ToolTip(Node trigger, string text, object action) => trigger.Tooltip(s_tooltip, () => WithKeys(text, trigger.BindingFor(action)));

    static readonly TooltipStyle s_tooltip = new(static tip =>
        Appear(Div().MaxW(320).Px(9).Pt(6).Pb(8).Rounded(4).TextSize(12).TextColor(static t => t.Text).Bg(WinColors.Popup).Border(1)
            .BorderColor(WinColors.PopupEdge).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 4), 8, 0))
            .Child(Text(() => tip.Text)), () => tip.Status, 1))
    {
        Place = new PositionerOptions { Side = Side.Top, SideOffset = 6 },
    };

    static string WithKeys(string text, KeyBinding? binding)
    {
        if (binding is null)
        {
            return text;
        }

        string keys = KeysOf(binding.Keystrokes);
        return text.Length == 0 ? keys : string.Concat(text, " (", keys, ")");
    }

    /// <summary>Gives a node a flyout, as WinUI draws one: a rounded panel beside the node while it is open.</summary>
    /// <remarks>
    /// <para>Pressing the trigger opens and closes it. Open, it takes focus, and gives it back to the trigger as it closes;
    /// Escape, a click outside and focus leaving close it.</para>
    /// <para>It opens above the trigger, centered on it, unless told otherwise, as WinUI's flyouts do; one that drops from a
    /// field or a button usually goes under it, in line with its start:</para>
    /// <code>
    /// Win.Flyout(Win.Button("Filter"), Filters, Side.Bottom, align: Alignment.Start, initialFocus: _ =&gt; search)
    /// </code>
    /// <para>An app's own popup with other rules can have the same look: see <see cref="PopupSurface(Func{TransitionStatus})"/>.</para>
    /// </remarks>
    /// <param name="trigger">The node that opens the flyout.</param>
    /// <param name="content">Builds what the flyout holds, each time it opens.</param>
    /// <param name="side">Which side of the trigger the flyout opens on, where it has room.</param>
    /// <param name="open">The signal that holds whether the flyout is open; <see langword="null"/> for one of its own.</param>
    /// <param name="align">Where along that side the flyout goes: in line with the trigger's start or end, or centered on it.</param>
    /// <param name="initialFocus">
    /// A function given what opened the flyout (<see langword="null"/> for code) that returns the node in it to focus;
    /// <see langword="null"/> for the first one that takes focus.
    /// </param>
    /// <returns><paramref name="trigger"/> itself, which keeps its place in a layout.</returns>
    public static Node Flyout(Node trigger, Func<Node> content, Side side = Side.Top, Signal<bool>? open = null,
        Alignment align = Alignment.Center, Func<PointerKind?, Node>? initialFocus = null)
    {
        var popover = new HL.Popover(open ?? Signal(false)) { InitialFocus = initialFocus };
        return popover.Trigger(trigger).FollowedBy(
            popover.Portal(() => popover.Positioner(Div(), new PositionerOptions { Side = side, Align = align, SideOffset = 4 }).Child(
                popover.Popup(PopupSurface(() => popover.Status).MinW(96).MaxW(456).Px(16).Pt(15).Pb(17).Child(content())))));
    }

    /// <summary>Builds the panel the skin's flyouts and menus are drawn on, for a popup of the app's own: rounded, with an edge and a shadow, and a column for what it holds.</summary>
    /// <remarks>
    /// Give it to the headless part that is the popup, with the space and the size the content wants:
    /// <code>
    /// var popover = new Popover { Modal = PopupModal.TrapFocus };
    /// popover.Portal(() =&gt; popover.Positioner(Div()).Child(
    ///     popover.Popup(Win.PopupSurface(() =&gt; popover.Status).W(280).P(16).Child(Content()))));
    /// </code>
    /// </remarks>
    /// <param name="status">
    /// Where the popup is in opening or closing, read as a signal: it then fades and grows in as a flyout does, and fades
    /// out; <see langword="null"/> for a panel that is there at once, as a menu is.
    /// </param>
    /// <returns>The panel's node.</returns>
    public static Node PopupSurface(Func<TransitionStatus>? status = null)
    {
        var surface = PopupSurface(Div());
        return status is null ? surface : Appear(surface, status, 0.98f);
    }

    /// <summary>Draws the panel on a node the skin has, such as the list in it.</summary>
    static Node PopupSurface(Node on) =>
        on.FlexCol().Rounded(8).Bg(WinColors.Popup).Border(1).BorderColor(WinColors.PopupEdge).TextSize(14).TextColor(static t => t.Text)
            .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 8), 16, 0));

    /// <summary>Builds a content dialog that says something, as WinUI draws one: a panel over the dimmed window with a title, its message, and buttons of one width that answer it.</summary>
    /// <remarks>
    /// The dialog holds the window while it is open: focus stays in it, and the rest of the window takes no pointer input.
    /// Pressing any of its buttons runs what the button does and closes it, unless the button says otherwise
    /// (<see cref="WinDialogButton.Closing"/>). Enter presses the default button, which has focus as the dialog opens;
    /// Escape does what the last button does. A click outside does nothing. As it closes, focus goes back to what had it.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="message">What the dialog says under its title, which describes it to assistive technology.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, string message, ReadOnlySpan<WinDialogButton> buttons) =>
        Dialog(open, _ => Text(title), dialog => dialog.Description(Text(message)), buttons, defaultFirst: true, null);

    /// <summary>Builds a content dialog whose message is worked out while it is open, such as one that says what went wrong or names what will be deleted.</summary>
    /// <remarks>
    /// It behaves and looks as the dialog <see cref="ContentDialog(Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/>
    /// builds. As it closes it keeps the message it had.
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="message">A function that gives what the dialog says under its title, read as a signal.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, Func<string> message, ReadOnlySpan<WinDialogButton> buttons)
    {
        Func<string>? said = null;
        return Dialog(open, _ => Text(title), dialog => dialog.Description(Text(said ??= dialog.WhileOpen(message))), buttons, defaultFirst: true, null);
    }

    /// <summary>Builds a content dialog that is open while there is something for it to be about, such as an error or the files to delete.</summary>
    /// <remarks>
    /// <para>The app keeps the value alone, and no flag beside it. Setting the signal shows the dialog, and the signal is
    /// cleared as the dialog closes, just before its button does what it does with the value. Clearing the signal closes the
    /// dialog. As it closes, the dialog keeps the words it had. Where a button sets a value, as one that tries again and fails
    /// does, the dialog stays open with that, even if it equals the one before. A button that waits
    /// (<see cref="WinDialogButton{T}.Closing"/>) still has the value in the signal meanwhile, and keeps the dialog by returning
    /// <see langword="false"/>.</para>
    /// <code>
    /// Win.ContentDialog(discarding, files =&gt; $"Discard {files.Count} changes?", _ =&gt; "You can't undo this.", [
    ///     new("Discard", files =&gt; repository.Discard(files), IsDefault: true),
    ///     new("Cancel")])
    /// </code>
    /// <para>It otherwise behaves and looks as the dialog
    /// <see cref="ContentDialog(Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/> builds. For a flyout, or a
    /// dialog with content of the app's own, see <see cref="PopupSubject{T}"/>.</para>
    /// </remarks>
    /// <typeparam name="T">The type of what the dialog is about.</typeparam>
    /// <param name="about">The signal that holds what the dialog is about; <see langword="null"/> while it is closed.</param>
    /// <param name="title">Gives the dialog's title, which names it to assistive technology; read as a signal.</param>
    /// <param name="message">Gives what the dialog says under its title; read as a signal.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog<T>(Signal<T?> about, Func<T, string> title, Func<T, string> message, ReadOnlySpan<WinDialogButton<T>> buttons)
        where T : class =>
        ContentDialog(PopupSubject.Of(about), title, message, buttons);

    /// <inheritdoc cref="ContentDialog{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{WinDialogButton{T}})"/>
    public static Node ContentDialog<T>(Signal<T?> about, Func<T, string> title, Func<T, string> message, ReadOnlySpan<WinDialogButton<T>> buttons)
        where T : struct =>
        ContentDialog(PopupSubject.Of(about), title, message, buttons);

    static Node ContentDialog<T>(PopupSubject<T> about, Func<T, string> title, Func<T, string> message, ReadOnlySpan<WinDialogButton<T>> buttons)
        where T : notnull
    {
        var answers = new WinDialogButton[buttons.Length];
        for (int i = 0; i < answers.Length; i++)
        {
            var button = buttons[i];
            answers[i] = new(button.Title, IsDefault: button.IsDefault)
            {
                Closing = button is { Closing: null, Pressed: null } ? null : async stop =>
                {
                    var asked = about.Value;
                    return (button.Closing is not { } closing || await closing(asked, stop) && !stop.IsCancellationRequested) && about.Answer(asked, button.Pressed);
                },
            };
        }

        Func<string>? named = null, said = null;
        return Dialog(about.Open, dialog => Text(named ??= dialog.WhileOpen(() => title(about.Value))),
            dialog => dialog.Description(Text(said ??= dialog.WhileOpen(() => message(about.Value)))), answers, defaultFirst: true, null);
    }

    /// <summary>Builds a content dialog that asks for something, holding whatever the app puts in it, as WinUI draws one.</summary>
    /// <remarks>
    /// <para>It behaves and looks as the dialog <see cref="ContentDialog(Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/>
    /// builds, but opens with focus on the first thing in its content that takes it.</para>
    /// <para>The default button submits a <see cref="Form"/> built in the content. The dialog stays while a field is wrong,
    /// with focus on it, and while the submit runs, when the button is disabled; once the form has been submitted, the
    /// button does what it does and the dialog closes. Another button, or Escape, closes it meanwhile and cancels the
    /// submit. Where the default button is the last, Escape only closes the dialog: nothing is submitted, and the button
    /// does nothing.</para>
    /// <code>
    /// Win.ContentDialog(open, "New folder", () =&gt;
    /// {
    ///     var name = Signal("");
    ///     var form = new Form { OnSubmit = async stop =&gt; await files.CreateAsync(name.Value, stop) };
    ///     return form.Root(Div(), () =&gt; NameField(name));
    /// }, [new("Create", IsDefault: true), new("Cancel")], width: 460);
    /// </code>
    /// </remarks>
    /// <param name="open">The signal that holds whether the dialog shows; set it to show the dialog.</param>
    /// <param name="title">The dialog's title, which names it to assistive technology.</param>
    /// <param name="content">Builds what the dialog holds under its title, each time it opens.</param>
    /// <param name="buttons">The dialog's buttons, three at the most, in the order WinUI shows them: what the dialog is for first, and the one that leaves things as they are last.</param>
    /// <param name="width">How wide the dialog is, where the window has room; <see langword="null"/> for as wide as its content, from 320 to 548 pixels, as WinUI's is.</param>
    /// <returns>The dialog's node, to place anywhere in the window; it takes no space.</returns>
    public static Node ContentDialog(Signal<bool> open, string title, Func<Node> content, ReadOnlySpan<WinDialogButton> buttons, float? width = null) =>
        Dialog(open, _ => Text(title), _ => content(), buttons, defaultFirst: false, width);

    /// <summary>What a button does when pressed, in the form a dialog's part takes; null for only closing.</summary>
    static Func<CancellationToken, ValueTask<bool>>? AnswerOf(WinDialogButton button)
    {
        var (closing, pressed) = (button.Closing, button.Pressed);
        if (closing is null)
        {
            return pressed is null ? null : _ =>
            {
                pressed();
                return ValueTask.FromResult(true);
            };
        }

        return pressed is null ? closing : async stop =>
        {
            if (!await closing(stop) || stop.IsCancellationRequested)
            {
                return false;
            }

            pressed();
            return true;
        };
    }

    static Node Dialog(Signal<bool> open, Func<HL.Dialog, Node> title, Func<HL.Dialog, Node> content, ReadOnlySpan<WinDialogButton> buttons, bool defaultFirst, float? width)
    {
        if (buttons.Length is 0 or > 3)
        {
            throw new ArgumentException("Iodine: A content dialog has from one to three buttons.", nameof(buttons));
        }

        var answers = buttons.ToArray();
        var does = Array.ConvertAll(answers, AnswerOf);
        Node first = default;
        HL.Dialog dialog = null!;
        dialog = new HL.Dialog(open)
        {
            DisablePointerDismissal = true,
            InitialFocus = defaultFirst && Array.Exists(answers, static a => a.IsDefault) ? _ => first : null,
            OnChange = (show, ref details) =>
            {
                if (!show && details.Reason == ChangeReason.EscapeKey && does[^1] is { } leave && !(answers[^1].IsDefault && dialog.HasForm))
                {
                    details.Cancel();
                    dialog.CloseWith(leave);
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

            for (int i = 0; i < answers.Length; i++)
            {
                var button = Button(answers[i].Title, answers[i].IsDefault ? WinButtonStyle.Accent : WinButtonStyle.Standard).Flex1().MinW(0);
                if (answers[i].IsDefault)
                {
                    first = button;
                    row.Child(dialog.Submit(button, does[i]));
                }
                else
                {
                    row.Child(does[i] is { } answer ? dialog.Answer(button, answer) : dialog.Close(button));
                }
            }

            var panel = Div().MinH(184).MaxH(756).FlexCol().Rounded(8).OverflowHidden();
            _ = width is { } wide ? panel.W(wide) : panel.MinW(320).MaxW(548);

            return Div().Children(
                dialog.Backdrop(Div().Bg(static t => t.Overlay)),
                dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().P(24).Child(
                    Appear(dialog.Popup(panel
                        .Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(14)
                        .Border(1).BorderColor(WinColors.DialogEdge).Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 32), 64, 0))
                        .Children(
                            Div().FlexCol().FlexGrow().FlexShrink(1).MinH(0).P(24).Gap(12).OverflowYScroll().Bg(WinColors.DialogTop).Children(
                                dialog.Title(title(dialog).TextSize(20).Leading(1.4f).SemiBold()),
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
                    Div().H(46).FlexNone().Me(14).FlexRow().ItemsCenter().Child(Mark(severity)),
                    said);
            if (closable)
            {
                bar.Child(Button(Glyph(Glyphs.Close), WinButtonStyle.Subtle, null).Label("Close").Size(38).Px(0).M(4).FlexNone()
                    .OnClick(_ => open.Value = false));
            }

            return bar.Live(severity is WinSeverity.Warning or WinSeverity.Error ? LiveRegion.Assertive : LiveRegion.Polite);
        });

    /// <summary>The round mark that says what kind of thing a message is.</summary>
    static Node Mark(WinSeverity severity) =>
        Div().Size(16).FlexNone().RoundedFull().FlexRow().ItemsCenter().JustifyCenter()
            .Bg(t => WinColors.SeverityIcon(t, severity)).TextColor(WinColors.Inverse)
            .Child(Glyph(severity switch
            {
                WinSeverity.Success => Glyphs.Check,
                WinSeverity.Warning => Glyphs.Alert,
                WinSeverity.Error => Glyphs.Close,
                _ => Glyphs.Info,
            }, 10));

    static Node Appear(Node node, Func<TransitionStatus> status, float scale) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0)
            .Transform(() => status() is TransitionStatus.None ? Transform.Identity : Transform.Scale(scale))
            .Transition(StyleProps.Opacity, 83, Easing.Linear)
            .Transition(StyleProps.Transform, 167, s_settle);
}
