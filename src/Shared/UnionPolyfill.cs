// .NET 11 declares these two types; C# 15 recognizes a union by them. On .NET 10 the framework
// declares them itself, internally: an app's C# 15 compiler matches them by name, so a .NET 10 build
// of the framework still offers unions that `switch` and `is` understand.
#if !NET11_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    /// <summary>Marks a type as a union: C# 15 reads its cases from its one-argument constructors.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
    internal sealed class UnionAttribute : Attribute { }

    /// <summary>A union's value as an object. Reading it boxes a struct case.</summary>
    internal interface IUnion
    {
        object? Value { get; }
    }
}
#endif
