// An iPhone app that knows Iodine.CSUI only through its packages. It starts, draws, says so and leaves. A frame it could
// not draw throws, and a library that isn't in the app stops it before that.
using Iodine.CSUI;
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
                Dispatcher.Current.After(TimeSpan.FromSeconds(1), Platform.Quit);
            }
        };
        Platform.Run();
    }
}
