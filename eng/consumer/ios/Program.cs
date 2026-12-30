// An iPhone app that knows Iodine.CSUI only through its packages. It starts, draws, says so and leaves. A frame it could
// not draw throws, and a library that isn't in the app stops it before that. Before it leaves it opens a UIWindow of its own
// over the framework's, as a library that signs a person in does, and says whether that keeps the keyboard.
using Iodine.CSUI;
using UIKit;
using static Iodine.CSUI.UI;

static class Program
{
    [STAThread]
    static void Main() => Platform.Launch(Run);

    static void Run()
    {
        using var window = new PlatformWindow("Consumer", 400, 800, TextSystem.CreateDefault());
        using var ui = SignalWindow.Mount(window, () =>
            Div().SizeFull().FlexCol().ItemsCenter().JustifyCenter().Bg(Rgba.Hex(0x0A84FF)).Child(Text("Packed, مرحبا, 你好").TextSize(28)));
        int frames = 0;
        window.Frame += () =>
        {
            if (ui.Draw() && ++frames == 1)
            {
                Console.WriteLine($"consumer drew a frame: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
                Dispatcher.Current.After(TimeSpan.FromSeconds(1), Cover);
            }
        };
        Platform.Run();
    }

    static void Cover()
    {
        var over = new UIWindow(UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().First())
        {
            WindowLevel = UIWindowLevel.Alert,
            RootViewController = new UIViewController(),
        };
        over.MakeKeyAndVisible();
        Dispatcher.Current.After(TimeSpan.FromSeconds(1), () =>
        {
            Console.WriteLine($"consumer's own window has the keyboard: {over.IsKeyWindow}");
            Platform.Quit();
        });
    }
}
