using System.Runtime.InteropServices;
using SDL;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The native shell's parts that need no person at the OS: the SDL library has the functions they call, responses
/// are read as SDL lays them out, and arguments are checked before anything opens. Menus, dialogs, the tray and
/// notifications themselves are checked in real windows by <c>bench shell</c> and the demo's <c>--notify-check</c>.
/// </summary>
public unsafe class ShellTests
{
    [Fact]
    public void The_SDL_library_shipped_has_the_notification_and_tray_functions()
    {
        Assert.True(Notifications.Supported);
        Assert.True(NativeLibrary.TryLoad("SDL3", typeof(Notifications).Assembly, null, out var lib));
        foreach (var name in new[] { "SDL_CreateTray", "SDL_InsertTrayEntryAt", "SDL_SetTrayEntryCallback", "SDL_ClickTrayEntry",
                     "SDL_GetTrayEntries", "SDL_GetTrayEntryParent", "SDL_RemoveTrayEntry", "SDL_ShowFileDialogWithProperties" })
            Assert.True(NativeLibrary.TryGetExport(lib, name, out _), name);
    }

    [Fact]
    public void A_notification_response_is_read_from_the_event_as_SDL_lays_it_out()
    {
        var responses = new List<NotificationResponse>();
        Notifications.Responded += responses.Add;
        try
        {
            var id = "open\0"u8.ToArray();
            fixed (byte* action = id)
            {
                SDL_Event e = default;
                var raw = (byte*)&e;
                *(uint*)raw = 0x1500;               // SDL_EVENT_NOTIFICATION_ACTION_INVOKED
                *(ulong*)(raw + 8) = 12345;         // timestamp
                *(uint*)(raw + 16) = 42;            // which
                *(IntPtr*)(raw + 24) = (IntPtr)action;
                Assert.True(Notifications.Handle(&e));
                *(IntPtr*)(raw + 24) = 0;            // no action id: the notification itself
                Assert.True(Notifications.Handle(&e));
                *(uint*)raw = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
                Assert.False(Notifications.Handle(&e));
            }
            Assert.Equal([new NotificationResponse(42, "open"), new NotificationResponse(42, NotificationResponse.Default)], responses);
            Assert.True(sizeof(SDL_Event) >= 32);
        }
        finally { Notifications.Responded -= responses.Add; }
    }

    [Fact]
    public void Arguments_are_checked_before_anything_opens()
    {
        // Thrown as the call is made, not through the task.
        Assert.Throws<ArgumentException>(() => { _ = Dialogs.OpenFile([new FileFilter("Images", ".png")]); });
        Assert.Throws<ArgumentException>(() => { _ = Dialogs.OpenFile([new FileFilter("Images", "")]); });
        Assert.Throws<ArgumentException>(() => Notifications.Show("t", actions: [new NotificationAction("default", "Open")]));
    }
}
