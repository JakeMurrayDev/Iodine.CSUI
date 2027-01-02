using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Explorer, through the shell's own calls.</summary>
internal static unsafe partial class WinFiles
{
    /// <summary>Shows an item chosen in its folder's window, which opens unless it is open. The thread has to be in a single-threaded apartment.</summary>
    public static void Show(string path)
    {
        IntPtr item;
        if (Parse(path, 0, &item, 0, null) < 0)
        {
            return;
        }

        try { _ = OpenAndSelect(item, 0, null, 0); }
        finally { Marshal.FreeCoTaskMem(item); }
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHParseDisplayName", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int Parse(string name, IntPtr context, IntPtr* item, uint asked, uint* found);

    [LibraryImport("shell32.dll", EntryPoint = "SHOpenFolderAndSelectItems")]
    private static partial int OpenAndSelect(IntPtr folder, uint count, IntPtr* items, uint flags);
}
