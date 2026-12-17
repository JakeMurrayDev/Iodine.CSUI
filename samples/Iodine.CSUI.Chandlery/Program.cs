// Chandlery: a photo catalogue made from the packages alone. Five thousand cards of which only those that show exist,
// filters, and a photo over the whole window that goes on from card to card.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Chandlery

using Iodine.CSUI;
using Iodine.CSUI.Chandlery;

static class Program
{
    [STAThread]
    static void Main()
    {
        var app = new ChandleryApp(new QuayStore(TimeSpan.FromMilliseconds(150)));
        using var window = new PlatformWindow("Chandlery", 1180, 780, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
    }
}
