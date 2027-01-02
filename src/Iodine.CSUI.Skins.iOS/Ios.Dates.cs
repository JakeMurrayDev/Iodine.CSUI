using System.Globalization;

using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a control that picks a day, a time or both, as a <c>UIDatePicker</c> draws one.</summary>
    /// <remarks>
    /// The names, their order, the first day of the week and whether the hours go to 12 or 24 are those of
    /// <paramref name="format"/>. An app built with invariant globalization has no culture's, so it gives the ones it wants.
    /// The calendar is always the Gregorian one, whose months and years are written in the words of the culture, also where the
    /// culture's own is another, as in Thailand, Saudi Arabia and Iran.
    /// </remarks>
    /// <param name="value">
    /// The signal that holds the date and time. A picker of one leaves the other as it is, and all leave its <see cref="DateTime.Kind"/>.
    /// A date outside the range stays until a person picks another.
    /// </param>
    /// <param name="mode">What is picked.</param>
    /// <param name="style">How the picker is drawn.</param>
    /// <param name="min">The earliest date and time, or <see langword="null"/> for none.</param>
    /// <param name="max">The latest date and time, or <see langword="null"/> for none.</param>
    /// <param name="format">How dates are written, or <see langword="null"/> for the current culture's way where the picker is built.</param>
    /// <param name="disabled">A function that says whether the picker is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The picker's node: 216 points high with wheels, and 330 points wide with a calendar, or as wide as there is room.</returns>
    public static Node DatePicker(Signal<DateTime> value, IosDatePickerMode mode = IosDatePickerMode.Date, IosDatePickerStyle style = IosDatePickerStyle.Compact,
        DateTime? min = null, DateTime? max = null, DateTimeFormatInfo? format = null, Func<bool>? disabled = null)
    {
        var dates = new Dates(value, min ?? DateTime.MinValue, max ?? DateTime.MaxValue, Gregorian(format ?? DateTimeFormatInfo.CurrentInfo), mode == IosDatePickerMode.Date, disabled);
        return style switch
        {
            IosDatePickerStyle.Wheels => dates.Wheels(mode),
            IosDatePickerStyle.Inline => mode == IosDatePickerMode.Time ? dates.Wheels(mode) : dates.Calendar(mode == IosDatePickerMode.DateAndTime),
            _ => dates.Compact(mode),
        };
    }

    /// <summary>The same words with the Gregorian calendar, since a <see cref="DateTime"/>'s month and year are Gregorian ones. Every culture allows it.</summary>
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

    /// <summary>A date picker's value and the words it is written in.</summary>
    sealed class Dates(Signal<DateTime> value, DateTime min, DateTime max, DateTimeFormatInfo format, bool daysAlone, Func<bool>? disabled)
    {
        static readonly string[] s_numbers = [.. Enumerable.Range(0, 60).Select(static n => n.ToString(CultureInfo.InvariantCulture))];
        static readonly string[] s_minutes = [.. Enumerable.Range(0, 60).Select(static n => n.ToString("00", CultureInfo.InvariantCulture))];

        readonly string[] _months = [.. format.MonthNames.Take(12)];
        readonly string _day = Before(format.MonthDayPattern, 'M', 'd') ? "ddd MMM d" : "ddd d MMM";

        static bool Before(string pattern, char one, char other) =>
            pattern.IndexOf(one, StringComparison.Ordinal) < pattern.IndexOf(other, StringComparison.Ordinal);

        bool Halves => format.ShortTimePattern.Contains('t', StringComparison.Ordinal);

        /// <summary>Takes a date, or the nearest in the range. Where only the day is chosen the time stays, whatever the range's is.</summary>
        void Take(DateTime date) => value.Value = DateTime.SpecifyKind(!daysAlone ? date < min ? min : date > max ? max : date
            : Date(Math.Clamp(DayOf(date), DayOf(min), DayOf(max))) + date.TimeOfDay, value.Peek().Kind);

        static DateTime On(int year, int month, int day, TimeSpan time) =>
            new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month))) + time;

        /// <summary>The days since the first there is, which numbers the rows of a wheel of days.</summary>
        static int DayOf(DateTime date) => (int)(date.Ticks / TimeSpan.TicksPerDay);

        /// <summary>A day by its number, or the nearest there is: a calendar has places before the first day of all and after the last.</summary>
        static DateTime Date(int day) => DateTime.MinValue.AddDays(Math.Clamp(day, 0, DayOf(DateTime.MaxValue)));

        /// <summary>The months since the year 0, which numbers a calendar's pages.</summary>
        static int MonthOf(DateTime date) => date.Year * 12 + date.Month - 1;

        /// <summary>
        /// A wheel for a part of the date: which row the date is on, and the date that another row makes of it. Where the rows are
        /// too many for strings made ahead, <paramref name="write"/> writes them as they come by.
        /// </summary>
        Node Part(Func<DateTime, int> row, Func<DateTime, int, DateTime> with, Func<int> count, Func<int, string> title, string label, string widest,
            TextAlign align, float lead, float trail, bool loops = false, Action<TextBuilder, int>? write = null)
        {
            var at = Signal(row(value.Peek()));
            Effect(() => at.Value = row(value.Value));
            var wheel = new HL.Wheel(at, count)
            {
                RowText = title,
                Loops = loops,
                Disabled = disabled,
                OnChange = (to, ref details) =>
                {
                    Take(with(value.Peek(), to));
                    if (row(value.Peek()) != to)
                    {
                        details.Cancel();
                    }
                },
            };
            return Wheel(wheel, widest, align, lead, trail, write).Label(label);
        }

        public Node Wheels(IosDatePickerMode mode)
        {
            var columns = Div().FlexRow().JustifyCenter().Gap(5).Px(9);
            if (mode == IosDatePickerMode.Date)
            {
                foreach (char part in format.ShortDatePattern.Where(static c => c is 'd' or 'M' or 'y').Distinct())
                {
                    columns.Child(part switch { 'M' => Months(), 'd' => Days(), _ => Years() });
                }

                return WheelFrame(columns);
            }

            if (mode == IosDatePickerMode.DateAndTime)
            {
                int first = DayOf(min);
                columns.Child(Part(d => DayOf(d) - first, (d, i) => Date(first + i) + d.TimeOfDay, () => DayOf(max) - first + 1, i => Date(first + i).ToString(_day, format),
                    "Day", new DateTime(2025, 11, 26).ToString(_day, format), TextAlign.End, 0, 10.3f, write: (text, i) =>
                    {
                        Span<char> day = stackalloc char[80];
                        Date(first + i).TryFormat(day, out int length, _day, format);
                        text.Append(day[..length]);
                    }));
            }

            Hours(columns, mode == IosDatePickerMode.Time);
            return WheelFrame(columns);
        }

        Node Months() => Part(static d => d.Month - 1, static (d, i) => On(d.Year, i + 1, d.Day, d.TimeOfDay), static () => 12, i => _months[i],
            "Month", _months.MaxBy(static m => m.Length)!, TextAlign.Start, 2.6f, 22.5f, loops: true);

        Node Days() => Part(static d => d.Day - 1, static (d, i) => On(d.Year, d.Month, i + 1, d.TimeOfDay), () => DateTime.DaysInMonth(value.Value.Year, value.Value.Month),
            static i => s_numbers[i + 1], "Day", "30", TextAlign.End, 0, 20, loops: true);

        Node Years() => Part(d => d.Year - min.Year, (d, i) => On(min.Year + i, d.Month, d.Day, d.TimeOfDay), () => max.Year - min.Year + 1, i => (min.Year + i).ToString(CultureInfo.InvariantCulture),
            "Year", "2000", TextAlign.Start, 10, 10, write: (text, i) => text.Append(min.Year + i));

        void Hours(Node columns, bool alone)
        {
            bool halves = Halves;
            columns.Children(
                Part(d => halves ? (d.Hour + 11) % 12 + (d.Hour >= 12 ? 12 : 0) : d.Hour, (d, i) => d.Date + new TimeSpan(halves ? (i + 1) % 12 + (i >= 12 ? 12 : 0) : i, d.Minute, d.Second),
                    static () => 24, i => halves ? s_numbers[i % 12 + 1] : s_numbers[i], "Hour", "00", TextAlign.End, 0, alone ? 26 : 16, loops: true),
                Part(static d => d.Minute, static (d, i) => d.Date + new TimeSpan(d.Hour, i, d.Second), static () => 60, static i => s_minutes[i],
                    "Minute", "00", TextAlign.End, 11, 10, loops: true));
            if (halves)
            {
                columns.Child(Part(static d => d.Hour / 12, static (d, i) => d.Date + new TimeSpan(d.Hour % 12 + i * 12, d.Minute, d.Second), static () => 2,
                    i => i == 0 ? format.AMDesignator : format.PMDesignator, "Before or after noon", format.AMDesignator, TextAlign.Center, alone ? 15 : 8, alone ? 15 : 10));
            }
        }

        /// <summary>A month's days in rows of a week, which share the height of six where the month has fewer. It is one Tab stop: the arrow keys move the day, Page Up and Page Down the month.</summary>
        public Node Calendar(bool time, bool popup = false)
        {
            var month = Signal(FirstOf(value.Peek()));
            var wheels = Signal(false);
            Effect(() => month.Value = FirstOf(value.Value));
            float cell = popup ? 38 : time ? 39 : 49.333f, circle = popup ? 38 : time ? 39 : 44;
            Func<Theme, Rgba> arrows = popup ? static t => t.Text : static t => t.Accent;
            int week = (int)format.FirstDayOfWeek, onward = Mirrored ? -1 : 1;
            var first = Memo(() => DayOf(month.Value) - ((int)month.Value.DayOfWeek - week + 7) % 7);
            int today = DayOf(DateTime.Today);

            void Turn(int by)
            {
                int to = MonthOf(month.Peek()) + by;
                if (by < 0 ? to >= MonthOf(min) : to <= MonthOf(max))
                {
                    month.Value = new DateTime(to / 12, to % 12 + 1, 1);
                }
            }

            var grid = Div().FlexCol().Focusable().Role(Role.Grid).Label(() => month.Value.ToString(format.YearMonthPattern, format));
            for (int r = 0; r < 6; r++)
            {
                int line = r * 7;
                var days = Div().FlexRow().Flex1().Role(Role.Row).Hidden(() => DayOf(month.Value) + DateTime.DaysInMonth(month.Value.Year, month.Value.Month) <= first.Value + line);
                for (int c = 0; c < 7; c++)
                {
                    int place = line + c;
                    days.Child(DayCell(() => first.Value + place, month, today, circle));
                }

                grid.Child(days);
            }

            grid.OnKeyDown(e =>
            {
                var from = value.Peek();
                int days = e.Key switch { Key.Left => -onward, Key.Right => onward, Key.Up => -7, Key.Down => 7, _ => 0 }, months = e.Key switch { Key.PageUp => -1, Key.PageDown => 1, _ => 0 };
                if (e.Modifiers != Modifiers.None || days == 0 && months == 0 || disabled is not null && Untrack(disabled))
                {
                    return false;
                }

                int day = DayOf(from) + days, to = MonthOf(from) + months;
                if (months < 0 ? to >= MonthOf(min) : months > 0 ? to <= MonthOf(max) : days < 0 ? day >= DayOf(min) : day <= DayOf(max))
                {
                    Take(months == 0 ? Date(day) + from.TimeOfDay : On(to / 12, to % 12 + 1, from.Day, from.TimeOfDay));
                }

                return true;
            });
            bool turned = false;
            grid.OnPan(e =>
            {
                if (e.Phase == PanPhase.Began)
                {
                    turned = false;
                }
                else if (e.Phase == PanPhase.Changed && !turned && MathF.Abs(e.Moved.X) > 60)
                {
                    turned = true;
                    Turn(e.Moved.X * onward < 0 ? 1 : -1);
                }

                return true;
            }, Orientation.Horizontal);

            var title = CalendarFont(Div().MinW(0).FlexRow().ItemsCenter().Gap(4), IosTextStyle.Headline).SemiBold().HitOutset(4, 11).Children(
                Text(() => month.Value.ToString(format.YearMonthPattern, format)).MinW(0).Truncate(),
                Svg(Glyphs.RightBold).Size(static () => 14 * CalendarScale).FlexNone().AccessibilityHidden().TextColor(static t => t.Accent)
                    .Transform(() => Transform.Rotate(wheels.Value ? 90 : Mirrored ? 180 : 0)).Transition(StyleProps.Transform, 250))
                .Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Text)));
            Node Chevron(SvgDocument glyph, string label, int by) => new HL.Button { Disabled = disabled }.Root(
                Div().Flex1().HFull().FlexRow().ItemsCenter().JustifyCenter().HitOutset(0, 3).TextColor(arrows)
                    .Active(s => s.TextColor(t => Themed.Pressed(t, arrows(t))))
                    .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel))
                    .Label(label).Child(Svg(glyph).Size(static () => 21 * CalendarScale).AccessibilityHidden())).OnClick(_ => Turn(by));

            bool mirrored = Mirrored;
            var calendar = Div().W(popup ? 320 : 330).MaxW(Length.Fraction(1)).Px(popup ? 10.667f : 0).FlexCol().Pt(16).Pb(popup ? 18 : time ? 0 : 10.667f).Children(
                Div().H(static () => TextSizes.Height(IosTextStyle.Headline, CalendarScale) + 17.333f).Ps(popup ? 9.333f : 12).FlexRow().ItemsCenter().Children(
                    new HL.Button { Disabled = disabled }.Root(title).Expanded(() => wheels.Value).OnClick(_ => wheels.Value = !wheels.Peek()),
                    Div().Flex1(),
                    Div().W(static () => 86.667f + 9.333f * Growth).MinW(static () => 44 * CalendarScale).FlexShrink(100).HFull().FlexRow().Me(popup ? -8.667f : -6).Hidden(() => wheels.Value).Children(Chevron(mirrored ? Glyphs.RightBold : Glyphs.LeftBold, "Previous month", -1), Chevron(mirrored ? Glyphs.LeftBold : Glyphs.RightBold, "Next month", 1))),
                Div().FlexCol().Pt(16).Px(() => popup ? 0 : 8.4f * Growth).Hidden(() => wheels.Value).Children(
                    DayNames(week),
                    grid.H(cell * 6)));
            calendar.Show(() => wheels.Value, () => Div().H(cell * 6 + 32).FlexCol().JustifyCenter().Child(WheelFrame(
                Div().FlexRow().JustifyCenter().Gap(5).Px(9).Children(Before(format.YearMonthPattern, 'y', 'M') ? [Years(), Months()] : [Months(), Years()]))));
            return time
                ? calendar.Child(Font(Div().FlexRow().ItemsCenter().JustifyBetween().Px(8).Pt(41), IosTextStyle.Headline).Children(Text("Time"), TimeCapsule()))
                : calendar;
        }

        /// <summary>The text of a calendar stops growing at the largest of the usual sizes, as its days have no more room.</summary>
        static float CalendarScale => Math.Min(Preferences.TextScale, 23 / 17f);

        /// <summary>How far the text is from the usual size to the largest of a calendar's, from 0 to 1.</summary>
        static float Growth => Math.Max(0, (CalendarScale - 1) * 17 / 6);

        /// <summary>A text style in a calendar.</summary>
        static Node CalendarFont(Node node, IosTextStyle style) =>
            node.FixedTextSize().Bind(() => TextSizes.Of(style, CalendarScale), static (n, size) => Sized(n, size));

        static void Sized(Node node, float size) => node.TextSize(size).Leading(1.2f).Tracking(TextSizes.Tracking(size));

        /// <summary>
        /// The names of the days, from the one a week starts with. They share one size: the text's, or the largest that keeps the
        /// widest of them clear of its neighbours, as a language's names or a font's letters can be wider than a column.
        /// </summary>
        Node DayNames(int week)
        {
            const float Apart = 3;
            var names = Div().FlexRow().H(static () => TextSizes.Height(IosTextStyle.Footnote, CalendarScale) + 1).FixedTextSize().SemiBold()
                .TextColor(static t => t.TextMuted).AccessibilityHidden();
            var words = new Node[7];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = Text(format.AbbreviatedDayNames[(week + i) % 7].ToUpperInvariant()).NoWrap();
                names.Child(Div().Flex1().FlexRow().JustifyCenter().Child(words[i]));
            }

            float size = 0;
            var widest = Signal(0f);
            names.Bind(() =>
            {
                float usual = TextSizes.Of(IosTextStyle.Footnote, CalendarScale), room = names.BoundsIn(names).Width / words.Length - Apart;
                return widest.Value > 0 && room > 0 ? Math.Min(usual, room / widest.Value) : usual;
            }, (n, to) => Sized(n, size = to));
            Effect(() =>
            {
                float width = 0;
                foreach (var word in words)
                {
                    width = Math.Max(width, word.BoundsIn(names).Width);
                }

                float each = width / size;
                if (Math.Abs(each - widest.Peek()) > 0.02f * widest.Peek())
                {
                    widest.Value = each;
                }
            });
            return names;
        }

        static DateTime FirstOf(DateTime date) => new(date.Year, date.Month, 1);

        Node DayCell(Func<int> day, Signal<DateTime> month, int today, float circle)
        {
            bool Shown() => day() >= DayOf(month.Value) && day() < DayOf(month.Value) + DateTime.DaysInMonth(month.Value.Year, month.Value.Month);
            bool Chosen() => day() == DayOf(value.Value);
            bool Off() => day() < DayOf(min) || day() > DayOf(max) || disabled is not null && disabled();
            var disc = CalendarFont(Div().Size(circle).FlexNone().RoundedFull().FlexRow().ItemsCenter().JustifyCenter(), IosTextStyle.Title3)
                .State(NodeStates.Selected, Chosen)
                .When(NodeStates.Selected, static s => s.SemiBold())
                .Bg(t => day() == today ? Chosen() ? t.Accent : t.Accent.WithAlpha(0.12f) : Chosen() ? t.Text : Rgba.Transparent)
                .TextColor(t => Chosen() ? day() == today ? t.TextOnAccent : t.Background : Off() ? IosColors.TertiaryLabel(t) : day() == today ? Themed.Readable(t, t.Accent, t.Accent.WithAlpha(0.12f)) : t.Text)
                .Child(Text(() => s_numbers[Date(day()).Day]));
            return Div().Flex1().FlexRow().Child(Div().Flex1().FlexRow().ItemsCenter().JustifyCenter().Role(Role.Button).Selected(Chosen).PartHidden(() => !Shown())
                .Label(() => Date(day()).ToString(format.LongDatePattern, format)).Disabled(Off)
                .OnClick(e =>
                {
                    int to = Untrack(day);
                    if (to != DayOf(value.Peek()))
                    {
                        Take(Date(to) + value.Peek().TimeOfDay);
                        Haptics.Answer(e.Pointer, Haptic.Selection);
                    }
                })
                .Child(disc));
        }

        public Node Compact(IosDatePickerMode mode) => mode switch
        {
            IosDatePickerMode.Date => DateCapsule(),
            IosDatePickerMode.Time => TimeCapsule(),
            _ => Div().MinW(0).FlexRow().FlexWrap().ItemsStretch().Gap(4).Children(DateCapsule(), TimeCapsule()),
        };

        Node DateCapsule() => Opening(() => value.Value.ToString(Medium(), format), "Date", 14, () => Calendar(time: false, popup: true));

        Node TimeCapsule() => Opening(() => value.Value.ToString(format.ShortTimePattern, format), "Time", 15.667f, () => Wheels(IosDatePickerMode.Time).W(260));

        /// <summary>UIKit's medium date: the month's short name, and the rest in the order of the culture's short date.</summary>
        string Medium()
        {
            string order = string.Concat(format.ShortDatePattern.Where(static c => c is 'd' or 'M' or 'y').Distinct());
            return order switch { "Mdy" => "MMM d, yyyy", "yMd" => "yyyy MMM d", _ => "d MMM yyyy" };
        }

        Node Opening(Func<string> text, string label, float around, Func<Node> content)
        {
            var capsule = Capsule(Font(Div().MinW(0).FlexRow().ItemsCenter().Px(12).HitOutset(0, 5), IosTextStyle.Body))
                .MinH(() => TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + around)
                .Bg(IosColors.TertiarySystemFill)
                .Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Text)))
                .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel))
                .Weight(FontWeight.Normal).Label(() => $"{label}, {text()}")
                .Child(Text(text));
            return PopoverAt(new HL.Button { Disabled = disabled }.Root(capsule), content, Side.Bottom, -11, 28, null);
        }
    }
}
