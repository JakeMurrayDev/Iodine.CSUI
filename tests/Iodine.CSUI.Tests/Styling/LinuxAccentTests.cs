using System.Runtime.InteropServices;

using Iodine.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>The accent color a Linux desktop's settings have, as the desktop portal gives it.</summary>
public sealed unsafe class LinuxAccentTests
{
    const int MethodReturn = 2;

    [Fact]
    public void The_portals_accent_is_red_green_and_blue_from_0_to_1()
    {
        LinuxSettings.Understand(0.2078431372549, 0.5176470588235, 0.8941176470588).Should().Be(Rgba.Hex(0x3584E4));
        LinuxSettings.Understand(0, 0, 0).Should().Be(Rgba.Black);
        LinuxSettings.Understand(1, 1, 1).Should().Be(Rgba.White);
    }

    [Theory]
    [InlineData(-1, -1, -1), InlineData(2, 2, 2), InlineData(1.0001, 0.5, 0.5), InlineData(0.5, -0.0001, 0.5), InlineData(0.5, 0.5, 1.5)]
    [InlineData(double.NaN, 0.5, 0.5), InlineData(0.5, double.NaN, 0.5), InlineData(0.5, 0.5, double.NaN), InlineData(0.5, double.PositiveInfinity, 0.5)]
    public void A_number_out_of_that_range_says_no_accent_is_picked(double red, double green, double blue) =>
        LinuxSettings.Understand(red, green, blue).Should().BeNull();

    /// <summary>The reply is made in memory by the library the portal's answers come through, so it needs no bus and no desktop.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void The_portals_reply_gives_the_accent_beside_the_other_settings_however_often_it_is_wrapped(bool wrapped)
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libdbus-1.so.3", out var library))
        {
            throw Xunit.Sdk.SkipException.ForSkip("The desktop portal is asked through Linux's libdbus");
        }

        var release = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(library, "dbus_message_unref");
        foreach (var (red, accent) in new (double, Rgba?)[] { (0.25, new Rgba(0.25f, 0.5f, 0.75f, 1)), (-1, null) })
        {
            var reply = Reply(library, red, 0.5, 0.75, wrapped);
            try
            {
                var answer = LinuxSettings.Read(reply);
                answer.Accent.Should().Be(accent);
                answer.Preferences.Should().Be(new SystemPreferences { IncreaseContrast = true });
            }
            finally { release(reply); }
        }
    }

    /// <summary>What the portal's ReadAll returns: a dictionary of each namespace's settings, here an accent color and then more contrast.</summary>
    static IntPtr Reply(IntPtr library, double red, double green, double blue, bool wrapped)
    {
        var create = (delegate* unmanaged[Cdecl]<int, IntPtr>)NativeLibrary.GetExport(library, "dbus_message_new");
        var begin = (delegate* unmanaged[Cdecl]<IntPtr, void*, void>)NativeLibrary.GetExport(library, "dbus_message_iter_init_append");
        var open = (delegate* unmanaged[Cdecl]<void*, int, byte*, void*, uint>)NativeLibrary.GetExport(library, "dbus_message_iter_open_container");
        var append = (delegate* unmanaged[Cdecl]<void*, int, void*, uint>)NativeLibrary.GetExport(library, "dbus_message_iter_append_basic");
        var close = (delegate* unmanaged[Cdecl]<void*, void*, uint>)NativeLibrary.GetExport(library, "dbus_message_iter_close_container");

        const int Iterator = 16;
        long* root = stackalloc long[Iterator], names = stackalloc long[Iterator], name = stackalloc long[Iterator], settings = stackalloc long[Iterator],
            setting = stackalloc long[Iterator], outer = stackalloc long[Iterator], value = stackalloc long[Iterator], parts = stackalloc long[Iterator];
        var reply = create(MethodReturn);
        begin(reply, root);
        fixed (byte* namespaces = "{sa{sv}}\0"u8, entries = "{sv}\0"u8, variant = "v\0"u8, color = "(ddd)\0"u8, number = "u\0"u8,
            appearance = "org.freedesktop.appearance\0"u8, accentColor = "accent-color\0"u8, contrast = "contrast\0"u8)
        {
            open(root, 'a', namespaces, names);
            open(names, 'e', null, name);
            Text(name, appearance);
            open(name, 'a', entries, settings);

            open(settings, 'e', null, setting);
            Text(setting, accentColor);
            long* holder = setting;
            if (wrapped)
            {
                open(setting, 'v', variant, outer);
                holder = outer;
            }

            open(holder, 'v', color, value);
            open(value, 'r', null, parts);
            foreach (double part in new[] { red, green, blue })
            {
                double one = part;
                append(parts, 'd', &one);
            }

            close(value, parts);
            close(holder, value);
            if (wrapped)
            {
                close(setting, outer);
            }

            close(settings, setting);

            open(settings, 'e', null, setting);
            Text(setting, contrast);
            open(setting, 'v', number, value);
            uint more = 1;
            append(value, 'u', &more);
            close(setting, value);
            close(settings, setting);

            close(name, settings);
            close(names, name);
            close(root, names);
        }

        return reply;

        void Text(long* into, byte* utf8) => append(into, 's', &utf8);
    }
}
