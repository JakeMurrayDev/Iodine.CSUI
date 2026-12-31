using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

using Iodine.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The boxing watchlist. Boxing a struct allocates, and the allocation tests only see the paths they
/// drive, so this reads every method body in the framework's assemblies for <c>box</c> instructions and
/// compares them with a reviewed list: a new box fails until someone looks at it, and a box that went
/// away fails until it is struck off, so the list stays true.
/// </summary>
public partial class BoxingTests
{
    static readonly Assembly[] Framework = [typeof(InputEvent).Assembly, typeof(UI).Assembly, typeof(Iodine.Headless.CSUI.Toggle).Assembly, typeof(Iodine.CSUI.Skins.Mac.Mac).Assembly, typeof(Iodine.CSUI.Skins.Windows.Win).Assembly,
        typeof(Iodine.CSUI.Skins.Linux.Adw).Assembly, typeof(Iodine.CSUI.Skins.iOS.Ios).Assembly];

    static string AllowlistPath()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Iodine.CSUI.slnx")))
            {
                return Path.Combine(dir.FullName, "tests", "Iodine.CSUI.Tests", "BoxingAllowlist.txt");
            }
        }

        throw new InvalidOperationException("Iodine: no `Iodine.CSUI.slnx` above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void Every_box_instruction_in_the_framework_is_on_the_reviewed_list()
    {
        string tfm = $"net{Environment.Version.Major}.0";
        var found = Framework.SelectMany(BoxesIn).ToHashSet();
        var allowed = new HashSet<string>();
        foreach (var raw in File.ReadAllLines(AllowlistPath()))
        {
            var line = raw.Split('#')[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }
            var m = TfmPrefix().Match(line);
            if (m.Success)
            {
                if (m.Groups[1].Value != tfm)
                {
                    continue;
                }

                line = line[m.Length..].Trim();
            }
            allowed.Add(line);
        }
        var added = found.Except(allowed).Order().ToList();
        var gone = allowed.Except(found).Order().ToList();
        (added.Count == 0 && gone.Count == 0).Should().BeTrue($"Boxing watchlist ({tfm}) is out of date: tests/Iodine.CSUI.Tests/BoxingAllowlist.txt.\n" +
            (added.Count > 0 ? $"New box instructions (remove them, or add them with the reason they are fine):\n  {string.Join("\n  ", added)}\n" : "") +
            (gone.Count > 0 ? $"Listed but no longer found (strike them off):\n  {string.Join("\n  ", gone)}\n" : ""));
    }

    /// <summary>
    /// <c>EqualityComparer&lt;T&gt;.Default</c> on a struct without <see cref="IEquatable{T}"/> falls back to
    /// <c>object.Equals</c>, which boxes both sides on every comparison. Signals compare every value they are
    /// set to, so every public struct someone might keep in one must implement it.
    /// </summary>
    [Fact]
    public void Every_public_struct_implements_IEquatable()
    {
        var missing = Framework.SelectMany(a => a.GetExportedTypes())
            .Where(t => t.IsValueType && !t.IsEnum && !t.IsByRefLike && !t.IsGenericTypeDefinition)
            .Where(t => !typeof(IEquatable<>).MakeGenericType(t).IsAssignableFrom(t))
            .Select(t => t.FullName)
            .Order()
            .ToList();
        (missing.Count == 0).Should().BeTrue("Public structs without IEquatable<T>:\n  " + string.Join("\n  ", missing));
    }

    [GeneratedRegex(@"^(net\d+\.\d+):")]
    private static partial Regex TfmPrefix();

    static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>
    /// Every <c>box</c> in the assembly as "Type::Method box BoxedType". A box the JIT removes is left out:
    /// one followed by a null test (<c>brtrue</c>/<c>brfalse</c>), or by <c>isinst</c> and then a null test
    /// or <c>unbox.any</c>, as the compiler emits for <c>value is T</c> on generic values.
    /// </summary>
    static IEnumerable<string> BoxesIn(Assembly assembly)
    {
        using var pe = new PEReader(File.OpenRead(assembly.Location));
        var md = pe.GetMetadataReader();
        var names = new NameProvider(md);
        var results = new List<string>();
        foreach (var typeHandle in md.TypeDefinitions)
        {
            var type = md.GetTypeDefinition(typeHandle);
            foreach (var methodHandle in type.GetMethods())
            {
                var method = md.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
                var ops = Decode(il);
                for (int i = 0; i < ops.Count; i++)
                {
                    if (ops[i].Op != OpCodes.Box)
                    {
                        continue;
                    }

                    var next = i + 1 < ops.Count ? ops[i + 1].Op : OpCodes.Nop;
                    var after = i + 2 < ops.Count ? ops[i + 2].Op : OpCodes.Nop;
                    if (IsNullTest(next))
                    {
                        continue;
                    }

                    if (next == OpCodes.Isinst && (IsNullTest(after) || after == OpCodes.Unbox_Any))
                    {
                        continue;
                    }

                    var boxed = names.Name(MetadataTokens.EntityHandle(ops[i].Operand));
                    results.Add($"{Stable(names.Name(typeHandle))}::{Stable(md.GetString(method.Name))} box {boxed}");
                }
            }
        }
        return results;
    }

    static bool IsNullTest(OpCode op) =>
        op == OpCodes.Brtrue || op == OpCodes.Brtrue_S || op == OpCodes.Brfalse || op == OpCodes.Brfalse_S;

    /// <summary>Compiler-generated names carry ordinals (<c>&lt;Main&gt;b__12_0</c>) that shift with unrelated edits.</summary>
    static string Stable(string name) => name.Contains('<') ? Ordinals().Replace(name, "*") : name;

    [GeneratedRegex(@"\d+(_\d+)?")]
    private static partial Regex Ordinals();

    static List<(OpCode Op, int Operand)> Decode(byte[] il)
    {
        var ops = new List<(OpCode, int)>();
        int at = 0;
        while (at < il.Length)
        {
            short value = il[at++];
            if (value == 0xFE)
            {
                value = unchecked((short)(0xFE00 | il[at++]));
            }

            var op = OpCodesByValue[value];
            int operand = 0;
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar: at += 1; break;
                case OperandType.InlineVar: at += 2; break;
                case OperandType.InlineI8 or OperandType.InlineR: at += 8; break;
                case OperandType.InlineSwitch: at += 4 + 4 * BitConverter.ToInt32(il, at); break;
                default: operand = BitConverter.ToInt32(il, at); at += 4; break;
            }
            ops.Add((op, operand));
        }
        return ops;
    }

    sealed class NameProvider(MetadataReader md) : ISignatureTypeProvider<string, object?>
    {
        public string Name(EntityHandle h) => h.Kind switch
        {
            HandleKind.TypeDefinition => Name((TypeDefinitionHandle)h),
            HandleKind.TypeReference => Name((TypeReferenceHandle)h),
            HandleKind.TypeSpecification => md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(this, null),
            _ => h.Kind.ToString(),
        };

        public string Name(TypeDefinitionHandle h)
        {
            var t = md.GetTypeDefinition(h);
            var declaring = t.GetDeclaringType();
            if (!declaring.IsNil)
            {
                return Name(declaring) + "+" + md.GetString(t.Name);
            }

            var ns = md.GetString(t.Namespace);
            return ns.Length == 0 ? md.GetString(t.Name) : ns + "." + md.GetString(t.Name);
        }

        string Name(TypeReferenceHandle h)
        {
            var t = md.GetTypeReference(h);
            if (t.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                return Name((TypeReferenceHandle)t.ResolutionScope) + "+" + md.GetString(t.Name);
            }

            var ns = md.GetString(t.Namespace);
            return ns.Length == 0 ? md.GetString(t.Name) : ns + "." + md.GetString(t.Name);
        }

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Name(handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Name(handle);
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => Name(handle);
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPinnedType(string elementType) => elementType;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType + "<" + string.Join(",", typeArguments) + ">";
        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;
        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
    }
}
