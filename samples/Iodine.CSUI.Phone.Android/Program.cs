// Phone for Android: the pages of the iPhone's sample that ask nothing of iOS itself, a page for each part of the framework.
// Build it with eng/android/build-wgpu.sh, then dotnet build, on a machine with the Android workload. To start on a page, or to
// have the input it hears in the log:
// adb shell am start -n dev.iodine.csui.phone/.MainActivity --es page Text --ez events true

using Android.App;
using Android.Content;
using Android.Content.PM;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>The app's activity: Android starts it, and it runs the app.</summary>
[Activity(Name = "dev.iodine.csui.phone.MainActivity", Label = "Iodine Phone", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = IodineActivity.Changes)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "iodine")]
public sealed class MainActivity : IodineActivity
{
    /// <inheritdoc/>
    protected override void Run() => Program.Run(Intent?.GetStringExtra("page"), Intent?.GetBooleanExtra("events", false) ?? false);
}

static class Program
{
    static readonly PhonePage[] s_pages =
    [
        new("Basics", BasicsPage.Build),
        new("Text", TextPage.Build),
        new("Reader", VoiceOverPage.Build),
        new("Scroll", ScrollPage.Build),
        new("Pointer", PointerPage.Build),
        new("Draw", DrawPage.Build),
        new("Drag", DragPage.Build),
        new("Menu", MenuPage.Build),
        new("Glass", GlassPage.Build),
    ];

    public static void Run(string? page, bool prints)
    {
        Diagnostics.Message += static m => Console.WriteLine($"Iodine: {m}{(m.Error is null ? "" : "\n" + m.Error)}");
        Platform.AppStateChanged += static () => Console.WriteLine($"Iodine: {Platform.AppState}");
        Platform.MemoryLow += static () => Console.WriteLine("Iodine: memory is low");
        Platform.Opened += static request => Console.WriteLine($"Iodine: asked to open {request.Location}");
        var window = new PlatformWindow(new WindowOptions { Title = "Phone" }, TextSystem.CreateDefault());
        var shown = Signal<IReadOnlyList<PhonePage>>([s_pages.FirstOrDefault(p => p.Title.Equals(page, StringComparison.OrdinalIgnoreCase)) ?? s_pages[0]]);
        var content = SignalWindow.Mount(window, () => Screen(shown));
        DrawPage.Send = e => content.Dispatch(e);
        window.Input += e =>
        {
            if (prints)
            {
                Console.WriteLine($"Iodine: {e.Value}");
            }

            ScrollPage.Hear(e);
            content.Dispatch(e);
        };
        window.Frame += () => content.Draw();
        window.Closed += content.Dispose;
        window.Resized += () => Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x");
        Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        Platform.Run();
    }

    static Node Screen(Signal<IReadOnlyList<PhonePage>> shown) =>
        Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).SafeArea(SafeAreaEdges.All).Children(
            Div().FlexRow().FlexNone().Gap(8).Px(20).Py(8).OverflowXScroll().Role(Role.Group).Label("Pages").Children([.. s_pages.Select(p => Tab(shown, p))]),
            Div().Flex1().MinH(0).FlexCol().For(shown, static p => p.Build()));

    static Node Tab(Signal<IReadOnlyList<PhonePage>> shown, PhonePage page) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(36).Px(14).Rounded(18).Border(1).BorderColor(static t => t.Border)
            .Bg(t => shown.Value[0] == page ? t.Accent : t.Background).TextColor(t => shown.Value[0] == page ? t.TextOnAccent : t.Text)
            .OnClick(_ => shown.Value = [page])
            .Child(Text(page.Title).SemiBold());
}

/// <summary>A page of the sample: the name on its button, and how it is built each time it is shown.</summary>
sealed record PhonePage(string Title, Func<Node> Build);
