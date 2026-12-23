// Fathom: a Git client in macOS's look.
//
//   dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Fathom -- --make DIR
//
//   --make DIR        makes a repository to try it on in an empty folder
//   --commits N       how many commits it has (default 300000)
//   --seed N          the seed it is made from (default 1)

using System.Globalization;

using Iodine.CSUI.Fathom;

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

        if (Arg("--make") is { } folder)
        {
            TestRepository.Make(folder, Number("--commits", 300_000), Number("--seed", 1));
        }

        return 0;
    }
}
