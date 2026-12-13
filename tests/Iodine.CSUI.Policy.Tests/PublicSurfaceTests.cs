using Microsoft.CodeAnalysis;

namespace Iodine.CSUI.Policy.Tests;

public sealed class PublicSurfaceTests
{
    [Fact]
    public void No_public_signature_names_a_Silk_NET_type()
    {
        var violations = new Violations();
        foreach (var member in ShippedApi.VisibleMembers)
        {
            foreach (var type in SignatureTypes(member))
            {
                if (IsSilk(type))
                {
                    violations.Add(member.ToDisplayString(), "names " + type.ToDisplayString() + ": the WebGPU bindings stay internal, so a Silk.NET release can't break apps.");
                }
            }
        }

        violations.AssertNone("Silk.NET in the public API");
    }

    [Fact]
    public void No_public_field_holds_an_array()
    {
        var violations = new Violations();
        foreach (var member in ShippedApi.VisibleMembers)
        {
            if (member is IFieldSymbol { Type: IArrayTypeSymbol } field)
            {
                violations.Add(field.ToDisplayString(), "is an array: callers could change its items; expose a read-only span or list.");
            }
        }

        violations.AssertNone("public array fields");
    }

    [Fact]
    public void The_engine_types_stay_internal()
    {
        string[] engine =
        [
            "Iodine.CSUI.Scene", "Iodine.CSUI.LayoutTree", "Iodine.CSUI.StyleTable", "Iodine.CSUI.TextArena",
            "Iodine.CSUI.GlyphAtlas", "Iodine.CSUI.ImagePages", "Iodine.CSUI.PathCache", "Iodine.CSUI.Painter",
            "Iodine.CSUI.Typography.TextShaper", "Iodine.CSUI.Rendering.SceneRenderer", "Iodine.CSUI.Rendering.OffscreenTarget",
            "Iodine.CSUI.QuadPrim", "Iodine.CSUI.SpritePrim",
        ];
        var violations = new Violations();
        foreach (var type in ShippedApi.Types.Where(t => ShippedApi.IsVisible(t)))
        {
            string name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted).WithGenericsOptions(SymbolDisplayGenericsOptions.None));
            if (engine.Contains(name, StringComparer.Ordinal))
            {
                violations.Add(name, "is public: the scene, layout tree, atlases, shaper and renderer change with the engine; reach them through InternalsVisibleTo.");
            }
        }

        violations.AssertNone("engine types in the public API");
    }

    static IEnumerable<ITypeSymbol> SignatureTypes(ISymbol member) => member switch
    {
        IMethodSymbol m => m.Parameters.Select(p => p.Type).Append(m.ReturnType).SelectMany(Expand),
        IPropertySymbol p => p.Parameters.Select(x => x.Type).Append(p.Type).SelectMany(Expand),
        IFieldSymbol f => Expand(f.Type),
        IEventSymbol e => Expand(e.Type),
        INamedTypeSymbol t => t.Interfaces.Cast<ITypeSymbol>().Concat(t.BaseType is null ? [] : [t.BaseType]).SelectMany(Expand),
        _ => [],
    };

    static IEnumerable<ITypeSymbol> Expand(ITypeSymbol type) => type switch
    {
        IPointerTypeSymbol p => Expand(p.PointedAtType).Prepend(type),
        IArrayTypeSymbol a => Expand(a.ElementType).Prepend(type),
        INamedTypeSymbol { IsGenericType: true } n => n.TypeArguments.SelectMany(Expand).Prepend(type),
        IFunctionPointerTypeSymbol f => f.Signature.Parameters.Select(p => p.Type).Append(f.Signature.ReturnType).SelectMany(Expand).Prepend(type),
        _ => [type],
    };

    static bool IsSilk(ITypeSymbol type) =>
        type is not IPointerTypeSymbol and not IArrayTypeSymbol
        && type.ContainingNamespace?.ToDisplayString().StartsWith("Silk.NET", StringComparison.Ordinal) == true;
}
