using System.Text.RegularExpressions;

namespace Iodine.CSUI.Policy.Tests;

/// <summary>
/// The numbers the documentation quotes come from committed benchmark results: a table copied from a result file
/// stays identical to it, and every link into <c>bench-results</c> names a file that is there.
/// </summary>
public sealed partial class BenchResultsPolicyTests
{
    static readonly string[] Documents = ["README.md", "docs", "site/content"];

    [Fact]
    public void Tables_copied_from_a_result_file_match_it()
    {
        var violations = new Violations();
        var results = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        int copies = 0;
        foreach (string path in DocumentFiles())
        {
            string text = File.ReadAllText(path).ReplaceLineEndings("\n");
            foreach (Match block in Block().Matches(text))
            {
                string file = block.Groups["file"].Value;
                string name = block.Groups["name"].Value;
                string at = Repository.Relative(path) + ": " + file + "#" + name;
                if (!results.TryGetValue(file, out var blocks))
                {
                    string source = Path.Combine(Repository.Root, file);
                    blocks = File.Exists(source) ? Blocks(File.ReadAllText(source).ReplaceLineEndings("\n")) : [];
                    results[file] = blocks;
                }

                copies++;
                if (!blocks.TryGetValue(name, out string? expected))
                {
                    violations.Add(at, "quotes a table the result file does not have; run the benchmark and copy its table");
                }
                else if (expected != block.Groups["body"].Value.Trim())
                {
                    violations.Add(at, "differs from the committed result: copy the table again from " + file);
                }
            }
        }

        copies.Should().BeGreaterThan(0, "docs/design/performance.md quotes the benchmark's tables");
        violations.AssertNone("Benchmark tables");
    }

    [Fact]
    public void Every_link_to_a_result_file_names_one_that_is_committed()
    {
        var violations = new Violations();
        foreach (string path in DocumentFiles())
        {
            string text = File.ReadAllText(path);
            foreach (Match link in Link().Matches(text))
            {
                string target = link.Groups["path"].Value;
                string full = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, target));
                if (!full.StartsWith(Path.Combine(Repository.Root, "bench-results"), StringComparison.Ordinal))
                {
                    full = Path.Combine(Repository.Root, "bench-results", Path.GetFileName(target));
                }

                if (!File.Exists(full))
                {
                    violations.Add(Repository.Relative(path), "links to " + target + ", which is not committed");
                }
            }
        }

        violations.AssertNone("Benchmark result links");
    }

    static IEnumerable<string> DocumentFiles() =>
        Documents.SelectMany(d =>
        {
            string full = Path.Combine(Repository.Root, d);
            return File.Exists(full)
                ? [full]
                : Directory.EnumerateFiles(full, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".md", StringComparison.Ordinal) || f.EndsWith(".html", StringComparison.Ordinal));
        });

    static Dictionary<string, string> Blocks(string text)
    {
        var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Source().Matches(text))
        {
            blocks[m.Groups["name"].Value] = m.Groups["body"].Value.Trim();
        }

        return blocks;
    }

    [GeneratedRegex(@"<!-- from (?<file>bench-results/[\w.-]+)#(?<name>[\w-]+) -->\n(?<body>.*?)\n<!-- /from -->", RegexOptions.Singleline)]
    private static partial Regex Block();

    [GeneratedRegex(@"<!-- table: (?<name>[\w-]+) -->\n(?<body>.*?)\n<!-- /table -->", RegexOptions.Singleline)]
    private static partial Regex Source();

    [GeneratedRegex(@"\((?<path>(?:\.\./)*bench-results/[\w.-]+\.(?:md|json))(?:#[\w-]*)?\)|href=""(?<path>[^""]*bench-results/[\w.-]+\.(?:md|json))""")]
    private static partial Regex Link();
}
