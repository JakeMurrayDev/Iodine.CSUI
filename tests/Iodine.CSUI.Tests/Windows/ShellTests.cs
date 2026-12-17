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
        var id = "open\0"u8.ToArray();
        fixed (byte* action = id)
        {
            SDL_Event e = default;
            var raw = (byte*)&e;
            *(uint*)raw = 0x1500;
            *(ulong*)(raw + 8) = 12345;
            *(uint*)(raw + 16) = 42;
            *(IntPtr*)(raw + 24) = (IntPtr)action;
            Notifications.Read(&e).Should().Be(new NotificationResponse(42, "open"));
            *(IntPtr*)(raw + 24) = 0;
            Notifications.Read(&e).Should().Be(new NotificationResponse(42, NotificationResponse.Default));
            *(uint*)raw = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
            Notifications.Read(&e).Should().BeNull();
        }
        (sizeof(SDL_Event) >= 32).Should().BeTrue();
    }

    [Theory]
    [InlineData("Sent"), InlineData("Fish & chips < 5 > \"4\" 'x'"), InlineData("a ]]> b ]]]]>> c"), InlineData("two\nlines, 😀"), InlineData("")]
    public void A_notifications_texts_survive_the_XML_SDL_writes_for_Windows(string text)
    {
        var toast = System.Xml.Linq.XElement.Parse($"<toast><text><![CDATA[{WinToasts.Text(text)}]]></text></toast>");
        toast.Element("text")!.Value.Should().Be(text);
        var action = System.Xml.Linq.XElement.Parse($"<action content=\"{WinToasts.Attribute(text)}\"/>");
        action.Attribute("content")!.Value.Should().Be(text.Replace('\n', ' '));
    }

    [Fact]
    public void Characters_XML_has_no_way_to_write_are_left_out_of_a_notification()
    {
        WinToasts.Text("a\0b\u0001c\uFFFEd\te").Should().Be("abcd\te");
        WinToasts.Attribute("\u001B&").Should().Be("&amp;");
    }

    [Theory]
    [InlineData(@"C:\Users\sam\AppData\Local\Temp\", true), InlineData(@"C:\Users\José\AppData\Local\Temp\", false), InlineData(@"C:\A & B\Temp\", false)]
    public void A_notification_goes_without_its_picture_where_SDL_cannot_name_the_file(string folder, bool takes) =>
        WinToasts.TakesPicture(folder).Should().Be(takes);

    [Fact]
    public void A_notification_Windows_is_set_not_to_show_says_so()
    {
        WinToasts.Reason(0).Should().BeNull();
        new[] { 1, 2, 3, 4 }.Select(WinToasts.Reason).Should().OnlyHaveUniqueItems().And.NotContainNulls();
    }

    [Fact]
    public void Windows_shows_a_menus_ampersand_rather_than_underline_the_next_letter()
    {
        WinMenus.Plain("Find & Replace").Should().Be("Find && Replace");
        WinMenus.Plain("Help").Should().Be("Help");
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
    public void A_system_drag_on_Windows_ends_for_the_app_to_go_on_with_once_the_pointer_is_back_over_its_window()
    {
        const int goOn = 0, drop = 0x00040100, cancel = 0x00040101;
        const uint held = 1, released = 0;
        bool home = false;
        var source = new WinDrag.DropSource(() => home);
        source.QueryContinueDrag(0, held).Should().Be(goOn);
        source.QueryContinueDrag(0, released).Should().Be(drop, "a release outside drops on what is there");
        source.CameBack.Should().BeFalse();

        home = true;
        source.QueryContinueDrag(0, held).Should().Be(cancel);
        (source.CameBack, source.Held).Should().Be((true, true));

        var let = new WinDrag.DropSource(() => true);
        let.QueryContinueDrag(0, released).Should().Be(cancel, "a release back inside is the app's drop, not text from another app");
        (let.CameBack, let.Held).Should().Be((true, false));

        var escaped = new WinDrag.DropSource(() => true);
        escaped.QueryContinueDrag(1, held).Should().Be(cancel);
        escaped.CameBack.Should().BeFalse("Escape ends the drag wherever the pointer is");
    }

    [Fact]
    public void Arguments_are_checked_before_anything_opens()
    {
        FluentActions.Invoking(() => { _ = Dialogs.OpenFile([new FileFilter("Images", ".png")]); }).Should().ThrowExactly<ArgumentException>();
        FluentActions.Invoking(() => { _ = Dialogs.OpenFile([new FileFilter("Images", "")]); }).Should().ThrowExactly<ArgumentException>();
        FluentActions.Invoking(() => Notifications.Show("t", actions: [new NotificationAction("default", "Open")])).Should().ThrowExactly<ArgumentException>();
    }
}
