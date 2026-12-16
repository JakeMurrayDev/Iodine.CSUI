// Charter: a long form made from the packages alone. Five sections that open and close, fields that hang on others, a
// summary of what is left to put right, and a draft that is there again the next time.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Charter

using Iodine.CSUI;
using Iodine.CSUI.Charter;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        string folder = args is ["--data", var chosen] ? chosen
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Iodine Charter");
        var app = new CharterApp(new FileShelf(Path.Combine(folder, "draft.json")));
        using var window = new PlatformWindow("Charter", 1080, 760, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, app.Build);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
        app.Keep();
    }
}
