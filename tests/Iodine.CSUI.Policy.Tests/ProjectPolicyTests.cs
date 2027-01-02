using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Iodine.CSUI.Policy.Tests;

public sealed partial class ProjectPolicyTests
{
    [Fact]
    public void Every_program_runs_its_windows_on_a_thread_where_Windows_can_drag_and_compose_text()
    {
        var violations = new Violations();
        var programs = new[] { "samples", "bench" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(Repository.Root, d), "Program.cs", SearchOption.AllDirectories))
            .Append(Path.Combine(Repository.TemplateContent("iodine-app"), "src", "IodineApp", "Program.cs"))
            .Where(f => !Repository.Relative(f).Contains("/bin/", StringComparison.Ordinal) && !Repository.Relative(f).Contains("/obj/", StringComparison.Ordinal))
            .ToList();
        programs.Select(Repository.Relative).Should().Contain([
            "samples/Iodine.CSUI.Bridge/Program.cs",
            "samples/Iodine.CSUI.Fathom/Program.cs",
            "samples/Iodine.CSUI.Flotilla/Program.cs",
            "samples/Iodine.CSUI.Purser/Program.cs",
            "samples/Iodine.CSUI.Channel16/Program.cs",
            "samples/Iodine.CSUI.Charter/Program.cs",
            "samples/Iodine.CSUI.Playground/Program.cs",
            "samples/Iodine.CSUI.TideBoard/Program.cs",
            "samples/Iodine.CSUI.Chandlery/Program.cs",
            "samples/Iodine.CSUI.Galley/Program.cs",
            "samples/Iodine.CSUI.Logbook/Program.cs",
            "samples/Iodine.CSUI.Tracker/Program.cs",
            "bench/Iodine.CSUI.Bench/Program.cs",
            Repository.Relative(Path.Combine(Repository.TemplateContent("iodine-app"), "src", "IodineApp", "Program.cs")),
        ]);
        foreach (string file in programs)
        {
            string text = File.ReadAllText(file);
            if (!StaMain().IsMatch(text) && !text.Contains(" : IodineActivity", StringComparison.Ordinal))
            {
                violations.Add(Repository.Relative(file), "must declare Main with [STAThread]: on Windows, OLE drag and drop and input methods need the UI thread in a single-threaded apartment, and statements at the top of a file run in a multithreaded one.");
            }
        }

        if (!ReadmePolicyTests.Regions().TryGetValue("main", out string? main) || !StaMain().IsMatch(main))
        {
            violations.Add("site/snippets", "the guide's main region must be the program's Main, declared with [STAThread].");
        }

