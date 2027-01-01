using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>
    /// What a day is beside <see cref="NodeStates.Disabled"/>, in states that say nothing to assistive technology. A later one is drawn over
    /// an earlier one: a day of another month, one with a ring, one that can't be picked though the days around it can, one between the
    /// ends of a range, and today.
    /// </summary>
    const NodeStates Beside = NodeStates.Highlighted, Ringed = NodeStates.Checked, Struck = NodeStates.Indeterminate, Banded = NodeStates.Filled, Now = NodeStates.Complete;

    static readonly SvgDocument s_calendar = SvgDocument.Parse(
        """<svg viewBox="0 0 12 12"><rect x="1" y="1" width="10" height="10" rx="2" fill="none" stroke="currentColor"/><path d="M1 4 L11 4" stroke="currentColor"/><path d="M3.75 6.25 L3.75 6.25 M6 6.25 L6 6.25 M8.25 6.25 L8.25 6.25 M3.75 8.5 L3.75 8.5 M6 8.5 L6 8.5" stroke="currentColor" stroke-width="1.3" stroke-linecap="round"/></svg>""");

    static readonly SvgDocument s_caretUp = SvgDocument.Parse(
        """<svg viewBox="0 0 8 8"><path d="M3.5 2.1 Q4 1.5 4.5 2.1 L7.2 5.5 Q7.7 6.5 6.7 6.5 L1.3 6.5 Q0.3 6.5 0.8 5.5 Z" fill="currentColor"/></svg>""");

    static readonly SvgDocument s_caretDown = SvgDocument.Parse(
        """<svg viewBox="0 0 8 8"><path d="M3.5 5.9 Q4 6.5 4.5 5.9 L7.2 2.5 Q7.7 1.5 6.7 1.5 L1.3 1.5 Q0.3 1.5 0.8 2.5 Z" fill="currentColor"/></svg>""");

    /// <summary>
    /// Makes a calendar: the days of a month in six weeks, under the month's name and two buttons that turn it. Today is filled with the
    /// accent color and a chosen day has a ring.
    /// <code>
    /// var day = Signal&lt;DateOnly?>(null);
    /// Win.CalendarView(new Calendar(day) { Min = () => DateOnly.FromDateTime(DateTime.Today) });
    /// </code>
    /// </summary>
    /// <param name="calendar">What it picks and its options: a day, several, or a range, which days can be picked, and how dates are written.</param>
    /// <param name="weekNumbers">Whether the number of each week stands before it.</param>
    /// <returns>The calendar's node.</returns>
    /// <remarks>
    /// A press on the name shows the months of the year, and from there the years of the decade; a press on one goes back in. A day that
    /// <see cref="HL.Calendar.Unavailable"/> leaves out is struck through. A range has a band behind its days, paler until its second end is
    /// picked. The days grow with the text, and get narrower where there is less room than they need.
    /// </remarks>
    public static Node CalendarView(HL.Calendar calendar, bool weekNumbers = false) => Month(calendar, weekNumbers, framed: true);

    /// <summary>
    /// Makes a date picker: a button that says the day, or the range of days, and opens a calendar under it.
    /// <code>
    /// Win.CalendarDatePicker(new Calendar(arrival), header: "Arrival");
    /// Win.CalendarDatePicker(new Calendar(stay), "Any dates", beside: popover => popover.Close(Win.Button("Any dates")).OnClick(_ => stay.Value = null));
    /// </code>
    /// </summary>
    /// <param name="calendar">What it picks and its options: a day or a range, which days can be picked, and how dates are written.</param>
    /// <param name="placeholder">The text shown while nothing is chosen.</param>
    /// <param name="header">The label above it, or <see langword="null"/> for none.</param>
    /// <param name="text">Writes the days on the button, or <see langword="null"/> for the short date of the calendar's format, two with a dash between them for a range.</param>
    /// <param name="beside">
    /// Builds what the app puts beside the month, such as ranges by name, given the popover, whose <see cref="HL.Popover.Close"/> makes a
    /// button close it; or <see langword="null"/> for nothing.
    /// </param>
    /// <param name="weekNumbers">Whether the number of each week stands before it.</param>
    /// <param name="open">The signal to use for whether the calendar is open, or <see langword="null"/> for one of its own.</param>
    /// <returns>The picker's node.</returns>
    /// <remarks>
    /// It opens with the focus on the chosen day, or today, and closes as a day is picked, or the second end of a range. Give it a header,
    /// or name it with <see cref="NodeExtensions.Label(Node, string)"/>: without either, assistive technology only hears that it is a calendar.
    /// </remarks>
    public static Node CalendarDatePicker(HL.Calendar calendar, string placeholder = "Select a date", string? header = null, Func<HL.DayRange, string>? text = null,
        Func<HL.Popover, Node>? beside = null, bool weekNumbers = false, Signal<bool>? open = null)
    {
        var picker = new HL.DatePicker(calendar, open) { Text = text };
        var button = picker.Trigger(Filled(Div().FlexRow().ItemsCenter().MinH(32).MinW(64).Rounded(4), WinButtonStyle.Standard)
            .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger))).Children(
            picker.ValueText(Div().Flex1().MinW(0).Ps(11).Pe(4).Pt(5).Pb(6).Truncate(), placeholder),
            Div().W(31).FlexNone().FlexRow().JustifyCenter().Child(Glyph(s_calendar).TextColor(static t => t.TextMuted)));
        if (header is null)
        {
            button.DefaultLabel(calendar.Words.Calendar);
        }

        return Opening(button, picker.Portal(() =>
        {
            var month = Month(calendar, weekNumbers, framed: false);
            var room = Memo(() => picker.Popover.Placement.Available);
            var surface = PopupSurface().BorderColor(WinColors.Edge).MaxW(() => room.Value.Width).MaxH(() => room.Value.Height).OverflowYScroll().Child(beside is null ? month : Div().FlexRow().FlexWrap().Children(
                Div().FlexCol().FlexGrow().Gap(2).P(8).Child(beside(picker.Popover)), month));
            return picker.Popover.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 })
                .Child(Appear(picker.Popup(surface), () => picker.Popover.Status, 0.98f));
        }), header);
    }

    /// <summary>The box around a button that opens something, under its label. The button takes the focus, so the label names it, and a form's states and errors belong to it.</summary>
    static Node Opening(Node button, Node portal, string? header)
    {
        var box = Div().FlexCol().Children(button, portal);
        if (header is null)
        {
            return box;
        }

        var title = Text(header);
        button.LabelledBy(title);
        return Div().FlexCol().Gap(8).Children(title, box);
    }

    /// <summary>The height of a day with the margin around it: 42 pixels, and more with larger text.</summary>
    static float DaySlot() => MathF.Max(40, Preferences.TextSizeOf(14) * 20 / 14 + 20) + 2;

    static Node Month(HL.Calendar calendar, bool weekNumbers, bool framed)
    {
        int columns = weekNumbers ? 8 : 7, around = framed ? 6 : 4;
        var frame = Div().Bg(WinColors.InputActive);
        if (framed)
        {
            frame.Border(1).BorderColor(WinColors.Edge).Rounded(4).When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger));
        }

        var zoomed = Animated(0f);
        static Node Turner(Node node, SvgDocument caret) => Filled(node.Size(32).H(31).My(6).FlexNone().Rounded(4).FlexRow().ItemsCenter().JustifyCenter(), WinButtonStyle.Subtle)
            .TextColor(WinColors.Outlined).When(NodeStates.Disabled, static s => s.TextColor(WinColors.StrongDisabled)).Child(Glyph(caret, 8));
        var view = Div().P(2).OverflowHidden()
            .Opacity(() => 1 - MathF.Abs(zoomed.Value))
            .Transform(() => zoomed.Value is not 0 and var off ? Transform.Scale(off > 0 ? 1 + off * 0.29f : 1 + off * 0.16f) : Transform.Identity)
            .Show(() => calendar.Zoom == HL.CalendarZoom.Month, () => Days(calendar, weekNumbers), () => Periods(calendar));
        var shown = Untrack(() => calendar.Zoom);
        Effect(() =>
        {
            var zoom = calendar.Zoom;
            if (zoom == shown)
            {
                return;
            }

            float from = zoom > shown ? 1 : -1;
            shown = zoom;
            if (!Preferences.ReduceMotion)
            {
                zoomed.Set(from);
                zoomed.AnimateTo(0, TimeSpan.FromMilliseconds(250), s_settle);
            }
        });
        return calendar.Root(frame).FlexCol().MinW(0).MaxW(Length.Full).W(() => DaySlot() * columns + around).TextSize(14).Leading(20 / 14f).TextColor(static t => t.Text).When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled)).Children(
            Div().FlexRow().ItemsCenter().Ps(7).Pe(7).Gap(6).Children(
                Div().Flex1().MinW(0).FlexRow().Py(6).Child(
                    calendar.Title(Filled(Div().MinW(0).MinH(31).Px(8).Py(5).Rounded(4), WinButtonStyle.Subtle), zooms: true).SemiBold().Child(Text(calendar.WriteTitle).Truncate())),
                calendar.Previous(Turner(Div(), s_caretUp)),
                calendar.Next(Turner(Div(), s_caretDown))),
            Div().H(1).Bg(WinColors.Divider),
            view);
    }

    static Node Days(HL.Calendar calendar, bool weekNumbers)
    {
        static Node Small(Node text) => Div().Flex1().MinW(0).M(1).MinH(40).FlexRow().ItemsCenter().JustifyCenter().TextSize(12).Leading(16 / 12f).Child(text.NoWrap());
        var names = Div().FlexRow();
        if (weekNumbers)
        {
            names.Child(Small(Div()));
        }

        bool strikes = calendar.Unavailable is not null;
        return calendar.Days(Div().FlexCol().Child(calendar.WeekDays(names, day => Small(Text(calendar.Format.GetShortestDayName(day))).SemiBold())),
            day => Day(calendar, day, strikes), week =>
            {
                var row = Div().FlexRow();
                if (calendar.PicksRange)
                {
                    row.Child(Band(calendar, week, row, weekNumbers));
                }

                return weekNumbers ? row.Child(Small(Text(text => text.Append(week.Number))).TextColor(static t => t.TextMuted).AccessibilityHidden()) : row;
            });
    }

    static NodeStates Look(HL.Calendar calendar, HL.CalendarDay day)
    {
        bool between = calendar.PicksRange && (day.IsChosen || day.IsPreview) && !day.IsFirst && !day.IsLast;
        return (day.IsOutside ? Beside : 0) | (between ? Banded : day.IsChosen || day.IsPreview ? Ringed : 0)
            | (day.IsToday ? Now : 0) | (day.IsUnavailable && !day.IsOutOfBounds ? Struck : 0);
    }

    static Node Round(Node node) => node.Flex1().MinW(0).M(1).Border(1).BorderColor(Rgba.Transparent).RoundedFull().FlexRow().ItemsCenter().JustifyCenter()
        .Hover(static s => s.Bg(WinColors.Hovered))
        .Active(static s => s.Bg(WinColors.Pressed).TextColor(static t => t.TextMuted))
        .When(Beside, static s => s.TextColor(static t => t.TextMuted))
        .When(Beside | NodeStates.Hover, static s => s.TextColor(static t => t.Text))
        .When(Now, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent))
        .When(Now | NodeStates.Hover, static s => s.Bg(static t => t.AccentHover).BorderColor(static t => t.AccentHover))
        .When(Now | NodeStates.Active, static s => s.Bg(static t => t.AccentPressed).BorderColor(static t => t.AccentPressed).TextColor(WinColors.OnAccentPressed))
        .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).BorderColor(Rgba.Transparent).TextColor(static t => t.TextDisabled))
        .When(Now | NodeStates.Disabled, static s => s.Bg(WinColors.AccentDisabled).BorderColor(WinColors.AccentDisabledEdge).TextColor(WinColors.OnAccentDisabled));

    static Node Day(HL.Calendar calendar, HL.CalendarDay day, bool strikes)
    {
        var node = Round(Div().MinH(40).Py(9).State(Beside | Ringed | Struck | Banded | Now, () => Look(calendar, day)))
            .When(Ringed, static s => s.Bg(WinColors.Ringed).BorderColor(static t => t.Accent).TextColor(WinColors.AccentText))
            .When(Ringed | NodeStates.Hover, static s => s.Bg(WinColors.Hovered).BorderColor(static t => t.AccentHover))
            .When(Ringed | NodeStates.Active, static s => s.Bg(WinColors.Pressed).BorderColor(static t => t.AccentPressed).TextColor(WinColors.AccentTextPressed))
            .When(Now | Ringed, static s => s.Shadow(new BoxShadow(s.Theme.TextOnAccent, default, 0, 1, Inset: true)))
            .Child(Text(day.WriteNumber));
        if (calendar.PicksRange)
        {
            node.When(Banded, static s => s.TextColor(WinColors.OnBand))
                .When(Now | Banded, static s => s.TextColor(static t => t.TextOnAccent).Shadow(new BoxShadow(WinColors.TodayOnBand(s.Theme), default, 0, 1, Inset: true)));
        }

        return strikes
            ? node.When(Struck | NodeStates.Disabled, static s => s.TextColor(static t => t.Text))
                .Child(Div().Absolute().Left(0).Right(0).Top(0).Bottom(0).FlexRow().ItemsCenter().JustifyCenter().Hidden(() => !day.IsUnavailable || day.IsOutOfBounds)
                    .Child(Div().W(static () => Preferences.TextSizeOf(14) * 1.25f).H(1).Bg(WinColors.Outlined).Transform(Transform.Rotate(-45))))
            : node;
    }

    /// <summary>The band behind a week's days in the range, which one node draws. It is round where the range ends, and goes on to the edge where the range does.</summary>
    static Node Band(HL.Calendar calendar, HL.CalendarWeek week, Node row, bool weekNumbers)
    {
        var band = Div().Absolute().Top(1).Bottom(1).RoundedFull().Hidden(() => week.RangeDays == 0)
            .Bg(t => WinColors.Band(t, calendar.IsPicking));
        int before = weekNumbers ? 1 : 0;
        bool mirrored = Mirrored;
        return band.Bind(() =>
        {
            float column = row.BoundsIn(row).Width / (before + 7);
            return (Start: column * (before + week.RangeStart) + 1, Width: column * week.RangeDays - 2);
        }, (n, at) =>
        {
            ref var style = ref n.StyleRef;
            (style.Inset.Left, style.Inset.Right) = mirrored ? (float.NaN, at.Start) : (at.Start, float.NaN);
            style.Width = at.Width;
        });
    }

    static Node Periods(HL.Calendar calendar) => calendar.Periods(Div().FlexCol(), period => Round(Div())
        .H(static () => DaySlot() * 7 / 4 - 2)
        .State(Beside | Now, () => (period.IsOutside ? Beside : 0) | (period.IsNow ? Now : 0))
        .Child(Text(period.WriteName)));
}
