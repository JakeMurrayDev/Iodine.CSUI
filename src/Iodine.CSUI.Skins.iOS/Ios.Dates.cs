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
    /// The calendar is the Gregorian one.
    /// </remarks>
    /// <param name="value">The signal that holds the date and time. A picker of one leaves the other as it is.</param>
    /// <param name="mode">What is picked.</param>
    /// <param name="style">How the picker is drawn.</param>
    /// <param name="min">The earliest date and time, or <see langword="null"/> for none.</param>
    /// <param name="max">The latest date and time, or <see langword="null"/> for none.</param>
    /// <param name="format">How dates are written, or <see langword="null"/> for the current culture's way where the picker is built.</param>
    /// <param name="disabled">A function that says whether the picker is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The picker's node: 216 points high with wheels, and 330 points wide with a calendar.</returns>
    public static Node DatePicker(Signal<DateTime> value, IosDatePickerMode mode = IosDatePickerMode.Date, IosDatePickerStyle style = IosDatePickerStyle.Compact,
        DateTime? min = null, DateTime? max = null, DateTimeFormatInfo? format = null, Func<bool>? disabled = null)
    {
        var dates = new Dates(value, min ?? DateTime.MinValue, max ?? DateTime.MaxValue, format ?? DateTimeFormatInfo.CurrentInfo, mode == IosDatePickerMode.Date, disabled);
        return style switch
        {
            IosDatePickerStyle.Wheels => dates.Wheels(mode),
            IosDatePickerStyle.Inline => mode == IosDatePickerMode.Time ? dates.Wheels(mode) : dates.Calendar(mode == IosDatePickerMode.DateAndTime),
            _ => dates.Compact(mode),
        };
    }

    /// <summary>A date picker's value and the words it is written in.</summary>
    sealed class Dates(Signal<DateTime> value, DateTime min, DateTime max, DateTimeFormatInfo format, bool daysAlone, Func<bool>? disabled)
    {
        static readonly string[] s_numbers = [.. Enumerable.Range(0, 60).Select(static n => n.ToString(CultureInfo.InvariantCulture))];
        static readonly string[] s_minutes = [.. Enumerable.Range(0, 60).Select(static n => n.ToString("00", CultureInfo.InvariantCulture))];

        readonly string[] _months = [.. format.MonthNames.Take(12)];
        readonly Dictionary<int, string> _years = [], _days = [];

        bool Halves => format.ShortTimePattern.Contains('t', StringComparison.Ordinal);

        /// <summary>Takes a date, or the nearest in the range. Where only the day is chosen the time stays, whatever the range's is.</summary>
        void Take(DateTime date) => value.Value = !daysAlone ? date < min ? min : date > max ? max : date
            : DayOf(date) < DayOf(min) ? min.Date + date.TimeOfDay : DayOf(date) > DayOf(max) ? max.Date + date.TimeOfDay : date;

        static DateTime On(int year, int month, int day, TimeSpan time) =>
            new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month))) + time;

        /// <summary>The days since the first there is, which numbers the rows of a wheel of days.</summary>
        static int DayOf(DateTime date) => (int)(date.Ticks / TimeSpan.TicksPerDay);

        string Year(int year) => _years.TryGetValue(year, out string? text) ? text : _years[year] = year.ToString(CultureInfo.InvariantCulture);

        string Day(int day)
        {
            if (!_days.TryGetValue(day, out string? text))
            {
                var date = DateTime.MinValue.AddDays(day);
                string named = format.MonthDayPattern.IndexOf('M', StringComparison.Ordinal) < format.MonthDayPattern.IndexOf('d', StringComparison.Ordinal) ? "ddd MMM d" : "ddd d MMM";
                _days[day] = text = date.ToString(named, format);
            }

            return text;
        }

        /// <summary>A wheel for a part of the date: which row the date is on, and the date that another row makes of it.</summary>
        Node Part(Func<DateTime, int> row, Func<DateTime, int, DateTime> with, Func<int> count, Func<int, string> title, string label, string widest,
            TextAlign align, float lead, float trail, bool loops = false)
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
            return Wheel(wheel, widest, align, lead, trail).Label(label);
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
                columns.Child(Part(d => DayOf(d) - first, (d, i) => DateTime.MinValue.AddDays(first + i) + d.TimeOfDay, () => DayOf(max) - first + 1, i => Day(first + i),
                    "Day", Day(DayOf(new DateTime(2025, 11, 26))), TextAlign.End, 0, 10.3f));
            }

            Hours(columns, mode == IosDatePickerMode.Time);
            return WheelFrame(columns);
        }

        Node Months() => Part(static d => d.Month - 1, static (d, i) => On(d.Year, i + 1, d.Day, d.TimeOfDay), static () => 12, i => _months[i],
            "Month", _months.MaxBy(static m => m.Length)!, TextAlign.Start, 2.6f, 22.5f, loops: true);

        Node Days() => Part(static d => d.Day - 1, static (d, i) => On(d.Year, d.Month, i + 1, d.TimeOfDay), () => DateTime.DaysInMonth(value.Value.Year, value.Value.Month),
            static i => s_numbers[i + 1], "Day", "30", TextAlign.End, 0, 20, loops: true);

        Node Years() => Part(d => d.Year - min.Year, (d, i) => On(min.Year + i, d.Month, d.Day, d.TimeOfDay), () => max.Year - min.Year + 1, i => Year(min.Year + i),
            "Year", "2000", TextAlign.Start, 10, 10);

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
                var from = month.Peek();
                int number = from.Year * 12 + from.Month - 1 + by;
                if (number >= min.Year * 12 + min.Month - 1 && number <= max.Year * 12 + max.Month - 1)
                {
                    month.Value = new DateTime(number / 12, number % 12 + 1, 1);
                }
            }

            var names = Div().FlexRow().H(() => TextSizes.Height(IosTextStyle.Footnote, CalendarScale) + 1);
            for (int i = 0; i < 7; i++)
            {
                names.Child(Div().Flex1().FlexRow().JustifyCenter().Child(Text(format.AbbreviatedDayNames[(week + i) % 7].ToUpperInvariant()).NoWrap()));
            }

            var grid = Div().FlexCol().Focusable().Role(Role.Grid).Label(() => month.Value.ToString(format.YearMonthPattern, format));
            for (int r = 0; r < 6; r++)
            {
                int line = r * 7;
                var days = Div().FlexRow().Flex1().Role(Role.Row).Hidden(() => DayOf(month.Value.AddMonths(1)) <= first.Value + line);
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

                if (days < 0 ? from - min >= TimeSpan.FromDays(-days) : max - from >= TimeSpan.FromDays(days) && (months <= 0 || from.Year < max.Year || from.Month < max.Month))
                {
                    Take(months < 0 && from.Year == min.Year && from.Month == min.Month ? from : from.AddDays(days).AddMonths(months));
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

            var title = CalendarFont(Div().FlexRow().ItemsCenter().Gap(4), IosTextStyle.Headline).SemiBold().HitOutset(4, 11).Children(
                Text(() => month.Value.ToString(format.YearMonthPattern, format)).NoWrap(),
                Svg(Glyphs.RightBold).Size(static () => 14 * CalendarScale).AccessibilityHidden().TextColor(static t => t.Accent)
                    .Transform(() => Transform.Rotate(wheels.Value ? 90 : Mirrored ? 180 : 0)).Transition(StyleProps.Transform, 250))
                .Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Text)));
            Node Chevron(SvgDocument glyph, string label, int by) => new HL.Button { Disabled = disabled }.Root(
                Div().W(static () => 43.333f + 4.667f * Growth).HFull().FlexRow().ItemsCenter().JustifyCenter().HitOutset(0, 3).TextColor(arrows)
                    .Active(s => s.TextColor(t => Themed.Pressed(t, arrows(t))))
                    .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel))
                    .Label(label).Child(Svg(glyph).Size(static () => 21 * CalendarScale).AccessibilityHidden())).OnClick(_ => Turn(by));

            bool mirrored = Mirrored;
            var calendar = Div().W(popup ? 320 : 330).Px(popup ? 10.667f : 0).FlexCol().Pt(16).Pb(popup ? 18 : time ? 0 : 10.667f).Children(
                Div().H(static () => TextSizes.Height(IosTextStyle.Headline, CalendarScale) + 17.333f).Ps(popup ? 9.333f : 12).FlexRow().ItemsCenter().Children(
                    new HL.Button { Disabled = disabled }.Root(title).Expanded(() => wheels.Value).OnClick(_ => wheels.Value = !wheels.Peek()),
                    Div().Flex1(),
                    Div().FlexRow().Me(popup ? -8.667f : -6).Hidden(() => wheels.Value).Children(Chevron(mirrored ? Glyphs.RightBold : Glyphs.LeftBold, "Previous month", -1), Chevron(mirrored ? Glyphs.LeftBold : Glyphs.RightBold, "Next month", 1))),
                Div().FlexCol().Pt(16).Px(() => popup ? 0 : 8.4f * Growth).Hidden(() => wheels.Value).Children(
                    CalendarFont(names, IosTextStyle.Footnote, most: 17).SemiBold().TextColor(static t => t.TextMuted).AccessibilityHidden(),
                    grid.H(cell * 6)));
            calendar.Show(() => wheels.Value, () => Div().H(cell * 6 + 32).FlexCol().JustifyCenter().Child(WheelFrame(
                Div().FlexRow().JustifyCenter().Gap(5).Px(9).Children(format.YearMonthPattern.TrimStart().StartsWith('y') ? [Years(), Months()] : [Months(), Years()]))));
            return time
                ? calendar.Child(Font(Div().FlexRow().ItemsCenter().JustifyBetween().Px(8).Pt(41), IosTextStyle.Headline).Children(Text("Time"), TimeCapsule()))
                : calendar;
        }

        /// <summary>The text of a calendar stops growing at the largest of the usual sizes, as its days have no more room.</summary>
        static float CalendarScale => Math.Min(Preferences.TextScale, 23 / 17f);

        /// <summary>How far the text is from the usual size to the largest of a calendar's, from 0 to 1.</summary>
        static float Growth => Math.Max(0, (CalendarScale - 1) * 17 / 6);

        /// <summary>A text style in a calendar. The names of the days stop at a size where seven of them still stand apart, which UIKit's don't.</summary>
        static Node CalendarFont(Node node, IosTextStyle style, float most = float.MaxValue) => node.FixedTextSize().Bind(static () => CalendarScale, (n, scale) =>
        {
            float size = Math.Min(most, TextSizes.Of(style, scale));
            n.TextSize(size).Leading(1.2f).Tracking(TextSizes.Tracking(size));
        });

        static DateTime FirstOf(DateTime date) => new(date.Year, date.Month, 1);

        Node DayCell(Func<int> day, Signal<DateTime> month, int today, float circle)
        {
            bool Shown() => day() >= DayOf(month.Value) && day() < DayOf(month.Value) + DateTime.DaysInMonth(month.Value.Year, month.Value.Month);
            bool Chosen() => day() == DayOf(value.Value);
            bool Off() => day() < DayOf(min) || day() > DayOf(max) || disabled is not null && disabled();
            var disc = CalendarFont(Div().Size(circle).RoundedFull().FlexRow().ItemsCenter().JustifyCenter(), IosTextStyle.Title3)
                .State(NodeStates.Selected, Chosen)
                .When(NodeStates.Selected, static s => s.SemiBold())
                .Bg(t => day() == today ? Chosen() ? t.Accent : t.Accent.WithAlpha(0.12f) : Chosen() ? t.Text : Rgba.Transparent)
                .TextColor(t => Chosen() ? day() == today ? t.TextOnAccent : t.Background : Off() ? IosColors.TertiaryLabel(t) : day() == today ? Themed.Readable(t, t.Accent, t.Background) : t.Text)
                .Child(Text(() => s_numbers[DateTime.MinValue.AddDays(day()).Day]));
            return Div().Flex1().FlexRow().Child(Div().Flex1().FlexRow().ItemsCenter().JustifyCenter().Role(Role.Button).Selected(Chosen).PartHidden(() => !Shown())
                .Label(() => DateTime.MinValue.AddDays(day()).ToString(format.LongDatePattern, format)).Disabled(Off)
                .OnClick(e =>
                {
                    int to = Untrack(day);
                    if (to != DayOf(value.Peek()))
                    {
                        Take(DateTime.MinValue.AddDays(to) + value.Peek().TimeOfDay);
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
            var capsule = Capsule(Font(Div().FlexNone().FlexRow().ItemsCenter().Px(12).HitOutset(0, 5), IosTextStyle.Body))
                .MinH(() => TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + around)
                .Bg(IosColors.TertiarySystemFill)
                .Active(static s => s.TextColor(static t => Themed.Pressed(t, t.Text)))
                .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel))
                .Weight(FontWeight.Normal).Label(() => $"{label}, {text()}")
                .Child(Text(text).NoWrap());
            return PopoverAt(new HL.Button { Disabled = disabled }.Root(capsule), content, Side.Bottom, -11, 28, null);
        }
    }
}
