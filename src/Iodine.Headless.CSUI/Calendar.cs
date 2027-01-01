using System.Globalization;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A calendar: the days of a month, of which a person picks one, several, or a range.
/// <code>
/// var day = Signal&lt;DateOnly?>(null);
/// var calendar = new Calendar(day) { Min = () => DateOnly.FromDateTime(DateTime.Today) };
/// calendar.Root(Div().FlexCol()).Children(
///     Div().FlexRow().Children(
///         calendar.Title(Text(calendar.WriteTitle)).FlexGrow(),
///         calendar.Previous(Button("‹")),
///         calendar.Next(Button("›"))),
///     calendar.WeekDays(Div().FlexRow(), name => Div().W(40).Child(Text(calendar.Format.GetShortestDayName(name)))),
///     calendar.Days(Div().FlexCol(), d => Div().Size(40).Bg(t => d.IsChosen ? t.Accent : default).Child(Text(d.WriteNumber))));
/// </code>
/// </summary>
/// <remarks>
/// <para>It makes 42 days once, six weeks of seven, which show other dates as the month turns. Turning the month, moving the focus
/// and the pointer over it allocate nothing.</para>
/// <para>It is one Tab stop, on the chosen day, or else today, or the first day that can be picked. The arrow keys move by a day and
/// a week, Home and End to the ends of the week, Page Up and Page Down by a month, with Shift by a year, and Enter and Space pick.
/// A move past an edge of the month turns it.</para>
/// <para>A range takes two presses, in either order, and shows what it will be in between, up to the pointer or the focused day.
/// Until the second, the app's range stays as it was; Escape drops the first. A press with Shift, or Shift and Enter, picks from the
/// first day of the range there is.</para>
/// <para>To assistive technology it is a grid, named by its month, of rows and cells, each named by its whole date.</para>
/// <para>The months are those of the Gregorian calendar, as a <see cref="DateOnly"/>'s are, in the words of any culture.</para>
/// <para>Build its days in one place at a time, as the focus goes to those built last. To show the same days twice, make two calendars with one signal.</para>
/// </remarks>
public sealed class Calendar
{
    /// <summary>The longest wait before the computer's date is read again. Its clock can be set, and a timer's stands still while it sleeps.</summary>
    static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(10);

    const int Places = 42, Periods16 = 16, LastDay = 3652058, FirstMonth = 12, LastMonth = 9999 * 12 + 11;

    readonly Signal<DateOnly>? _day;
    readonly Signal<DateOnly?>? _maybe;
    readonly Signal<DayRange?>? _range;
    readonly SelectionModel<DateOnly>? _several;
    readonly Signal<CalendarZoom> _zoom = Signal(CalendarZoom.Month);

    /// <summary>The day the focus was last on, the first day of a range half picked, and the place under the pointer, or -1.</summary>
    readonly Signal<int> _at = Signal(-1), _from = Signal(-1), _over = Signal(-1);
    readonly Signal<int> _first = Signal(0), _arranged = Signal(0), _built = Signal(0);
    readonly Signal<(int First, int Last)> _ends = Signal((int.MaxValue, -1));
    readonly Signal<DateOnly> _clock = Signal(DateOnly.FromDateTime(DateTime.Now));
    readonly LateStart _start, _startPeriods;
    readonly DateTimeFormatInfo _format = Gregorian(DateTimeFormatInfo.CurrentInfo);
    /// <summary>The places, once a part shows the month: the calendar of a picker that nobody opens has none.</summary>
    CalendarDay[] _days = [];
    CalendarWeek[]? _weeks;
    CalendarPeriod[]? _periods;
    Signal<DateOnly>? _month;
    /// <summary>What the app's value was when the calendar last followed it or set it.</summary>
    DayRange? _seen;
    bool _follows;
    /// <summary>The node Tab stops on, and the day or the period with the focus.</summary>
    Node _stop, _focused;
    /// <summary>The focus goes to the next node that Tab stops on, once it is there: a person went to other days by key or press.</summary>
    bool _enters, _zooms;
    /// <summary>The way the right arrow goes: on to the next day, or back where reading goes from right to left.</summary>
    int _onward = 1;

    Calendar()
    {
        _start = new LateStart(() =>
        {
            if (_days.Length == 0)
            {
                _days = new CalendarDay[Places];
                for (int i = 0; i < Places; i++)
                {
                    _days[i] = new CalendarDay(this, i);
                }
            }

            Tell();
            Effect(Arrange);
            Effect(Mark);
            Effect(Follow);
            Effect(PlaceStop);
        });
        _startPeriods = new LateStart(() => Effect(ArrangePeriods));
    }

    /// <summary>Initializes a new instance of the <see cref="Calendar"/> class.</summary>
    /// <param name="day">The signal that holds the day it picks, or <see langword="null"/> for none; the calendar reads it, and sets it as a person picks.</param>
    public Calendar(Signal<DateOnly?> day) : this()
    {
        ArgumentNullException.ThrowIfNull(day);
        _maybe = day;
    }

