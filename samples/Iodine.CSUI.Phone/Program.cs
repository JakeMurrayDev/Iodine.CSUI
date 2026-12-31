// Phone: what the framework does on an iPhone or an iPad, a page for each part. Build it with eng/ios/build-wgpu.sh, then
// dotnet build, on a Mac with the iOS workload. An argument names the page to start on, another a check to run there;
// --events prints the input it hears, --pen has a made-up pen write on the Draw page, --second opens another window on
// the same page, where the check looks, "fill" has the Screens page fill the window, and with "high" every window asks for
// all the colours its screen has, whichever page it is.

using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

static class Program
{
    static readonly PhonePage[] s_pages =
    [
        new("Basics", BasicsPage.Build),
        new("Text", TextPage.Build),
        new("VoiceOver", VoiceOverPage.Build),
        new("Scroll", ScrollPage.Build),
        new("Screens", ScreensPage.Build),
        new("Pointer", PointerPage.Build),
        new("Draw", DrawPage.Build),
        new("Drag", DragPage.Build),
        new("Menu", MenuPage.Build),
        new("Glass", GlassPage.Build),
        new("Skin", SkinPage.Build),
        new("Post", PostPage.Build) { Fills = true },
        new("NativeViews", NativeViewsPage.Build),
        new("Services", ServicesPage.Build),
        new("Colour", ColourPage.Build),
        new("Windows", WindowsPage.Build),
    ];

    static readonly TextSystem s_text = TextSystem.CreateDefault();
    static bool s_prints, s_fills, s_high;

    /// <summary>How many pages there are, each with a tab.</summary>
    public static int PageCount => s_pages.Length;

    [STAThread]
    static void Main() => Platform.Launch(static () => Run(Foundation.NSProcessInfo.ProcessInfo.Arguments));

    static void Run(string[] args)
    {
        Diagnostics.Message += static m => Console.WriteLine($"Iodine: {m}{(m.Error is null ? "" : "\n" + m.Error)}");
        (s_prints, s_fills, s_high) = (args.Contains("--events"), args.Contains("fill"), args.Contains("high"));
        Platform.WindowRequested += static request => Open(new WindowOptions { Title = "Phone", RestoreKey = request.RestoreKey });
        Platform.Opened += WindowsPage.Opened;
        var page = s_pages.FirstOrDefault(p => args.Contains(p.Title, StringComparer.OrdinalIgnoreCase));
        var window = Open(new WindowOptions { Title = "Phone", Size = new Size(400, 800) }, page);
        Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        if (args.Contains("--second"))
        {
            window = Open(new WindowOptions { Title = "Phone" }, page);
        }

        if (args.Contains("--pen"))
        {
            Dispatcher.Current.After(TimeSpan.FromSeconds(1), static () => DrawPage.ByItself?.Invoke());
        }

        if (PhoneCheck.Named(args) is { } check)
        {
            Dispatcher.Current.Post(() => PhoneCheck.Run(check, window));
        }

        Platform.Run();
    }

    /// <summary>Opens a window on a page: the one named, or the one it showed when the system put it away.</summary>
    public static PlatformWindow Open(WindowOptions options, PhonePage? page = null)
    {
        var window = new PlatformWindow(options with { ColorRange = s_high ? ColorRange.High : ColorRange.Standard }, s_text);
        page ??= s_pages.FirstOrDefault(p => p.Title == window.RestoreKey) ?? s_pages[0];
        window.RestoreKey = page.Title;
        var shown = Signal<IReadOnlyList<PhonePage>>([page]);
        var content = SignalWindow.Mount(window, () => Provide(WindowsPage.Window, window, () => s_fills ? ScreensPage.Fill() : Provide(Shown, shown, () => Screen(window, shown))));
        DrawPage.Send = e => content.Dispatch(e);
        window.Input += e =>
        {
            if (s_prints)
            {
                Console.WriteLine($"{Clock.Now / (System.Diagnostics.Stopwatch.Frequency / 1000)} {e.Value}");
            }

            ScrollPage.Hear(e);
            content.Dispatch(e);
        };
        window.Frame += () => content.Draw();
        window.Closed += content.Dispose;
        WindowsPage.Follow(window, content);
        return window;
    }

    static Node Screen(PlatformWindow window, Signal<IReadOnlyList<PhonePage>> shown) =>
        Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).Bind(() => shown.Value[0].Fills ? SafeAreaEdges.None : SafeAreaEdges.All, static (n, edges) => n.SafeArea(edges)).Children(
            Div().FlexRow().FlexNone().Gap(8).Px(20).Py(8).OverflowXScroll().Role(Role.Group).Label("Pages").Hidden(() => shown.Value[0].Fills).Children(
                [.. s_pages.Select(p => Tab(window, shown, p))]),
            Div().Flex1().MinH(0).FlexCol().For(shown, static p => p.Build()));

    /// <summary>The page a window shows, for one that fills the window and so has to offer a way out itself.</summary>
    public static readonly Context<Signal<IReadOnlyList<PhonePage>>?> Shown = new(null);

    /// <summary>The page the sample starts on.</summary>
    public static PhonePage First => s_pages[0];

    static Node Tab(PlatformWindow window, Signal<IReadOnlyList<PhonePage>> shown, PhonePage page) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(36).Px(14).Rounded(18).Border(1).BorderColor(static t => t.Border)
            .Bg(t => shown.Value[0] == page ? t.Accent : t.Background).TextColor(t => shown.Value[0] == page ? t.TextOnAccent : t.Text)
            .OnClick(_ =>
            {
                shown.Value = [page];
                window.RestoreKey = page.Title;
            })
            .Child(Text(page.Title).SemiBold());
}

/// <summary>A page of the sample: the name on its button, and how it is built each time it is shown.</summary>
sealed record PhonePage(string Title, Func<Node> Build)
{
    /// <summary>Whether it has the window to itself, without the row of pages.</summary>
    public bool Fills { get; init; }
}