        violations.AssertNone("Programs run their windows on an STA thread");
    }

    [GeneratedRegex(@"\[STAThread\]\s*(?:(?:public|internal|private)\s+)?static\s+(?:void|int)\s+Main\(")]
    private static partial Regex StaMain();

    static readonly Dictionary<string, string[]> AllowedReferences = new(StringComparer.Ordinal)
    {
        ["Iodine.CSUI.Core"] = [],
        ["Iodine.CSUI"] = ["Iodine.CSUI.Core"],
        ["Iodine.CSUI.iOS"] = [],
        ["Iodine.CSUI.Android"] = ["Iodine.CSUI"],
        ["Iodine.CSUI.Testing"] = ["Iodine.CSUI"],
        ["Iodine.Headless.CSUI"] = ["Iodine.CSUI"],
        ["Iodine.Validation.CSUI"] = ["Iodine.CSUI"],
        ["Iodine.CSUI.Skins.Mac"] = ["Iodine.Headless.CSUI"],
        ["Iodine.CSUI.Skins.Windows"] = ["Iodine.Headless.CSUI"],
        ["Iodine.CSUI.Skins.Linux"] = ["Iodine.Headless.CSUI"],
        ["Iodine.CSUI.Skins.iOS"] = ["Iodine.Headless.CSUI"],
    };

    [Fact]
    public void A_clone_without_submodules_has_everything_the_build_needs()
    {
        var violations = new Violations();
        if (File.Exists(Path.Combine(Repository.Root, ".gitmodules")))
        {
            violations.Add(".gitmodules", "lists a submodule, which a plain clone doesn't fetch. Take the dependency as a package.");
        }

        foreach (string file in Repository.BuildFiles())
        {
            foreach (var reference in XDocument.Load(file).Descendants("ProjectReference"))
            {
                string include = ((string)reference.Attribute("Include")!).Replace('\\', '/').Replace("$(MSBuildThisFileDirectory)", "", StringComparison.Ordinal);
                string target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, include));
                string relative = Repository.Relative(target);
                if (relative.StartsWith("../", StringComparison.Ordinal) || relative.StartsWith("external/", StringComparison.Ordinal) || !File.Exists(target))
                {
                    violations.Add(Repository.Relative(file), "references " + include + ", which isn't a project in this repository.");
                }
            }
        }

        violations.AssertNone("A plain clone builds");
    }

    static readonly string[] BannedTestPackages =
        ["Moq", "FakeItEasy", "JustMock", "Shouldly", "NFluent", "FluentAssertions", "xunit.assert"];

    [Fact]
    public void Shipped_projects_reference_only_what_they_build_on()
    {
        var violations = new Violations();
        foreach (string project in Repository.Projects("src"))
        {
            string name = Path.GetFileNameWithoutExtension(project);
            if (!AllowedReferences.TryGetValue(name, out var allowed))
            {
                violations.Add(Repository.Relative(project), "is not a known shipped project. Add it to the policy with what it may reference.");
                continue;
            }

            foreach (var reference in XDocument.Load(project).Descendants("ProjectReference"))
            {
                string target = Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/'));
                if (!allowed.Contains(target, StringComparer.Ordinal))
                {
                    violations.Add(Repository.Relative(project), "references " + target + ", which it may not.");
                }
            }
        }

        violations.AssertNone("Project boundaries");
    }

    [Fact]
    public void Shipped_projects_document_and_check_their_api()
    {
        string props = File.ReadAllText(Path.Combine(Repository.Root, "src", "Directory.Build.props"));
        props.Should().Contain("<GenerateDocumentationFile>true</GenerateDocumentationFile>");
        props.Should().Contain("<IsAotCompatible>true</IsAotCompatible>");
        props.Should().Contain("Microsoft.CodeAnalysis.PublicApiAnalyzers");
        props.Should().Contain("Microsoft.CodeAnalysis.BannedApiAnalyzers");
        foreach (string project in Repository.Projects("src").Where(HasAssembly))
        {
            string folder = Path.GetDirectoryName(project)!;
            File.Exists(Path.Combine(folder, "PublicAPI.Shipped.txt")).Should().BeTrue(Repository.Relative(folder) + " tracks its public API");
            File.Exists(Path.Combine(folder, "PublicAPI.Unshipped.txt")).Should().BeTrue(Repository.Relative(folder) + " tracks its public API");
        }
    }

    [Fact]
    public void The_public_api_files_are_in_byte_order()
    {
        var violations = new Violations();
        foreach (string project in Repository.Projects("src").Where(HasAssembly))
        {
            string file = Path.Combine(Path.GetDirectoryName(project)!, "PublicAPI.Unshipped.txt");
            string[] lines = [.. File.ReadLines(file).Where(line => line != "#nullable enable")];
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.CompareOrdinal(lines[i - 1], lines[i]) >= 0)
                {
                    violations.Add(Repository.Relative(file), $"has \"{lines[i]}\" out of order. Run eng/update-public-api.sh, or sort it with LC_ALL=C sort -u.");
                }
            }
        }

        violations.AssertNone("Public API files out of order, which make changes to them hard to read and to merge");
    }

    static bool HasAssembly(string project) =>
        XDocument.Load(project).Descendants("IncludeBuildOutput").All(e => e.Value != "false");

    [Fact]
    public void A_shipped_project_without_an_assembly_compiles_nothing()
    {
        var violations = new Violations();
        foreach (string project in Repository.Projects("src").Where(p => !HasAssembly(p)))
        {
            foreach (string source in Directory.EnumerateFiles(Path.GetDirectoryName(project)!, "*.cs", SearchOption.AllDirectories))
            {
                violations.Add(Repository.Relative(source), "is in a package that ships no assembly, so nobody gets it.");
            }
        }

        violations.AssertNone("Packages without an assembly");
    }

    [Fact]
    public void Tests_use_only_the_approved_libraries()
    {
        var violations = new Violations();
        foreach (string project in Repository.Projects("tests").Concat(Repository.Projects("bench")))
        {
            foreach (var reference in XDocument.Load(project).Descendants("PackageReference"))
            {
                string package = (string)reference.Attribute("Include")!;
                if (BannedTestPackages.Contains(package, StringComparer.OrdinalIgnoreCase))
                {
                    violations.Add(Repository.Relative(project), "references " + package + ", which the family doesn't use.");
                }
            }
        }

        string banned = File.ReadAllText(Path.Combine(Repository.Root, "tests", "BannedSymbols.Tests.txt"));
        banned.Should().Contain("T:Xunit.Assert");
        violations.AssertNone("Test libraries");
    }

    static readonly string[] NotPacked = [];

    [Fact]
    public void Every_shipped_library_packs_as_a_preview_with_its_notices()
    {
        var violations = new Violations();
        string propsPath = Path.Combine(Repository.Root, "src", "Directory.Build.props");
        var props = XDocument.Load(propsPath);
        string Property(string name) => props.Descendants(name).Select(e => e.Value).FirstOrDefault() ?? "";
        if (Property("IsPackable") != "true")
        {
            violations.Add("src/Directory.Build.props", "must make the libraries packable.");
        }

        if (!Property("VersionPrefix").StartsWith("0.", StringComparison.Ordinal) || Property("VersionSuffix").Length == 0)
        {
            violations.Add("src/Directory.Build.props", "must version the packages 0.x with a prerelease suffix until 1.0.");
        }

        foreach (var (name, value) in new[]
        {
            ("IncludeSymbols", "true"), ("SymbolPackageFormat", "snupkg"), ("PublishRepositoryUrl", "true"),
            ("PackageIcon", "icon.png"), ("PackageReadmeFile", "README.md"),
        })
        {
            if (Property(name) != value)
            {
                violations.Add("src/Directory.Build.props", "must set " + name + " to " + value + ".");
            }
        }

        if (Property("PackageTags").Length == 0)
        {
            violations.Add("src/Directory.Build.props", "must tag the packages, which is how nuget.org's search finds them.");
        }

        var packed = props.Descendants("None").Where(e => (string?)e.Attribute("Pack") == "true").Select(e => (string)e.Attribute("Include")!).ToArray();
        if (!packed.Any(p => p.EndsWith("icon.png", StringComparison.Ordinal)))
        {
            violations.Add("src/Directory.Build.props", "must pack icon.png into every package.");
        }

        foreach (string notice in new[] { "LICENSE", "THIRD-PARTY-NOTICES.md" })
        {
            if (!packed.Any(p => p.EndsWith("../" + notice, StringComparison.Ordinal)))
            {
                violations.Add("src/Directory.Build.props", "must pack " + notice + " into every package.");
            }
        }

        foreach (string project in Repository.Projects("src"))
        {
            string name = Path.GetFileNameWithoutExtension(project);
            string? packable = XDocument.Load(project).Descendants("IsPackable").Select(e => e.Value).FirstOrDefault();
            if (NotPacked.Contains(name, StringComparer.Ordinal) != (packable == "false"))
            {
                violations.Add(Repository.Relative(project), packable == "false"
                    ? "turns packing off; only " + string.Join(", ", NotPacked) + " may."
                    : "must turn packing off, as the policy lists it as not packed.");
            }
        }

        string core = Path.Combine(Repository.Root, "src", "Iodine.CSUI.Core", "Iodine.CSUI.Core.csproj");
        var natives = XDocument.Load(core).Descendants("None").Where(e => (string?)e.Attribute("Pack") == "true")
            .ToDictionary(e => (string)e.Attribute("Include")!, e => (string?)e.Attribute("PackagePath") ?? "");
        string adapters = Path.Combine(Path.GetDirectoryName(core)!, "native", "accesskit");
        foreach (var (rid, library) in new[]
        {
            ("linux-x64", "libaccesskit.so"),
            ("osx-x64", "libaccesskit.dylib"), ("osx-arm64", "libaccesskit.dylib"),
            ("win-x64", "accesskit.dll"), ("win-arm64", "accesskit.dll"),
        })
        {
            string path = Path.Combine(adapters, rid, library);
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
            {
                violations.Add(Repository.Relative(path), "must ship the AccessKit library for " + rid + ".");
            }
        }

        foreach (string rid in Directory.EnumerateDirectories(adapters).Select(d => Path.GetFileName(d)))
        {
            if (!natives.TryGetValue("native/accesskit/" + rid + "/*", out string? target) || target != "runtimes/" + rid + "/native/")
            {
                violations.Add("src/Iodine.CSUI.Core/Iodine.CSUI.Core.csproj", "must pack native/accesskit/" + rid + " into runtimes/" + rid + "/native/.");
            }
        }

        if (!natives.TryGetValue("native/accesskit/LICENSE*", out string? licences) || licences != "licenses/accesskit/")
        {
            violations.Add("src/Iodine.CSUI.Core/Iodine.CSUI.Core.csproj", "must pack AccessKit's licences into licenses/accesskit/.");
        }

        string phone = Path.Combine(Repository.Root, "src", "Iodine.CSUI.iOS", "native", "libaccesskit.xcframework");
        foreach (string slice in new[] { "ios-arm64", "ios-arm64-simulator" })
        {
            foreach (string file in new[] { "libaccesskit", "Info.plist", "PrivacyInfo.xcprivacy" })
            {
                string path = Path.Combine(phone, slice, "libaccesskit.framework", file);
                if (!File.Exists(path) || new FileInfo(path).Length == 0)
                {
                    violations.Add(Repository.Relative(path), "must ship in AccessKit's framework for iPhone and iPad; eng/ios/get-accesskit.sh makes it.");
                }
            }
        }

        string android = Path.Combine(Repository.Root, "src", "Iodine.CSUI.Android", "native");
        foreach (string processor in new[] { "arm64-v8a", "x86_64" })
        {
            string path = Path.Combine(android, processor, "libaccesskit.so");
            if (!File.Exists(path) || PageSize(File.ReadAllBytes(path)) < 16 * 1024)
            {
                violations.Add(Repository.Relative(path), "must ship AccessKit for Android, laid out for memory pages of 16 KB, which newer phones have and Google Play demands; eng/android/get-accesskit.sh makes it.");
            }
        }

        violations.AssertNone("Packages");
    }

    [Fact]
    public void The_notices_name_every_crate_in_accesskits_libraries()
    {
        const string Made = "eng/accesskit-licenses.sh makes it again.";
        var violations = new Violations();
        string core = Path.Combine(Repository.Root, "src", "Iodine.CSUI.Core", "native", "accesskit");
        string notices = Path.Combine(core, "LICENSES.txt");
        var named = NamedCrate().Matches(File.ReadAllText(notices)).Select(m => m.Groups[1].Value + " " + m.Groups[2].Value)
            .ToHashSet(StringComparer.Ordinal);
        string[] folders =
        [
            core,
            Path.Combine(Repository.Root, "src", "Iodine.CSUI.iOS", "native"),
            Path.Combine(Repository.Root, "src", "Iodine.CSUI.Android", "native"),
        ];
        foreach (string library in folders.SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .Where(f => Path.GetFileName(f) is "libaccesskit" or "libaccesskit.so" or "libaccesskit.dylib" or "accesskit.dll"))
        {
            var crates = LinkedCrate().Matches(Encoding.Latin1.GetString(File.ReadAllBytes(library)))
                .Select(m => m.Groups[1].Value + " " + m.Groups[2].Value).Distinct(StringComparer.Ordinal).ToList();
            if (crates.Count == 0)
            {
                violations.Add(Repository.Relative(library), "no longer says which crates it was made from, so this test can't check the notices.");
            }

            foreach (string crate in crates.Where(c => !named.Contains(c)))
            {
                violations.Add(Repository.Relative(notices), "must carry the licence of " + crate + ", which is in " + Repository.Relative(library) + "; " + Made);
            }
        }

        violations.AssertNone("AccessKit's notices");
    }

    /// <summary>A crate's source file, as a library names it in the messages of its panics.</summary>
    [GeneratedRegex(@"index\.crates\.io-[0-9a-f]+[/\\]([A-Za-z0-9_-]+?)-([0-9]+\.[0-9]+\.[0-9]+[A-Za-z0-9.+-]*)[/\\]")]
    private static partial Regex LinkedCrate();

    /// <summary>The line of the notices that begins a crate's licence.</summary>
    [GeneratedRegex(@"^([A-Za-z0-9_-]+) ([0-9]+\.[0-9]+\.[0-9]+\S*) \(", RegexOptions.Multiline)]
    private static partial Regex NamedCrate();

    /// <summary>The smallest pages a library for a 64-bit processor can be loaded into: its loadable segments' alignment, or 0 if it has none.</summary>
    static ulong PageSize(ReadOnlySpan<byte> elf)
    {
        const int Load = 1;
        if (elf.Length < 64 || !elf.StartsWith("\u007fELF"u8))
        {
            return 0;
        }

        int table = (int)BinaryPrimitives.ReadUInt64LittleEndian(elf[32..]);
        int size = BinaryPrimitives.ReadUInt16LittleEndian(elf[54..]), count = BinaryPrimitives.ReadUInt16LittleEndian(elf[56..]);
        ulong smallest = ulong.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var segment = elf.Slice(table + (i * size), size);
            if (BinaryPrimitives.ReadUInt32LittleEndian(segment) == Load)
            {
                smallest = Math.Min(smallest, BinaryPrimitives.ReadUInt64LittleEndian(segment[48..]));
            }
        }

        return smallest == ulong.MaxValue ? 0 : smallest;
    }

    [Fact]
    public void The_release_list_names_every_package_after_those_it_depends_on()
    {
        const string List = "eng/packages.txt";
        var violations = new Violations();
        string[] listed = File.ReadAllLines(Path.Combine(Repository.Root, "eng", "packages.txt"));
        var projects = Repository.Projects("src")
            .Append(Path.Combine(Repository.Root, "templates", "Iodine.CSUI.Templates", "Iodine.CSUI.Templates.csproj"))
            .Where(p => !NotPacked.Contains(Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal))
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal);
        foreach (string missing in projects.Keys.Except(listed, StringComparer.Ordinal))
        {
            violations.Add(List, "must list " + missing + ", or it is neither packed nor published.");
        }

        for (int i = 0; i < listed.Length; i++)
        {
            if (!projects.TryGetValue(listed[i], out string? project))
            {
                violations.Add(List + ":" + (i + 1), "lists \"" + listed[i] + "\", which isn't a package here.");
                continue;
            }

            foreach (string target in DependenciesHere(project))
            {
                if (Array.IndexOf(listed, target, 0, i) < 0)
                {
                    violations.Add(List + ":" + (i + 1), listed[i] + " must come after " + target + ", which it depends on.");
                }
            }
        }

        violations.AssertNone("The release list");
    }

    static IEnumerable<string> DependenciesHere(string project)
    {
        var references = XDocument.Load(project).Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(((string)r.Attribute("Include")!).Replace('\\', '/')));
        string nuspec = Path.ChangeExtension(project, ".nuspec");
        return File.Exists(nuspec)
            ? references.Concat(XDocument.Load(nuspec).Descendants().Where(e => e.Name.LocalName == "dependency")
                .Select(e => (string)e.Attribute("id")!).Where(id => id.StartsWith("Iodine.", StringComparison.Ordinal)))
            : references;
    }

    [Fact]
    public void The_package_readme_shows_the_iPhone_project_CI_builds()
    {
        const string Readme = "src/README.md";
        string built = File.ReadAllText(Path.Combine(Repository.Root, "eng", "consumer", "ios", "Consumer.csproj.in")).ReplaceLineEndings("\n")
            .Replace("dev.iodine.csui.consumer", "com.example.counter", StringComparison.Ordinal)
            .Replace("Consumer", "Counter", StringComparison.Ordinal)
            .Replace("@VERSION@", "VERSION", StringComparison.Ordinal);
        var violations = new Violations();
        if (!File.ReadAllText(Path.Combine(Repository.Root, Readme)).ReplaceLineEndings("\n").Contains("```xml\n" + built + "```\n", StringComparison.Ordinal))
        {
            violations.Add(Readme, "must show the project eng/consumer/ios builds from the packages, with the app's name and version changed.");
        }

        violations.AssertNone("The iPhone project in the package readme");
    }

    [Fact]
    public void The_package_readme_shows_the_Android_project_CI_builds()
    {
        const string Readme = "src/README.md";
        string built = File.ReadAllText(Path.Combine(Repository.Root, "eng", "consumer", "android", "Consumer.csproj.in")).ReplaceLineEndings("\n")
            .Replace("dev.iodine.csui.consumer", "com.example.counter", StringComparison.Ordinal)
            .Replace("Consumer", "Counter", StringComparison.Ordinal)
            .Replace("@VERSION@", "VERSION", StringComparison.Ordinal);
        var violations = new Violations();
        if (!File.ReadAllText(Path.Combine(Repository.Root, Readme)).ReplaceLineEndings("\n").Contains("```xml\n" + built + "```\n", StringComparison.Ordinal))
        {
            violations.Add(Readme, "must show the project eng/consumer/android builds from the packages, with the app's name and version changed.");
        }

        violations.AssertNone("The Android project in the package readme");
    }

    [Fact]
    public void The_package_readme_installs_from_nuget_org()
    {
        const string Readme = "src/README.md";
        var violations = new Violations();
        string path = Path.Combine(Repository.Root, "src", "README.md");
        string text = File.ReadAllText(path);
        if (!File.ReadAllLines(path).Contains("dotnet new install Iodine.CSUI.Templates", StringComparer.Ordinal))
        {
            violations.Add(Readme, "must install the template from nuget.org, where it is read.");
        }

        foreach (string local in new[] { "pack.sh", "--feed" })
        {
            if (text.Contains(local, StringComparison.Ordinal))
            {
                violations.Add(Readme, "mentions " + local + ", which needs a clone: it ships in the packages, and a published one can't be corrected.");
            }
        }

        foreach (string package in File.ReadAllLines(Path.Combine(Repository.Root, "eng", "packages.txt")))
        {
            if (!text.Contains("| " + package + " |", StringComparison.Ordinal))
            {
                violations.Add(Readme, "must say what " + package + " is for.");
            }
        }

        violations.AssertNone("The package readme");
    }

    [Fact]
    public void The_app_template_references_the_packed_version_and_quotes_the_guide()
    {
        var violations = new Violations();
        var props = XDocument.Load(Path.Combine(Repository.Root, "src", "Directory.Build.props"));
        string version = props.Descendants("VersionPrefix").Single().Value + "-" + props.Descendants("VersionSuffix").Single().Value;
        string packageProject = Path.Combine(Repository.Root, "templates", "Iodine.CSUI.Templates", "Iodine.CSUI.Templates.csproj");
        var package = XDocument.Load(packageProject);
        string packed = package.Descendants("VersionPrefix").Single().Value + "-" + package.Descendants("VersionSuffix").Single().Value;
        if (packed != version)
        {
            violations.Add(Repository.Relative(packageProject), "packs " + packed + ", not the libraries' " + version + ".");
        }

        string app = Repository.TemplateContent("iodine-app");
        string config = File.ReadAllText(Path.Combine(app, ".template.config", "template.json"));
        if (!config.Contains("\"defaultValue\": \"" + version + "\"", StringComparison.Ordinal) || !config.Contains("\"replaces\": \"" + version + "\"", StringComparison.Ordinal))
        {
            violations.Add("iodine-app/.template.config/template.json", "must default IodineVersion to " + version + " and replace that version in the content.");
        }

        var pinned = XDocument.Load(Path.Combine(Repository.Root, "Directory.Packages.props")).Descendants("PackageVersion")
            .ToDictionary(e => (string)e.Attribute("Include")!, e => (string)e.Attribute("Version")!, StringComparer.Ordinal);
        foreach (string project in Directory.EnumerateFiles(app, "*.csproj", SearchOption.AllDirectories))
        {
            foreach (var reference in XDocument.Load(project).Descendants("PackageReference"))
            {
                string id = (string)reference.Attribute("Include")!;
                string wanted = id.StartsWith("Iodine.", StringComparison.Ordinal) ? version : pinned.GetValueOrDefault(id, "a version the repository pins");
                if ((string?)reference.Attribute("Version") != wanted)
                {
                    violations.Add(Path.GetRelativePath(app, project), id + " must be " + wanted + ", as the repository builds and tests against.");
                }
            }
        }

        foreach (string page in Directory.EnumerateFiles(Path.Combine(Repository.Root, "site", "content"), "*.html"))
        {
            string[] lines = File.ReadAllLines(page);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("<PackageReference Include=\"Iodine.", StringComparison.Ordinal)
                    && lines[i].Contains(" Version=\"", StringComparison.Ordinal))
                {
                    violations.Add(Repository.Relative(page) + ":" + (i + 1), "must add the package with dotnet add --prerelease: the source's version isn't on nuget.org until it is released.");
                }
            }
        }

        var regions = ReadmePolicyTests.Regions();
        string[] counter = regions["counter"].Split('\n');
        string[] template = File.ReadAllLines(Path.Combine(app, "src", "IodineApp", "Counter.cs"));
        int start = Array.IndexOf(template, "    public " + counter[0]);
        if (start < 0 || !template.Skip(start + 1).Take(counter.Length - 1).Select(l => l.Length >= 4 ? l[4..] : l).SequenceEqual(counter.Skip(1)))
        {
            violations.Add("iodine-app/src/IodineApp/Counter.cs", "must hold the guide's counter region, made public.");
        }

        string program = File.ReadAllText(Path.Combine(app, "src", "IodineApp", "Program.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string main = string.Join("\n", regions["main"].Replace("\"Counter\"", "\"IodineApp\"", StringComparison.Ordinal)
            .Split('\n').Select(l => l.Length > 0 ? "    " + l : l));
        if (!program.Contains(main, StringComparison.Ordinal))
        {
            violations.Add("iodine-app/src/IodineApp/Program.cs", "must hold the guide's main region in Program, with the app's name as the window's title.");
        }

        violations.AssertNone("The app template");
    }

    [Fact]
    public void An_iPad_app_with_one_window_has_the_same_scene_manifest_otherwise()
    {
        var one = SceneManifest("OneWindow.plist");
        one.Element("false").Should().NotBeNull();
        one.Element("false")!.Name = "true";

        XNode.DeepEquals(one, SceneManifest("Iodine.CSUI.iOS.plist")).Should().BeTrue("only UIApplicationSupportsMultipleScenes may differ");

        static XElement SceneManifest(string file)
        {
            var plist = XDocument.Load(Path.Combine(Repository.Root, "src", "Iodine.CSUI.iOS", "buildTransitive", file));
            var key = plist.Descendants("key").Single(static k => k.Value == "UIApplicationSceneManifest");
            return key.ElementsAfterSelf().First();
        }
    }

    [Fact]
    public void Packages_are_managed_centrally_and_pinned()
    {
        var violations = new Violations();
        foreach (string path in Repository.BuildFiles().Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)))
        {
            foreach (var reference in XDocument.Load(path).Descendants("PackageReference"))
            {
                if (reference.Attribute("Version") is not null)
                {
                    violations.Add(Repository.Relative(path), "sets Version on " + (string)reference.Attribute("Include")! + ": versions live in Directory.Packages.props.");
                }
            }
        }

        string packages = File.ReadAllText(Path.Combine(Repository.Root, "Directory.Packages.props"));
        packages.Should().Contain("<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>");
        packages.Should().Contain("<CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>");
        violations.AssertNone("Central package management");
    }
}
