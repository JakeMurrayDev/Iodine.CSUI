namespace Iodine.Headless.CSUI;

/// <summary>Represents the days from one to another, both of them in it.</summary>
/// <remarks>A <see cref="Calendar"/> picks one. A range of no days is a <see langword="null"/> one.</remarks>
public readonly record struct DayRange
{
    /// <summary>Initializes a new instance of the <see cref="DayRange"/> record.</summary>
    /// <param name="one">One end, which can be the later one.</param>
    /// <param name="other">The other end.</param>
    public DayRange(DateOnly one, DateOnly other) => (First, Last) = one <= other ? (one, other) : (other, one);

    /// <summary>Gets the first day.</summary>
    /// <value>The first day, which is in the range.</value>
    public DateOnly First { get; }

    /// <summary>Gets the last day.</summary>
    /// <value>The last day, which is in the range.</value>
    public DateOnly Last { get; }

    /// <summary>Gets how many days there are.</summary>
    /// <value>The number of days, at least 1.</value>
    public int Days => Last.DayNumber - First.DayNumber + 1;

    /// <summary>Returns a value indicating whether a day is in the range.</summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> if it is one of the range's days; otherwise, <see langword="false"/>.</returns>
    public bool Contains(DateOnly day) => day >= First && day <= Last;
}
