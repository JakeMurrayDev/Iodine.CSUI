// Channel 16: a chat made from the packages alone. Messages of every height, history that loads as you scroll up to it,
// pictures, and a list that stays at its end until you scroll away.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Channel16

using Iodine.CSUI;
using Iodine.CSUI.Channel16;

static class Program
{
    [STAThread]
    static void Main()
    {
        var app = new Channel16App(new SeaRadio(TimeSpan.FromMilliseconds(400)));
        using var window = new PlatformWindow("Channel 16", 980, 720, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        using var traffic = new Traffic(app);
        window.Run();
    }
}
