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

        var light = Signal(1f);
        var over = Signal(false);
        int told = 0, drawn = 0;
        PlatformWindow.PretendScreen = s_bright;
        var window = new PlatformWindow(new WindowOptions { Title = "Colors", Size = new Size(240, 160), Position = new Point(60, 120) }, text);
        nint view = AppleView.New("NSView", default);
        var content = SignalWindow.Mount(window, () =>
        {
            var root = Div().SizeFull().Bg(Rgba.P3(1, 0, 0)).CornerCurve(CornerCurve.Continuous);
            Effect(() =>
            {
                _ = root.ScreenColors();
                told++;
            });
            return root.Children(
                    Div().Size(50).Bg(() => Rgba.White.Brighten(light.Value)),
                    Div().Absolute().Right(10).Bottom(10).Size(60).Rounded(16).Bg(Rgba.P3(0, 1, 0)).Border(2).BorderColor(() => Rgba.White.Brighten(light.Value)))
                .Show(() => over.Value, () => Div().Size(50).Children(NativeView(view).SizeFull(), Div().Absolute().Size(20).Bg(Rgba.White.Brighten(4))));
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

            var made = window.Gpu.Pipelines(SceneRenderer.WideFormat, text.Atlas.BytesPerPixel == 4, shortcuts: true, ranged: true);
            Check("with continuous corners in it, only the pipelines that draw both are made for that",
                made.Has(PipelineKind.Quad, curves: true) && !made.Has(PipelineKind.Quad, curves: false));

            Moved(window, ScreenColors.Standard);
            Check("moved to a screen of sRGB's colors, it goes back to 8 bits",
                PumpUntil(() => window.SurfaceFormat != SceneRenderer.WideFormat) && window.ColorMatched == true, State());

            Moved(window, s_bright);
            Check("and moved back, to 16-bit floats",
                PumpUntil(() => window.SurfaceFormat == SceneRenderer.WideFormat) && window.ColorMatched == true, State());

            Rest(TimeSpan.FromSeconds(0.3));
            drawn = 0;
            light.Value = 4;
            Check("something brighter than white has the screen make room for it, which is noticed as it comes and drawn for",
                PumpUntil(() => window.IsBright && window.ScreenColors.Headroom == 3 && drawn > 1), State());

            over.Value = true;
            Check("the layers over the system's views, made then, show it too",
                PumpUntil(() => window.Natives is { LayerCount: 1 }) && AppleScreen.IsExtended(window.Natives!.FirstLayer), State());
            over.Value = false;
            PumpUntil(() => window.Natives is null);

            bool part = window.PartOf(new Bounds(0, 0, 60, 10), out int x, out int y, out int width, out int height);
            var read = new byte[width * height * 4];
            window.ReadPart(x, y, width, height, read);
            Check("a picture of a part of it, as a drag takes one, is in 8 bits with its colors held to sRGB's",
                part && read.AsSpan(0, 4).SequenceEqual((ReadOnlySpan<byte>)[255, 255, 255, 255]) && read.AsSpan(read.Length - 4).SequenceEqual((ReadOnlySpan<byte>)[255, 0, 0, 255]),
                $"{read[0]} {read[1]} {read[2]} {read[3]}, {read[^4]} {read[^3]} {read[^2]} {read[^1]}");

            SDL_HideWindow(window.SdlWindow);
            Rest(TimeSpan.FromSeconds(1));
            Check("out of sight, it doesn't look at the screen", !window.LooksForLight && window.IsBright, State());
            SDL_ShowWindow(window.SdlWindow);
            Rest(TimeSpan.FromSeconds(2.5));
            PlatformWindow.PretendScreen = s_bright with { Headroom = 2 };
            Rest(TimeSpan.FromSeconds(1));
            Check("and seen again, it does: room that came or went is noticed, without a word from the system", window.ScreenColors.Headroom == 2, State());
            PlatformWindow.PretendScreen = s_bright;
            PumpUntil(() => window.ScreenColors.Headroom == 3);

            PlatformWindow.LightSettles = TimeSpan.FromSeconds(0.03);
            WalkColors(window, State);
            PlatformWindow.LightSettles = TimeSpan.FromSeconds(2);

            light.Value = 1;
            Check("with nothing brighter left, the window lets go of it", PumpUntil(() => !window.IsBright), State());
            Rest(TimeSpan.FromSeconds(2.2));
            drawn = 0;
            Rest(TimeSpan.FromSeconds(0.5));
            Check("and then sleeps", drawn == 0, State());
        }
        finally
        {
            PlatformWindow.LightSettles = TimeSpan.FromSeconds(2);
            Hold(0);
            PlatformWindow.PretendScreen = null;
            content.Dispose();
            window.Dispose();
            ObjC.Release(view);
            Pump(2);
        }
    }

    static readonly ScreenColors s_bright = new(IsWide: true, Headroom: 3, MostHeadroom: 8);

    static readonly (string Name, ScreenColors Has)[] s_screens =
        [("sRGB", ScreenColors.Standard), ("P3", new(IsWide: true, 1, 1)), ("HDR", s_bright), ("HDR without room yet", s_bright with { Headroom = 1 })];

    /// <summary>
    /// With something brighter than white in a window that is still, each thing its light hangs on changes, from every state
    /// there is: what the window asked for, the screen it is on, and what has it do without. Nothing in the window says
    /// so: it has the light exactly where it should each time, and knows the headroom that comes with it.
    /// </summary>
    static void WalkColors(PlatformWindow window, Func<string> state)
    {
        int steps = 0, wrong = 0;
        var (range, screen, held) = (2, 2, 0);
        for (int at = 0; at < 36; at++)
        {
            var (r, s, h) = (at % 3, at / 3 % 4, at / 12);
            Go(r, s, h);
            for (int i = r + 1; i < 3; i++)
            {
                Go(i, s, h);
                Go(r, s, h);
            }

            for (int i = s + 1; i < 4; i++)
            {
                Go(r, i, h);
                Go(r, s, h);
            }

            for (int i = h + 1; i < 3; i++)
            {
                Go(r, s, i);
                Go(r, s, h);
            }
        }

        Check("whatever changes in a still window, it has light above white exactly where it should", wrong == 0, $"{wrong} of {steps} changes went wrong");

        void Go(int r, int s, int h)
        {
            if (r != range)
            {
                string was = Name();
                window.ColorRange = (ColorRange)(range = r);
                Look(was);
            }

            if (s != screen)
            {
                string was = Name();
                Tell(window, s_screens[screen = s].Has);
                Look(was);
            }

            if (h != held)
            {
                string was = Name();
                Hold(held = h);
                Look(was);
            }
        }

        void Look(string was)
        {
            steps++;
            bool bright = (ColorRange)range == ColorRange.High && screen >= 2 && held == 0;
            var has = s_screens[screen].Has;
            var shows = (bright ? has : has with { Headroom = 1 }).Within((ColorRange)range, held != 0);
            if (!PumpUntil(() => window.IsBright == bright && window.ScreenColors == shows))
            {
                wrong++;
                Console.WriteLine($"      from {was} to {Name()}: {state()}");
            }

            Rest(TimeSpan.FromSeconds(0.06));
        }

        string Name() => $"({(ColorRange)range}, {s_screens[screen].Name}, {(held == 0 ? "free" : held == 1 ? "low power" : "held")})";
    }

    /// <summary>Has windows do without light above white: 0 for not, 1 as the device saves power, 2 as the system asks for it.</summary>
    static void Hold(int by)
    {
        SystemPower.Pretend = by == 1 ? new PowerState(true, HeatLevel.Normal) : by == 0 ? null : default(PowerState);
        SystemPower.Tell();
        if (PlatformWindow.PretendHeld != (by == 2))
        {
            PlatformWindow.PretendHeld = by == 2;
            AppleScreen.Tell();
        }
    }

    /// <summary>Runs the loop for a time, asleep but for what the window itself wants.</summary>
    static void Rest(TimeSpan time)
    {
        Platform.WakeAt(Clock.Now + Dispatcher.Ticks(time));
        RunFor(time);
    }

    /// <summary>Tells a window that sleeps that it is on another screen, of the same size and density, as SDL does once it was dragged there.</summary>
    static void Moved(PlatformWindow window, ScreenColors screen)
    {
        Rest(TimeSpan.FromSeconds(0.3));
        Tell(window, screen);
    }

    static void Tell(PlatformWindow window, ScreenColors screen)
    {
        PlatformWindow.PretendScreen = screen;
        SDL_Event e = default;
        e.window.type = SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED;
        e.window.windowID = SDL_GetWindowID(window.SdlWindow);
        SDL_PushEvent(&e);
    }
}
