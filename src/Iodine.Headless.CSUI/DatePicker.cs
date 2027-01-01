using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A date picker: a button that says the day, or the range of days, and opens a <see cref="Calendar"/> to pick another.
/// <code>
/// var day = Signal&lt;DateOnly?>(null);
/// var picker = new DatePicker(new Calendar(day));
/// Div().FlexRow().Children(
///     picker.Trigger(Div().H(32).Px(12)).Label("Arrival").Child(picker.ValueText(Div(), "Pick a day")),
///     picker.Portal(() => picker.Popover.Positioner(Div()).Child(picker.Popup(Div()).Child(MyCalendar(picker.Calendar)))));
/// </code>
/// </summary>
/// <remarks>
/// <para>It opens with the focus on the chosen day, or today, closes as a day is picked, or the second end of a range, and gives the
/// focus back to the button. It closes too by Escape and a press outside, and then a range half picked is forgotten.</para>
/// <para>The calendar is built as it opens, so a closed picker is a button.</para>
/// </remarks>
public sealed class DatePicker
{
    readonly Signal<string?> _placeholder = Signal<string?>(null);

    /// <summary>Initializes a new instance of the <see cref="DatePicker"/> class.</summary>
    /// <param name="calendar">The calendar it opens, with the day or the range it picks and its options.</param>
    /// <param name="open">The signal to use for whether it is open, or <see langword="null"/> for one of its own.</param>
    /// <exception cref="ArgumentException"><paramref name="calendar"/> picks several days.</exception>
    public DatePicker(Calendar calendar, Signal<bool>? open = null)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (calendar.PicksSeveral)
        {
            throw new ArgumentException("Iodine: A date picker picks a day or a range of days. Put a calendar of several days in a popover of your own.", nameof(calendar));
        }

        Calendar = calendar;
        Popover = new Popover(open ?? Signal(false)) { InitialFocus = _ => InSight(calendar.Stop) };
        calendar.Picked = Popover.Hide;
    }

    /// <summary>Gets the calendar it opens.</summary>
    /// <value>The calendar.</value>
    public Calendar Calendar { get; }

    /// <summary>Gets the popover the calendar is in.</summary>
    /// <value>The popover, whose other parts, such as the one that places it, the app uses as they are.</value>
    public Popover Popover { get; }

    /// <summary>Gets or initializes how the days are written on the button.</summary>
    /// <value>
    /// A function that gives the text, or <see langword="null"/> for the short date of the calendar's <see cref="Calendar.Format"/>, and
    /// the two with a dash between them for a range.
    /// </value>
    public Func<DayRange, string>? Text { get; init; }

    /// <summary>Makes a node the button, which opens the calendar and whose value is the day, or the placeholder while none is chosen.</summary>
    /// <param name="node">The button, which the app names.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is the one to give to <see cref="FormField.Control"/>. It is disabled while the calendar is, and holds <see cref="NodeStates.Filled"/> while a day is chosen.</remarks>
    public Node Trigger(Node node) => Popover.Trigger(node, disabled: Calendar.Disabled).AccessValue(WriteValue)
        .State(NodeStates.Filled, () => Calendar.Chosen is not null);

    /// <summary>Makes a node show the day, or a placeholder while none is chosen.</summary>
    /// <param name="into">The node to hold the text.</param>
    /// <param name="placeholder">The text shown while no day is chosen, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>It holds <see cref="NodeStates.Filled"/> while a day is chosen.</remarks>
    public Node ValueText(Node into, string? placeholder = null)
    {
        _placeholder.Value = placeholder;
        return into.State(NodeStates.Filled, () => Calendar.Chosen is not null).Child(UI.Text(WriteValue));
    }

    /// <summary>Makes the node where the calendar lives in the tree: it takes no space, and holds what a function builds while the picker is open or closing.</summary>
    /// <param name="build">The function that builds the popover's parts and the calendar in them.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>Place it just after the button, so Tab goes from the button into it.</remarks>
    public Node Portal(Func<Node> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return Popover.Portal(() =>
        {
            Calendar.Reset();
            OnCleanup(Calendar.Drop);
            return build();
        });
    }

    /// <summary>Makes a node the popover's surface, as <see cref="Popover.Popup"/> does, and names it.</summary>
    /// <param name="node">The surface.</param>
    /// <returns>The node.</returns>
    public Node Popup(Node node) => Popover.Popup(node).DefaultLabel(Calendar.Words.Calendar);

    static Node InSight(Node day)
    {
        if (day.IsAlive)
        {
            day.ScrollIntoView();
        }

        return day;
    }

    void WriteValue(TextBuilder text)
    {
        if (Calendar.Chosen is not { } days)
        {
            text.Append(_placeholder.Value);
            return;
        }

        if (Text is { } says)
        {
            text.Append(says(days));
            return;
        }

        var format = Calendar.Format;
        Calendar.Write(text, days.First, format.ShortDatePattern, format);
        if (days.Last != days.First)
        {
            text.Append(" – ");
            Calendar.Write(text, days.Last, format.ShortDatePattern, format);
        }
    }
}
