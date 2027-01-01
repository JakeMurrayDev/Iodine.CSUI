using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;

namespace Iodine.CSUI.Rendering;

/// <summary>
/// The wgpu-native library, as Silk.NET's bindings ask for its functions. Silk.NET has a loader of its own, which looks for
/// the file through the location of assemblies and the app's dependencies: Native AOT warns of both in every app that has it.
/// .NET finds the library in the same places by itself.
/// </summary>
internal sealed class WgpuLibrary : INativeContext
{
    readonly nint _library = Load();

    /// <inheritdoc />
    public nint GetProcAddress(string proc, int? slot = default) => NativeLibrary.GetExport(_library, proc);

    /// <inheritdoc />
    public bool TryGetProcAddress(string proc, out nint addr, int? slot = default) => NativeLibrary.TryGetExport(_library, proc, out addr);

    /// <inheritdoc />
    public void Dispose() => NativeLibrary.Free(_library);

    /// <summary>
    /// By the name of its file, except on iOS, where it is among the app's frameworks. A program that was started without
    /// knowing its packages, as some test hosts are, still has them in the <c>runtimes</c> folder beside it.
    /// </summary>
    static nint Load()
    {
        string file = OperatingSystem.IsIOS() ? AppFrameworks.PathOf("libwgpu_native")
            : OperatingSystem.IsWindows() ? "wgpu_native.dll"
            : OperatingSystem.IsMacOS() ? "libwgpu_native.dylib" : "libwgpu_native.so";
        if (NativeLibrary.TryLoad(file, typeof(WgpuLibrary).Assembly, null, out nint library) || NativeLibrary.TryLoad(InRuntimes(file), out library))
        {
            return library;
        }

        throw new DllNotFoundException($"Iodine: {file}, which draws the windows, wasn't found beside the app or among its packages' libraries, or couldn't be loaded.");
    }

    static string InRuntimes(string file)
    {
        string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        return Path.Combine(AppContext.BaseDirectory, "runtimes", $"{os}-{arch}", "native", Path.GetFileName(file));
    }
}