    /// <summary>Initializes a new instance of the <see cref="Calendar"/> class.</summary>
    /// <param name="day">The signal that holds the day it picks, where there is always one; the calendar reads it, and sets it as a person picks.</param>
    public Calendar(Signal<DateOnly> day) : this()
    {
        ArgumentNullException.ThrowIfNull(day);
        _day = day;
    }

    /// <summary>Initializes a new instance of the <see cref="Calendar"/> class.</summary>
    /// <param name="range">The signal that holds the range it picks, or <see langword="null"/> for none; the calendar reads it, and sets it as a person picks its second end.</param>
    public Calendar(Signal<DayRange?> range) : this()
    {
        ArgumentNullException.ThrowIfNull(range);
        _range = range;
    }

    /// <summary>Initializes a new instance of the <see cref="Calendar"/> class.</summary>
    /// <param name="days">The selection that holds the days it picks. With <see cref="SelectionMode.Multiple"/> a press adds a day or takes it away, and with <see cref="SelectionMode.Single"/> it chooses that one.</param>
    public Calendar(SelectionModel<DateOnly> days) : this()
    {
        ArgumentNullException.ThrowIfNull(days);
        _several = days;
    }

    /// <summary>Gets or initializes the month shown, as any day in it.</summary>
    /// <value>
    /// The signal that holds it. The app can read it, and set it to turn the calendar. By default it starts at the chosen day's
    /// month, or today's.
    /// </value>
    /// <remarks>As a person turns the calendar, it holds the first day of the month. A month past the least or the greatest day can be set but not turned to.</remarks>
    public Signal<DateOnly> Month { get => _month ??= Signal(Untrack(StartMonth)); init => _month = value; }

    /// <summary>Gets or initializes the least day that can be picked, read as a signal.</summary>
    /// <value>A function that gives the day, or <see langword="null"/> for none.</value>
    public Func<DateOnly>? Min { get; init; }

    /// <summary>Gets or initializes the greatest day that can be picked, read as a signal.</summary>
    /// <value>A function that gives the day, or <see langword="null"/> for none.</value>
    public Func<DateOnly>? Max { get; init; }

    /// <summary>Gets or initializes which days between the least and the greatest can't be picked, and why.</summary>
    /// <value>
    /// A function, read as a signal, that gives the reason a day can't be picked, an empty string for no reason given, and
    /// <see langword="null"/> for a day that can; or <see langword="null"/> if all can.
    /// </value>
    /// <remarks>
    /// <para>Assistive technology says the reason after the day's name, so the focus goes to such a day too. A range can't end on
    /// one, but it can go over them: refuse such a range in <see cref="OnChange"/>.</para>
    /// <para>It is called for the 42 days as the month turns. Give it strings made ahead, and turning allocates nothing.</para>
    /// </remarks>
    public Func<DateOnly, string?>? Unavailable { get; init; }

    /// <summary>Gets or initializes what day is today, read as a signal.</summary>
    /// <value>
    /// A function that gives the day, or <see langword="null"/> for the computer's date, which moves on at midnight. After the computer
    /// slept through midnight, or its clock was set, it is right again once the window is active, or within ten minutes.
    /// </value>
    public Func<DateOnly>? Today { get; init; }

