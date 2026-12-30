using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Maps font files into memory for HarfBuzz, so that a large one costs address space until its pages are read, and those
/// stay the OS's to drop. HarfBuzz's own way to open a file maps it only where it was built to, and the build in use
/// wasn't: it read the whole file, 190 MB for the first emoji on macOS.
/// </summary>
internal static unsafe class FontFile
{
    const int LockedTries = 100;

    /// <summary>Maps a file. HarfBuzz ends the mapping when nothing uses the blob any more.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A HarfBuzz blob of the file, or zero if it is empty or can't be read.</returns>
    public static IntPtr Map(string path) => Map(path, static () => Thread.Sleep(1));

    /// <summary>
    /// Maps a file, trying again while another holds its lock. Off Windows a file just written can stay locked for a
    /// moment after it is closed: a process started meanwhile has a copy of every open file until its own program begins.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="wait">Waits between two tries.</param>
    /// <returns>A HarfBuzz blob of the file, or zero if it is empty or can't be read.</returns>
    internal static IntPtr Map(string path, Action wait)
    {
        for (int tries = 1; ; tries++)
        {
            try
            {
                return Open(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                if (tries == LockedTries || e is not IOException || e is FileNotFoundException or DirectoryNotFoundException)
                {
                    return IntPtr.Zero;
                }
            }

            wait();
        }
    }

    static IntPtr Open(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
        long length = file.Length;
        if (length is 0 or > int.MaxValue)
        {
            return IntPtr.Zero;
        }

        using var mapped = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
        var view = mapped.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read).SafeMemoryMappedViewHandle;
        byte* data = null;
        view.AcquirePointer(ref data);
        delegate* unmanaged[Cdecl]<void*, void> unmap = &Unmap;
        return HB.BlobCreate(data, (uint)length, HB.MemoryModeReadOnly, (void*)GCHandle.ToIntPtr(GCHandle.Alloc(view)), (IntPtr)unmap);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Unmap(void* handle)
    {
        try
        {
            var held = GCHandle.FromIntPtr((IntPtr)handle);
            var view = (SafeMemoryMappedViewHandle)held.Target!;
            held.Free();
            view.ReleasePointer();
            view.Dispose();
        }
        catch (Exception e)
        {
            NativeCallback.Keep(e);
        }
    }
}
