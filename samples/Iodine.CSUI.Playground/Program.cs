// The playground: every feature of Iodine.CSUI and every headless component in one window, to try by hand.
//
//   dotnet run -c Release --project samples/Iodine.CSUI.Playground
//   dotnet watch run --project samples/Iodine.CSUI.Playground        (edits rebuild the open page in place)
//
// ⌥⌘I (Ctrl+Alt+I elsewhere) opens DevTools, F6 takes focus to the toasts, ⌥1…⌥9 jump between pages.
//
//   --check        visits every page with the pointer and Tab, prints what threw, and quits
//   --shots DIR    draws every page off-screen, whole, into DIR as PNGs (--light for the light theme)

using Iodine.CSUI;
using Iodine.CSUI.Playground;
using Iodine.CSUI.Rendering;

var text = TextSystem.CreateDefault();
int shots = Array.IndexOf(args, "--shots");
if (shots >= 0 && shots + 1 < args.Length)
{
    Themes.System = args.Contains("--light") ? SystemTheme.Light : SystemTheme.Dark;
    using var gpu = GpuContext.CreateHeadless();
    using var host = new HeadlessHost(gpu, text, new Size(1360, 4400), 1f);
    using var offscreen = new PlaygroundApp(host);
    return offscreen.Shots(host, args[shots + 1]);
}
using var window = new PlatformWindow("Iodine Playground", 1360, 880, text);
using var app = new PlaygroundApp(window);
window.Input += e => app.Window.Dispatch(e);
window.Frame += app.Frame;
if (args.Contains("--check"))
{
    app.Check();
}

window.Run();
return 0;
