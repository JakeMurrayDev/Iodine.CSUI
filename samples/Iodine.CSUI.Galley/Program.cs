// Galley: a cook's tablet made from the packages alone. A page, a strip, rows, knobs and a drawer, all dragged by the same
// finger; a stove that hangs in the swell with its sliders on it; and words up to twice their usual size.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Galley

using Iodine.CSUI;
using Iodine.CSUI.Galley;

static class Program
{
    [STAThread]
    static void Main() => Platform.Launch(Run);

    static void Run()
    {
        var app = new GalleyApp(new Stores());
        double seconds = 0;
        Dispatcher.Current.Every(TimeSpan.FromSeconds(1), () => app.Heel.Value = MathF.Round(GalleyApp.MostLean * (float)Math.Sin(++seconds * 0.7)));
        using var window = new PlatformWindow("Galley", 820, 900, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
    }
}
