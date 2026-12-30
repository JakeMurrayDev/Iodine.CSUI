// The playground: every feature of Iodine.CSUI and every headless component in one window, to try by hand.
//
//   dotnet run -c Release --project samples/Iodine.CSUI.Playground
//   dotnet watch run --project samples/Iodine.CSUI.Playground        (edits rebuild the open page in place)
//
// ⌥⌘I (Ctrl+Alt+I elsewhere) opens DevTools, F6 takes focus to the toasts, ⌥1…⌥9 jump between pages.
//
//   --check        visits every page with the pointer and Tab, prints what threw, and quits: 0 if nothing did
//   --check-fails  the same, with one error made on purpose, so it must quit with 1
//   --shots DIR    draws every page off-screen, whole, into DIR as PNGs (--light for the light theme,
//                  --only NAME for one page, --scale N for N pixels a point)
//   --text-size N  starts as if the person asked for text at N percent
//   --beside-uikit DIR  draws the iPhone skin's controls beside the pictures of UIKit's that eng/ios/uikit/measure.sh
//                  left in DIR, and says how far apart they are (--only NAME for the pictures with NAME in theirs)
//   --contrast     starts as if they asked for more contrast, and --contrast-theme as if they picked Windows's Night sky

using Iodine.CSUI;
using Iodine.CSUI.Playground;
using Iodine.CSUI.Rendering;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] is "--table" or "--grid" or "--form" or "--gallery" or "--layout" or "--services"
            or "--access-check" or "--access-text-check" or "--notify-check" or "--notify-wait"
            or "--rows" or "--smoke" or "--exit-after" or "--latency")
        {
            Standalone.Run(args);
            return Environment.ExitCode;
        }

        int larger = Array.IndexOf(args, "--text-size");
        if (larger >= 0 && larger + 1 < args.Length)
        {
            Preferences.TextScale = float.Parse(args[larger + 1], System.Globalization.CultureInfo.InvariantCulture) / 100;
        }

        Preferences.IncreaseContrast = args.Contains("--contrast") || args.Contains("--contrast-theme");
        if (args.Contains("--contrast-theme"))
        {
            Preferences.ContrastColors = new ContrastColors
            {
                Background = Rgba.Black,
                Text = Rgba.White,
                Link = Rgba.Hex(0x8080FF),
                Disabled = Rgba.Hex(0xA6A6A6),
                Highlight = Rgba.Hex(0xD6B4FD),
                HighlightText = Rgba.Hex(0x2B2B2B),
                Button = Rgba.Black,
                ButtonText = Rgba.Hex(0xFFEE32),
            };
        }

        var text = TextSystem.CreateDefault();
        int shots = Array.IndexOf(args, "--shots");
        if (shots >= 0 && shots + 1 < args.Length)
        {
            Themes.System = args.Contains("--light") ? SystemTheme.Light : SystemTheme.Dark;
            using var gpu = GpuContext.CreateHeadless();
            int only = Array.IndexOf(args, "--only");
            int scale = Array.IndexOf(args, "--scale");
            float pixels = scale >= 0 && scale + 1 < args.Length ? float.Parse(args[scale + 1], System.Globalization.CultureInfo.InvariantCulture) : 1f;
            using var host = new HeadlessHost(gpu, text, new Size(1360, MathF.Min(4400, 8192 / pixels)), pixels);
            using var offscreen = new PlaygroundApp(host);
            return offscreen.Shots(host, args[shots + 1], only >= 0 && only + 1 < args.Length ? args[only + 1] : null);
        }

        int beside = Array.IndexOf(args, "--beside-uikit");
        if (beside >= 0 && beside + 1 < args.Length)
        {
            using var gpu = GpuContext.CreateHeadless();
            int only = Array.IndexOf(args, "--only");
            return BesideUIKit.Run(gpu, text, args[beside + 1], only >= 0 && only + 1 < args.Length ? args[only + 1] : null);
        }

        using var window = new PlatformWindow("Iodine Playground", 1360, 880, text);
        using var app = new PlaygroundApp(window);
        window.Input += e => app.Window.Dispatch(e);
        window.Frame += app.Frame;
        if (args.Contains("--check") || args.Contains("--check-fails"))
        {
            app.Check(failOnPurpose: args.Contains("--check-fails"));
        }

        window.Run();
        return app.CheckResult;
    }
}