    /// <summary>The computer's clock.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>Gets or initializes how dates are written and which day a week starts with.</summary>
    /// <value>
    /// The names, the patterns of a month and a date, the first day of the week and the rule for the week's number. The default is the
    /// current culture's.
    /// </value>
    /// <remarks>
    /// An app that is built without cultures (<c>InvariantGlobalization</c>) makes one:
    /// <c>new DateTimeFormatInfo { FirstDayOfWeek = DayOfWeek.Monday, YearMonthPattern = "MMMM yyyy" }</c>. One for another calendar
    /// than the Gregorian is read with that one in its place.
    /// </remarks>
    public DateTimeFormatInfo Format
    {
        get => _format;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _format = Gregorian(value);
        }
    }

    /// <summary>Gets or initializes the day a week starts with, where it isn't the one of <see cref="Format"/>.</summary>
    /// <value>The day, or <see langword="null"/> for the one of <see cref="Format"/>.</value>
    public DayOfWeek? FirstDayOfWeek { get; init; }

    /// <summary>Gets or initializes the words said to assistive technology beside the names of days and months.</summary>
    /// <value>The words. The default is in English.</value>
    public CalendarWords Words { get; init; } = new();

    /// <summary>Gets or initializes a function, read as a signal, that says whether the calendar is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while it is disabled, or <see langword="null"/> if it never is.</value>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets or initializes the handler asked before the days change, with those picked.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>
    /// A single day comes as a range of that day. Canceling the details leaves the value as it was; a range then waits for another
    /// second end.
    /// </remarks>
    public ChangeHandler<DayRange>? OnChange { get; init; }

    /// <summary>Gets the days chosen, read as a signal.</summary>
    /// <value>The range, or the day as a range of one, or <see langword="null"/> for none. Of several days it is the first that was picked.</value>
    public DayRange? Chosen =>
        _range is not null ? _range.Value
        : _day is not null ? new DayRange(_day.Value, _day.Value)
        : _maybe is not null ? _maybe.Value is { } day ? new DayRange(day, day) : null
        : _several!.TryGetFirst(out var first) ? new DayRange(first, first) : null;

    /// <summary>Gets a value indicating whether a range is half picked, read as a signal.</summary>
    /// <value><see langword="true"/> from the first press to the second; otherwise, <see langword="false"/>.</value>
    public bool IsPicking => _from.Value >= 0;

    /// <summary>Gets what the calendar shows at once, read as a signal.</summary>
    /// <value>The days of a month, the months of a year or the years of a decade. The default is <see cref="CalendarZoom.Month"/>.</value>
    /// <remarks>Show <see cref="Days"/> or <see cref="Periods"/> by it. A calendar without a <see cref="Title"/> that zooms stays at the month.</remarks>
    public CalendarZoom Zoom => _zoom.Value;

    /// <summary>Gets a value indicating whether the calendar picks a range of days.</summary>
    /// <value><see langword="true"/> if it was made with a signal of a <see cref="DayRange"/>; otherwise, <see langword="false"/>.</value>
    public bool PicksRange => _range is not null;

    /// <summary>The numbers of the first and the last day of the range, chosen or previewed; the first comes after the last where there is none.</summary>
    internal (int First, int Last) Ends => _ends.Value;

    internal bool PicksSeveral => _several is not null;

    /// <summary>Called as a day or a whole range was picked, after the value was set.</summary>
    internal Action? Picked { get; set; }

    internal DayOfWeek WeekStart => FirstDayOfWeek ?? _format.FirstDayOfWeek;

    internal int FirstShown => _first.Value;

    /// <summary>The node to put the focus on as the calendar opens.</summary>
    internal Node Stop => _stop;

    int Least => Min is { } min ? min().DayNumber : 0;

    int Most => Max is { } max ? max().DayNumber : LastDay;

    DateOnly Now => Today is { } today ? today() : _clock.Value;

    bool IsOff => Disabled is { } off && off();

    /// <summary>The same words with the Gregorian calendar, whose months a <see cref="DateOnly"/>'s are. Every culture allows it.</summary>
    static DateTimeFormatInfo Gregorian(DateTimeFormatInfo format)
    {
        if (format.Calendar is GregorianCalendar)
        {
            return format;
        }

        var ours = (DateTimeFormatInfo)format.Clone();
        ours.Calendar = new GregorianCalendar();
        return ours;
    }

    static int MonthOf(DateOnly day) => day.Year * 12 + day.Month - 1;

    static DateOnly FirstOf(int month) => new(month / 12, month % 12 + 1, 1);

    /// <summary>A day by its number, held between two others. Where they are the wrong way round it is the least.</summary>
    static int Held(int day, int least, int most) => Math.Max(least, Math.Min(day, most));

    internal static void Write(TextBuilder text, DateOnly date, string pattern, DateTimeFormatInfo format)
    {
        Span<char> words = stackalloc char[128];
        if (date.TryFormat(words, out int length, pattern, format))
        {
            text.Append(words[..length]);
        }
        else
        {
            text.Append(date.ToString(pattern, format));
        }
    }

    /// <summary>Turns to a day's month, and makes it the day that Tab stops on, and that has the focus if a day has it.</summary>
    /// <param name="day">The day, which is not picked by it.</param>
    public void Show(DateOnly day)
    {
        using (UntrackScope())
        {
            MoveTo(day.DayNumber);
        }
    }

    /// <summary>Goes back to the month of the chosen day, or of today, and drops the first day of a range half picked.</summary>
    /// <remarks>Call it as a popup of the app's own opens the calendar. A <see cref="DatePicker"/> does.</remarks>
    public void Reset()
    {
        using (UntrackScope())
        using (BatchScope())
        {
            _start.Ensure();
            Tell();
            _from.Value = _over.Value = _at.Value = -1;
            _zoom.Value = CalendarZoom.Month;
            TurnTo(MonthOf(StartMonth()));
        }
    }

    /// <summary>Forgets the first day of a range half picked.</summary>
    internal void Drop() => _from.Value = -1;

    /// <summary>Moves the focus to the day that Tab stops on, or the month or the year.</summary>
    /// <returns><see langword="true"/> if it took the focus; otherwise, <see langword="false"/>, as while the calendar isn't shown.</returns>
    public bool Focus()
    {
        if (!_stop.IsAlive || !_stop.CanFocus)
        {
            return false;
        }

        _stop.Focus();
        return true;
    }

    /// <summary>Gets a value indicating whether the calendar can be turned, read as a signal.</summary>
    /// <param name="by">How far: 1 for the next month, -1 for the one before, and so on. It counts years while the months show, and decades while the years do.</param>
    /// <returns><see langword="true"/> if a day there can be reached; otherwise, <see langword="false"/>.</returns>
    public bool CanTurn(int by)
    {
        int month = MonthOf(Month.Value), least = MonthOf(DateOnly.FromDayNumber(Least)), most = MonthOf(DateOnly.FromDayNumber(Most)), per = Step(_zoom.Value);
        int to = month / per + by;
        return by < 0 ? to >= least / per : to <= most / per;
    }

    /// <summary>Turns the calendar, as its buttons do.</summary>
    /// <param name="by">How far: 1 for the next month, -1 for the one before, and so on. It counts years while the months show, and decades while the years do.</param>
    /// <remarks>It does nothing where <see cref="CanTurn"/> says it can't.</remarks>
    public void Turn(int by)
    {
        using (UntrackScope())
        {
            if (by != 0 && CanTurn(by))
            {
                Tell();
                TurnMonths(by * Step(_zoom.Peek()));
            }
        }
    }

    /// <summary>Shows the months of the year, or from there the years of the decade.</summary>
    /// <remarks>The focus goes along if a day or a month has it.</remarks>
    public void ZoomOut() => ZoomTo(_zoom.Peek() + 1);

    /// <summary>Shows the months of the year again, or from there the days of the month.</summary>
    /// <remarks>The focus goes along if a month or a year has it.</remarks>
    public void ZoomIn() => ZoomTo(_zoom.Peek() - 1);

    void ZoomTo(CalendarZoom zoom)
    {
        if (zoom <= CalendarZoom.Decade)
        {
            using (BatchScope())
            {
                _enters |= _focused.IsAlive;
                _zoom.Value = zoom;
            }
        }
    }

    /// <summary>Writes what the calendar shows: the month and its year, the year, or the first and the last year of the decade.</summary>
    /// <param name="text">The text to write to, as <c>Text(calendar.WriteTitle)</c> gives it.</param>
    public void WriteTitle(TextBuilder text)
    {
        var month = Month.Value;
        switch (_zoom.Value)
        {
            case CalendarZoom.Month:
                Write(text, month, _format.YearMonthPattern, _format);
                break;
            case CalendarZoom.Year:
                text.Append(month.Year);
                break;
            default:
                int first = month.Year / 10 * 10;
                text.Append(Math.Max(1, first)).Append('–').Append(first + 9);
                break;
        }
    }

    /// <summary>Makes a node the calendar, which holds its parts.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Escape in it drops the first day of a range half picked, or goes back from the months to the days; any other Escape is left for
    /// what is around it. Control and Up or Down go to the months and the years and back.
    /// </remarks>
    public Node Root(Node node)
    {
        _start.Ensure();
        node.DefaultRole(Role.Group);
        if (Disabled is { } disabled)
        {
            node.Disabled(disabled);
        }

        return node.OnKeyDown(RootKey);
    }

    /// <summary>Makes a node the title: a change of what it says is announced.</summary>
    /// <param name="node">The node, which shows what <see cref="WriteTitle"/> writes.</param>
    /// <param name="zooms">Whether it is a button that shows the months of the year, and from there the years of the decade.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node, bool zooms = false)
    {
        _start.Ensure();
        node.Live();
        _zooms |= zooms;
        return zooms
            ? node.Role(Role.Button).OnClick(this, static (c, _) => c.ZoomOut()).Disabled(() => _zoom.Value == CalendarZoom.Decade).FocusableWhenDisabled()
            : node;
    }

    /// <summary>Makes a node the button that goes back a month, or a year or ten as the calendar shows more.</summary>
    /// <param name="node">The button, which needs no name of its own.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is disabled where the least day is reached, and keeps the focus then.</remarks>
    public Node Previous(Node node) => Turner(node, -1);

    /// <summary>Makes a node the button that goes on a month, or a year or ten as the calendar shows more.</summary>
    /// <param name="node">The button, which needs no name of its own.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is disabled where the greatest day is reached, and keeps the focus then.</remarks>
    public Node Next(Node node) => Turner(node, 1);

    Node Turner(Node node, int by)
    {
        _start.Ensure();
        return node.Role(Role.Button).OnClick(this, by, static (c, by, _) => c.Turn(by)).Disabled(() => !CanTurn(by)).FocusableWhenDisabled()
            .DefaultLabel(text => text.Append((_zoom.Value, by) switch
            {
                (CalendarZoom.Month, < 0) => Words.PreviousMonth,
                (CalendarZoom.Month, _) => Words.NextMonth,
                (CalendarZoom.Year, < 0) => Words.PreviousYear,
                (CalendarZoom.Year, _) => Words.NextYear,
                (_, < 0) => Words.PreviousDecade,
                _ => Words.NextDecade,
            }));
    }

    /// <summary>Adds the names of the seven days to a node, from the one a week starts with.</summary>
    /// <param name="into">The node to add them to.</param>
    /// <param name="build">Builds a node for a day, which shows as much of its name as there is room for. Assistive technology says all of it.</param>
    /// <returns><paramref name="into"/>.</returns>
    public Node WeekDays(Node into, Func<DayOfWeek, Node> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        for (int i = 0; i < 7; i++)
        {
            var day = (DayOfWeek)(((int)WeekStart + i) % 7);
            into.Child(build(day).Role(Role.ColumnHeader).DefaultLabel(_format.GetDayName(day)));
        }

        return into.Role(Role.Row);
    }

    /// <summary>Adds the days to a node, in six rows of a week.</summary>
    /// <param name="into">The node to add the weeks to.</param>
    /// <param name="build">Builds a node for a place, whose day it reads as signals: it shows another as the month turns.</param>
    /// <param name="week">Builds the node of a week, which its days are added to, or <see langword="null"/> for a plain row. It can hold the week's number.</param>
    /// <returns><paramref name="into"/>.</returns>
    public Node Days(Node into, Func<CalendarDay, Node> build, Func<CalendarWeek, Node>? week = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        _start.Ensure();
        _onward = ReadingDirection.Value == TextDirection.RightToLeft ? -1 : 1;
        KeepsTime(into).Role(Role.Grid).DefaultLabel(WriteTitle).OnKeyDown(DayKey);
        if (_range is not null || _several is { Mode: SelectionMode.Multiple })
        {
            into.Multiselectable();
        }

        for (int w = 0; w < 6; w++)
        {
            var row = week is null ? Div().FlexRow() : week((_weeks ??= new CalendarWeek[6])[w] ??= new CalendarWeek(this, w));
            for (int i = w * 7; i < w * 7 + 7; i++)
            {
                row.Child(Wire(build(_days[i]), _days[i]));
            }

            into.Child(row.Role(Role.Row));
        }

        _built.Value = _built.Peek() + 1;
        return into;
    }

    Node Wire(Node node, CalendarDay day)
    {
        day.Node = node;
        node.Role(Role.Cell).OnClick(day, static (d, e) => d.Calendar.Press(d, in e)).TabStop(false)
            .Selected(() => day.IsChosen).Current(() => day.IsToday).Disabled(() => day.IsUnavailable).DefaultLabel(day.WriteName)
            .OnHover(on =>
            {
                if (on)
                {
                    _over.Value = day.Place;
                }
                else if (_over.Peek() == day.Place)
                {
                    _over.Value = -1;
                }
            })
            .OnFocus(on =>
            {
                Focused(day.Node, on);
                if (on && !Untrack(() => day.IsOutside))
                {
                    _at.Value = _first.Peek() + day.Place;
                }
            });
        return Unavailable is null ? node : node.PartDescription(() => day.Reason.Value);
    }

    void Focused(Node node, bool on)
    {
        if (on)
        {
            _focused = node;
        }
        else if (_focused == node)
        {
            _focused = default;
        }
    }

    /// <summary>Adds the months of the year, or the years of the decade, to a node, in four rows of four.</summary>
    /// <param name="into">The node to add the rows to.</param>
    /// <param name="build">Builds a node for a place, whose month or year it reads as signals.</param>
    /// <returns><paramref name="into"/>.</returns>
    /// <remarks>Show it while <see cref="Zoom"/> isn't <see cref="CalendarZoom.Month"/>. A press goes to the month or the year.</remarks>
    public Node Periods(Node into, Func<CalendarPeriod, Node> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _start.Ensure();
        if (_periods is null)
        {
            _periods = new CalendarPeriod[Periods16];
            for (int i = 0; i < Periods16; i++)
            {
                _periods[i] = new CalendarPeriod(this, i);
            }
        }

        _startPeriods.Ensure();
        KeepsTime(into).Role(Role.Grid).DefaultLabel(WriteTitle).OnKeyDown(PeriodKey);
        for (int r = 0; r < 4; r++)
        {
            var row = Div().FlexRow();
            for (int i = r * 4; i < r * 4 + 4; i++)
            {
                var period = _periods[i];
                row.Child(period.Node = build(period).Role(Role.Cell).OnClick(period, static (p, _) => p.Calendar.Enter(p)).TabStop(false)
                    .Current(() => period.IsNow).Disabled(() => period.IsUnavailable).DefaultLabel(period.WriteWholeName)
                    .OnFocus(on => Focused(period.Node, on)));
            }

            into.Child(row.Role(Role.Row));
        }

        _built.Value = _built.Peek() + 1;
        return into;
    }

    /// <summary>Brings the computer's date up to date.</summary>
    /// <returns>How long to wait before the next time: until just after midnight, or <see cref="LongestWait"/> if that is sooner.</returns>
    TimeSpan Tell()
    {
        if (Today is not null)
        {
            return LongestWait;
        }

        var now = Clock.GetLocalNow();
        _clock.Value = DateOnly.FromDateTime(now.DateTime);
        var left = TimeSpan.FromDays(1) - now.TimeOfDay + TimeSpan.FromMilliseconds(50);
        return left < LongestWait ? left : LongestWait;
    }

    /// <summary>Keeps the computer's date up to date for as long as a grid that marks today is built.</summary>
    Node KeepsTime(Node grid)
    {
        if (Today is not null)
        {
            return grid;
        }

        Ticker? next = null;
        next = Ticker(Wait);
        Wait();
        return grid.OnWindowActive(active =>
        {
            if (active)
            {
                Wait();
            }
        });

        void Wait()
        {
            if (grid.IsAlive)
            {
                next!.Start(Tell());
            }
        }
    }

    DateOnly StartMonth()
    {
        int day = Chosen is { } chosen ? chosen.First.DayNumber : Held(Now.DayNumber, Least, Most);
        return FirstOf(MonthOf(DateOnly.FromDayNumber(day)));
    }

    /// <summary>Gives the places their days, and what the month, the bounds and the clock make of each.</summary>
    void Arrange()
    {
        var month = Month.Value;
        int one = FirstOf(MonthOf(month)).DayNumber, length = DateTime.DaysInMonth(month.Year, month.Month);
        int first = StartOfWeek(one);
        int least = Least, most = Most, today = Now.DayNumber;
        for (int i = 0; i < Places; i++)
        {
            int day = first + i;
            var marks = day < one || day >= one + length ? CalendarMarks.Outside : CalendarMarks.None;
            string? why = null;
            if (day is < 0 or > LastDay)
            {
                marks |= CalendarMarks.Missing | CalendarMarks.Unavailable;
            }
            else if (day < least || day > most)
            {
                marks |= CalendarMarks.Beyond | CalendarMarks.Unavailable;
            }
            else if (Unavailable is { } unavailable && (why = unavailable(DateOnly.FromDayNumber(day))) is not null)
            {
                marks |= CalendarMarks.Unavailable;
            }

            _days[i].Arranged = day == today ? marks | CalendarMarks.Now : marks;
            if (Unavailable is not null)
            {
                _days[i].Reason.Value = why ?? "";
            }
        }

        _first.Value = first;
        _arranged.Value = _arranged.Peek() + 1;
    }

    /// <summary>Says of each day whether it is picked, or would be. Only the days that differ tell who reads them.</summary>
    void Mark()
    {
        _ = _arranged.Value;
        int first = _first.Value, from = _from.Value, lo = int.MaxValue, hi = -1;
        var inside = CalendarMarks.Chosen;
        if (from >= 0)
        {
            int to = _over.Value is >= 0 and var over ? first + over : _at.Value is >= 0 and var at ? at : from;
            if (to - first is >= 0 and < Places and var place && (_days[place].Arranged & CalendarMarks.Unavailable) != 0)
            {
                to = from;
            }

            (lo, hi, inside) = (Math.Min(from, to), Math.Max(from, to), CalendarMarks.Preview);
        }
        else if (_several is not null)
        {
            _ = _several.Count;
        }
        else if (Chosen is { } chosen)
        {
            (lo, hi) = (chosen.First.DayNumber, chosen.Last.DayNumber);
        }

        if (PicksRange)
        {
            _ends.Value = (lo, hi);
        }

        using (UntrackScope())
        {
            for (int i = 0; i < Places; i++)
            {
                int day = first + i;
                var marks = _days[i].Arranged;
                if ((marks & CalendarMarks.Missing) != 0)
                {
                    _days[i].Marks = marks;
                    continue;
                }

                if (day >= lo && day <= hi || _several is not null && _several.IsSelected(DateOnly.FromDayNumber(day)))
                {
                    marks |= inside;
                }

                if (PicksRange)
                {
                    marks |= (day == lo ? CalendarMarks.First : 0) | (day == hi ? CalendarMarks.Last : 0) | (day == from ? CalendarMarks.Chosen : 0);
                }

                _days[i].Marks = marks;
            }
        }
    }

    /// <summary>Shows days that the app chose, and not the calendar, and takes them for the answer to a range half picked.</summary>
    void Follow()
    {
        if (_several is not null)
        {
            return;
        }

        var now = Chosen;
        using (UntrackScope())
        {
            if (!_follows || now == _seen)
            {
                (_follows, _seen) = (true, now);
                return;
            }

            _seen = now;
            _from.Value = _at.Value = -1;
            if (now is { } chosen && MonthOf(Month.Peek()) is var month && (MonthOf(chosen.Last) < month || MonthOf(chosen.First) > month))
            {
                TurnTo(MonthOf(chosen.First));
            }
        }
    }

    /// <summary>The day Tab stops on: where the focus was, the chosen one, today, or the first that can be reached, in the month shown.</summary>
    int StopDay()
    {
        int month = MonthOf(Month.Value), one = FirstOf(month).DayNumber, last = one + DateTime.DaysInMonth(month / 12, month % 12 + 1) - 1;
        int least = Math.Max(one, Least), most = Math.Min(last, Most);
        if (least > most)
        {
            return one;
        }

        if (_at.Value is var at && at >= least && at <= most)
        {
            return at;
        }

        if (Chosen is { } chosen)
        {
            if (chosen.First.DayNumber is var first && first >= least && first <= most)
            {
                return first;
            }

            if (chosen.Last.DayNumber is var end && end >= least && end <= most)
            {
                return end;
            }
        }

        return Now.DayNumber is var today && today >= least && today <= most ? today : least;
    }

    /// <summary>Makes one node the Tab stop, and keeps the focus on it where a day, a month or a year has it.</summary>
    void PlaceStop()
    {
        _ = _built.Value;
        bool off = IsOff;
        var zoom = _zoom.Value;
        Node node = default;
        if (zoom == CalendarZoom.Month)
        {
            int place = StopDay() - _first.Value;
            node = place is >= 0 and < Places ? _days[place].Node : default;
        }
        else if (_periods is not null)
        {
            int month = MonthOf(Month.Value), place = (zoom == CalendarZoom.Year ? month : month / 12) - FirstPeriod(zoom, month);
            node = place is >= 0 and < Periods16 ? _periods[place].Node : default;
        }

        if (_stop != node && _stop.IsAlive)
        {
            _stop.TabStop(false);
        }

        _stop = node;
        for (int i = 0; i < Places && zoom == CalendarZoom.Month; i++)
        {
            if (_days[i].Node is { IsAlive: true } day)
            {
                day.FocusableWhenDisabled(!off);
            }
        }

        if (!node.IsAlive)
        {
            return;
        }

        node.TabStop(!off);
        if (_enters || _focused.IsAlive && _focused != node)
        {
            _enters = false;
            node.Focus();
            node.ScrollIntoView();
        }
    }

    /// <summary>How many months a turn is.</summary>
    static int Step(CalendarZoom zoom) => zoom switch { CalendarZoom.Month => 1, CalendarZoom.Year => 12, _ => 120 };

    void TurnMonths(int by)
    {
        int least = MonthOf(DateOnly.FromDayNumber(Least)), most = MonthOf(DateOnly.FromDayNumber(Most));
        TurnTo(Held(MonthOf(Month.Peek()) + by, least, most));
    }

    void TurnTo(int month)
    {
        month = Held(month, FirstMonth, LastMonth);
        if (MonthOf(Month.Peek()) != month)
        {
            Month.Value = FirstOf(month);
        }
    }

    void MoveTo(int day)
    {
        int least = Least, most = Most;
        if (least > most)
        {
            return;
        }

        day = Held(day, least, most);
        using (BatchScope())
        {
            (_over.Value, _at.Value) = (-1, day);
            TurnTo(MonthOf(DateOnly.FromDayNumber(day)));
        }
    }

    /// <summary>The same day of a month so many later, or the last that month has.</summary>
    static int MonthsOn(int day, int months)
    {
        var date = DateOnly.FromDayNumber(day);
        int to = MonthOf(date) + months;
        if (to is < FirstMonth or > LastMonth)
        {
            return months < 0 ? 0 : LastDay;
        }

        return FirstOf(to).DayNumber + Math.Min(date.Day, DateTime.DaysInMonth(to / 12, to % 12 + 1)) - 1;
    }

    /// <summary>The day with the focus, or the one that would have it.</summary>
    int FocusedDay()
    {
        foreach (var day in _days)
        {
            if (day.Node == _focused && _focused.IsAlive)
            {
                return _first.Peek() + day.Place;
            }
        }

        return Untrack(StopDay);
    }

    bool RootKey(KeyDownEvent k)
    {
        var zoom = _zoom.Peek();
        if (k.Modifiers == Modifiers.None && k.Key == Key.Escape)
        {
            if (_from.Peek() >= 0)
            {
                _from.Value = -1;
                return true;
            }

            if (zoom == CalendarZoom.Month)
            {
                return false;
            }

            _enters = true;
            _zoom.Value = CalendarZoom.Month;
            return true;
        }

        if (k.Modifiers != Modifiers.Control || k.Key is not (Key.Up or Key.Down) || !_zooms || IsOff)
        {
            return false;
        }

        if (k.Key == Key.Up)
        {
            ZoomOut();
        }
        else if (zoom > CalendarZoom.Month)
        {
            ZoomIn();
        }

        return true;
    }

    bool DayKey(KeyDownEvent k)
    {
        if (IsOff)
        {
            return false;
        }

        int day = FocusedDay();
        if (PicksRange && k.Modifiers == Modifiers.Shift && k.Key is Key.Enter or Key.Space)
        {
            if (!k.IsRepeat)
            {
                Pick(day, extends: true, ChangeDetails.From(k, ChangeReason.ItemPress, _focused));
            }

            return true;
        }

        int? to = k.Modifiers switch
        {
            Modifiers.None => k.Key switch
            {
                Key.Left => day - _onward,
                Key.Right => day + _onward,
                Key.Up => day - 7,
                Key.Down => day + 7,
                Key.Home => StartOfWeek(day),
                Key.End => StartOfWeek(day) + 6,
                Key.PageUp => MonthsOn(day, -1),
                Key.PageDown => MonthsOn(day, 1),
                _ => null,
            },
            Modifiers.Shift => k.Key switch
            {
                Key.PageUp => MonthsOn(day, -12),
                Key.PageDown => MonthsOn(day, 12),
                _ => null,
            },
            _ => null,
        };
        if (to is not { } there)
        {
            return false;
        }

        MoveTo(there);
        return true;
    }

    int StartOfWeek(int day) => day - ((day + 1) % 7 - (int)WeekStart + 7) % 7;

    bool PeriodKey(KeyDownEvent k)
    {
        if (IsOff || k.Modifiers != Modifiers.None)
        {
            return false;
        }

        int per = _zoom.Peek() == CalendarZoom.Year ? 1 : 12, column = MonthOf(Month.Peek()) / per % 4;
        int? by = k.Key switch
        {
            Key.Left => -_onward,
            Key.Right => _onward,
            Key.Up => -4,
            Key.Down => 4,
            Key.Home => -column,
            Key.End => 3 - column,
            Key.PageUp => per == 1 ? -12 : -10,
            Key.PageDown => per == 1 ? 12 : 10,
            _ => null,
        };
        if (by is not { } periods)
        {
            return false;
        }

        TurnMonths(periods * per);
        return true;
    }

    internal void Press(CalendarDay day, in ClickEvent click) =>
        Pick(_first.Peek() + day.Place, (click.Modifiers & Modifiers.Shift) != 0, ChangeDetails.From(click, ChangeReason.ItemPress, day.Node));

    /// <summary>A day is pressed: it is the one, or the first of a range, or the second end.</summary>
    void Pick(int day, bool extends, ChangeDetails details)
    {
        int place = day - _first.Peek();
        if (IsOff || place is < 0 or >= Places || (_days[place].Arranged & CalendarMarks.Unavailable) != 0)
        {
            return;
        }

        MoveTo(day);
        var date = DateOnly.FromDayNumber(day);
        if (_range is null)
        {
            Choose(new DayRange(date, date), ref details);
        }
        else if (_from.Peek() is >= 0 and var from)
        {
            Choose(new DayRange(DateOnly.FromDayNumber(from), date), ref details);
        }
        else if (extends && _range.Peek() is { } range)
        {
            Choose(new DayRange(range.First, date), ref details);
        }
        else
        {
            _from.Value = day;
        }
    }

    void Choose(DayRange days, ref ChangeDetails details)
    {
        OnChange?.Invoke(days, ref details);
        if (details.IsCanceled)
        {
            return;
        }

        if (_several is not null)
        {
            bool changed = _several.Mode == SelectionMode.Multiple ? _several.Toggle(days.First, ref details) : _several.Replace(days.First, ref details);
            if (!changed)
            {
                return;
            }
        }
        else
        {
            using (BatchScope())
            {
                _seen = days;
                _from.Value = -1;
                if (_range is not null)
                {
                    _range.Value = days;
                }
                else if (_maybe is not null)
                {
                    _maybe.Value = days.First;
                }
                else
                {
                    _day!.Value = days.First;
                }
            }
        }

        Picked?.Invoke();
    }

    /// <summary>A month or a year is pressed: the calendar goes to it, and shows its days or its months.</summary>
    internal void Enter(CalendarPeriod period)
    {
        if (IsOff)
        {
            return;
        }

        using (BatchScope())
        {
            int to = MonthOf(period.Date), least = MonthOf(DateOnly.FromDayNumber(Least)), most = MonthOf(DateOnly.FromDayNumber(Most));
            _enters = true;
            TurnTo(Held(_zoom.Peek() == CalendarZoom.Year ? to : to + MonthOf(Month.Peek()) % 12, least, most));
            _zoom.Value = _zoom.Peek() - 1;
        }
    }

    /// <summary>The month or the year at the first place, counted from the year 0. A year's months start at a row, and so does every fourth year.</summary>
    static int FirstPeriod(CalendarZoom zoom, int month) => zoom == CalendarZoom.Year ? month / 12 * 12 : month / 120 * 10 / 4 * 4;

    internal DateOnly PeriodAt(int place)
    {
        var zoom = _zoom.Value;
        int at = FirstPeriod(zoom, MonthOf(Month.Value)) + place;
        return FirstOf(Held(zoom == CalendarZoom.Year ? at : at * 12, FirstMonth, LastMonth));
    }

    void ArrangePeriods()
    {
        var zoom = _zoom.Value;
        if (zoom == CalendarZoom.Month)
        {
            return;
        }

        int month = MonthOf(Month.Value), first = FirstPeriod(zoom, month), per = zoom == CalendarZoom.Year ? 1 : 12;
        int least = MonthOf(DateOnly.FromDayNumber(Least)) / per, most = MonthOf(DateOnly.FromDayNumber(Most)) / per, now = MonthOf(Now) / per;
        for (int i = 0; i < Periods16; i++)
        {
            int at = first + i;
            bool outside = zoom == CalendarZoom.Year ? at / 12 != month / 12 : at / 10 != month / 120;
            _periods![i].Marks = (outside ? CalendarMarks.Outside : 0) | (at == now ? CalendarMarks.Now : 0)
                | (at < least || at > most ? CalendarMarks.Unavailable : 0)
                | (at * per is < FirstMonth or > LastMonth ? CalendarMarks.Missing : 0);
        }
    }
}
