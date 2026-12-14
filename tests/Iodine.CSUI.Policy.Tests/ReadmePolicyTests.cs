using System.Text.RegularExpressions;

namespace Iodine.CSUI.Policy.Tests;

public sealed partial class ReadmePolicyTests
{
    static readonly string[] RegionSources = ["site/snippets", "tests/Iodine.CSUI.Tests/Samples/ReadmeTests.cs"];

    [Fact]
    public void Every_csharp_block_in_the_readme_quotes_compiled_code_exactly()
    {
        var regions = Regions();
        string[] lines = File.ReadAllLines(Path.Combine(Repository.Root, "README.md"));
        var violations = new Violations();
        int blocks = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] != "```csharp")
            {
                continue;
            }

            blocks++;
            string at = "README.md:" + (i + 1);
            int end = Array.IndexOf(lines, "```", i + 1);
            if (end < 0)
            {
                violations.Add(at, "a C# block that is never closed");
                break;
            }

            var marker = i > 0 ? Marker().Match(lines[i - 1]) : Match.Empty;
            if (!marker.Success)
            {
                violations.Add(at, "a C# block without a <!-- region: name --> line above it naming the code it quotes");
                i = end;
                continue;
            }

            string[] names = marker.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var unknown = names.Where(n => !regions.ContainsKey(n)).ToArray();
            if (unknown.Length > 0)
            {
                violations.Add(at, "no #region named " + string.Join(", ", unknown) + " in " + string.Join(" or ", RegionSources));
                i = end;
                continue;
            }

            string[] expected = string.Join("\n\n", names.Select(n => regions[n])).Split('\n');
            string[] actual = lines[(i + 1)..end];
            int differs = Enumerable.Range(0, Math.Max(expected.Length, actual.Length))
                .FirstOrDefault(k => k >= expected.Length || k >= actual.Length || expected[k] != actual[k], -1);
            if (differs >= 0)
            {
                string want = differs < expected.Length ? expected[differs] : "(the end of the code)";
                violations.Add("README.md:" + (i + 2 + differs), "differs from " + string.Join(" ", names) + ", which has: " + want);
            }

            i = end;
        }

        violations.AssertNone("README examples are copies of code that compiles");
        blocks.Should().BePositive();
    }

    internal static Dictionary<string, string> Regions()
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string source in RegionSources)
        {
            string path = Path.Combine(Repository.Root, source);
            IEnumerable<string> files = Directory.Exists(path) ? Directory.EnumerateFiles(path, "*.cs").Order(StringComparer.Ordinal) : [path];
            foreach (string file in files)
            {
                string[] lines = File.ReadAllLines(file);
                var open = new Stack<(string Name, int Start)>();
                for (int i = 0; i < lines.Length; i++)
                {
                    var start = RegionStart().Match(lines[i]);
                    if (start.Success)
                    {
                        open.Push((start.Groups[1].Value, i));
                    }
                    else if (RegionEnd().IsMatch(lines[i]) && open.Count > 0)
                    {
                        var (name, from) = open.Pop();
                        var body = lines[(from + 1)..i].Where(l => !RegionStart().IsMatch(l) && !RegionEnd().IsMatch(l)).ToArray();
                        regions[name] = Dedent(body);
                    }
                }
            }
        }

        return regions;
    }

    static string Dedent(string[] lines)
    {
        int first = Array.FindIndex(lines, l => l.Trim().Length > 0);
        int last = Array.FindLastIndex(lines, l => l.Trim().Length > 0);
        if (first < 0)
        {
            return "";
        }

        var kept = lines[first..(last + 1)];
        int cut = kept.Where(l => l.Trim().Length > 0).Min(l => l.Length - l.TrimStart(' ').Length);
        return string.Join("\n", kept.Select(l => l.Trim().Length > 0 ? l[cut..].TrimEnd() : ""));
    }

    [GeneratedRegex(@"^<!-- region: ([\w\- ]+) -->$")]
    private static partial Regex Marker();

    [GeneratedRegex(@"^\s*#region\s+(\S+)\s*$")]
    private static partial Regex RegionStart();

    [GeneratedRegex(@"^\s*#endregion\b")]
    private static partial Regex RegionEnd();
}
