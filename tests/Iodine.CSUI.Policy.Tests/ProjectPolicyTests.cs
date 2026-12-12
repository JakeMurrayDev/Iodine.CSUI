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
