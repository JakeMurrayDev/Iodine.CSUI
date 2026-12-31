// An Android app that knows Iodine.CSUI only through its packages. It starts, draws, says so, and says when it goes away, comes
// back and is asked to open a link. A frame it could not draw throws, and a library that isn't in the app stops it before that.
using Android.App;
using Android.Content;
using Android.Content.PM;
using Iodine.CSUI;
using static Iodine.CSUI.UI;

[Activity(Name = "dev.iodine.csui.consumer.MainActivity", Label = "Consumer", MainLauncher = true, Exported = true,
    LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = IodineActivity.Changes)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "consumer")]
public sealed class MainActivity : IodineActivity
{
    protected override void Run()
    {
        Diagnostics.Message += static message => Console.WriteLine(message);
        Platform.AppStateChanged += static () => Console.WriteLine($"consumer is {Platform.AppState}");
        Platform.Opened += static request => Console.WriteLine($"consumer opened {request.Location}");
        using var window = new PlatformWindow("Consumer", 400, 800, TextSystem.CreateDefault());
        using var ui = SignalWindow.Mount(window, () =>
            Div().SizeFull().FlexCol().ItemsCenter().JustifyCenter().Bg(Rgba.Hex(0x0A84FF)).Child(Text("Packed, مرحبا, 你好").TextSize(28)));
        int frames = 0;
        window.Frame += () =>
        {
            if (ui.Draw() && ++frames == 1)
            {
                Console.WriteLine($"consumer drew a frame: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
            }
        };
        Platform.Run();
    }
}
