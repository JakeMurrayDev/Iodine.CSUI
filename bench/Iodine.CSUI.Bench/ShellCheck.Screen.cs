using System.Diagnostics;

using Iodine.CSUI;

using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

static unsafe partial class ShellCheck
{
    /// <summary>
    /// An open window leaves the screen to the system's setting, as SDL doesn't by itself. One that shows a node made with
    /// <see cref="NodeExtensions.KeepScreenOn(Node, Func{bool})"/> keeps it on, for as long as the person can see that node: read
    /// from SDL, and on macOS from the system's own list of who keeps the display on.
    /// </summary>
    static void ScreenChecks(TextSystem text)
    {
        var plain = Small("Plain", 0, text);
        PumpUntil(() => plain.IsSeen);
        Screen("an open window leaves the screen to the system's setting", on: false);

        var (playing, hidden) = (Signal(true), Signal(false));
        var film = Small("Film", 1, text);
        var page = SignalWindow.Mount(film, () => Div().SizeFull().Child(Div().Size(40).Hidden(() => hidden.Value).KeepScreenOn(() => playing.Value)));
        film.Frame += () => page.Draw();
        PumpUntil(() => film.KeepsScreenOn);
        Screen("a film that plays keeps the screen on", on: true);

        playing.Value = false;
        Pump(2);
        Screen("a film paused lets it sleep", on: false);
        playing.Value = true;
        Pump(2);
        Screen("a film that goes on keeps it on again", on: true);
        hidden.Value = true;
        Pump(2);
        Screen("a film hidden lets it sleep", on: false);
        hidden.Value = false;
        Pump(2);

        film.Minimize();
        PumpUntil(() => !film.IsSeen);
        Pump(2);
        Screen("a film's window minimized lets it sleep", on: false);
        film.State = WindowState.Normal;
        PumpUntil(() => film.IsSeen);
        Pump(2);
        Screen("a film's window brought back keeps it on", on: true);

        Platform.Become(AppState.Background);
        Screen("an app put in the background lets it sleep at once", on: false);
        Platform.Become(AppState.Active);
        Pump(2);
        Screen("an app brought back keeps it on", on: true);

        film.Close();
        Pump(2);
        Screen("a film's window closed lets it sleep", on: false);

        var again = Small("Disposed", 1, text);
        var root = SignalWindow.Mount(again, () => Div().SizeFull().KeepScreenOn());
        again.Frame += () => root.Draw();
        PumpUntil(() => again.KeepsScreenOn);
        Screen("a window whose root asks keeps it on", on: true);
        again.Dispose();
        Screen("a window disposed outside the loop lets it sleep", on: false);

        page.Dispose();
        root.Dispose();
        plain.Dispose();
        Pump(2);
    }

    static void Screen(string what, bool on)
    {
        bool sdl = !(bool)SDL_ScreenSaverEnabled();
        string held = OperatingSystem.IsMacOS() ? HeldByUs() : "";
        Check(what, sdl == on && (!OperatingSystem.IsMacOS() || held.Length > 0 == on), $"SDL {(sdl ? "holds it on" : "lets it sleep")}{(held.Length > 0 ? ", " + held : "")}");
    }

    /// <summary>What macOS says this process holds of the display, as <c>pmset -g assertions</c> lists it.</summary>
    static string HeldByUs()
    {
        using var pmset = Process.Start(new ProcessStartInfo("/usr/bin/pmset", ["-g", "assertions"]) { RedirectStandardOutput = true })!;
        string all = pmset.StandardOutput.ReadToEnd();
        pmset.WaitForExit();
        return all.Split('\n').FirstOrDefault(static line => line.Contains($"pid {Environment.ProcessId}(", StringComparison.Ordinal)
            && line.Contains("PreventUserIdleDisplaySleep", StringComparison.Ordinal))?.Trim() ?? "";
    }
}
