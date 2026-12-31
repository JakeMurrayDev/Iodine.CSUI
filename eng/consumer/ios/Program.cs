// An iPhone app that knows Iodine.CSUI only through its packages. It starts, draws, says so, and says whether its window
// knows its scene and whether the phone may lock by itself. A frame it could not draw throws, and a library that isn't in the
// app stops it before that. Once it has been away and is back, it opens a UIWindow of its own over the framework's, as a
// library that signs a person in does, says whether that keeps the keyboard, and leaves. It stays a second after the last
// thing it says, which would otherwise have to reach the log while the app is ending.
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
                Console.WriteLine($"consumer's open sessions: {UIApplication.SharedApplication.OpenSessions.Count}");
                Console.WriteLine($"consumer's window knows its scene: {Scene.Title == window.Title}");
                Console.WriteLine($"consumer lets the phone lock: {!UIApplication.SharedApplication.IdleTimerDisabled}");
            }
        };
        bool away = false;
        window.StateChanged += () =>
        {
            Console.WriteLine($"consumer's window is {window.State}");
            if (window.State == WindowState.Minimized)
            {
                away = true;
            }
            else if (away)
            {
                away = false;
                Dispatcher.Current.After(TimeSpan.FromSeconds(1), Cover);
            }
        };
        Platform.Run();
    }

    static UIWindowScene Scene => UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().First();

    static void Cover()
    {
        var over = new UIWindow(Scene)
        {
            WindowLevel = UIWindowLevel.Alert,
            RootViewController = new UIViewController(),
        };
        over.MakeKeyAndVisible();
        Dispatcher.Current.After(TimeSpan.FromSeconds(1), () =>
        {
            Console.WriteLine($"consumer's own window has the keyboard: {over.IsKeyWindow}");
            Dispatcher.Current.After(TimeSpan.FromSeconds(1), Platform.Quit);
        });
    }
}
