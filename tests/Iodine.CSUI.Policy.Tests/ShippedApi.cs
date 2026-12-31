using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Iodine.CSUI.Policy.Tests;

internal static class ShippedApi
{
    public static readonly string[] Assemblies =
        ["Iodine.CSUI.Core", "Iodine.CSUI", "Iodine.CSUI.Testing", "Iodine.Headless.CSUI", "Iodine.Validation.CSUI", "Iodine.CSUI.Skins.Mac",
         "Iodine.CSUI.Skins.Windows", "Iodine.CSUI.Skins.Linux", "Iodine.CSUI.Skins.iOS"];

    static readonly Lazy<IReadOnlyList<INamedTypeSymbol>> s_types = new(LoadTypes);

    public static IReadOnlyList<INamedTypeSymbol> Types => s_types.Value;

    public static IEnumerable<ISymbol> VisibleMembers =>
        Types.SelectMany(t => t.GetMembers().Prepend(t)).Where(IsVisible).Where(IsDeclared);

    public static bool IsVisible(ISymbol symbol)
    {
        for (ISymbol? s = symbol; s is not null and not INamespaceSymbol; s = s.ContainingSymbol)
        {
            if (s.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsRecord(INamedTypeSymbol type) =>
        type.IsRecord || type.GetMembers("PrintMembers").Any(m => m is IMethodSymbol { Parameters: [{ Type.Name: "StringBuilder" }] });

    public static bool IsCompilerGenerated(ISymbol symbol) =>
        symbol.GetAttributes().Any(a => a.AttributeClass is { Name: "CompilerGeneratedAttribute" });

    static bool IsDeclared(ISymbol s) =>
        !s.IsImplicitlyDeclared
        && !IsCompilerGenerated(s)
        && s.ContainingType is not { TypeKind: TypeKind.Delegate }
        && s is not IMethodSymbol { MethodKind: MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.EventRaise }
        && s is not IMethodSymbol { Name: "PrintMembers" or "<Clone>$" or "Deconstruct" }
        && s is not IPropertySymbol { Name: "EqualityContract" }
        && !(s is IFieldSymbol { Name: "value__" });

    static IEnumerable<string> Selected()
    {
        string? only = Environment.GetEnvironmentVariable("IODINE_POLICY_ASSEMBLIES");
        return string.IsNullOrWhiteSpace(only) ? Assemblies : only.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    public static string PathOf(string name)
    {
        foreach (string configuration in new[] { "Release", "Debug" })
        {
            string path = Path.Combine(Repository.Root, "out", "bin", name, configuration, "net10.0", name + ".dll");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new InvalidOperationException("Iodine: build `src/" + name + "` for net10.0 before the policy tests.");
    }

    static IReadOnlyList<INamedTypeSymbol> LoadTypes()
    {
        var all = Assemblies.Where(name => Selected().Contains(name) || File.Exists(Path.Combine(Repository.Root, "out", "bin", name, "Release", "net10.0", name + ".dll")))
            .Select(name => (name, path: PathOf(name)))
            .ToList();
        var shipped = all.Select(a => MetadataReference.CreateFromFile(a.path, documentation: new XmlFileDocumentationProvider(Path.ChangeExtension(a.path, ".xml")))).ToList();
        var dependencies = all
            .SelectMany(a => Directory.EnumerateFiles(Path.GetDirectoryName(a.path)!, "*.dll"))
            .Where(p => !Assemblies.Contains(Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal))
            .DistinctBy(Path.GetFileName)
            .Select(p => MetadataReference.CreateFromFile(p));
        IEnumerable<MetadataReference> platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(
            "PolicyProbe",
            references: platform.Concat(dependencies).Concat(shipped),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
        var selected = Selected().ToHashSet(StringComparer.Ordinal);
        return shipped
            .Zip(all)
            .Where(p => selected.Contains(p.Second.name))
            .Select(p => (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(p.First)!)
            .SelectMany(a => TypesIn(a.GlobalNamespace))
            .ToList();
    }

    static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceOrTypeSymbol container) =>
        container.GetMembers().SelectMany(m => m switch
        {
            INamespaceSymbol ns => TypesIn(ns),
            INamedTypeSymbol type => TypesIn(type).Prepend(type),
            _ => [],
        });
}
