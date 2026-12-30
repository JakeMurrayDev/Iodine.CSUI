using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    static readonly (string, string)[] s_periods = [("d", "Day"), ("w", "Week"), ("m", "Month")];

    static readonly (string, string)[] s_five = [("1", "One"), ("2", "Two"), ("3", "Three"), ("4", "Four"), ("5", "Five")];

    static (string, Func<Node>)[] Toggles =>
    [
        ("toggle-on", static () => Ios.Switch(Signal(true))),
        ("toggle-off", static () => Ios.Switch(Signal(false))),
        ("toggle-on-disabled", static () => Ios.Switch(Signal(true), disabled: Yes)),
        ("toggle-off-disabled", static () => Ios.Switch(Signal(false), disabled: Yes)),
    ];

    static (string, Func<Node>)[] Sliders =>
    [
        ("slider", static () => Ios.Slider(Signal(30.0))),
        ("slider-empty", static () => Ios.Slider(Signal(0.0))),
        ("slider-full", static () => Ios.Slider(Signal(100.0))),
        ("slider-disabled", static () => Ios.Slider(Signal(30.0), disabled: Yes)),
    ];

    static (string, Func<Node>)[] Steppers =>
    [
        ("stepper", static () => Ios.Stepper(Signal(5.0))),
        ("stepper-at-least", static () => Ios.Stepper(Signal(0.0))),
        ("stepper-disabled", static () => Ios.Stepper(Signal(5.0), disabled: Yes)),
    ];

    static (string, Func<Node>)[] Segments =>
    [
        ("segments-3", static () => Ios.Segmented(Signal("w"), s_periods)),
        ("segments-first", static () => Ios.Segmented(Signal("d"), s_periods)),
        ("segments-natural", static () => Ios.Segmented(Signal("w"), s_periods)),
        ("segments-5", static () => Ios.Segmented(Signal("5"), s_five)),
        ("segments-disabled", static () => Ios.Segmented(Signal("w"), s_periods, Yes)),
    ];

    static (string, Func<Node>)[] Dots =>
    [
        ("pages-5", static () => Ios.PageControl(Signal(1), static () => 5)),
        ("pages-prominent", static () => Ios.PageControl(Signal(1), static () => 5, background: true)),
        ("pages-20", static () => Ios.PageControl(Signal(9), static () => 20)),
    ];

    static (string, Func<Node>)[] Progress =>
    [
        ("progress-30", static () => Ios.ProgressBar(static () => 30)),
        ("progress-0", static () => Ios.ProgressBar(static () => 0)),
        ("progress-100", static () => Ios.ProgressBar(static () => 100)),
        ("activity", static () => Ios.ActivityIndicator()),
        ("activity-large", static () => Ios.ActivityIndicator(IosControlSize.Large)),
    ];

    static (string, Func<Node>)[] Fields =>
    [
        ("field", static () => Ios.TextField(Signal("Ada"))),
        ("field-empty", static () => Ios.TextField(Signal(""), "Name")),
        ("field-disabled", static () => Ios.TextField(Signal("Ada"), disabled: Yes)),
        ("field-plain", static () => Ios.TextField(Signal("Ada"), border: false)),
        ("field-secure", static () => Ios.SecureField(Signal("secret"))),
        ("text-area", static () => Ios.TextArea(Signal("A text view with two lines of text, which wrap."), rows: 2)),
    ];

    static (string, Func<Node>)[] Searches =>
    [
        ("search", static () => Div().FlexCol().Px(8).Pt(10).Pb(10).Child(Ios.SearchField(Signal("")))),
        ("search-text", static () => Div().FlexCol().Px(8).Pt(10).Pb(10).Child(Ios.SearchField(Signal("Ada")))),
        ("search-field", static () => Ios.SearchField(Signal(""), size: IosControlSize.Medium)),
        ("search-field-text", static () => Ios.SearchField(Signal("Ada"), size: IosControlSize.Medium)),
    ];

    static readonly (string, string)[] s_fruit =
        [.. new[] { "Apple", "Banana", "Cherry", "Damson", "Elderberry", "Fig", "Grape", "Hazelnut", "Ilama" }.Select(static f => (f, f))];

    static readonly string[] s_digits = ["1", "2", "3", "4", "5", "6", "7", "8", "9"];

    static Node Fruit(string chosen) => Ios.Picker(Signal(chosen), s_fruit, "Fruit");

    static Node FruitAndNumber() => Ios.Wheels(
        Ios.Wheel(Signal(4), static () => s_fruit.Length, static i => s_fruit[i].Item2, "Fruit"),
        Ios.Wheel(Signal(4), static () => s_digits.Length, static i => s_digits[i], "Number"));

    static (string, Func<Node>)[] Wheels =>
    [
        ("wheel", static () => Fruit("Elderberry")),
        ("wheel-2", FruitAndNumber),
        ("wheel-start", static () => Fruit("Apple")),
    ];

    /// <summary>How dates are written in the United States, which this app has no culture for: it is built with invariant globalization.</summary>
    public static readonly System.Globalization.DateTimeFormatInfo American = new()
    {
        ShortDatePattern = "M/d/yyyy",
        ShortTimePattern = "h:mm\u202ftt",
        LongDatePattern = "dddd, MMMM d, yyyy",
        MonthDayPattern = "MMMM d",
        YearMonthPattern = "MMMM yyyy",
    };

    static Node Picks(IosDatePickerMode mode, IosDatePickerStyle style) =>
        Ios.DatePicker(Signal(new DateTime(2025, 3, 13, 9, 30, 0)), mode, style, format: American);

    static (string, Func<Node>)[] Dates =>
    [
        ("date-compact", static () => Div().Ps(4).Child(Picks(IosDatePickerMode.Date, IosDatePickerStyle.Compact))),
        ("time-compact", static () => Picks(IosDatePickerMode.Time, IosDatePickerStyle.Compact)),
        ("date-time-compact", static () => Div().Ps(4).Child(Picks(IosDatePickerMode.DateAndTime, IosDatePickerStyle.Compact))),
    ];

    static (string, Func<Node>)[] DateWheels =>
    [
        ("date-wheels", static () => Picks(IosDatePickerMode.Date, IosDatePickerStyle.Wheels)),
        ("time-wheels", static () => Picks(IosDatePickerMode.Time, IosDatePickerStyle.Wheels)),
        ("date-time-wheels", static () => Picks(IosDatePickerMode.DateAndTime, IosDatePickerStyle.Wheels)),
    ];

    static (string, Func<Node>)[] Calendars =>
    [
        ("calendar", static () => Picks(IosDatePickerMode.Date, IosDatePickerStyle.Inline)),
        ("calendar-now", static () => Ios.DatePicker(Signal(DateTime.Now), style: IosDatePickerStyle.Inline, format: American)),
        ("calendar-near", static () => Ios.DatePicker(Signal(DateTime.Now.AddDays(-3)), style: IosDatePickerStyle.Inline, format: American)),
        ("calendar-time", static () => Picks(IosDatePickerMode.DateAndTime, IosDatePickerStyle.Inline)),
    ];
}
