using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Harbor.Allocations;

/// <summary>
/// Reports what a method marked <c>[AllocationFree]</c> allocates where it is written, and each call it makes to code
/// that carries no such promise. It reads one method at a time, so it proves nothing about the code it calls.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AllocationAnalyzer : DiagnosticAnalyzer
{
    public static readonly DiagnosticDescriptor Allocates = new("AUDIT001", "An allocation-free method allocates",
        "Iodine: '{0}' is marked [AllocationFree] but allocates {1}", "Performance", DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor Unproven = new("AUDIT002", "An allocation-free method calls code with no promise",
        "Iodine: '{0}' is marked [AllocationFree] but calls '{1}', which is marked neither [AllocationFree] nor [MayAllocate]", "Performance", DiagnosticSeverity.Warning, true);

    static readonly ImmutableHashSet<string> s_known = ["System.Array", "System.Math", "System.MathF", "System.BitConverter", "System.Span<T>", "System.ReadOnlySpan<T>", "System.MemoryExtensions",
        "System.Runtime.InteropServices.MemoryMarshal", "System.Runtime.CompilerServices.Unsafe", "System.HashCode", "System.Threading.Volatile", "System.Threading.Interlocked"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Allocates, Unproven];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationBlockAction(static c =>
        {
            if (!Marked(c.OwningSymbol, "AllocationFreeAttribute"))
            {
                return;
            }

            foreach (var block in c.OperationBlocks)
            {
                if (block.Kind == OperationKind.Attribute)
                {
                    continue;
                }

                foreach (var o in block.DescendantsAndSelf())
                {
                    if (Thrown(o))
                    {
                        continue;
                    }

                    if (What(o) is { } what)
                    {
                        c.ReportDiagnostic(Diagnostic.Create(Allocates, o.Syntax.GetLocation(), c.OwningSymbol.Name, what));
                    }
                    else if (Called(o) is { } to && !Trusted(to))
                    {
                        c.ReportDiagnostic(Diagnostic.Create(Unproven, o.Syntax.GetLocation(), c.OwningSymbol.Name, to.ContainingType?.Name + "." + to.Name));
                    }
                }
            }
        });
    }

    static string? What(IOperation o) => o switch
    {
        IObjectCreationOperation { Type: { IsReferenceType: true } t } => "a " + t.Name,
        IArrayCreationOperation a when !(a.IsImplicit && a.DimensionSizes.Length == 1 && a.DimensionSizes[0].ConstantValue.Value is 0) => a.IsImplicit ? "the array of a params call" : "an array",
        ICollectionExpressionOperation { Type.IsReferenceType: true, Elements.Length: > 0 } c => "a collection, " + c.Type!.Name,
        IAnonymousObjectCreationOperation => "an anonymous object",
        IInterpolatedStringOperation { ConstantValue.HasValue: false, Type.SpecialType: SpecialType.System_String } s when s.Parent is not IConversionOperation { Type.SpecialType: not SpecialType.System_String } => "an interpolated string",
        IBinaryOperation { Type.SpecialType: SpecialType.System_String, ConstantValue.HasValue: false } => "a joined string",
        IConversionOperation { Type.IsReferenceType: true, Operand.Type.IsValueType: true, ConstantValue.HasValue: false } v => "a box of " + v.Operand.Type!.Name,
        IDelegateCreationOperation { Target: IAnonymousFunctionOperation f } when Captures(f) => "a closure",
        IDelegateCreationOperation { Target: IMethodReferenceOperation { Instance: not null } } => "a delegate to an instance method",
        _ => null,
    };

    static IMethodSymbol? Called(IOperation o) => o switch
    {
        IInvocationOperation i => i.TargetMethod,
        IPropertyReferenceOperation p => p.Property.GetMethod ?? p.Property.SetMethod,
        IObjectCreationOperation { Type.IsValueType: true, Constructor: { } k } => k,
        _ => null,
    };

    static bool Trusted(IMethodSymbol m)
    {
        var s = m.AssociatedSymbol ?? m;
        return m.IsImplicitlyDeclared || m.MethodKind == MethodKind.Constructor && m.DeclaringSyntaxReferences.Any(static r => r.GetSyntax() is Microsoft.CodeAnalysis.CSharp.Syntax.RecordDeclarationSyntax) || Marked(m, "AllocationFreeAttribute") || Marked(m, "MayAllocateAttribute") || Marked(s, "AllocationFreeAttribute") || Marked(s, "MayAllocateAttribute")
            || s is IPropertySymbol p && Auto(p) || s_known.Contains(m.ContainingType.OriginalDefinition.ToDisplayString());
    }

    static bool Auto(IPropertySymbol p) => p.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, p));

    static bool Marked(ISymbol s, string attribute) => s.GetAttributes().Any(a => a.AttributeClass?.Name == attribute);

    static bool Thrown(IOperation? o)
    {
        for (; o is not null; o = o.Parent)
        {
            if (o is IThrowOperation)
            {
                return true;
            }
        }

        return false;
    }

    static bool Captures(IAnonymousFunctionOperation f) => !f.Symbol.IsStatic && f.Body.DescendantsAndSelf().Any(o => o switch
    {
        ILocalReferenceOperation l => !Within(l.Local),
        IParameterReferenceOperation p => !Within(p.Parameter),
        IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } => true,
        _ => false,
    });

    static bool Within(ISymbol s) => s.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction };
}
