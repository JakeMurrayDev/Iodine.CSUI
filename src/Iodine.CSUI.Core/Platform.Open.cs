using System.Buffers;
using System.Text;

using static SDL.SDL3;

namespace Iodine.CSUI;

public static unsafe partial class Platform
{
    static bool s_mayShow;

    /// <summary>
    /// Whether the app has opened a window or run the loop, which <see cref="Run"/> and each window set for good. Reading
    /// <see cref="Theme"/> starts the platform too, which a test may do, so that the platform runs isn't enough.
    /// </summary>
    internal static bool MayShow { get => Volatile.Read(ref s_mayShow); set => Volatile.Write(ref s_mayShow, value); }

    /// <summary>Opens a web page in the person's browser, or a letter in their mail app.</summary>
    /// <remarks>
    /// <para>The address goes to the system as it is, never through a shell, so nothing in it can be taken for a command. Only
    /// <c>http</c>, <c>https</c> and <c>mailto</c> are opened unless the app names other schemes, as another one can start any
    /// app there is: a link out of a message, a page or a repository is safe to give to this as it came, whatever is in it.</para>
    /// <para>A <c>file</c> address is never opened, as that can run a program: show the file with <see cref="Reveal"/>.</para>
    /// <para>Nothing opens before <see cref="Run"/> or the app's first window, so a test that presses a link opens none.</para>
    /// </remarks>
    /// <param name="url">The whole address, its scheme included.</param>
    /// <param name="schemes">Other schemes the app knows it opens here, such as <c>tel</c> or <c>ms-settings</c>, without the colon.</param>
    /// <returns><see langword="true"/> if the system took the address; <see langword="false"/> if it isn't a whole one, its scheme isn't allowed, or nothing opens it.</returns>
    /// <exception cref="ArgumentException"><paramref name="schemes"/> has <c>file</c> in it.</exception>
    public static bool OpenUrl(string url, params ReadOnlySpan<string> schemes) => OpenWith(url, schemes, Hand);

    /// <summary>Opens an address by <paramref name="hand"/>, which a test has in the system's place.</summary>
    internal static bool OpenWith(string url, ReadOnlySpan<string> schemes, Func<string, bool> hand) =>
        Openable(url, schemes) is { } address && MayShow && hand(address);

    /// <summary>Shows a file or a folder where it is, chosen, in Finder, Explorer or the desktop's file manager.</summary>
    /// <remarks>
    /// <para>The path goes to the system as it is, never through a shell, so it may have any characters in it. Nothing is waited for:
    /// whether something is there is looked up on another thread, as a disk or a server may take its time, and nothing is shown if
    /// nothing is. On a Linux desktop whose file manager can't choose a file, the folder it is in opens.</para>
    /// <para>Show what the app itself opened or saved. On Windows a path can name a server, as <c>\\server\share\report.txt</c> does,
    /// and looking there tells that server who the person is: a path out of a message, a page or a repository may name one that
    /// was put there for this. Device paths, which begin with <c>\\?\</c> or <c>\\.\</c>, aren't shown.</para>
    /// <para>Nothing is shown before <see cref="Run"/> or the app's first window, so a test shows none.</para>
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> if the file manager is asked, once something is found at the path; <see langword="false"/> if it can't be a path, or on iOS and Android, where an app can't ask.</returns>
    public static bool Reveal(string path) => RevealWith(path, Show) is not null;

    /// <summary>Shows a file by <paramref name="show"/>, which a test has in the file manager's place, called if something is at the path.</summary>
    /// <returns>The thread that looks and calls, or null for a path that isn't to be looked for.</returns>
    internal static Thread? RevealWith(string path, Action<string> show)
    {
        if (Showable(path) is not { } asked || !MayShow || IsPhone)
        {
            return null;
        }

        var asking = new Thread(() =>
        {
            try
            {
                if (Found(asked) is { } whole)
                {
                    show(whole);
                }
            }
            catch (Exception e) when (e is IOException or NotSupportedException) { }
            catch (Exception e) { Fail(e); }
        }) { IsBackground = true, Name = "Iodine file manager" };
        if (OperatingSystem.IsWindows())
        {
            asking.SetApartmentState(ApartmentState.STA);
        }

        asking.Start();
        return asking;
    }

