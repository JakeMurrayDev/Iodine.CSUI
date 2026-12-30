// Phone: what the framework does on an iPhone or an iPad, a page for each part. Build it with eng/ios/build-wgpu.sh, then
// dotnet build, on a Mac with the iOS workload. An argument names the page to start on.

using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

static class Program
{
    static readonly PhonePage[] s_pages =
    [
        new("Basics", BasicsPage.Build),
        new("Services", ServicesPage.Build),
        new("Windows", WindowsPage.Build),
    ];

    static readonly TextSystem s_text = TextSystem.CreateDefault();

    [STAThread]
    static void Main(string[] args) => Platform.Launch(() => Run(args));

    static void Run(string[] args)
    {
        Diagnostics.Message += static m => Console.WriteLine("Iodine: " + m);
        Platform.WindowRequested += static request => Open(new WindowOptions { Title = "Phone", RestoreKey = request.RestoreKey });
        Platform.Opened += WindowsPage.Opened;
        var window = Open(new WindowOptions { Title = "Phone", Size = new Size(400, 800) }, s_pages.FirstOrDefault(p => args.Contains(p.Title, StringComparer.OrdinalIgnoreCase)));
        Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        Platform.Run();
    }

    /// <summary>Opens a window on a page: the one named, or the one it showed when the system put it away.</summary>
    public static PlatformWindow Open(WindowOptions options, PhonePage? page = null)
    {
        var window = new PlatformWindow(options, s_text);
        page ??= s_pages.FirstOrDefault(p => p.Title == window.RestoreKey) ?? s_pages[0];
        window.RestoreKey = page.Title;
        var shown = Signal<IReadOnlyList<PhonePage>>([page]);
        var content = SignalWindow.Mount(window, () => Provide(WindowsPage.Window, window, () => Screen(window, shown)));
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Closed += content.Dispose;
        WindowsPage.Follow(window);
        return window;
    }

    static Node Screen(PlatformWindow window, Signal<IReadOnlyList<PhonePage>> shown) =>
        Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).Children(
            Div().FlexRow().FlexNone().Gap(8).Px(20).Py(8).OverflowXScroll().Role(Role.Group).Label("Pages").Children(
                [.. s_pages.Select(p => Tab(window, shown, p))]),
            Div().Flex1().MinH(0).FlexCol().For(shown, static p => p.Build()));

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
sealed record PhonePage(string Title, Func<Node> Build);
