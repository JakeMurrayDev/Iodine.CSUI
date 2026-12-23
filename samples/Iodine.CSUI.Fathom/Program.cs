// Fathom: a Git client in macOS's look, made to find the framework's limits. It reads histories of any length, shows
// diffs of any length, and stages and commits.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Fathom -- [FOLDER]
//
//   FOLDER            the repository to open (default: the one opened last)
//   --demo            opens a repository made for trying it out, making it the first time
//   --make DIR        makes a repository to try it on in an empty folder, and quits
//   --commits N       how many commits a made one has (default 300000; 20000 for --demo)
//   --seed N          the seed it is made from (default 1)
//   --measure FOLDER  says how long a repository takes to show, how it scrolls and how soon input shows, and quits
//   --seconds N       how long it scrolls each list and gives input (default 10; 0 for the launch alone)
//   --soak MINUTES    uses the app offscreen until the time is up: 0 if memory stayed flat
//   --smoke           drives the app in real windows, checks what it should, and quits: 0 if all held

using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Fathom;
using Iodine.CSUI.Skins.Mac;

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

        if (Arg("--make") is { } make)
        {
            TestRepository.Make(make, Number("--commits", 300_000), Number("--seed", 1));
            return 0;
        }

        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Iodine Fathom");
        string? folder = args is [{ } first, ..] && !first.StartsWith('-') ? Path.GetFullPath(first) : null;
        if (args.Contains("--demo"))
        {
            int commits = Number("--commits", 20_000), seed = Number("--seed", 1);
            folder = Path.Combine(data, seed == 1 ? $"Demo {commits}" : $"Demo {commits} of seed {seed}");
            if (!Directory.Exists(folder))
            {
                // made beside its place and then moved there, so that one stopped halfway isn't taken for whole
                string half = folder + " " + Environment.ProcessId;
                Console.WriteLine($"Making a repository of {commits:N0} commits in {folder}…");
                TestRepository.Make(half, commits, seed);
                Directory.Move(half, folder);
            }
        }

        if (Arg("--soak") is { } minutes)
        {
            Mac.UseThemes();
            return Soak.Run(TextSystem.CreateDefault(), TimeSpan.FromMinutes(double.Parse(minutes, CultureInfo.InvariantCulture)));
        }

        if (args.Contains("--smoke"))
        {
            Mac.UseThemes();
            // what the user opened last is none of the checks' business
            var checkedApp = new App(TextSystem.CreateDefault(), null);
            using var checks = new Checks(checkedApp);
            checkedApp.Welcome();
            checks.Start();
            Platform.Run();
            return checks.Result;
        }

        if (Arg("--measure") is { } measure)
        {
            var measured = new Opening(measure);
            Mac.UseThemes();
            var times = new Measure(new App(TextSystem.CreateDefault(), null), measured, TimeSpan.FromSeconds(Number("--seconds", 10)));
            if (times.Start())
            {
                Platform.Run();
            }

            return times.Result;
        }

        var app = new App(TextSystem.CreateDefault(), data);
        folder ??= app.Recent.Folders is [{ } last, ..] ? last : null;
        // git reads while the OS loads what windows are made of, which takes longer
        var opening = folder is null ? null : new Opening(folder);
        Mac.UseThemes();
        string? problem = opening is null ? null : app.Open(opening);
        if (app.Windows.Count == 0)
        {
            app.Welcome(problem);
        }

        Platform.Run();
        return 0;
    }
}
