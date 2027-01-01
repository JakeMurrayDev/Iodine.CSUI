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
    public void Nothing_a_frame_runs_takes_buffers_from_the_shared_pool()
    {
        string[] outsideFrames = ["src/Iodine.CSUI.Core/AccessKit.cs", "src/Iodine.CSUI.Core/PlatformWindow.cs", "src/Iodine.CSUI/Collections/TextFilter.cs", "src/Iodine.CSUI/Text/RichHtml.cs", "src/Iodine.Headless.CSUI/OtpField.cs"];
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            string relative = Repository.Relative(path);
            if (!relative.StartsWith("src/", StringComparison.Ordinal) || outsideFrames.Contains(relative, StringComparer.Ordinal))
            {
                continue;
            }

            foreach (var name in root.DescendantNodes().OfType<GenericNameSyntax>().Where(static n => n.Identifier.Text == "ArrayPool"))
            {
                violations.Add(Location(path, name.GetLocation()), "ArrayPool. It lets its buffers go at a garbage collection, so a later frame allocates: keep one with what uses it.");
            }
        }

        violations.AssertNone("Frames allocate nothing, after a garbage collection too");
    }

    [Fact]
    public void A_headless_control_asks_how_a_pointer_presses_and_not_whether_it_is_a_finger()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            string relative = Repository.Relative(path);
            if (!relative.StartsWith("src/Iodine.Headless.CSUI/", StringComparison.Ordinal) || relative.EndsWith("/Pointers.cs", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var comparison in root.DescendantNodes().OfType<BinaryExpressionSyntax>()
                .Where(static b => b.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression && b.Right.ToString() is "PointerKind.Touch" or "PointerKind.Pen"))
            {
                violations.Add(Location(path, comparison.GetLocation()), $"{comparison}. A pen on a tablet presses as a finger does: ask Pointers.Taps, Clicks or Hovers.");
            }
        }

        violations.AssertNone("Headless controls take a pen on a tablet for a finger");
    }

    [Fact]
    public void A_control_hides_and_describes_the_nodes_an_app_gives_it_beside_what_the_app_says()
    {
        string[] controls = ["src/Iodine.Headless.CSUI/", "src/Iodine.CSUI/Popups/", "src/Iodine.CSUI/Forms/"];
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            string relative = Repository.Relative(path);
            if (!controls.Any(c => relative.StartsWith(c, StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                string? instead = call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name } ? null
                    : name == "Hidden" ? "PartHidden"
                    : name == "Description" && call.ArgumentList.Arguments is [{ Expression: LambdaExpressionSyntax or LiteralExpressionSyntax }] ? "PartDescription"
                    : null;
                if (instead is not null)
                {
                    violations.Add(Location(path, call.GetLocation()),
                        $"replaces what an app set on a node of its own, or is replaced by it. Use {instead}, which stands beside it.");
                }
            }
        }

        violations.AssertNone("Controls leave an app's settings alone");
    }

    [Fact]
    public void A_test_that_makes_a_GPU_context_asks_for_the_fixtures_first()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("tests/Iodine.CSUI.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var test in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(static m => m.AttributeLists.Count > 0))
            {
                var made = test.DescendantNodes().OfType<IdentifierNameSyntax>().FirstOrDefault(static n => n.Identifier.Text == "GpuContext"
                    && n.Parent is MemberAccessExpressionSyntax { Name.Identifier.Text: "CreateHeadless" or "CreateOffscreen" } or ObjectCreationExpressionSyntax);
                bool asked = made is not null && test.DescendantNodes().OfType<IdentifierNameSyntax>()
                    .Any(n => n.Identifier.Text == "Gpu" && n.SpanStart < made.SpanStart);
                if (made is not null && !asked)
                {
                    violations.Add(Location(path, made.GetLocation()), "makes a GpuContext before reading Gpu, so it runs where IODINE_GPU_TESTS is off. Start with _ = Gpu;");
                }
            }
        }

        violations.AssertNone("GPU tests skip where they are turned off");
    }

    [Fact]
    public void A_test_that_expects_nothing_allocated_warms_up_as_long_as_the_JIT_needs()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("tests/Iodine.CSUI.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var test in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var names = test.DescendantNodes().OfType<IdentifierNameSyntax>().ToList();
                var counted = names.FirstOrDefault(static n => n.Identifier.Text == "GetAllocatedBytesForCurrentThread");
                bool expectsNone = test.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call =>
                    call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Be" } && call.ArgumentList.Arguments is [var first, ..] && first.ToString() == "0");
                if (counted is not null && expectsNone && !names.Any(static n => n.Identifier.Text == "Allocation"))
                {
                    violations.Add(Location(path, counted.GetLocation()),
                        "counts bytes for itself and expects 0. The JIT allocates once as it moves on to optimized code, and other threads can be counted in: use Allocation.Steady, or Allocation.WarmUp before counting.");
                }
            }
        }

        violations.AssertNone("Tests of what allocates nothing don't fail by chance");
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

    [Fact]
    public void Tests_skip_for_a_missing_GPU_only_through_the_fixture_that_fails_when_one_is_required()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (Repository.Relative(path) == "tests/Iodine.CSUI.Tests/Infrastructure/TestHosts.cs")
            {
                continue;
            }

            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression.ToString().EndsWith("SkipException.ForSkip", StringComparison.Ordinal)
                    && call.ArgumentList.ToString().Contains("GPU", StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add(Location(path, call.GetLocation()),
                        "skips a test for a missing GPU itself. Throw GpuFixture.Missing(), which fails instead when IODINE_GPU_TESTS=on.");
                }
            }
        }

        violations.AssertNone("GPU tests skip only through GpuFixture");
    }

    [Fact]
    public void Tests_that_draw_on_the_GPU_ask_the_fixture_whether_there_is_one()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("tests/Iodine.CSUI.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var node in root.DescendantNodes())
            {
                bool draws = node switch
                {
                    InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Picture" or "CheckContrast" or "TextContrasts" or "CreateHeadless" } } => true,
                    ObjectCreationExpressionSyntax made => made.Type.ToString() == "HeadlessHost",
                    _ => false,
                };
                if (!draws || node.Ancestors().OfType<TypeDeclarationSyntax>().LastOrDefault() is not { } type)
                {
                    continue;
                }

                if (!type.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(static n => n.Identifier.ValueText == "GpuFixture"))
                {
                    violations.Add(Location(path, node.GetLocation()),
                        "draws on the GPU with no GpuFixture. Take one and throw its Missing() where Gpu is null: the Windows runners' adapter crashes the process.");
                }
                else if (node.Ancestors().OfType<MethodDeclarationSyntax>().LastOrDefault() is { AttributeLists.Count: > 0 } test
                    && !test.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.SpanStart < node.Span.End && Asks(type, n.Identifier.ValueText)))
                {
                    violations.Add(Location(path, node.GetLocation()),
                        "draws on the GPU before the test asks whether there is one. Throw GpuFixture.Missing() where Gpu is null first: the Windows runners' adapter crashes the process.");
                }
            }
        }

        violations.AssertNone("Tests that draw on the GPU ask GpuFixture for it");

        static bool Asks(TypeDeclarationSyntax type, string name) =>
            name == "Missing" || type.Members.Any(m => (m is MethodDeclarationSyntax { Identifier.ValueText: var method } && method == name
                    || m is PropertyDeclarationSyntax { Identifier.ValueText: var property } && property == name)
                && m.DescendantNodes().OfType<IdentifierNameSyntax>().Any(static n => n.Identifier.ValueText == "Missing"));
    }

    [Fact]
    public void Tests_that_register_fonts_run_alone()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("tests/Iodine.CSUI.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var call in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                if (call.Name.Identifier.ValueText == "Register" && call.Expression.ToString().Split('.')[^1] == "Fonts"
                    && !call.Ancestors().OfType<TypeDeclarationSyntax>().SelectMany(static t => t.AttributeLists).SelectMany(static l => l.Attributes)
                        .Any(static a => a.Name.ToString() == "Collection" && a.ArgumentList?.ToString() == "(RegisteredFonts.Name)"))
                {
                    violations.Add(Location(path, call.GetLocation()),
                        "registers a font for the whole process beside other tests. Put the class in the RegisteredFonts collection: other tests' windows open the font too, and some count what their frames allocate.");
                }
            }
        }

        violations.AssertNone("Tests that register fonts run alone");
    }

    [Fact]
    public void SDL_never_hears_that_Androids_keyboard_shows()
    {
        var violations = new Violations();
        int passed = 0;
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("src/Iodine.CSUI.Android/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(static c => c.Expression.ToString() == "base.OnApplyWindowInsets"))
            {
                if (call.ArgumentList.Arguments.LastOrDefault()?.Expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "WithoutKeyboard" } })
                {
                    passed++;
                }
                else
                {
                    violations.Add(Location(path, call.GetLocation()), "pass WithoutKeyboard(insets). SDL takes a keyboard that shows for its own, and moves it to a hidden field when the phone is turned.");
                }
            }
        }

        violations.AssertNone("SDL leaves Android's keyboard to the framework");
        passed.Should().BePositive("the surface tells SDL of the bars and the cutout");
    }

    [Fact]
    public void Nothing_has_wgpu_wait_for_the_GPU()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "DevicePoll" }
                    && !(call.ArgumentList.Arguments.Count > 1 && call.ArgumentList.Arguments[1].Expression.IsKind(SyntaxKind.FalseLiteralExpression)))
                {
                    violations.Add(Location(path, call.GetLocation()),
                        "DevicePoll that waits. After 5 seconds it takes work the GPU still does for done, and says nothing: wait with GpuContext.WaitIdle.");
                }
            }
        }

        violations.AssertNone("Work counts as done when the GPU has done it");
    }

    [Fact]
    public void Nothing_frees_a_GPU_device_without_asking_whether_it_is_done()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(static c => Calls(c, "DeviceRelease")))
            {
                if (call.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() is not { } member
                    || !member.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static c => Calls(c, "DevicePoll")))
                {
                    violations.Add(Location(path, call.GetLocation()),
                        "DeviceRelease in a method that doesn't poll the device first. After 5 seconds wgpu frees what the GPU still draws with, which can end the process: let go of a device with GpuContext.Release.");
                }
            }
        }

        violations.AssertNone("A GPU device is freed once the GPU is done with it");

        static bool Calls(InvocationExpressionSyntax call, string name) =>
            call.Expression is MemberAccessExpressionSyntax member && member.Name.Identifier.ValueText == name;
    }

    [Fact]
    public void Native_callbacks_are_static_functions_that_throw_nothing_back_into_native_code()
    {
        var violations = new Violations();
        foreach ((string path, SyntaxNode root) in ParseCodeFiles())
        {
            if (!Repository.Relative(path).StartsWith("src/", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                if (creation.Type.ToString().Split('.')[^1].StartsWith("Pfn", StringComparison.Ordinal)
                    && creation.ArgumentList is { Arguments: [var argument] }
                    && !argument.Expression.IsKind(SyntaxKind.AddressOfExpression))
                {
                    violations.Add(Location(path, creation.GetLocation()),
                        "native callback made from a delegate. It stays pinned for good, and an exception thrown in it ends the process. Pass &Method, a static [UnmanagedCallersOnly] method.");
                }
            }

            var imports = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(m => m.Modifiers.Any(SyntaxKind.ExternKeyword)
                    || m.AttributeLists.SelectMany(list => list.Attributes).Any(a => a.Name.ToString() is "LibraryImport" or "DllImport"))
                .Select(m => m.Identifier.ValueText)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (!method.AttributeLists.SelectMany(list => list.Attributes).Any(a => a.Name.ToString() is "UnmanagedCallersOnly" or "UnmanagedCallersOnlyAttribute"))
                {
                    continue;
                }

                foreach (var thrown in method.DescendantNodes().Where(n => n is ThrowStatementSyntax or ThrowExpressionSyntax))
                {
                    if (EscapesToNativeCode(thrown, method))
                    {
                        violations.Add(Location(path, thrown.GetLocation()),
                            "throw that reaches native code from an [UnmanagedCallersOnly] method, which ends the process. Catch every exception in the callback and report it after the native call returns.");
                    }
                }

                foreach (var call in method.DescendantNodes().Where(n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax))
                {
                    if (EscapesToNativeCode(call, method) && !call.Ancestors().Any(a => a is CatchClauseSyntax) && !CannotThrow(call, imports))
                    {
                        violations.Add(Location(path, call.GetLocation()),
                            "call outside a try with a catch-all in an [UnmanagedCallersOnly] method: whatever it throws reaches native code and ends the process. Wrap the body in try with catch (Exception), keep the exception (NativeCallback.Keep, or Platform.Fail for a callback the OS makes), and throw it once the native call returns.");
                    }
                }
            }
        }

        violations.AssertNone("Native callbacks throw nothing back into native code");
    }

    static bool EscapesToNativeCode(SyntaxNode thrown, SyntaxNode method)
    {
        for (var node = thrown.Parent; node != null && node != method; node = node.Parent)
        {
            if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)
            {
                return false;
            }

            if (node is BlockSyntax block && block.Parent is TryStatementSyntax attempt && attempt.Block == block && attempt.Catches.Any(CatchesEverything))
            {
                return false;
            }
        }

        return true;
    }

    static bool CannotThrow(SyntaxNode call, HashSet<string> imports) => call is InvocationExpressionSyntax invocation && invocation.Expression switch
    {
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Interlocked" or "NativeMemory" } } => true,
        IdentifierNameSyntax name => imports.Contains(name.Identifier.ValueText),
        _ => false,
    };

    static bool CatchesEverything(CatchClauseSyntax clause) =>
        clause.Filter == null && (clause.Declaration == null || clause.Declaration.Type.ToString() is "Exception" or "System.Exception");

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
