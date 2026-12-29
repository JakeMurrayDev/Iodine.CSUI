using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Iodine.CSUI;

/// <summary>
/// What the person asks for and the accent color picked in a Linux desktop's settings, from the desktop portal over D-Bus, which answers in a
/// sandbox too: the settings the desktops agreed on (<c>org.freedesktop.appearance</c>), then GNOME's and KDE's own. A
/// thread of its own waits for the portal to say one changed. No desktop has a setting for opaque surfaces.
/// </summary>
internal static unsafe partial class LinuxSettings
{
    const string Library = "libdbus-1.so.3";
    const string Portal = "org.freedesktop.portal.Desktop", PortalPath = "/org/freedesktop/portal/desktop", Settings = "org.freedesktop.portal.Settings";
    const string Appearance = "org.freedesktop.appearance", Gnome = "org.gnome.desktop.interface", GnomeAccess = "org.gnome.desktop.a11y.interface", Kde = "org.kde.kdeglobals.KDE";

    /// <summary>How long a first answer is waited for on the UI thread, and by the listening thread, which has time: the portal starts when first asked.</summary>
    const int Briefly = 300, Patiently = 25_000;

    static volatile Answer? s_known;

    /// <summary>What the portal answers: the accessibility settings, and the accent color where one is picked.</summary>
    internal sealed record Answer(SystemPreferences Preferences, Rgba? Accent);

    /// <summary>The settings, as the listening thread last heard them, or asked for now.</summary>
    public static SystemPreferences Read() => Known()?.Preferences ?? SystemPreferences.None;

    /// <summary>The accent color the desktop's settings have, heard or asked for as the others are, or null where they have none.</summary>
    public static Rgba? Accent() => Known()?.Accent;

    static Answer? Known()
    {
        if (s_known is { } known)
        {
            return known;
        }

        var bus = Connect();
        if (bus == 0)
        {
            return null;
        }

        try { return Ask(bus, Briefly); }
        finally { Disconnect(bus); }
    }

    /// <summary>Call <paramref name="changed"/> on a thread of its own when the portal first answers, and whenever it says a setting changed.</summary>
    public static void Listen(Action changed) =>
        new Thread(() => Follow(changed)) { IsBackground = true, Name = "Iodine desktop settings" }.Start();

    static void Follow(Action changed)
    {
        var bus = Connect();
        if (bus == 0)
        {
            return;
        }

        try
        {
            AddMatch(bus, $"type='signal',interface='{Settings}',member='SettingChanged'", null);
            do
            {
                if (Ask(bus, Patiently) is not { } now)
                {
                    return;
                }

                s_known = now;
                changed();
            }
            while (WaitForChange(bus));
        }
        catch (Exception e) { Platform.Fail(e); }
        finally
        {
            s_known = null;
            Disconnect(bus);
        }
    }

    /// <summary>Wait until the portal says a setting changed; false when the bus has gone.</summary>
    static bool WaitForChange(IntPtr bus)
    {
        while (true)
        {
            bool heard = false;
            for (var message = Pop(bus); message != 0; message = Pop(bus))
            {
                heard |= IsSignal(message, Settings, "SettingChanged") != 0;
                Release(message);
            }

            if (heard)
            {
                return true;
            }

            if (ReadWrite(bus, Timeout.Infinite) == 0)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// A connection of our own to the session's bus, or 0 where there is none. The library would start a bus of its own
    /// for want of one, so it is only asked where the session says it has one.
    /// </summary>
    static IntPtr Connect()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))
            && !File.Exists(Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/nowhere", "bus")))
        {
            return 0;
        }

        try
        {
            var bus = Open(0, null);
            if (bus != 0)
            {
                ExitOnDisconnect(bus, 0);
            }

            return bus;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return 0;
        }
    }

    static void Disconnect(IntPtr bus)
    {
        Close(bus);
        Unref(bus);
    }

    /// <summary>The portal's settings, or null if it doesn't answer in <paramref name="milliseconds"/>.</summary>
    static Answer? Ask(IntPtr bus, int milliseconds)
    {
        var call = NewCall(Portal, PortalPath, Settings, "ReadAll");
        if (call == 0)
        {
            return null;
        }

        Iterator all, names;
        BeginAppend(call, &all);
        OpenContainer(&all, 'a', "s", &names);
        foreach (string name in (ReadOnlySpan<string>)[Appearance, Gnome, GnomeAccess, Kde])
        {
            byte* utf8 = Utf8StringMarshaller.ConvertToUnmanaged(name);
            AppendBasic(&names, 's', &utf8);
            Utf8StringMarshaller.Free(utf8);
        }

        CloseContainer(&all, &names);
        var reply = SendAndWait(bus, call, milliseconds, null);
        Release(call);
        if (reply == 0)
        {
            return null;
        }

        try { return Read(reply); }
        finally { Release(reply); }
    }

    /// <summary>What the portal's reply says, a dictionary of each namespace's settings.</summary>
    internal static Answer Read(IntPtr reply)
    {
        Dictionary<string, double> found = [];
        Rgba? accent = null;
        Iterator root;
        if (BeginRead(reply, &root) != 0)
        {
            Each(&root, (name, values) => Each((Iterator*)values, (key, value) =>
            {
                if (Number((Iterator*)value) is { } number)
                {
                    found[name + " " + key] = number;
                }
                else if (name == Appearance && key == "accent-color")
                {
                    accent = Color((Iterator*)value);
                }
            }));
        }

        return new Answer(Understand(found), accent);
    }

