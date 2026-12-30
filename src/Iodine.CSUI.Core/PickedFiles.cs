using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Provides a way back to files and folders a person chose, also after the app was started again.</summary>
/// <remarks>
/// <para>
/// An app on iOS may only use a file outside its own folder because a person chose it, and only while it holds the leave to. The
/// framework takes that leave as <see cref="Dialogs"/> returns a path and keeps it until the app ends, so any .NET API can use
/// the path, on any thread. In a chosen folder, that goes for everything in it.
/// </para>
/// <para>
/// A path saved in the app's settings is worth nothing at the next start. Save what <see cref="Keep"/> gives instead, and
/// <see cref="Find"/> gives the path. On macOS both also find a file that was moved or renamed meanwhile. On Windows and Linux
/// what is kept is the path itself, so one piece of code does for all.
/// </para>
/// <code>
/// if (await Dialogs.OpenFile(owner: window) is [var path])
///     settings.LastFile = PickedFiles.Keep(path);
///
/// // At the next start:
/// if (PickedFiles.Find(settings.LastFile) is { } last)
///     Open(last);
/// </code>
/// </remarks>
public static unsafe partial class PickedFiles
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";
    const string Mark = "bookmark:";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Bookmark(IntPtr url, IntPtr selector, nuint options, IntPtr keys, IntPtr relative, IntPtr* error);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Resolve(IntPtr cls, IntPtr selector, IntPtr data, nuint options, IntPtr relative, byte* stale, IntPtr* error);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Data(IntPtr cls, IntPtr selector, byte* bytes, nuint length);

    /// <summary>The URLs the app holds the leave for, by their paths. Only such a URL can be asked for a bookmark later.</summary>
    static readonly Dictionary<string, IntPtr> s_held = new(StringComparer.Ordinal);
    static readonly Lock s_lock = new();

    static bool HasBookmarks => OperatingSystem.IsIOS() || OperatingSystem.IsMacOS();

    /// <summary>Makes a text to save, from which <see cref="Find"/> gets the file or folder back.</summary>
    /// <param name="path">A path the person chose, one inside a folder they chose, or one of the app's own.</param>
    /// <returns>The text. It is one or two thousand characters long on Apple's platforms, and the path itself elsewhere.</returns>
    /// <exception cref="IOException">The file isn't there, or the app has no leave to use it.</exception>
    public static string Keep(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!HasBookmarks)
        {
            return path;
        }

        var pool = ObjC.PoolPush();
        try
        {
            string root = HeldAbove(path) ?? path;
            IntPtr url;
            lock (s_lock)
            {
                url = s_held.TryGetValue(root, out var held) ? held : Url(root);
            }

            IntPtr error = 0;
            var data = Bookmark(url, ObjC.Selector("bookmarkDataWithOptions:includingResourceValuesForKeys:relativeToURL:error:"), 0, 0, 0, &error);
            if (data == 0)
            {
                throw new IOException("Iodine: The file can't be kept: " + ObjC.String(ObjC.Send(error, "localizedDescription")));
            }

            var bytes = new ReadOnlySpan<byte>((void*)ObjC.Send(data, "bytes"), (int)ObjC.GetInt(data, ObjC.Selector("length")));
            return Mark + Convert.ToBase64String(bytes) + ":" + (root == path ? "" : Path.GetRelativePath(root, path));
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Finds a file or folder again.</summary>
    /// <param name="kept">What <see cref="Keep"/> gave, in this run of the app or an earlier one.</param>
    /// <returns>The path, which the app may use from now on; or <see langword="null"/> if it is gone or out of reach.</returns>
    /// <remarks>
    /// After a file was moved, call <see cref="Keep"/> again and save that. A file in the cloud may have to be downloaded as it
    /// is read, so read off the UI thread.
    /// </remarks>
    public static string? Find(string? kept)
    {
        if (string.IsNullOrEmpty(kept))
        {
            return null;
        }

        if (!kept.StartsWith(Mark, StringComparison.Ordinal))
        {
            return Path.Exists(kept) ? kept : null;
        }

        int end = kept.IndexOf(':', Mark.Length);
        var bytes = new byte[kept.Length];
        if (!HasBookmarks || end < 0 || !Convert.TryFromBase64Chars(kept.AsSpan(Mark.Length, end - Mark.Length), bytes, out int length))
        {
            return null;
        }

        var pool = ObjC.PoolPush();
        try
        {
            IntPtr data, url;
            fixed (byte* b = bytes)
            {
                data = Data(ObjC.Class("NSData"), ObjC.Selector("dataWithBytes:length:"), b, (nuint)length);
            }

            byte stale = 0;
            IntPtr error = 0;
            url = Resolve(ObjC.Class("NSURL"), ObjC.Selector("URLByResolvingBookmarkData:options:relativeToURL:bookmarkDataIsStale:error:"), data, WithoutUI | WithoutMounting, 0, &stale, &error);
            if (url == 0)
            {
                return null;
            }

            string path = Hold(url);
            if (end + 1 < kept.Length)
            {
                path = Path.Combine(path, kept[(end + 1)..]);
            }

            return Path.Exists(path) ? path : null;
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Gives back the leave to use a file or folder the app is done with.</summary>
    /// <param name="path">A path <see cref="Dialogs"/> or <see cref="Find"/> gave.</param>
    /// <remarks>
    /// Only an app that opens files by the hundred needs this, as iOS lets an app hold a limited number at once. The path stops
    /// working there until the person chooses it again or <see cref="Find"/> finds it. Nothing happens elsewhere.
    /// </remarks>
    public static void LetGo(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        IntPtr url;
        lock (s_lock)
        {
            if (!s_held.Remove(Path.TrimEndingDirectorySeparator(path), out url))
            {
                return;
            }
        }

        if (OperatingSystem.IsIOS())
        {
            ObjC.Send(url, "stopAccessingSecurityScopedResource");
        }

        ObjC.Release(url);
    }

    const nuint WithoutUI = 1 << 8, WithoutMounting = 1 << 9;

    /// <summary>How many the app holds, for checks.</summary>
    internal static int Held
    {
        get
        {
            lock (s_lock)
            {
                return s_held.Count;
            }
        }
    }

    /// <summary>The URL that carries the leave for a path, for checks: this one and no copy of it. 0 if the app holds none.</summary>
    internal static IntPtr HeldAs(string path)
    {
        lock (s_lock)
        {
            return s_held.GetValueOrDefault(path);
        }
    }

    /// <summary>A file URL for a path, autoreleased.</summary>
    internal static IntPtr Url(string path) => ObjC.Send(ObjC.Class("NSURL"), ObjC.Selector("fileURLWithPath:"), ObjC.NSString(path));

    /// <summary>Takes the leave a URL from the system carries, and holds it until <see cref="LetGo"/>. One held already isn't taken twice.</summary>
    /// <returns>The URL's path.</returns>
    internal static string Hold(IntPtr url)
    {
        string path = Path.TrimEndingDirectorySeparator(ObjC.String(ObjC.Send(url, "path")) ?? "");
        lock (s_lock)
        {
            if (!s_held.ContainsKey(path) && (!OperatingSystem.IsIOS() || ObjC.GetBool(url, ObjC.Selector("startAccessingSecurityScopedResource")) != 0))
            {
                s_held.Add(path, ObjC.Send(url, "retain"));
            }
        }

        return path;
    }

    /// <summary>The nearest folder above a path, or the path itself, that the app holds.</summary>
    static string? HeldAbove(string path)
    {
        lock (s_lock)
        {
            for (string? at = path; at is { Length: > 0 }; at = Path.GetDirectoryName(at))
            {
                if (s_held.ContainsKey(at))
                {
                    return at;
                }
            }
        }

        return null;
    }
}
