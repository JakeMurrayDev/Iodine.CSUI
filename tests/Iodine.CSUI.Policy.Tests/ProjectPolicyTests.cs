using System.Xml.Linq;

namespace Iodine.CSUI.Policy.Tests;

public sealed class ProjectPolicyTests
{
    static readonly Dictionary<string, string[]> AllowedReferences = new(StringComparer.Ordinal)
    {
        ["Iodine.CSUI.Core"] = [],
        ["Iodine.CSUI"] = ["Iodine.CSUI.Core"],
        ["Iodine.CSUI.Testing"] = ["Iodine.CSUI"],
        ["Iodine.Headless.CSUI"] = ["Iodine.CSUI"],
        ["Iodine.Validation.CSUI"] = ["Iodine.CSUI", "Iodine.Validation"],
        ["Iodine.CSUI.Skins.Mac"] = ["Iodine.Headless.CSUI"],
    };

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
        foreach (string project in Repository.Projects("src"))
        {
            string folder = Path.GetDirectoryName(project)!;
            File.Exists(Path.Combine(folder, "PublicAPI.Shipped.txt")).Should().BeTrue(Repository.Relative(folder) + " tracks its public API");
            File.Exists(Path.Combine(folder, "PublicAPI.Unshipped.txt")).Should().BeTrue(Repository.Relative(folder) + " tracks its public API");
        }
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

    static readonly string[] NotPacked = ["Iodine.Validation.CSUI"];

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
            violations.Add("src/Directory.Build.props", "must version the packages 0.x with a prerelease suffix until the API is shipped.");
        }

        var packed = props.Descendants("None").Where(e => (string?)e.Attribute("Pack") == "true").Select(e => (string)e.Attribute("Include")!).ToArray();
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
        foreach (string rid in Directory.EnumerateDirectories(Path.Combine(Path.GetDirectoryName(core)!, "native", "accesskit")).Select(d => Path.GetFileName(d)))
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

        violations.AssertNone("Packages");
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
