using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Iodine.CSUI;

/// <summary>The desktop's file manager, asked over D-Bus to show a file, by the interface the desktops agreed on.</summary>
internal static unsafe partial class LinuxFiles
{
    const string Library = "libdbus-1.so.3";
    const string Manager = "org.freedesktop.FileManager1", ManagerPath = "/org/freedesktop/FileManager1";

    /// <summary>How long a file manager that starts for this has to answer, in milliseconds.</summary>
    const int Patiently = 25_000;

    /// <summary>Has the file manager show an item chosen in its folder, and waits for it to answer.</summary>
    /// <returns><see langword="false"/> if there is no bus to ask on, or no file manager that can.</returns>
    public static bool Show(string path)
    {
        if (!HasBus())
        {
            return false;
        }

        try
        {
            var bus = Open(0, null);
            if (bus == 0)
            {
                return false;
            }

            ExitOnDisconnect(bus, 0);
            try { return Ask(bus, UrlOf(path)); }
            finally
            {
                Close(bus);
                Unref(bus);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    /// <summary>A path as a URL, each part escaped, so that no character of a name ends it or stands for another.</summary>
    internal static string UrlOf(string path) => "file://" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>Whether the session has a bus: the library would start one of its own for want of it.</summary>
    static bool HasBus() => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))
        || File.Exists(Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/nowhere", "bus"));

    static bool Ask(IntPtr bus, string url)
    {
        var call = NewCall(Manager, ManagerPath, Manager, "ShowItems");
        if (call == 0)
        {
            return false;
        }

        try
        {
            Iterator all, urls;
            BeginAppend(call, &all);
            OpenContainer(&all, 'a', "s", &urls);
            Append(&urls, url);
            CloseContainer(&all, &urls);
            Append(&all, "");
            var reply = SendAndWait(bus, call, Patiently, null);
            if (reply == 0)
            {
                return false;
            }

            Release(reply);
            return true;
        }
        finally { Release(call); }
    }

    static void Append(Iterator* at, string text)
    {
        byte* utf8 = Utf8StringMarshaller.ConvertToUnmanaged(text);
        AppendBasic(at, 's', &utf8);
        Utf8StringMarshaller.Free(utf8);
    }

    /// <summary>The library's <c>DBusMessageIter</c>, which is 72 bytes where a pointer is 8, with room to spare.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    struct Iterator
    {
        [FieldOffset(0)] public IntPtr First;
    }

    [LibraryImport(Library, EntryPoint = "dbus_bus_get_private")]
    private static partial IntPtr Open(int kind, void* error);

    [LibraryImport(Library, EntryPoint = "dbus_connection_set_exit_on_disconnect")]
    private static partial void ExitOnDisconnect(IntPtr bus, uint exit);

    [LibraryImport(Library, EntryPoint = "dbus_connection_close")]
    private static partial void Close(IntPtr bus);

    [LibraryImport(Library, EntryPoint = "dbus_connection_unref")]
    private static partial void Unref(IntPtr bus);

    [LibraryImport(Library, EntryPoint = "dbus_connection_send_with_reply_and_block")]
    private static partial IntPtr SendAndWait(IntPtr bus, IntPtr message, int milliseconds, void* error);

    [LibraryImport(Library, EntryPoint = "dbus_message_new_method_call", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr NewCall(string destination, string path, string type, string method);

    [LibraryImport(Library, EntryPoint = "dbus_message_unref")]
    private static partial void Release(IntPtr message);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_init_append")]
    private static partial void BeginAppend(IntPtr message, Iterator* at);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_open_container", StringMarshalling = StringMarshalling.Utf8)]
    private static partial uint OpenContainer(Iterator* at, int type, string holds, Iterator* inner);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_append_basic")]
    private static partial uint AppendBasic(Iterator* at, int type, void* value);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_close_container")]
    private static partial uint CloseContainer(Iterator* at, Iterator* inner);
}
