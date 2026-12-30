// Phone: what the framework does on an iPhone or an iPad, a page for each part. Build it with eng/ios/build-wgpu.sh, then
// dotnet build, on a Mac with the iOS workload. An argument names the page to start on, another a check to run there;
// --events prints the input it hears, and --pen has a made-up pen write on the Draw page.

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
        new("Pointer", PointerPage.Build),
        new("Draw", DrawPage.Build),
        new("Drag", DragPage.Build),
        new("Menu", MenuPage.Build),
        new("Glass", GlassPage.Build),
        new("Skin", SkinPage.Build),
        new("NativeViews", NativeViewsPage.Build),
        new("Services", ServicesPage.Build),
    ];

    /// <summary>How many pages there are, each with a tab.</summary>
    public static int PageCount => s_pages.Length;

    static readonly Signal<IReadOnlyList<PhonePage>> s_shown = Signal<IReadOnlyList<PhonePage>>([s_pages[0]]);

    [STAThread]
    static void Main() => Platform.Launch(static () => Run(Foundation.NSProcessInfo.ProcessInfo.Arguments));

    static void Run(string[] args)
    {
        Diagnostics.Message += static m => Console.WriteLine($"Iodine: {m}{(m.Error is null ? "" : "\n" + m.Error)}");
        if (s_pages.FirstOrDefault(p => args.Contains(p.Title, StringComparer.OrdinalIgnoreCase)) is { } first)
        {
            s_shown.Value = [first];
        }

        using var window = new PlatformWindow("Phone", 400, 800, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, Screen);
        DrawPage.Send = e => content.Dispatch(e);
        bool prints = args.Contains("--events");
        window.Input += e =>
        {
            if (prints)
            {
                Console.WriteLine($"{Clock.Now / (System.Diagnostics.Stopwatch.Frequency / 1000)} {e.Value}");
            }

            ScrollPage.Hear(e);
            content.Dispatch(e);
        };
        bool writes = args.Contains("--pen");
        window.Frame += () =>
        {
            content.Draw();
            if (writes)
            {
                writes = false;
                Platform.Post(static () => DrawPage.ByItself?.Invoke());
            }
        };
        Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        if (PhoneCheck.Named(args) is { } check)
        {
            Dispatcher.Current.Post(() => PhoneCheck.Run(check, content));
        }

        Platform.Run();
    }

    static Node Screen() =>
        Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).Children(
            Div().FlexRow().FlexNone().Gap(8).Px(20).Py(8).OverflowXScroll().Role(Role.Group).Label("Pages").Children(
                [.. s_pages.Select(static p => Tab(p))]),
            Div().Flex1().MinH(0).FlexCol().For(s_shown, static p => p.Build()));

    static Node Tab(PhonePage page) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(36).Px(14).Rounded(18).Border(1).BorderColor(static t => t.Border)
            .Bg(t => s_shown.Value[0] == page ? t.Accent : t.Background).TextColor(t => s_shown.Value[0] == page ? t.TextOnAccent : t.Text)
            .OnClick(_ => s_shown.Value = [page])
            .Child(Text(page.Title).SemiBold());
}

/// <summary>A page of the sample: the name on its button, and how it is built each time it is shown.</summary>
sealed record PhonePage(string Title, Func<Node> Build);
