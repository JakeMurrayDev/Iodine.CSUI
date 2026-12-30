using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

static unsafe partial class ShellCheck
{
    /// <summary>
    /// A window that shows more than sRGB's colors, as it comes to other screens and its screen makes room above white. The
    /// screens are made up, as a Mac has one or two; the window, its surface and its Metal layer are real.
    /// </summary>
    static void ColorChecks(TextSystem text)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Console.WriteLine("colors: a window shows sRGB's everywhere but on macOS and iOS");
            return;
        }

        var good = new ScreenColors(IsWide: true, Headroom: 1, MostHeadroom: 8);
        var light = Signal(1f);
        int told = 0, drawn = 0;
        PlatformWindow.PretendScreen = good;
        var window = new PlatformWindow(new WindowOptions { Title = "Colors", Size = new Size(240, 160), Position = new Point(60, 120) }, text);
        var content = SignalWindow.Mount(window, () =>
        {
            var root = Div().SizeFull().Bg(Rgba.P3(1, 0, 0));
            Effect(() =>
            {
                _ = root.ScreenColors();
                told++;
            });
            return root.Child(Div().Size(50).Bg(() => Rgba.White.Brighten(light.Value)));
        });
        window.Frame += () => drawn += content.Draw() ? 1 : 0;
        try
        {
            Pump(5);
            string State() => $"{window.SurfaceFormat}, light {window.IsBright}, {window.ScreenColors}, told {told}, drawn {drawn}";
            Check("a window that asks for nothing is drawn in 8 bits on any screen, tagged sRGB",
                window.SurfaceFormat != SceneRenderer.WideFormat && window.ColorMatched == true && window.ScreenColors == ScreenColors.Standard, State());

            window.ColorRange = ColorRange.High;
            Check("asked for more, it is drawn in 16-bit floats, tagged as such, and its content hears of it once",
                PumpUntil(() => window.SurfaceFormat == SceneRenderer.WideFormat) && window.ColorMatched == true && !window.IsBright && told == 2, State());

            Moved(window, ScreenColors.Standard);
            Check("moved to a screen of sRGB's colors, it goes back to 8 bits",
                PumpUntil(() => window.SurfaceFormat != SceneRenderer.WideFormat) && window.ColorMatched == true, State());

            Moved(window, good);
            Check("and moved back, to 16-bit floats",
                PumpUntil(() => window.SurfaceFormat == SceneRenderer.WideFormat) && window.ColorMatched == true, State());

            light.Value = 4;
            Check("something brighter than white has the screen make room for it", PumpUntil(() => window.IsBright), State());
            drawn = 0;
            PlatformWindow.PretendScreen = good with { Headroom = 3 };
            Check("the room is noticed as it comes, with nothing said, and the window drawn again for it",
                PumpUntil(() => window.ScreenColors.Headroom == 3) && drawn > 0, State());

            SystemPower.Pretend = new PowerState(true, HeatLevel.Normal);
            SystemPower.Tell();
            Check("Low Power Mode takes it away", PumpUntil(() => !window.IsBright) && window.ScreenColors.Headroom == 1, State());
            SystemPower.Pretend = null;
            SystemPower.Tell();
            Check("and gives it back", PumpUntil(() => window.IsBright) && window.ScreenColors.Headroom == 3, State());

            light.Value = 1;
            Check("with nothing brighter left, the window lets go of it", PumpUntil(() => !window.IsBright), State());
            RunFor(TimeSpan.FromSeconds(2.2));
            drawn = 0;
            RunFor(TimeSpan.FromSeconds(0.5));
            Check("and then sleeps", drawn == 0, State());
        }
        finally
        {
            SystemPower.Pretend = null;
            PlatformWindow.PretendScreen = null;
            content.Dispose();
            window.Dispose();
            Pump(2);
        }
    }

    /// <summary>Tells a window that sleeps that it is on another screen, of the same size and density, as SDL does once it was dragged there.</summary>
    static void Moved(PlatformWindow window, ScreenColors screen)
    {
        RunFor(TimeSpan.FromSeconds(0.3));
        PlatformWindow.PretendScreen = screen;
        SDL_Event e = default;
        e.window.type = SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED;
        e.window.windowID = SDL_GetWindowID(window.SdlWindow);
        SDL_PushEvent(&e);
    }
}
