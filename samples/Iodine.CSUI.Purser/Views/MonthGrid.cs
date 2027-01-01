using System.Globalization;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>A month's days to pick from. Neither the framework nor its Windows skin has a calendar.</summary>
/// <remarks>
/// The days are the rows of a <see cref="SelectableList{TKey}"/>, which needs to know they stand in sevens for the arrow keys
/// to go where they point, so the grid is the list's layout too.
/// </remarks>
sealed class MonthGrid : IListLayout
{
    const float Cell = 34;
    const int Week = 7, Shown = 6 * Week;

    readonly Signal<DateOnly> _month;
    readonly Memo<IReadOnlyList<DateOnly>> _days;
    readonly SelectableList<DateOnly> _list;
    readonly Func<DateOnly, bool> _isIn, _isEnd;
    readonly DateOnly _first, _today;

    /// <param name="first">A day in the month shown first.</param>
    /// <param name="today">The day marked as today.</param>
    /// <param name="pick">What a day picked does.</param>
    /// <param name="isIn">Whether a day is in what is picked.</param>
    /// <param name="isEnd">Whether a day is the first or the last of it.</param>
    public MonthGrid(DateOnly first, DateOnly today, Action<DateOnly, Modifiers> pick, Func<DateOnly, bool> isIn, Func<DateOnly, bool> isEnd)
    {
        _month = Signal(new DateOnly(first.Year, first.Month, 1));
        _days = Memo<IReadOnlyList<DateOnly>>(() =>
        {
            var month = _month.Value;
            var monday = month.AddDays(-(((int)month.DayOfWeek + 6) % Week));
            return [.. Enumerable.Range(0, Shown).Select(monday.AddDays)];
        });
        (_first, _today, _isIn, _isEnd) = (first, today, isIn, isEnd);
        var days = new ListCollection<DateOnly, DateOnly>(() => _days.Value, static d => d, Says);
        _list = new SelectableList<DateOnly>(days, new SelectionModel<DateOnly>(SelectionMode.None))
        {
            Layout = this,
            TypeToSelect = false,
            OnChoose = (day, details) => pick(day, details.Modifiers),
        };
    }

    /// <summary>The day that takes focus first.</summary>
    public Node Start => _list.RowOf(_first);

    public int Count => Shown;

    public int Columns => Week;

    public float ViewportSize => Shown / Week * Cell;

    public float OffsetOf(int index) => index / Week * Cell;

    public int IndexAtOffset(float offset) => Math.Clamp((int)(offset / Cell) * Week, 0, Shown - 1);

    public void ScrollToIndex(int index, ScrollAlign align, bool animate)
    {
    }

    public static string Says(DateOnly day) => day.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);

    public Node Build()
    {
        var names = Div().FlexRow().Children([.. "Mo Tu We Th Fr Sa Su".Split(' ').Select(static n =>
            Look.Caption(n).W(Cell).FlexNone().TextAlign(TextAlign.Center).AccessibilityHidden())]);
        var grid = _list.Root(Div().W(Week * Cell).FlexRow().FlexWrap().Label(() => MonthName(_month.Value)))
            .OnKeyDown(Turn)
            .For(() => _days.Value, Day);
        return Div().FlexCol().Gap(4).Children(
            Div().FlexRow().ItemsCenter().Children(
                Text(() => MonthName(_month.Value)).SemiBold().Flex1().Ps(8).Live(),
                Look.IconButton(Look.Left, "Previous month", () => _month.Value = _month.Peek().AddMonths(-1)),
                Look.IconButton(Look.Right, "Next month", () => _month.Value = _month.Peek().AddMonths(1))),
            names,
            grid);
    }

    Node Day(DateOnly day)
    {
        return _list.Row(
            Div().Size(Cell).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Rounded(4).Cursor(CursorStyle.Pointer)
                .Label(Says(day)).Selected(() => _isIn(day)).Current(() => day == _today)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                .Bg(t => _isEnd(day) ? t.Accent : _isIn(day) ? t.Selection : Rgba.Transparent)
                .TextColor(t => _isEnd(day) ? t.TextOnAccent : day.Month != _month.Value.Month ? t.TextMuted : t.Text)
                .Child(Text(day.Day.ToString(CultureInfo.InvariantCulture)).NoWrap().Underline(day == _today)),
            day);
    }

    /// <summary>Turns to another month when a key goes past the days shown. Within them the list moves by itself.</summary>
    bool Turn(KeyDownEvent k)
    {
        if (k.Modifiers != Modifiers.None || !_list.TryGetFocused(out var day))
        {
            return false;
        }

        var to = k.Key switch
        {
            Key.Left => day.AddDays(-1),
            Key.Right => day.AddDays(1),
            Key.Up => day.AddDays(-Week),
            Key.Down => day.AddDays(Week),
            Key.PageUp => day.AddMonths(-1),
            Key.PageDown => day.AddMonths(1),
            _ => day,
        };
        if (to == day || k.Key is not (Key.PageUp or Key.PageDown) && _days.Value.Contains(to))
        {
            return false;
        }

        _month.Value = new DateOnly(to.Year, to.Month, 1);
        _list.SetCurrent(to);
        return true;
    }

    static string MonthName(DateOnly month) => month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
}