    /// <summary>What the settings found mean, each under its namespace and key. Booleans are 0 or 1.</summary>
    internal static SystemPreferences Understand(IReadOnlyDictionary<string, double> found)
    {
        bool Is(string name, string key, double value) => found.TryGetValue(name + " " + key, out double now) && now == value;

        return new SystemPreferences
        {
            ReduceMotion = Is(Appearance, "reduced-motion", 1) || Is(Gnome, "enable-animations", 0) || Is(Kde, "AnimationDurationFactor", 0),
            IncreaseContrast = Is(Appearance, "contrast", 1) || Is(GnomeAccess, "high-contrast", 1),
            TextScale = found.TryGetValue(Gnome + " text-scaling-factor", out double scale) && scale is >= 0.5 and <= 3 ? (float)scale : 1,
        };
    }

    /// <summary>The accent color the portal gives as red, green and blue from 0 to 1 in sRGB, or null for a value out of that range, which says none is picked.</summary>
    internal static Rgba? Understand(double red, double green, double blue) =>
        red is >= 0 and <= 1 && green is >= 0 and <= 1 && blue is >= 0 and <= 1 ? new Rgba((float)red, (float)green, (float)blue, 1) : null;

    /// <summary>Visit the entries of the dictionary at <paramref name="at"/>: each key, and where its value is.</summary>
    static void Each(Iterator* at, Action<string, IntPtr> visit)
    {
        if (TypeAt(at) != 'a')
        {
            return;
        }

        Iterator entries;
        for (Recurse(at, &entries); TypeAt(&entries) == 'e'; Next(&entries))
        {
            Iterator entry;
            Recurse(&entries, &entry);
            if (TypeAt(&entry) != 's')
            {
                continue;
            }

            byte* key;
            GetBasic(&entry, &key);
            Next(&entry);
            visit(Marshal.PtrToStringUTF8((IntPtr)key)!, (IntPtr)(&entry));
        }
    }

    /// <summary>The value inside <paramref name="at"/>, which may be wrapped more than once.</summary>
    static Iterator Unwrapped(Iterator* at)
    {
        Iterator inner = *at;
        while (TypeAt(&inner) == 'v')
        {
            Iterator next;
            Recurse(&inner, &next);
            inner = next;
        }

        return inner;
    }

    /// <summary>The color a value holds as three numbers, or null.</summary>
    static Rgba? Color(Iterator* at)
    {
        var value = Unwrapped(at);
        if (TypeAt(&value) != 'r')
        {
            return null;
        }

        Iterator part;
        Recurse(&value, &part);
        double* parts = stackalloc double[3];
        for (int i = 0; i < 3; i++, Next(&part))
        {
            if (TypeAt(&part) != 'd')
            {
                return null;
            }

            GetBasic(&part, parts + i);
        }

        return Understand(parts[0], parts[1], parts[2]);
    }

    /// <summary>The number a value holds, a boolean or a text that is one included, or null.</summary>
    static double? Number(Iterator* at)
    {
        var inner = Unwrapped(at);
        long bits = 0;
        switch (TypeAt(&inner))
        {
            case 'b' or 'u':
                GetBasic(&inner, &bits);
                return *(uint*)&bits;
            case 'i':
                GetBasic(&inner, &bits);
                return *(int*)&bits;
            case 'd':
                GetBasic(&inner, &bits);
                return *(double*)&bits;
            case 's':
                GetBasic(&inner, &bits);
                return double.TryParse(Marshal.PtrToStringUTF8((IntPtr)bits), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : null;
            default:
                return null;
        }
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

    [LibraryImport(Library, EntryPoint = "dbus_bus_add_match", StringMarshalling = StringMarshalling.Utf8)]
    private static partial void AddMatch(IntPtr bus, string rule, void* error);

    [LibraryImport(Library, EntryPoint = "dbus_connection_read_write")]
    private static partial uint ReadWrite(IntPtr bus, int milliseconds);

    [LibraryImport(Library, EntryPoint = "dbus_connection_pop_message")]
    private static partial IntPtr Pop(IntPtr bus);

    [LibraryImport(Library, EntryPoint = "dbus_connection_send_with_reply_and_block")]
    private static partial IntPtr SendAndWait(IntPtr bus, IntPtr message, int milliseconds, void* error);

    [LibraryImport(Library, EntryPoint = "dbus_message_new_method_call", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr NewCall(string destination, string path, string type, string method);

    [LibraryImport(Library, EntryPoint = "dbus_message_is_signal", StringMarshalling = StringMarshalling.Utf8)]
    private static partial uint IsSignal(IntPtr message, string type, string name);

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

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_init")]
    private static partial uint BeginRead(IntPtr message, Iterator* at);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_get_arg_type")]
    private static partial int TypeAt(Iterator* at);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_recurse")]
    private static partial void Recurse(Iterator* at, Iterator* inner);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_next")]
    private static partial uint Next(Iterator* at);

    [LibraryImport(Library, EntryPoint = "dbus_message_iter_get_basic")]
    private static partial void GetBasic(Iterator* at, void* value);
}
