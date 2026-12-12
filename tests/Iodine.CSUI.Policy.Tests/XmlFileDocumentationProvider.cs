using System.Globalization;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace Iodine.CSUI.Policy.Tests;

internal sealed class XmlFileDocumentationProvider : DocumentationProvider
{
    readonly string _path;
    readonly Dictionary<string, string> _members;

    public XmlFileDocumentationProvider(string path)
    {
        _path = path;
        _members = File.Exists(path)
            ? XDocument.Load(path)
                .Descendants("member")
                .GroupBy(m => m.Attribute("name")!.Value, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().ToString(), StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public override bool Equals(object? obj) => obj is XmlFileDocumentationProvider other && other._path == _path;

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_path);

    protected override string? GetDocumentationForSymbol(string documentationMemberID, CultureInfo preferredCulture, CancellationToken cancellationToken = default) =>
        _members.GetValueOrDefault(documentationMemberID);
}
