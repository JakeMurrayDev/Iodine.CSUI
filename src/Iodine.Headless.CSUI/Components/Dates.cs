using Iodine.CSUI;

using H = Iodine.Headless.CSUI;

namespace Iodine.Headless.CSUI.Components;

/// <summary>Declares a calendar and connects its parts to the nearest root.</summary>
public static class Calendar
{
    static readonly Context<H.Calendar?> Scope = new();

    /// <summary>Gets the nearest calendar being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.Calendar? Current => Scope.Value;

    static H.Calendar Required => Current
        ?? throw new InvalidOperationException("Iodine: Build Calendar parts inside a matching Calendar.Root.");

    /// <summary>Builds the root of a calendar that picks a day and provides it to the parts built inside.</summary>
    /// <param name="day">The signal that holds the day, or <see langword="null"/> for none.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Signal<DateOnly?> day, Func<Node> build) => Root(new H.Calendar(day), build);

    /// <summary>Builds the root of a calendar that picks a range of days and provides it to the parts built inside.</summary>
    /// <param name="range">The signal that holds the range, or <see langword="null"/> for none.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(Signal<H.DayRange?> range, Func<Node> build) => Root(new H.Calendar(range), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Calendar component, Func<Node> build) => component.Root(UI.Provide(Scope, component, build));

    /// <inheritdoc cref="H.Calendar.Title"/>
    public static Node Title(Node node, bool zooms = false) => Required.Title(node, zooms);

    /// <inheritdoc cref="H.Calendar.Previous"/>
    public static Node Previous(Node node) => Required.Previous(node);

    /// <inheritdoc cref="H.Calendar.Next"/>
    public static Node Next(Node node) => Required.Next(node);

    /// <inheritdoc cref="H.Calendar.WeekDays"/>
    public static Node WeekDays(Node into, Func<DayOfWeek, Node> build) => Required.WeekDays(into, build);

    /// <inheritdoc cref="H.Calendar.Days"/>
    public static Node Days(Node into, Func<H.CalendarDay, Node> build, Func<H.CalendarWeek, Node>? week = null) => Required.Days(into, build, week);

    /// <inheritdoc cref="H.Calendar.Periods"/>
    public static Node Periods(Node into, Func<H.CalendarPeriod, Node> build) => Required.Periods(into, build);
}

/// <summary>Declares a date picker and connects its parts to the nearest root.</summary>
public static class DatePicker
{
    static readonly Context<H.DatePicker?> Scope = new();

    /// <summary>Gets the nearest date picker being built.</summary>
    /// <value>The component, or <see langword="null"/> outside a matching root.</value>
    public static H.DatePicker? Current => Scope.Value;

    static H.DatePicker Required => Current
        ?? throw new InvalidOperationException("Iodine: Build DatePicker parts inside a matching DatePicker.Root.");

    /// <summary>Builds a root and provides it to the parts built inside.</summary>
    /// <param name="calendar">The calendar it opens, with the day or the range it picks and its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <param name="open">The signal to use, or null for the default state.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.Calendar calendar, Func<Node> build, Signal<bool>? open = null) => Root(new H.DatePicker(calendar, open), build);

    /// <summary>Builds parts with the options of an existing component.</summary>
    /// <param name="component">The component with its options.</param>
    /// <param name="build">Builds the root node and its parts.</param>
    /// <returns>The node built by the function.</returns>
    public static Node Root(H.DatePicker component, Func<Node> build) => UI.Provide(Scope, component, build);

    /// <inheritdoc cref="H.DatePicker.Trigger"/>
    public static Node Trigger(Node node) => Required.Trigger(node);

    /// <inheritdoc cref="H.DatePicker.ValueText"/>
    public static Node ValueText(Node into, string? placeholder = null) => Required.ValueText(into, placeholder);

    /// <inheritdoc cref="H.DatePicker.Portal"/>
    public static Node Portal(Func<Node> build) => Required.Portal(build);

    /// <inheritdoc cref="H.DatePicker.Popup"/>
    public static Node Popup(Node node) => Required.Popup(node);
}
