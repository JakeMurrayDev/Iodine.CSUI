using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// Whether the screen dims, turns off and locks by itself, as the system is set to. SDL is made for games: it keeps the screen on
/// from its start to its end unless told otherwise, and has one switch for the whole process.
/// </summary>
internal static class ScreenSleep
{
    /// <summary>
    /// Tells the system whether to keep the screen on. SDL's own switch says how it is now, so nothing is told twice, and one
    /// that something else turned is turned back.
    /// </summary>
    public static void Hold(bool on)
    {
        if (on != (bool)SDL_ScreenSaverEnabled())
        {
            return;
        }

        if (!(on ? SDL_DisableScreenSaver() : SDL_EnableScreenSaver()))
        {
            Diagnostics.Report(DiagnosticOrigin.Platform, $"The system didn't take whether to keep the screen on ({(on ? "on" : "off")}): {SDL_GetError()}");
        }
    }
}
