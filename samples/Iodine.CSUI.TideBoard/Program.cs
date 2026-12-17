// Tide board: a live dashboard made from the packages alone. Charts that move ten times a second and allocate nothing,
// limits that say when they are crossed, and two looks: a desk's, and a wall's that is read from across the room.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.TideBoard

using Iodine.CSUI;
using Iodine.CSUI.TideBoard;

static class Program
{
    [STAThread]
    static void Main()
    {
        var app = new TideBoardApp(new Harbour());
        using var window = new PlatformWindow("Tide board", 1200, 680, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        using var time = new Passing(app);
        window.Run();
    }
}
