using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Iodine.CSUI.Policy.Tests;

public sealed partial class XmlDocConventionTests
{
    [Fact]
    public void Public_api_follows_the_documentation_conventions()
    {
        var violations = new Violations();
        foreach (var member in ShippedApi.VisibleMembers)
        {
            Check(member, violations);
        }

        violations.AssertNone("XML documentation conventions");
    }

    internal static void Check(ISymbol member, Violations violations)
    {
        string? xml = member.GetDocumentationCommentXml();
        string id = member.GetDocumentationCommentId() ?? member.ToDisplayString();
        if (string.IsNullOrWhiteSpace(xml))
        {
            if (!IsRecordProperty(member))
            {
                violations.Add(id, "has no documentation.");
            }

            return;
        }

        var doc = XElement.Parse(xml);
        string? summary = Text(doc.Element("summary"));
        if (doc.Elements("summary").Skip(1).Any())
        {
            violations.Add(id, "has more than one <summary>: document a partial type on one of its parts.");
        }
        if (InternalReference().IsMatch(xml))
        {
            violations.Add(id, "refers to an internal document (a decision record, a § mark or a docs/ path).");
        }

        if (IsOverrideOrImplementation(member))
        {
            if (doc.Element("inheritdoc") is null || doc.Element("summary") is not null)
            {
                violations.Add(id, "overrides or implements a member: use <inheritdoc /> alone, with <remarks> for what it adds.");
            }

            return;
        }

        if (doc.Element("inheritdoc") is not null)
        {
            return;
        }

        if (IsRecordProperty(member))
        {
            return;
        }

        if (summary is null)
        {
            violations.Add(id, "has no <summary>.");
            return;
        }

        if (!summary.EndsWith('.') && !summary.EndsWith(".</c>", StringComparison.Ordinal) && !summary.EndsWith("</code>", StringComparison.Ordinal))
        {
            violations.Add(id, "summary must end with a period.");
        }

        foreach (var typeParameter in TypeParameters(member))
        {
            var tag = doc.Elements("typeparam").FirstOrDefault(e => (string?)e.Attribute("name") == typeParameter.Name);
            if (tag is null)
            {
                violations.Add(id, "has no <typeparam name=\"" + typeParameter.Name + "\">.");
            }
            else if (!(Text(tag) ?? "").StartsWith("The type of", StringComparison.Ordinal))
            {
                violations.Add(id, "<typeparam name=\"" + typeParameter.Name + "\"> must start with \"The type of\".");
            }
        }

        foreach (var parameter in Parameters(member))
        {
            if (!doc.Elements("param").Any(e => (string?)e.Attribute("name") == parameter.Name))
            {
                violations.Add(id, "has no <param name=\"" + parameter.Name + "\">.");
            }
        }

        switch (member)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } constructor:
                if (!IsPrimaryConstructor(constructor, xml) && !IsConstructorSummary(summary, constructor.ContainingType))
                {
                    violations.Add(id, "summary must read \"Initializes a new instance of the <see cref=\"...\"/> " + KindWord(constructor.ContainingType) + ".\"");
                }

                break;
            case IMethodSymbol method when !method.ReturnsVoid && doc.Element("returns") is null:
                violations.Add(id, "has no <returns>.");
                break;
            case INamedTypeSymbol { TypeKind: TypeKind.Delegate } d when d.DelegateInvokeMethod is { ReturnsVoid: false } && doc.Element("returns") is null:
                violations.Add(id, "has no <returns>.");
                break;
            case IPropertySymbol property:
                if (ExpectedPropertyPrefix(property) is { } prefix && !StartsWith(summary, prefix))
                {
                    violations.Add(id, "summary must start with \"" + prefix + "\".");
                }

                if (doc.Element("value") is null)
                {
                    violations.Add(id, "has no <value>.");
                }

                break;
            case IFieldSymbol:
                if (!summary.StartsWith("Represents ", StringComparison.Ordinal) && !summary.StartsWith("Specifies ", StringComparison.Ordinal))
                {
                    violations.Add(id, "a field, constant or enum member's summary must start with \"Represents\" or \"Specifies\".");
                }

