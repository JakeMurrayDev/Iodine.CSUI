namespace Iodine.CSUI.Skins.iOS;

/// <summary>Specifies how a date picker is drawn, as UIKit's <c>UIDatePickerStyle</c> does.</summary>
public enum IosDatePickerStyle
{
    /// <summary>Specifies the date and the time on a capsule each, which open a calendar and wheels over the screen.</summary>
    Compact,

    /// <summary>Specifies wheels, one for each part of the date and the time.</summary>
    Wheels,

    /// <summary>Specifies a month's days, with the time under them on a capsule. A time alone is picked on wheels.</summary>
    Inline,
}
