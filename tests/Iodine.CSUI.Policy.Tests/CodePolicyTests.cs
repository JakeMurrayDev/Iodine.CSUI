using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Iodine.CSUI.Policy.Tests;

public sealed class CodePolicyTests
{
    static readonly string[] SuppressionAttributes =
        ["SuppressMessage", "SuppressMessageAttribute", "UnconditionalSuppressMessage", "UnconditionalSuppressMessageAttribute"];

    [Fact]
    public void Code_has_no_comments()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
            {
                if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
                {
                    violations.Add(Location(path, trivia.GetLocation()), "comment found. Say it with names, types or a test.");
                }
            }
        }

        violations.AssertNone("No comments in C# code");
    }

    [Fact]
    public void Code_has_no_warning_suppressions()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            string relative = Repository.Relative(path);
            foreach (var pragma in root
                         .DescendantTrivia(descendIntoTrivia: true)
                         .Select(t => t.GetStructure())
                         .OfType<PragmaWarningDirectiveTriviaSyntax>()
                         .Where(p => p.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword)))
            {
                foreach (string id in pragma.ErrorCodes.Select(c => c.ToString()).DefaultIfEmpty("*"))
                {
                    if (!SuppressionAllowList.Allows(relative, id))
                    {
                        violations.Add(Location(path, pragma.GetLocation()), "#pragma warning disable " + id + ". Fix the cause instead.");
                    }
                }
            }

            foreach (var attribute in root.DescendantNodes().OfType<AttributeSyntax>())
            {
                string name = attribute.Name.ToString().Split('.')[^1];
                if (SuppressionAttributes.Contains(name, StringComparer.Ordinal))
                {
                    string id = attribute.ArgumentList?.Arguments.Count > 1 ? attribute.ArgumentList.Arguments[1].ToString().Trim('"') : "*";
                    if (!SuppressionAllowList.Allows(relative, id))
                    {
                        violations.Add(Location(path, attribute.GetLocation()), "[" + name + "] suppresses " + id + ". Fix the cause instead.");
                    }
                }
            }
        }

        violations.AssertNone("No warning suppressions in C# code");
    }

    [Fact]
    public void Build_files_and_editorconfig_have_no_suppressions()
    {
        var violations = new Violations();
        foreach (string path in Repository.BuildFiles())
        {
            string relative = Repository.Relative(path);
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("<NoWarn", StringComparison.Ordinal) && !SuppressionAllowList.Allows(relative, "NoWarn"))
                {
                    violations.Add(relative + ":" + (i + 1), "<NoWarn> found. Fix the cause instead.");
                }

                if (lines[i].Contains("<WarningsNotAsErrors", StringComparison.Ordinal) && !SuppressionAllowList.Allows(relative, "WarningsNotAsErrors"))
                {
                    violations.Add(relative + ":" + (i + 1), "<WarningsNotAsErrors> found. Fix the cause instead.");
                }
            }
        }

        foreach (string path in new[] { Path.Combine(Repository.Root, ".editorconfig") }.Where(File.Exists))
        {
            string relative = Repository.Relative(path);
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Replace(" ", "", StringComparison.Ordinal);
                if (line.StartsWith("dotnet_diagnostic.", StringComparison.Ordinal)
                    && (line.EndsWith("=none", StringComparison.Ordinal)
                        || line.EndsWith("=silent", StringComparison.Ordinal)
                        || line.EndsWith("=suggestion", StringComparison.Ordinal))
                    && !SuppressionAllowList.Allows(relative, line.Split('.')[1]))
                {
                    violations.Add(relative + ":" + (i + 1), "diagnostic severity downgraded. Fix the cause instead.");
                }
            }
        }

        violations.AssertNone("No suppressions in build files or .editorconfig");
    }

    [Fact]
    public void Exception_messages_start_with_the_family_prefix()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("src/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (creation.Parent is not (ThrowStatementSyntax or ThrowExpressionSyntax)
                    || MessageOf(creation) is not { } message)
                {
                    continue;
                }

                string? start = message switch
                {
                    LiteralExpressionSyntax { Token.ValueText: var text } when message.IsKind(SyntaxKind.StringLiteralExpression) => text,
                    InterpolatedStringExpressionSyntax interpolated => interpolated.Contents.FirstOrDefault() is InterpolatedStringTextSyntax first ? first.TextToken.ValueText : "",
                    BinaryExpressionSyntax binary => Leftmost(binary),
                    _ => null,
                };
                if (start is not null && !start.StartsWith("Iodine: ", StringComparison.Ordinal))
                {
                    violations.Add(Location(path, creation.GetLocation()), "exception message must start with \"Iodine: \".");
                }
            }
        }

        violations.AssertNone("Exception messages start with \"Iodine: \"");
    }

    static ExpressionSyntax? MessageOf(BaseObjectCreationExpressionSyntax creation)
    {
        if (creation.ArgumentList is not { Arguments: { Count: > 0 } arguments })
        {
            return null;
        }

        if (arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "message") is { } named)
        {
            return named.Expression;
        }

        string? type = creation is ObjectCreationExpressionSyntax { Type: var t } ? t.ToString().Split('.')[^1] : null;
        return type is "ArgumentNullException" or "ArgumentOutOfRangeException"
            ? arguments.Count >= 2 ? arguments[^1].Expression : null
            : arguments[0].Expression;
    }

    static string? Leftmost(BinaryExpressionSyntax binary)
    {
        ExpressionSyntax left = binary;
        while (left is BinaryExpressionSyntax b)
        {
            left = b.Left;
        }

        return left switch
        {
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
            InterpolatedStringExpressionSyntax interpolated => interpolated.Contents.FirstOrDefault() is InterpolatedStringTextSyntax first ? first.TextToken.ValueText : "",
            _ => null,
        };
    }

    static IEnumerable<(string Path, SyntaxNode Root)> ParseCodeFiles() =>
        Repository.CodeFiles().Select(path => (path, CSharpSyntaxTree
            .ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Preview), path)
            .GetRoot()));

    static string Location(string path, Location location) =>
        Repository.Relative(path) + ":" + (location.GetLineSpan().StartLinePosition.Line + 1);
}
