// Logbook: a document editor made from the packages alone. One long text with formats, an outline that follows the
// scroll, comments in the margin that stay beside their words, and a toolbar over what is selected.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Logbook

using Iodine.CSUI;
using Iodine.CSUI.Logbook;

static class Program
{
    [STAThread]
    static void Main()
    {
        var app = new LogbookApp(Voyage.Text, Voyage.Runs, Voyage.Remarks());
        using var window = new PlatformWindow("Logbook", 1240, 820, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
    }
}
