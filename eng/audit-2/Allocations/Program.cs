using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.InteropServices;

using Iodine.CSUI;
using Iodine.CSUI.Testing;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using static Iodine.CSUI.UI;

namespace Harbor.Allocations;

/// <summary>
/// Tries the proposed analyzer and budget on one real hot path: <c>GridTracks</c>, which a responsive rule sets each
/// time it crosses its breakpoint. Every case says what it expects, and the run fails if any expectation is wrong.
/// </summary>
public static class Program
{
    sealed record Case(string Name, string Body, string[] Expect);

    static readonly Case[] Cases =
    [
        new("new object", "[AllocationFree] object M() => new object();", ["AUDIT001"]),
        new("new array", "[AllocationFree] int M() { var a = new int[4]; return a[0]; }", ["AUDIT001"]),
        new("params array", "[MayAllocate(\"test\")] static void P(params int[] a) { } [AllocationFree] void M() => P(1, 2);", ["AUDIT001"]),
        new("box", "[AllocationFree] object M(int n) => n;", ["AUDIT001"]),
        new("closure", "[AllocationFree] Func<int> M(int n) => () => n;", ["AUDIT001"]),
        new("interpolated string", "[AllocationFree] string M(int n) => $\"{n}\";", ["AUDIT001"]),
        new("joined string", "[AllocationFree] string M(string a) => a + a;", ["AUDIT001"]),
        new("list expression", "[AllocationFree] List<int> M(int n) => [n];", ["AUDIT001"]),
        new("call with no promise", "static int Q() => 1; [AllocationFree] int M() => Q();", ["AUDIT002"]),
        new("not marked", "object M() => new object();", []),
        new("struct", "readonly record struct R(int A); [AllocationFree] int M() => new R(1).A;", []),
        new("stack and spans", "[AllocationFree] int M() { Span<int> s = stackalloc int[4]; s.Fill(2); return s[1]; }", []),
        new("params span", "[AllocationFree] static int P(params ReadOnlySpan<int> a) => a.Length; [AllocationFree] int M() => P(1, 2);", []),
        new("static lambda", "[AllocationFree] Func<int, int> M() => static n => n + 1;", []),
        new("lambda with no captures", "[AllocationFree] Func<int, int> M() => n => n + 1;", []),
        new("constant string", "[AllocationFree] string M() => \"a\" + \"b\";", []),
        new("only when it throws", "[AllocationFree] int M(int n) => n > 0 ? n : throw new ArgumentException($\"bad {n}\");", []),
        new("call that promises", "[AllocationFree] static int Q() => 1; [AllocationFree] int M() => Q();", []),
        new("call with a stated reason", "[MayAllocate(\"first use\")] static object Q() => new(); [AllocationFree] object M() => Q();", []),
    ];

