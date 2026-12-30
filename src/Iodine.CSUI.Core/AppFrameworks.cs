using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Iodine.CSUI;

/// <summary>
/// Finds native libraries in an iOS app, which carries each as a framework of its own: <c>SDL3</c> is at
/// <c>Frameworks/SDL3.framework/SDL3</c>, where .NET doesn't look. One made from a library file keeps the file's <c>lib</c>, which
/// the name asked for may lack, as elsewhere.
/// </summary>
internal static class AppFrameworks
{
    static int s_resolving;

    /// <summary>Has libraries .NET can't find looked for among the app's frameworks, from now on.</summary>
    public static void Resolve()
    {
        if (Interlocked.Exchange(ref s_resolving, 1) == 0)
        {
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += static (_, name) =>
                NativeLibrary.TryLoad(PathOf(name), out nint library) || NativeLibrary.TryLoad(PathOf("lib" + name), out library) ? library : 0;
        }
    }

    /// <summary>Where the app's framework of a name keeps its library.</summary>
    public static string PathOf(string name)
    {
        string file = Path.GetFileNameWithoutExtension(name);
        return Path.Combine(AppContext.BaseDirectory, "Frameworks", file + ".framework", file);
    }
}
