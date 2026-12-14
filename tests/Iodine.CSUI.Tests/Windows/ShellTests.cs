using System.Runtime.InteropServices;

using SDL;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The native shell's parts that need no person at the OS: the SDL library has the functions they call, responses
/// are read as SDL lays them out, and arguments are checked before anything opens. Menus, dialogs, the tray and
/// notifications themselves are checked in real windows by <c>bench shell</c> and Playground's <c>--notify-check</c>.
/// </summary>
public unsafe class ShellTests
{
    [Fact]
    public void The_SDL_library_shipped_has_the_notification_and_tray_functions()
    {
        Notifications.Supported.Should().BeTrue();
        NativeLibrary.TryLoad("SDL3", typeof(Notifications).Assembly, null, out var lib).Should().BeTrue();
        foreach (var name in new[] { "SDL_CreateTray", "SDL_InsertTrayEntryAt", "SDL_SetTrayEntryCallback", "SDL_ClickTrayEntry",
                     "SDL_GetTrayEntries", "SDL_GetTrayEntryParent", "SDL_RemoveTrayEntry", "SDL_ShowFileDialogWithProperties" })
        {
            NativeLibrary.TryGetExport(lib, name, out _).Should().BeTrue(name);
        }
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
                *(uint*)raw = 0x1500;
                *(ulong*)(raw + 8) = 12345;
                *(uint*)(raw + 16) = 42;
                *(IntPtr*)(raw + 24) = (IntPtr)action;
                Notifications.Handle(&e).Should().BeTrue();
                *(IntPtr*)(raw + 24) = 0;
                Notifications.Handle(&e).Should().BeTrue();
                *(uint*)raw = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
                Notifications.Handle(&e).Should().BeFalse();
            }
            responses.Should().Equal([new NotificationResponse(42, "open"), new NotificationResponse(42, NotificationResponse.Default)]);
            (sizeof(SDL_Event) >= 32).Should().BeTrue();
        }
        finally { Notifications.Responded -= responses.Add; }
    }

    [Fact]
    public void A_UI_thread_on_Windows_is_told_to_declare_STAThread_unless_it_did()
    {
        static string? AdviceOn(ApartmentState state)
        {
            string? advice = null;
            var thread = new Thread(() => advice = Platform.ApartmentAdvice());
            if (OperatingSystem.IsWindows())
            {
                thread.SetApartmentState(state);
            }

            thread.Start();
            thread.Join();
            return advice;
        }

        if (OperatingSystem.IsWindows())
        {
            AdviceOn(ApartmentState.MTA).Should().Contain("[STAThread]", "drag and drop and input methods need a single-threaded apartment");
            AdviceOn(ApartmentState.STA).Should().BeNull();
        }
        else
        {
            AdviceOn(ApartmentState.MTA).Should().BeNull("only Windows needs one");
        }
    }

    [Fact]
    public void Arguments_are_checked_before_anything_opens()
    {
        FluentActions.Invoking(() => { _ = Dialogs.OpenFile([new FileFilter("Images", ".png")]); }).Should().ThrowExactly<ArgumentException>();
        FluentActions.Invoking(() => { _ = Dialogs.OpenFile([new FileFilter("Images", "")]); }).Should().ThrowExactly<ArgumentException>();
        FluentActions.Invoking(() => Notifications.Show("t", actions: [new NotificationAction("default", "Open")])).Should().ThrowExactly<ArgumentException>();
    }
}
