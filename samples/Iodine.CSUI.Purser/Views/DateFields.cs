using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>Buttons that open a calendar: one for a day, one for a range of days.</summary>
/// <remarks>
/// The skin's flyout can't say what takes focus as it opens, and the first thing in these is not the day to start from, so they
/// are the headless popover in the flyout's look.
/// </remarks>
static class DateFields
{
    /// <summary>A button that says a day and opens a month to pick another from.</summary>
    public static Node Day(Signal<DateOnly> value, DateOnly today)
    {
        var open = Signal(false);
        return Flyout(open, Trigger(() => DateRange.Day(value.Value)), () =>
        {
            var month = new MonthGrid(value.Peek(), today, (day, _) => (value.Value, open.Value) = (day, false), day => day == value.Value, day => day == value.Value);
            return (month.Build(), month);
        });
    }

    /// <summary>A button that says a range and opens ranges by name, and a month to pick the first and the last day from.</summary>
    public static Node Range(Filter filter)
    {
        var (open, dates) = (Signal(false), filter.Dates);
        return Flyout(open, Trigger(() => dates.Value.Says()).WFull(), () =>
        {
            // the day picked first, while the other end is still to come
            var from = Signal<DateOnly?>(null);
            void Pick(DateOnly day, Modifiers keys)
            {
                if ((keys & Modifiers.Shift) != 0 && dates.Peek().From is { } start)
                {
                    (dates.Value, from.Value, open.Value) = (DateRange.Between(start, day), null, false);
                }
                else if (from.Peek() is { } first)
                {
                    (dates.Value, from.Value, open.Value) = (DateRange.Between(first, day), null, false);
                }
                else
                {
                    (dates.Value, from.Value) = (new DateRange(day, day), day);
                }
            }

            var month = new MonthGrid(dates.Peek().To ?? filter.Today, filter.Today, Pick,
                day => !dates.Value.IsAll && dates.Value.Contains(day), day => day == dates.Value.From || day == dates.Value.To);
            return (Div().FlexRow().Gap(12).Children(
                Div().FlexCol().Gap(2).Role(Role.Group).Label("Ranges").Children([.. filter.Presets.Select(p =>
                    Win.Button(p.Name, WinButtonStyle.Subtle).OnClick(_ => (dates.Value, open.Value) = (p.Range, false)))]),
                Div().FlexCol().Gap(6).Children(
                    month.Build(),
                    Look.Muted(Text(() => from.Value is null ? "Pick the first day" : "Now pick the last day").TextSize(12)).Ps(8).Live())), month);
        });
    }

    static Node Flyout(Signal<bool> open, Node trigger, Func<(Node Content, MonthGrid Month)> build)
    {
        MonthGrid? month = null;
        var popover = new Popover(open) { InitialFocus = _ => month?.Start ?? default };
        return Div().FlexRow().Children(
            popover.Trigger(trigger),
            popover.Portal(() =>
            {
                (var content, month) = build();
                return popover.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }).Child(
                    popover.Popup(Div().P(16).Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Surface).TextColor(static t => t.Text).TextSize(14)
                        .ShadowLg().When(NodeStates.Starting, static s => s.Opacity(0)).When(NodeStates.Ending, static s => s.Opacity(0))
                        .Transition(StyleProps.Opacity, 83)).Child(content));
            }));
    }

    static Node Trigger(Func<string> says) =>
        Win.Button(Div().FlexRow().ItemsCenter().Gap(8).Flex1().Children(Text(says).NoWrap().Truncate().Flex1(), Look.Icon(Look.Down, 10)), WinButtonStyle.Standard, null);
}