    static readonly MetadataReference[] References = [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static p => MetadataReference.CreateFromFile(p))];

    public static int Main(string[] args)
    {
        int wrong = 0;
        Console.WriteLine("The analyzer on small cases");
        foreach (var c in Cases)
        {
            var found = Analyze($"using System; using System.Collections.Generic; using Harbor.Allocations; unsafe class C {{ {c.Body} }}").Select(static d => d.Id).Distinct().Order().ToArray();
            bool right = found.SequenceEqual(c.Expect);
            wrong += right ? 0 : 1;
            Console.WriteLine($"  {(right ? "ok   " : "WRONG")} {c.Name,-28} {(found.Length == 0 ? "silent" : string.Join(", ", found))}");
        }

        string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        Console.WriteLine("\nThe analyzer on GridTracks.Intern as it ships, marked in memory");
        string grid = File.ReadAllText(Path.Combine(root, "src/Iodine.CSUI.Core/Grid.cs"));
        const string Intern = "    static GridTracks Intern(";
        if (!grid.Contains(Intern, StringComparison.Ordinal))
        {
            Console.WriteLine("  WRONG GridTracks.Intern has moved: point this at its successor");
            return 1;
        }

        var core = Directory.GetFiles(Path.Combine(root, "src/Iodine.CSUI.Core"), "*.cs", SearchOption.AllDirectories).Select(p => Path.GetFileName(p) == "Grid.cs"
            ? CSharpSyntaxTree.ParseText(grid.Replace(Intern, "    [Harbor.Allocations.AllocationFree]\n" + Intern, StringComparison.Ordinal), Options, "Grid.cs")
            : CSharpSyntaxTree.ParseText(File.ReadAllText(p), Options, p));
        var real = Run(core, own: true).Where(static d => d.Id.StartsWith("AUDIT", StringComparison.Ordinal)).ToList();
        foreach (var d in real.Where(static d => d.Id == "AUDIT001"))
        {
            Console.WriteLine($"  Grid.cs:{d.Location.GetLineSpan().StartLinePosition.Line} {d.Id} {d.GetMessage()}");
        }

        Console.WriteLine($"  and {real.Count(static d => d.Id == "AUDIT002")} calls with no promise");
        wrong += real.Any(static d => d.Id == "AUDIT001") ? 0 : 1;

        Console.WriteLine("\nThe corrected lookup");
        string corrected = File.ReadAllText(Path.Combine(root, "eng/audit-2/Allocations/TrackTable.cs"));
        var left = Run([CSharpSyntaxTree.ParseText(corrected, Options)]).Where(static d => d.Id.StartsWith("AUDIT", StringComparison.Ordinal)).ToList();
        left.ForEach(static d => Console.WriteLine("  " + d));
        Console.WriteLine(left.Count == 0 ? "  silent" : "  WRONG");
        wrong += left.Count;

        Console.WriteLine("\nBudgets, each after a second of warm-up (least of three takes of 1,000 runs)");
        foreach (var m in typeof(Budgets).GetMethods(BindingFlags.Static | BindingFlags.Public).Where(static m => m.GetCustomAttribute<AllocationBudgetAttribute>() is not null))
        {
            long budget = m.GetCustomAttribute<AllocationBudgetAttribute>()!.Bytes;
            long used = TestWindow.Run(() => Take((Func<Action>)m.CreateDelegate(typeof(Func<Action>))));
            bool over = used > budget, meant = m.Name.StartsWith("Control", StringComparison.Ordinal) || m.Name.StartsWith("Now", StringComparison.Ordinal);
            wrong += over == meant ? 0 : 1;
            Console.WriteLine($"  {(over ? "OVER" : "within"),-7} {m.Name,-34} {used,6:n0} B of {budget}{(over == meant ? "" : "   WRONG")}");
        }

        Console.WriteLine(wrong == 0 ? "\nEvery expectation met" : $"\n{wrong} expectations wrong");
        return wrong == 0 ? 0 : 1;
    }

    const string Usings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;";

    static readonly CSharpParseOptions Options = new(LanguageVersion.Preview, preprocessorSymbols: ["NET10_0", "NET10_0_OR_GREATER", "NET"]);

    static ImmutableArray<Diagnostic> Run(IEnumerable<SyntaxTree> trees, bool own = false)
    {
        var compilation = CSharpCompilation.Create("under-test", trees.Append(CSharpSyntaxTree.ParseText(Usings, Options)), References.Where(r => !own || !Path.GetFileName(r.Display!).StartsWith("Iodine.CSUI", StringComparison.Ordinal)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
        return compilation.WithAnalyzers([new AllocationAnalyzer()]).GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();
    }

    static List<Diagnostic> Analyze(string code)
    {
        var tree = CSharpSyntaxTree.ParseText(code, Options);
        var errors = CSharpCompilation.Create("check", [tree], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true)).GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToList();
        return errors.Count > 0 ? throw new InvalidOperationException(errors[0].ToString()) : [.. Run([tree])];
    }

    static long Take(Func<Action> make)
    {
        var run = make();
        long end = Environment.TickCount64 + 1000;
        while (Environment.TickCount64 < end)
        {
            run();
        }

        long least = long.MaxValue;
        for (int take = 0; take < 3; take++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                run();
            }

            least = Math.Min(least, (GC.GetAllocatedBytesForCurrentThread() - start) / 1000);
        }

        return least;
    }
}

/// <summary>What the analyzer cannot prove, measured: calls into other assemblies, interface calls, growth.</summary>
public static class Budgets
{
    static readonly GridTracks s_one = GridTracks.Repeat(1, GridTrack.Fr(1)), s_two = GridTracks.Repeat(2, GridTrack.Fr(1));

    static Action Crossing(Action<Node, bool> set)
    {
        var wide = Signal(false);
        var window = new TestWindow(() => Div().Child(Div().Size(60).Bind(() => wide.Value, set)), new Size(200, 200));
        return () =>
        {
            wide.Value = !wide.Peek();
            window.Window.Draw();
        };
    }

    [AllocationBudget(0)] public static Action Now_GridCols_by_count() => Crossing(static (n, b) => n.GridCols(b ? 2 : 1));
    [AllocationBudget(0)] public static Action Consumer_GridCols_cached() => Crossing(static (n, b) => n.GridCols(b ? s_two : s_one));

    [AllocationBudget(0)] public static Action Corrected_lookup()
    {
        var table = new TrackTable();
        bool two = false;
        return () =>
        {
            two = !two;
            table.Repeat(two ? 2 : 1, GridTrack.Fr(1));
        };
    }

    [AllocationBudget(0)] public static Action Control_that_must_fail()
    {
        object? kept = null;
        return () => kept = new byte[kept is byte[] { Length: 8 } ? 9 : 8];
    }
}