    /// <summary>Has the file manager show what is at a path. AppKit is asked on its own thread, with all that has to be looked up known.</summary>
    static void Show(string path)
    {
        if (OperatingSystem.IsMacOS())
        {
            bool folder = Directory.Exists(path);
            Post(() => MacFiles.Show(path, folder));
        }
        else if (OperatingSystem.IsWindows())
        {
            WinFiles.Show(path);
        }
        else if (!LinuxFiles.Show(path))
        {
            Hand(LinuxFiles.UrlOf(Path.GetDirectoryName(path) ?? path));
        }
    }

    /// <summary>
    /// The path to look for, or null for what can't be one or isn't to be shown, by its letters alone: nobody is asked, as even
    /// <see cref="Path.GetFullPath(string)"/> asks the disk or the server on Windows, for the long name of a part with a <c>~</c> in it.
    /// It is called only for a path that starts in the folder the app is in, which has to be taken now.
    /// </summary>
    internal static string? Showable(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Length == 0 || path.Contains('\0') || (OperatingSystem.IsWindows() && WinFiles.IsDevice(path)))
        {
            return null;
        }

        try { return Path.IsPathFullyQualified(path) ? path : Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The path written out, if something is there and it isn't a device by another name, such as <c>CON</c>; otherwise, null. It may take its time.</summary>
    static string? Found(string path)
    {
        string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return !(OperatingSystem.IsWindows() && WinFiles.IsDevice(whole)) && Path.Exists(whole) ? whole : null;
    }

    /// <summary>
    /// The address to give the system, in ASCII, or null for one that isn't to be opened. <see cref="Uri"/> reads some of an
    /// address only when asked for it, and throws what it likes at one it can't make sense of.
    /// </summary>
    internal static string? Openable(string url, ReadOnlySpan<string> schemes)
    {
        ArgumentNullException.ThrowIfNull(url);
        foreach (string scheme in schemes)
        {
            if (scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Iodine: Opening a file address can run a program. Show the file with Platform.Reveal.", nameof(schemes));
            }
        }

        if (!IsWellFormed(url))
        {
            return null;
        }

        try { return Uri.TryCreate(url, UriKind.Absolute, out var uri) && !uri.IsFile && Allowed(uri.Scheme, schemes) ? InAscii(uri) : null; }
        catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether every surrogate has its other half. .NET 11 writes another character for one that hasn't, also in a host's name,
    /// and so would open another address than the one given; .NET 10 refuses it there.
    /// </summary>
    static bool IsWellFormed(ReadOnlySpan<char> text)
    {
        while (text.IndexOfAnyInRange('\uD800', '\uDFFF') is >= 0 and var at)
        {
            if (Rune.DecodeFromUtf16(text[at..], out _, out int used) != OperationStatus.Done)
            {
                return false;
            }

            text = text[(at + used)..];
        }

        return true;
    }

    static bool Allowed(string scheme, ReadOnlySpan<string> named)
    {
        foreach (string other in named)
        {
            if (other.Equals(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return scheme is "http" or "https" or "mailto";
    }

    static string? InAscii(Uri uri)
    {
        if (uri.Scheme is "http" or "https" && !Ascii.IsValid(uri.Host))
        {
            uri = new UriBuilder(uri) { Host = uri.IdnHost }.Uri;
        }

        string address = uri.AbsoluteUri;
        return address.AsSpan().ContainsAnyExceptInRange('!', '~') || address.Contains('"') ? null : address;
    }

    static bool Hand(string address)
    {
        var utf8 = RentUtf8(address);
        try
        {
            fixed (byte* p = utf8)
            {
                return SDL_OpenURL(p);
            }
        }
        finally { ReturnUtf8(utf8); }
    }
}

/// <summary>Finder, through <c>NSWorkspace</c>.</summary>
internal static class MacFiles
{
    internal const string Selector = "activateFileViewerSelectingURLs:";

    /// <summary>Shows a file, on the UI thread. That it is a folder, or isn't, is told, as the URL would look on the disk for it.</summary>
    public static void Show(string path, bool folder)
    {
        var pool = ObjC.PoolPush();
        try
        {
            ObjC.Send(ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Selector("sharedWorkspace")), ObjC.Selector(Selector), Chosen(path, folder));
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>The files to choose, autoreleased: an NSArray of the one's URL.</summary>
    internal static IntPtr Chosen(string path, bool folder) => ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"),
        ObjC.Send(ObjC.Class("NSURL"), ObjC.Selector("fileURLWithPath:isDirectory:"), ObjC.NSString(path), folder ? 1 : 0));
}
