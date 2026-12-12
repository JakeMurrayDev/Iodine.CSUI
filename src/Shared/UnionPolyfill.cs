#if !NET11_0_OR_GREATER
namespace System.Runtime.CompilerServices;

/// <summary>Marks a type as a union: C# 15 reads its cases from its one-argument constructors.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
internal sealed class UnionAttribute : Attribute { }

/// <summary>A union's value as an object. Reading it boxes a struct case.</summary>
internal interface IUnion
{
    object? Value { get; }
}
#endif
