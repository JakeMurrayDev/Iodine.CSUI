using System.Runtime.CompilerServices;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A type's fields are made before anything else of it runs. One that asks for what only another system has takes the whole type
/// away, and where the framework can go on without it, quietly: a field of UIKit's once left every desktop window without its
/// screen reader adapter.
/// </summary>
public class StartingTypesTests
{
    /// <summary>What the types begin with that only an iPhone uses, and those that only Apple's systems do.</summary>
    static readonly string[] Phone = ["UIKit"], Apple =
        [.. Phone, "Mac", "Ios", "ObjC", "DisplayLink", "NativeBlock", "MainRunLoop", "AppleView", "AppleScreen", "NativePresses", "NativeStack"];

    [Fact]
    public void Every_type_a_platform_uses_starts_there()
    {
        var elsewhere = OperatingSystem.IsMacOS() ? Phone : Apple;
        var broken = new List<string>();
        foreach (var type in new[] { typeof(PlatformWindow), typeof(SignalWindow) }.SelectMany(static t => t.Assembly.GetTypes()))
        {
            if (type.TypeInitializer is null || type.ContainsGenericParameters || IsOneOf(type, elsewhere))
            {
                continue;
            }

            try
            {
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            }
            catch (TypeInitializationException e)
            {
                broken.Add($"{type.FullName}: {e.InnerException?.Message}");
            }
        }

        broken.Should().BeEmpty();
    }

    static bool IsOneOf(Type type, string[] names)
    {
        for (var t = type; t is not null; t = t.DeclaringType)
        {
            if (names.Any(name => t.Name.StartsWith(name, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }
}
