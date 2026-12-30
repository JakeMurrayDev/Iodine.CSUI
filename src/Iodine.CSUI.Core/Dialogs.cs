using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>Represents a kind of file a dialog offers.</summary>
/// <param name="Name">The name the dialog shows, such as <c>"Images"</c>.</param>
/// <param name="Pattern">
/// The extensions it takes, separated by semicolons and without dots, such as <c>"png;jpg;jpeg"</c>, or <c>"*"</c> for
/// any file.
/// </param>
public readonly record struct FileFilter(string Name, string Pattern);

/// <summary>Provides the OS's own file dialogs.</summary>
/// <remarks>
/// <para>
/// Each completes its task when the person chooses: with the paths chosen, or with <see langword="null"/> if they
/// cancelled. With an <c>owner</c>, the dialog belongs to that window, as a sheet on macOS, and the call returns at once.
/// </para>
/// <para>
/// Without an owner, macOS shows the dialog app-modal: the call returns only once it has closed, and meanwhile the loop
/// doesn't run, so windows don't draw and timers and posted work wait. Pass the window the dialog is for to keep them
/// going.
/// </para>
/// <para>
/// Open a dialog from the UI thread. The task completes on the UI thread, so code after <c>await</c> can touch the
/// UI. Where the OS runs the dialog on a thread of its own (Windows), the paths are copied there and handed over
/// with <see cref="Platform.Post"/>. An OS that has no dialog to show (a Linux desktop without a portal or zenity)
/// fails the task with the reason SDL gives.
/// </para>
/// <para>
/// iOS shows its Files screen over the app, which goes on running, and shows no title. A file chosen there can be read and
/// written by its path until the app ends; <see cref="PickedFiles"/> keeps it for the next start. A file in the cloud is
/// fetched before the task completes, and saving makes an empty file at once, for the app to write to.
/// </para>
/// </remarks>
public static partial class Dialogs
{
    /// <summary>Shows the dialog that chooses a file to open, or several.</summary>
    /// <param name="filters">The kinds of file to offer, or <see langword="null"/> for any file.</param>
    /// <param name="location">The full path of a folder to start in, or <see langword="null"/> for the OS's choice.</param>
    /// <param name="many"><see langword="true"/> to let the person choose several files; otherwise, <see langword="false"/>.</param>
    /// <param name="owner">The window the dialog belongs to, or <see langword="null"/> for none.</param>
    /// <param name="title">The dialog's title, or <see langword="null"/> for the OS's. Not shown on iOS.</param>
    /// <returns>A task that completes with the paths chosen, or with <see langword="null"/> if the person cancelled.</returns>
    public static Task<string[]?> OpenFile(IReadOnlyList<FileFilter>? filters = null, string? location = null, bool many = false,
        PlatformWindow? owner = null, string? title = null) =>
        Show(Kind.OpenFile, filters, location, many, owner, title);

    /// <summary>Shows the dialog that chooses where to save a file.</summary>
    /// <param name="filters">The kinds of file to offer, or <see langword="null"/> for any file.</param>
    /// <param name="location">
    /// The full path of a folder to start in, or of a file whose folder opens with its name offered, or
    /// <see langword="null"/> for the OS's choice.
    /// </param>
    /// <param name="owner">The window the dialog belongs to, or <see langword="null"/> for none.</param>
    /// <param name="title">The dialog's title, or <see langword="null"/> for the OS's. Not shown on iOS.</param>
    /// <returns>A task that completes with the path chosen, or with <see langword="null"/> if the person cancelled.</returns>
    public static async Task<string?> SaveFile(IReadOnlyList<FileFilter>? filters = null, string? location = null,
        PlatformWindow? owner = null, string? title = null) =>
        await Show(Kind.SaveFile, filters, location, false, owner, title) is [var path, ..] ? path : null;

    /// <summary>Shows the dialog that chooses a folder, or several.</summary>
    /// <param name="location">The full path of a folder to start in, or <see langword="null"/> for the OS's choice.</param>
    /// <param name="many"><see langword="true"/> to let the person choose several folders; otherwise, <see langword="false"/>.</param>
    /// <param name="owner">The window the dialog belongs to, or <see langword="null"/> for none.</param>
    /// <param name="title">The dialog's title, or <see langword="null"/> for the OS's. Not shown on iOS.</param>
    /// <returns>A task that completes with the paths chosen, or with <see langword="null"/> if the person cancelled.</returns>
    public static Task<string[]?> OpenFolder(string? location = null, bool many = false, PlatformWindow? owner = null, string? title = null) =>
        Show(Kind.OpenFolder, null, location, many, owner, title);

    enum Kind { OpenFile = 0, SaveFile = 1, OpenFolder = 2 }
}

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

        if (OperatingSystem.IsIOS())
        {
            return kind == Kind.SaveFile ? DocumentSheet.Save(filters ?? [], location, owner)
                : DocumentSheet.Open(filters ?? [], kind == Kind.OpenFolder, location, many, owner);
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
        try
        {
            var handle = GCHandle.FromIntPtr(userdata);
            var pending = (Pending)handle.Target!;
            handle.Free();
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
