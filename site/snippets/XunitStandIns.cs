// Stand-ins for the two pieces of xUnit the testing page shows, so this project needs no package
// beyond the framework's own projects. A real test project references xunit.v3 (as tests/Iodine.CSUI.Tests does)
// and drops this file. Nothing here is part of Iodine.
namespace Xunit;

[AttributeUsage(AttributeTargets.Method)]
public sealed class FactAttribute : Attribute;

public static class Assert
{
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
        }
    }

    public static void True(bool condition)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Expected true.");
        }
    }
}
