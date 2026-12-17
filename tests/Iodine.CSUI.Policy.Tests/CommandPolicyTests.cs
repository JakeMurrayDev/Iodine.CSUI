using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Iodine.CSUI.Policy.Tests;

/// <summary>
/// The commands the documentation gives can be pasted and run: each names a project that is there, and the framework to
/// run it on where the project builds for more than one, which <c>dotnet run</c> refuses to choose between.
/// </summary>
public sealed partial class CommandPolicyTests
{
    static readonly string[] Documents = ["docs", "site/content", "eng", "samples"];

    [Fact]
    public void Every_documented_run_names_a_project_and_the_framework_it_needs()
    {
        var violations = new Violations();
        int multiTargeted = 0;
        foreach (string path in DocumentFiles())
        {
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match run in Run().Matches(lines[i]))
                {
                    string options = run.Groups["options"].Value;
                    if (Project().Match(options) is not { Success: true } named)
                    {
                        continue;
                    }

                    string project = named.Groups["path"].Value;
                    string at = Repository.Relative(path) + ":" + (i + 1);
                    if (ProjectFile(project) is not { } file)
                    {
                        violations.Add(at, "runs " + project + ", which isn't a project in this repository.");
                        continue;
                    }

                    if (!XDocument.Load(file).Descendants("TargetFrameworks").Any())
                    {
                        continue;
                    }

                    multiTargeted++;
                    if (!Framework().IsMatch(options))
                    {
                        violations.Add(at, "runs " + project + ", which builds for more than one framework: add -f net10.0, or dotnet run stops and asks for one.");
                    }
                }
            }
        }

        multiTargeted.Should().BeGreaterThan(0, "docs/running.md says how to run the sample apps, which build for two frameworks");
        violations.AssertNone("Documented commands run");
    }

    static IEnumerable<string> DocumentFiles() =>
        Directory.EnumerateFiles(Repository.Root, "*.md")
            .Concat(Documents.SelectMany(d => Directory.EnumerateFiles(Path.Combine(Repository.Root, d), "*.*", SearchOption.AllDirectories)))
            .Where(f => Path.GetExtension(f) is ".md" or ".html" || Path.GetFileName(f) == "Program.cs");

    static string? ProjectFile(string project)
    {
        string path = Path.Combine(Repository.Root, project);
        return File.Exists(path) ? path
            : Directory.Exists(path) ? Directory.EnumerateFiles(path, "*.csproj").SingleOrDefault()
            : null;
    }

    [GeneratedRegex(@"\bdotnet (?:watch )?run\b(?<options>(?:(?! -- )[^`<\r\n])*)")]
    private static partial Regex Run();

    [GeneratedRegex(@"\s--project\s+(?<path>(?:samples|bench|eng|tests)/[^\s`]+)")]
    private static partial Regex Project();

    [GeneratedRegex(@"\s(?:-f|--framework)\s+net\d")]
    private static partial Regex Framework();
}
