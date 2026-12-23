// Flotilla: a chat for communities, made to find out what a steady stream of events, moving pictures and a call do to the
// framework. Its server is this program again, as a process of its own that makes everything up from a seed.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Flotilla
//
//   --seed N          the seed everybody and everything comes from (default 1)
//   --storm N         how many events a second there are to begin with (default 0)
//   --measure PART    measures one thing in a real window and quits: launch, channels, storm, calm, call, memory or rest
//   --seconds N       how long the parts that go on for a while do (default 60)
//   --offscreen       measures without a window: the app's own work, but not what the display adds
//   --soak MINUTES    uses the app offscreen for that many minutes' worth of a storm: 0 if memory stayed flat
//   --shots DIR       saves pictures of the app, drawn offscreen, and quits
//   --serve           is the server: the app starts it

using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Flotilla;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        int Number(string name, int otherwise) => int.TryParse(Arg(name), CultureInfo.InvariantCulture, out int n) ? n : otherwise;

        int seed = Number("--seed", 1);
        if (args.Contains("--serve"))
        {
            return Serve.Run(seed, WorldSize.Full).GetAwaiter().GetResult();
        }

        Look.UseThemes();
        if (Arg("--shots") is { } folder)
        {
            Offscreen.Shots(folder, seed);
            return 0;
        }

        if (args.Contains("--soak"))
        {
            return Soak.Run(TimeSpan.FromMinutes(Number("--soak", 60)), seed);
        }

        var each = TimeSpan.FromSeconds(Number("--seconds", 60));
        string? part = Arg("--measure");
        if (part is not null && args.Contains("--offscreen"))
        {
            return Offscreen.Measured(part, each, seed);
        }

        Themes.FollowSystem();
        Preferences.FollowSystem();
        using var app = new App(TextSystem.CreateDefault(), seed, Offscreen.Window);
        if (part is not null)
        {
            var measure = new Measure(app, Platform.Quit, part, each);
            if (measure.Start())
            {
                Platform.Run();
            }

            return measure.Result;
        }

        app.Shell.Storm.Value = Number("--storm", 0);
        Platform.Run();
        return 0;
    }
}
