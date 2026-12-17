using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Text;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// What SDL leaves to its caller for a notification on Windows. It writes the toast's XML from the texts as they are, so
/// one XML can't hold, such as <c>&amp;</c> in a button's label, shows nothing; and it says a toast was shown when
/// Windows's settings turn the app's notifications off.
/// </summary>
internal static unsafe partial class WinToasts
{
    /// <summary>The bytes a button's label and id have between them: SDL writes past its buffer for more.</summary>
    internal const int ActionBytes = 440;

    const int CreateNotifierWithId = 7, GetSetting = 8, Release = 2;

    static readonly Guid s_managerStatics = new("50AC103F-D235-4598-BBEF-98FE4D1A3AD4");

    /// <summary>A title or message as SDL's CDATA section can hold it: without what would end the section, or that XML has no way to write.</summary>
    internal static string Text(string text) => Writable(text).Replace("]]>", "]]]]><![CDATA[>", StringComparison.Ordinal);

    /// <summary>A button's label or id as an attribute's value, which Windows reads back as it was.</summary>
    internal static string Attribute(string text) => SecurityElement.Escape(Writable(text));

    /// <summary>
    /// Whether SDL can be given a picture when <paramref name="folder"/> is where it writes the notification's. It puts the
    /// path into the XML as it is, so an ampersand makes a toast Windows refuses, and under a folder named in Cyrillic it
    /// corrupted the heap, which ended the process. One accented letter got through, but nothing says it would again.
    /// </summary>
    internal static bool TakesPicture(string folder) => folder.Length < 300 && Ascii.IsValid(folder) && !folder.Contains('&');

    static string Writable(string text)
    {
        if (!text.AsSpan().ContainsAnyInRange('\0', '\x1F') && !text.AsSpan().ContainsAnyInRange('￾', '￿'))
        {
            return text;
        }

        var kept = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\t' or '\n' or '\r' or (>= ' ' and < '￾'))
            {
                kept.Append(c);
            }
        }

        return kept.ToString();
    }

    /// <summary>Why Windows doesn't show the app's notifications, or null when it does or doesn't say. SDL has to have shown one, which tells Windows of the app.</summary>
    [SupportedOSPlatform("windows")]
    public static string? Refusal()
    {
        string type = "Windows.UI.Notifications.ToastNotificationManager", app = AppId();
        IntPtr typeName = 0, appName = 0, manager = 0, notifier = 0;
        try
        {
            int setting;
            fixed (Guid* statics = &s_managerStatics)
            {
                if (CreateString(type, (uint)type.Length, &typeName) < 0
                    || CreateString(app, (uint)app.Length, &appName) < 0
                    || ActivationFactory(typeName, statics, &manager) < 0
                    || ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)(*(void***)manager)[CreateNotifierWithId])(manager, appName, &notifier) < 0
                    || ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)(*(void***)notifier)[GetSetting])(notifier, &setting) < 0)
                {
                    return null;
                }
            }

            return Reason(setting);
        }
        finally
        {
            foreach (var held in (ReadOnlySpan<IntPtr>)[notifier, manager])
            {
                if (held != 0)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(void***)held)[Release])(held);
                }
            }

            DeleteString(appName);
            DeleteString(typeName);
        }
    }

    /// <summary>What a <c>NotificationSetting</c> says, or null for the one that lets notifications show.</summary>
    internal static string? Reason(int setting) => setting switch
    {
        0 => null,
        1 => "Windows has this app's notifications turned off, in Settings > System > Notifications",
        2 => "Windows has all notifications turned off, in Settings > System > Notifications",
        3 => "a policy turns notifications off on this PC",
        _ => "Windows has this app's notifications turned off",
    };

    /// <summary>The name SDL gives Windows for the app: its identifier if SDL was told one, or the program's file name.</summary>
    static string AppId() =>
        SDL_GetAppMetadataProperty("SDL.app.metadata.identifier") is { Length: > 0 } id ? id : Path.GetFileName(Environment.ProcessPath) ?? "";

    [LibraryImport("combase.dll", EntryPoint = "WindowsCreateString", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CreateString(string text, uint length, IntPtr* made);

    [LibraryImport("combase.dll", EntryPoint = "WindowsDeleteString")]
    private static partial int DeleteString(IntPtr text);

    [LibraryImport("combase.dll", EntryPoint = "RoGetActivationFactory")]
    private static partial int ActivationFactory(IntPtr type, Guid* kind, IntPtr* factory);
}
