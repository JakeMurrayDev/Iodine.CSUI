namespace Iodine.CSUI;

/// <summary>Specifies whether the person can see the app and use it.</summary>
/// <remarks>
/// A phone puts apps away: one that isn't in front is suspended within seconds, and may be ended later without a word.
/// Save what matters on the way to <see cref="Background"/>. A desktop never does, so there an app is always
/// <see cref="Active"/>; whether a window is the one in use is <see cref="WindowFocusEvent"/>'s to say.
/// </remarks>
public enum AppState : byte
{
    /// <summary>Specifies an app in front, taking input.</summary>
    Active,

    /// <summary>
    /// Specifies an app that shows but takes no input for now: under a call, the notification or the control centre, in
    /// the app switcher, or on its way in or out. It goes on drawing.
    /// </summary>
    Inactive,

    /// <summary>Specifies an app nobody sees. It draws nothing, and the system suspends it soon.</summary>
    Background,
}
