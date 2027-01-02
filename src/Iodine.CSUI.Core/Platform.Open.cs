using System.Text;

using static SDL.SDL3;

namespace Iodine.CSUI;

public static unsafe partial class Platform
{
    /// <summary>Opens a web page in the person's browser, or a letter in their mail app.</summary>
    /// <remarks>
    /// <para>The address goes to the system as it is, never through a shell, so nothing in it can be taken for a command. Only
    /// <c>http</c>, <c>https</c> and <c>mailto</c> are opened unless the app names other schemes, as another one can start any
    /// app there is: a link out of a message, a page or a repository is safe to give to this as it came.</para>
    /// <para>A <c>file</c> address is never opened, as that can run a program: show the file with <see cref="Reveal"/>.</para>
    /// <para>Nothing opens before <see cref="Run"/> or the app's first window, so a test that presses a link opens none.</para>
    /// </remarks>
    /// <param name="url">The whole address, its scheme included.</param>
    /// <param name="schemes">Other schemes the app knows it opens here, such as <c>tel</c> or <c>ms-settings</c>, without the colon.</param>
    /// <returns><see langword="true"/> if the system took the address; <see langword="false"/> if it isn't a whole one, its scheme isn't allowed, or nothing opens it.</returns>
    /// <exception cref="ArgumentException"><paramref name="schemes"/> has <c>file</c> in it.</exception>
    public static bool OpenUrl(string url, params ReadOnlySpan<string> schemes) => Openable(url, schemes) is { } address && IsStarted && Hand(address);

    /// <summary>Shows a file or a folder where it is, chosen, in Finder, Explorer or the desktop's file manager.</summary>
    /// <remarks>
    /// The path goes to the system as it is, never through a shell, so it may have any characters in it. The file manager takes its
    /// time to come up, and this doesn't wait for it. On a Linux desktop whose file manager can't choose a file, the folder it
    /// is in opens. Nothing is shown before <see cref="Run"/> or the app's first window, so a test shows none.
    /// </remarks>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> if the file manager was asked; <see langword="false"/> if nothing is at the path, or on iOS and Android, where an app can't ask.</returns>
    public static bool Reveal(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!IsStarted || IsPhone || !Path.Exists(path))
        {
            return false;
        }

        if (OperatingSystem.IsMacOS())
        {
            MacFiles.Show(path);
            return true;
        }

        var asking = new Thread(() =>
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    WinFiles.Show(path);
                }
                else if (!LinuxFiles.Show(path))
                {
                    Hand(LinuxFiles.UrlOf(Path.GetDirectoryName(path) ?? path));
                }
            }
            catch (Exception e) { Fail(e); }
        }) { IsBackground = true, Name = "Iodine file manager" };
        if (OperatingSystem.IsWindows())
        {
            asking.SetApartmentState(ApartmentState.STA);
        }

        asking.Start();
        return true;
    }

    /// <summary>The address to give the system, in ASCII, or null for one that isn't to be opened.</summary>
    internal static string? Openable(string url, ReadOnlySpan<string> schemes)
    {
        ArgumentNullException.ThrowIfNull(url);
        bool named = false;
        bool whole = Uri.TryCreate(url, UriKind.Absolute, out var uri);
        foreach (string scheme in schemes)
        {
            if (scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Iodine: Opening a file address can run a program. Show the file with Platform.Reveal.", nameof(schemes));
            }

            named |= whole && scheme.Equals(uri!.Scheme, StringComparison.OrdinalIgnoreCase);
        }

        if (!whole || uri!.IsFile || !(named || uri.Scheme is "http" or "https" or "mailto"))
        {
            return null;
        }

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

    public static void Show(string path)
    {
        var pool = ObjC.PoolPush();
        try
        {
            ObjC.Send(ObjC.Send(ObjC.Class("NSWorkspace"), ObjC.Selector("sharedWorkspace")), ObjC.Selector(Selector), Chosen(path));
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>The files to choose, autoreleased: an NSArray of the one's URL.</summary>
    internal static IntPtr Chosen(string path) => ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), PickedFiles.Url(path));
}
