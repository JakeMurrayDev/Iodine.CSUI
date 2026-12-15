using System.Globalization;

namespace Harbor.Probes;

/// <summary>What a probe found at the audited revision: the claim held, or it did not.</summary>
public enum Outcome { Holds, Fails }

public readonly record struct Finding(bool Held, string Seen);

public sealed record Probe(string Id, Outcome Known, string Claim, Func<Finding> Run);

public static class Runner
{
    static readonly List<Probe> s_all = [];

    public static void Add(string id, Outcome known, string claim, Func<Finding> run) => s_all.Add(new Probe(id, known, claim, run));

    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string mode = args.Length > 0 ? args[0] : "check";
        string rest = args.Length > 1 ? args[1] : "";
        return mode switch
        {
            "check" => Check(rest),
            "shots" => Shots.Save(rest.Length == 0 ? "out/audit-2/shots" : rest),
            "measure" => Measure.Run(args[1..]),
            "profiles" => Profiles.Run(args[1..]),
            _ => Usage(),
        };
    }

    static int Usage()
    {
        Console.WriteLine("check [id prefix] | shots [folder] | measure [avatars|large|theme|tracks|setters|readback|burst|eviction] | profiles [contract|collections|posts]");
        return 2;
    }

    static int Check(string prefix)
    {
        WorkspaceProbes.Register();
        HostProbes.Register();
        PeopleProbes.Register();
        BookingProbes.Register();
        ThemeProbes.Register();
        PadProbes.Register();
        LayoutProbes.Register();
        int changed = 0, ran = 0;
        foreach (var p in s_all.Where(p => p.Id.StartsWith(prefix, StringComparison.Ordinal)))
        {
            Finding f;
            f = Timed(p);
            var now = f.Held ? Outcome.Holds : Outcome.Fails;
            ran++;
            string mark = now == p.Known ? "" : "  <-- CHANGED, was " + p.Known;
            changed += now == p.Known ? 0 : 1;
            Console.WriteLine($"{(f.Held ? "holds" : "FAILS")}  {p.Id,-34} {p.Claim}\n       {f.Seen}{mark}");
        }

        Console.WriteLine($"{ran} probes, {changed} changed since the audited revision");
        return changed == 0 ? 0 : 1;
    }

    /// <summary>A probe that never ends is a finding, not a hung run. Its thread is left behind, as nothing can stop it.</summary>
    static Finding Timed(Probe p)
    {
        Finding f = default;
        var thread = new Thread(() =>
        {
            try { f = p.Run(); }
            catch (Exception e) { f = new Finding(false, "threw " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
        }, 16 << 20) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(30)) ? f : new Finding(false, "did not end within 30 s");
    }
}
