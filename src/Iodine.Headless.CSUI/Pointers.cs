using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>Which of a component's two ways to press a pointer has: a finger's, which waits for the lift because until then it may scroll, or the mouse's.</summary>
internal static class Pointers
{
    /// <summary>Whether a pointer presses as a finger does: a finger, and a pen on a tablet.</summary>
    public static bool Taps(PointerKind? pointer) => pointer is { } kind && PlatformConventions.Current.Touches(kind);

    /// <summary>Whether a pointer acts as it goes down: the mouse, and a pen on a desktop.</summary>
    public static bool Clicks(PointerKind? pointer) => pointer is PointerKind.Mouse or PointerKind.Pen && !Taps(pointer);

    /// <summary>Whether a pointer shows what it is over before it presses: a pen that hovers is like the mouse everywhere.</summary>
    public static bool Hovers(PointerKind pointer) => pointer != PointerKind.Touch;
}
