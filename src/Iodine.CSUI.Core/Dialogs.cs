using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// A kind of file a dialog offers: <paramref name="Name"/> as shown (<c>"Images"</c>) and the extensions it takes,
/// separated by semicolons and without dots (<c>"png;jpg;jpeg"</c>), or <c>"*"</c> for any file.
/// </summary>
public readonly record struct FileFilter(string Name, string Pattern);

/// <summary>
/// The OS's own file dialogs. Each returns at once and completes its task when the person chooses: with the paths
/// chosen, or null if they cancelled. With an <c>owner</c> the dialog belongs to that window (a sheet on macOS).
/// </summary>
/// <remarks>
/// Open a dialog from the UI thread. The task completes on the UI thread, so code after <c>await</c> can touch the
/// UI. Where the OS runs the dialog on a thread of its own (Windows), the paths are copied there and handed over
/// with <see cref="Platform.Post"/>. An OS that has no dialog to show (a Linux desktop without a portal or zenity)
/// fails the task with the reason SDL gives.
/// </remarks>
public static partial class Dialogs
{
    /// <summary>Choose a file to open, or several with <paramref name="many"/>.</summary>
    public static Task<string[]?> OpenFile(IReadOnlyList<FileFilter>? filters = null, string? location = null, bool many = false,
        PlatformWindow? owner = null, string? title = null) =>
        Show(Kind.OpenFile, filters, location, many, owner, title);

    /// <summary>
    /// Choose where to save a file. <paramref name="location"/> is a folder to start in, or a file path whose name is
    /// offered.
    /// </summary>
    public static async Task<string?> SaveFile(IReadOnlyList<FileFilter>? filters = null, string? location = null,
        PlatformWindow? owner = null, string? title = null) =>
        await Show(Kind.SaveFile, filters, location, false, owner, title) is [var path, ..] ? path : null;

    /// <summary>Choose a folder, or several with <paramref name="many"/>.</summary>
    public static Task<string[]?> OpenFolder(string? location = null, bool many = false, PlatformWindow? owner = null, string? title = null) =>
        Show(Kind.OpenFolder, null, location, many, owner, title);

    enum Kind { OpenFile = 0, SaveFile = 1, OpenFolder = 2 }   // SDL_FileDialogType
}

/// <summary>The dialogs' interop: SDL's call, the filter list it reads, and its callback.</summary>
public static unsafe partial class Dialogs
{

    [StructLayout(LayoutKind.Sequential)]
    struct NativeFilter { public byte* Name, Pattern; }

    [LibraryImport("SDL3", EntryPoint = "SDL_ShowFileDialogWithProperties")]
    private static partial void ShowWithProperties(int type, delegate* unmanaged[Cdecl]<IntPtr, byte**, int, void> callback, IntPtr userdata, SDL_PropertiesID props);

    /// <summary>One dialog open: its task, and the native filter list SDL reads until it calls back.</summary>
    sealed class Pending
    {
        public readonly TaskCompletionSource<string[]?> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public NativeFilter* Filters;
        public int FilterCount;

        public void Free()
        {
            for (int i = 0; i < FilterCount; i++)
            {
                NativeMemory.Free(Filters[i].Name);
                NativeMemory.Free(Filters[i].Pattern);
            }
            NativeMemory.Free(Filters);
            Filters = null;
            FilterCount = 0;
        }
    }

