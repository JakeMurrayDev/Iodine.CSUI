using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// SDL's clipboard by MIME type: what <see cref="PlatformWindow"/> offers for <see cref="IClipboard.Set"/>,
/// <see cref="IClipboard.Get"/> and <see cref="IClipboard.Formats"/>. The items set are copied into one native block,
/// which SDL hands back by type as an app pastes and frees when the clipboard changes.
/// <para>
/// Once SDL has taken the block, freeing it is SDL's alone: a failure after that has run the cleanup already or
/// leaves it registered, so the block is let go through <c>SDL_ClearClipboardData</c>, which runs a registered
/// cleanup once and nothing a second time. Only with no video subsystem does SDL never take it.
/// </para>
/// </summary>
internal static unsafe partial class ClipboardData
{
    [LibraryImport("SDL3", EntryPoint = "SDL_SetClipboardData")]
    private static partial byte SetData(delegate* unmanaged[Cdecl]<nint, byte*, nuint*, void*> callback, delegate* unmanaged[Cdecl]<nint, void> cleanup, nint userdata, byte** mimeTypes, nuint count);

    [LibraryImport("SDL3", EntryPoint = "SDL_GetClipboardData")]
    private static partial void* GetData(byte* mimeType, nuint* size);

    [LibraryImport("SDL3", EntryPoint = "SDL_GetClipboardMimeTypes")]
    private static partial byte** MimeTypes(nuint* count);

    [LibraryImport("SDL3", EntryPoint = "SDL_free")]
    private static partial void Free(void* memory);

    /// <summary>The kinds of text X11 apps ask for, besides the MIME type, all given the same UTF-8.</summary>
    static readonly string[] s_x11Text = ["text/plain", "UTF8_STRING", "TEXT", "STRING"];

    /// <summary>
    /// One block: the count, then for each type a pointer to its zero-terminated name, a pointer to its data and the
    /// data's length, then the names and data themselves.
    /// </summary>
    public static bool Set(ReadOnlySpan<ClipboardItem> items)
    {
        int types = 0;
        nuint bytes = 0;
        foreach (var item in items)
        {
            int kinds = 1 + (ClipboardItem.IsText(item.MimeType) && OperatingSystem.IsLinux() ? s_x11Text.Length : 0);
            types += kinds;
            bytes += (nuint)(item.Data.Length + 1);
            bytes += (nuint)(Encoding.UTF8.GetByteCount(item.MimeType) + 1);
            foreach (var alias in kinds > 1 ? s_x11Text : [])
            {
                bytes += (nuint)(alias.Length + 1);
            }
        }

        if (types == 0 || SDL_WasInit(SDL_InitFlags.SDL_INIT_VIDEO) == 0)
        {
            return false;
        }

        nuint head = (nuint)(sizeof(nint) + types * 3 * sizeof(nint));
        var block = (byte*)NativeMemory.Alloc(head + bytes);
        *(nint*)block = types;
        var entries = (nint*)(block + sizeof(nint));
        var at = block + head;
        int e = 0;
        foreach (var item in items)
        {
            var data = at;
            item.Data.Span.CopyTo(new Span<byte>(at, item.Data.Length));
            at += item.Data.Length;
            *at++ = 0;
            Entry(ref e, entries, ref at, item.MimeType, data, item.Data.Length);
            if (ClipboardItem.IsText(item.MimeType) && OperatingSystem.IsLinux())
            {
                foreach (var alias in s_x11Text)
                {
                    Entry(ref e, entries, ref at, alias, data, item.Data.Length);
                }
            }
        }

        var names = stackalloc byte*[types];
        for (int i = 0; i < types; i++)
        {
            names[i] = (byte*)entries[i * 3];
        }

        if (SetData(&Provide, &Release, (nint)block, names, (nuint)types) == 0)
        {
            SDL_ClearClipboardData();
            return false;
        }

        return true;
    }

    static void Entry(ref int e, nint* entries, ref byte* at, string name, byte* data, int length)
    {
        entries[e * 3] = (nint)at;
        entries[e * 3 + 1] = (nint)data;
        entries[e * 3 + 2] = length;
        int n = Encoding.UTF8.GetBytes(name, new Span<byte>(at, Encoding.UTF8.GetByteCount(name)));
        at[n] = 0;
        at += n + 1;
        e++;
    }

    /// <summary>SDL asks for one type's data as an app pastes; it stays SDL's to read until the clipboard changes.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void* Provide(nint userdata, byte* mimeType, nuint* size)
    {
        try
        {
            var block = (byte*)userdata;
            var entries = (nint*)(block + sizeof(nint));
            var wanted = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(mimeType);
            for (nint i = 0, n = *(nint*)block; i < n; i++)
            {
                if (MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)entries[i * 3]).SequenceEqual(wanted))
                {
                    *size = (nuint)entries[i * 3 + 2];
                    return (void*)entries[i * 3 + 1];
                }
            }
        }
        catch (Exception e) { Platform.Fail(e); }

        *size = 0;
        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Release(nint userdata) => NativeMemory.Free((void*)userdata);

    public static byte[]? Get(string mimeType)
    {
        var name = Encoding.UTF8.GetBytes(mimeType + "\0");
        nuint size;
        void* data;
        fixed (byte* n = name)
        {
            data = GetData(n, &size);
        }

        if (data == null)
        {
            return null;
        }

        try
        {
            return size == 0 ? null : new ReadOnlySpan<byte>(data, checked((int)size)).ToArray();
        }
        finally
        {
            Free(data);
        }
    }

    public static IReadOnlyList<string> Formats()
    {
        nuint count;
        var types = MimeTypes(&count);
        if (types == null)
        {
            return [];
        }

        try
        {
            var list = new string[(int)count];
            for (int i = 0; i < list.Length; i++)
            {
                list[i] = Marshal.PtrToStringUTF8((nint)types[i]) ?? "";
            }

            return list;
        }
        finally
        {
            Free(types);
        }
    }
}
