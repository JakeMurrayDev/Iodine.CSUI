// Purser: a household's money in Windows's look. Four pages that keep their place, a ledger of two years to search, sort,
// edit in place and change many of at once, and what it once had to work around in WORKAROUND_AUDIT.md.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Purser
//
//   --dark   opens it in dark mode, whatever the system's is

using Iodine.CSUI;
using Iodine.CSUI.Purser;
using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Win.UseThemes();
        if (args.Contains("--dark"))
        {
            Themes.Mode = ThemeMode.Dark;
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var options = new WindowOptions { Title = "Purser", Size = new Size(1280, 800), MinimumSize = new Size(1060, 560), TitleBar = TitleBarStyle.Hidden };
        SignalWindow.Open(options, window =>
        {
            var app = new PurserApp(Seed.Make(today), today, name => Dialogs.SaveFile(
                [new FileFilter("Comma-separated values", "csv")], Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), name), window));
            return app.Build(() => Win.TitleBar(window, static () => "Purser"));
        }).Keymap = PurserApp.Keys;
        Platform.Run();
    }
}
