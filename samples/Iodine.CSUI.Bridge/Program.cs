// Bridge: a dense workspace made from the packages alone. Three panes to drag, 10,000 ships, the one picked, and every
// command by name, in three looks from one set of recipes.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Bridge

using Iodine.CSUI;
using Iodine.CSUI.Bridge;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var window = new PlatformWindow("Bridge", 1200, 760, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, () => new BridgeApp().Build());
        content.Keymap = BridgeApp.Keys;
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
    }
}