    static Task<string[]?> Show(Kind kind, IReadOnlyList<FileFilter>? filters, string? location, bool many, PlatformWindow? owner, string? title)
    {
        foreach (var f in filters ?? [])
        {
            if (f.Pattern.Length == 0 || f.Pattern.Contains('.') && f.Pattern != "*")
            {
                throw new ArgumentException($"Iodine: A filter's pattern lists extensions without dots, separated by semicolons (\"png;jpg\"), or is \"*\": not \"{f.Pattern}\".", nameof(filters));
            }
        }

        Platform.Start();
        if (!SDL_IsMainThread())
        {
            throw new InvalidOperationException("Iodine: Open file dialogs from the UI thread: the one the windows run on.");
        }

        var pending = new Pending();
        var props = SDL_CreateProperties();
        try
        {
            if (filters is { Count: > 0 })
            {
                pending.FilterCount = filters.Count;
                pending.Filters = (NativeFilter*)NativeMemory.AllocZeroed((nuint)(filters.Count * sizeof(NativeFilter)));
                for (int i = 0; i < filters.Count; i++)
                {
                    pending.Filters[i].Name = Utf8(filters[i].Name);
                    pending.Filters[i].Pattern = Utf8(filters[i].Pattern);
                }
                fixed (byte* n = SDL_PROP_FILE_DIALOG_FILTERS_POINTER)
                {
                    SDL_SetPointerProperty(props, n, (IntPtr)pending.Filters);
                }

                fixed (byte* n = SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER)
                {
                    SDL_SetNumberProperty(props, n, filters.Count);
                }
            }
            if (location != null)
            {
                // SDL reads a location without a trailing separator as a file: the folder it is in, and its name.
                if (Directory.Exists(location) && !Path.EndsInDirectorySeparator(location))
                {
                    location += Path.DirectorySeparatorChar;
                }

                SetString(props, SDL_PROP_FILE_DIALOG_LOCATION_STRING, location);
            }
            if (title != null)
            {
                SetString(props, SDL_PROP_FILE_DIALOG_TITLE_STRING, title);
            }

            if (many)
            {
                fixed (byte* n = SDL_PROP_FILE_DIALOG_MANY_BOOLEAN)
                {
                    SDL_SetBooleanProperty(props, n, true);
                }
            }

            var w = owner != null ? owner.SdlWindow : null;
            if (w != null)
            {
                fixed (byte* n = SDL_PROP_FILE_DIALOG_WINDOW_POINTER)
                {
                    SDL_SetPointerProperty(props, n, (IntPtr)w);
                }
            }

            // SDL copies the strings it is given; the filters it reads until it calls back, so they live until then.
            var handle = GCHandle.Alloc(pending);
            ShowWithProperties((int)kind, &Done, GCHandle.ToIntPtr(handle), props);
        }
        catch
        {
            pending.Free();
            throw;
        }
        finally { SDL_DestroyProperties(props); }
        return pending.Result.Task;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Done(IntPtr userdata, byte** files, int filter)
    {
        var handle = GCHandle.FromIntPtr(userdata);
        var pending = (Pending)handle.Target!;
        handle.Free();
        try
        {
            // Copied here, on whatever thread SDL calls from: the list is SDL's only until this returns.
            if (files == null)
            {
                var error = new InvalidOperationException("The file dialog failed: " + SDL_GetError());
                Platform.Post(() => { pending.Free(); pending.Result.TrySetException(error); });
                return;
            }
            int n = 0;
            while (files[n] != null)
            {
                n++;
            }

            string[]? paths = null;
            if (n > 0)
            {
                paths = new string[n];
                for (int i = 0; i < n; i++)
                {
                    paths[i] = Marshal.PtrToStringUTF8((IntPtr)files[i])!;
                }
            }
            Platform.Post(() => { pending.Free(); pending.Result.TrySetResult(paths); });
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    static byte* Utf8(string s)
    {
        int max = Encoding.UTF8.GetMaxByteCount(s.Length) + 1;
        var p = (byte*)NativeMemory.Alloc((nuint)max);
        int written = Encoding.UTF8.GetBytes(s, new Span<byte>(p, max));
        p[written] = 0;
        return p;
    }

    static void SetString(SDL_PropertiesID props, ReadOnlySpan<byte> name, string value)
    {
        var utf8 = Platform.RentUtf8(value);
        fixed (byte* n = name) fixed (byte* v = utf8)
        {
            SDL_SetStringProperty(props, n, v);
        }

        Platform.ReturnUtf8(utf8);
    }
}