                break;
        }
    }

    static IEnumerable<ITypeParameterSymbol> TypeParameters(ISymbol member) => member switch
    {
        IMethodSymbol m => m.TypeParameters,
        INamedTypeSymbol t => t.TypeParameters,
        _ => [],
    };

    static IEnumerable<IParameterSymbol> Parameters(ISymbol member) => member switch
    {
        IMethodSymbol m => m.Parameters,
        IPropertySymbol p => p.Parameters,
        INamedTypeSymbol { TypeKind: TypeKind.Delegate } d => d.DelegateInvokeMethod?.Parameters ?? [],
        INamedTypeSymbol type => PrimaryConstructorOf(type)?.Parameters ?? [],
        _ => [],
    };

    static IMethodSymbol? PrimaryConstructorOf(INamedTypeSymbol type)
    {
        string? typeDoc = type.GetDocumentationCommentXml();
        return string.IsNullOrWhiteSpace(typeDoc)
            ? null
            : type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length > 0 && IsPrimaryConstructor(c, c.GetDocumentationCommentXml()));
    }

    static bool IsPrimaryConstructor(IMethodSymbol constructor, string? xml) =>
        !string.IsNullOrWhiteSpace(xml)
        && Normalize(xml) == Normalize(constructor.ContainingType.GetDocumentationCommentXml())
        && (!ShippedApi.IsRecord(constructor.ContainingType) || constructor.Parameters.All(p => constructor.ContainingType.GetMembers(p.Name).OfType<IPropertySymbol>().Any()));

    static string Normalize(string? xml) => xml is null ? "" : Whitespace().Replace(Regex.Replace(xml, "<member name=\"[^\"]*\">", ""), " ").Trim();

    static bool IsRecordProperty(ISymbol member) =>
        member is IPropertySymbol { ContainingType: { } type } p
        && ShippedApi.IsRecord(type)
        && PrimaryConstructorOf(type) is { } primary
        && primary.Parameters.Any(x => x.Name == p.Name);

    static string? ExpectedPropertyPrefix(IPropertySymbol property)
    {
        bool readable = property.GetMethod is { } getter && ShippedApi.IsVisible(getter);
        string verbs = (property.SetMethod is { } setter && ShippedApi.IsVisible(setter) ? setter : null) switch
        {
            null => "Gets",
            { IsInitOnly: true } when !readable => "Initializes",
            _ when !readable => "Sets",
            { IsInitOnly: true } => "Gets or initializes",
            _ => "Gets or sets",
        };

        return property.Type.SpecialType == SpecialType.System_Boolean ? verbs + " a value indicating whether" : verbs + " ";
    }

    static bool StartsWith(string summary, string prefix) =>
        summary.StartsWith(prefix, StringComparison.Ordinal)
        && (prefix != "Gets " || !summary.StartsWith("Gets or ", StringComparison.Ordinal));

    static bool IsConstructorSummary(string summary, INamedTypeSymbol type) =>
        summary.StartsWith("Initializes a new instance of the <see cref=", StringComparison.Ordinal)
        && summary.EndsWith(" " + KindWord(type) + ".", StringComparison.Ordinal);

    static string KindWord(INamedTypeSymbol type) => type switch
    {
        _ when ShippedApi.IsRecord(type) => "record",
        { TypeKind: TypeKind.Struct } => "structure",
        _ => "class",
    };

    static bool IsOverrideOrImplementation(ISymbol member)
    {
        if (member is INamedTypeSymbol)
        {
            return false;
        }

        if (member.IsOverride)
        {
            return true;
        }

        bool explicitImplementation = member switch
        {
            IMethodSymbol m => !m.ExplicitInterfaceImplementations.IsEmpty,
            IPropertySymbol p => !p.ExplicitInterfaceImplementations.IsEmpty,
            IEventSymbol e => !e.ExplicitInterfaceImplementations.IsEmpty,
            _ => false,
        };

        return explicitImplementation
            || member.ContainingType.AllInterfaces
                .Where(ShippedApi.IsVisible)
                .SelectMany(i => i.GetMembers())
                .Any(i => SymbolEqualityComparer.Default.Equals(member.ContainingType.FindImplementationForInterfaceMember(i), member));
    }

    static string? Text(XElement? element) =>
        element is null ? null : Whitespace().Replace(string.Concat(element.Nodes().Select(n => n.ToString())), " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"§|\bADR\b|docs/")]
    private static partial Regex InternalReference();
}
