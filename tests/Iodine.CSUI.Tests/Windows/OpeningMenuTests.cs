using System.Runtime.InteropServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Submenus made as they open, in the system's own menus.</summary>
public partial class OpeningMenuTests
{
    sealed record Open(string Name);

    [Fact]
    public void Numbers_given_back_by_a_menu_are_used_again()
    {
        var numbers = new MenuNumbers();
        var item = NativeMenuItem.Run("Item", static () => { });
        numbers.Add(item, 0).Should().Be(1);
        numbers.Keep(10, 0, item);
        for (int i = 0; i < 5; i++)
        {
            numbers.Empty(10);
            numbers.Menus.Should().Be(1, "what was inside the menu is gone with what it held");
            numbers.Keep(11, 10);
            numbers.Keep(12, 11, item);
            int[] given = [numbers.Add(item, 10), numbers.Add(item, 11), numbers.Add(item, 12)];
            given.Order().Should().Equal(2, 3, 4);
            numbers.In(10).ToArray().Should().Equal(given[0]);
            numbers.Highest.Should().Be(4);
        }

        numbers.MadeBy(12).Should().Be(item);
        numbers.MadeBy(11).Should().BeNull();
        numbers.Empty(10);
        (numbers[1], numbers[2], numbers[3], numbers[4], numbers[0], numbers[5]).Should().Be((item, null, null, null, null, null));
    }

    [Fact]
    public void A_nodes_menu_makes_it_as_the_menu_opens() => TestWindow.Run(() =>
    {
        int made = 0;
        using var w = new TestWindow(() => Div().SizeFull().NativeContextMenu(new NativeMenu("Repository",
            NativeMenuItem.Of("Open Recent", () => new NativeMenu("", NativeMenuItem.Run("Repo " + ++made, static () => { }))),
            NativeMenuItem.Of("None", static () => null))));
        w.Host.TakesHolds = true;
        for (int i = 1; i <= 2; i++)
        {
            var menu = ((IWindowContent)w.Window).MenuAt(new Point(10, 10))!;
            menu.Items.Select(static m => m.Label).Should().Equal(["Open Recent"], "a submenu with nothing in it is left out");
            menu.Items[0].Items!.Select(static m => m.Label).Should().Equal("Repo " + i);
        }
    });

    [Fact]
    public void The_macOS_bar_makes_it_as_it_opens_and_not_for_a_key_pressed() => TestWindow.Run(() =>
    {
        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSMenu is macOS's");
        }

        var opened = new List<string>();
        int made = 0, inner = 0;
        NativeMenu? Recent()
        {
            made++;
            return made == 4 ? null : new NativeMenu("", NativeMenuItem.For("Repo " + made, new Open("repo " + made)), NativeMenuItem.Separator(),
                NativeMenuItem.Of("More", () => { inner++; return new NativeMenu("", NativeMenuItem.Run("Inner " + inner, () => opened.Add("inner " + inner))); }));
        }

        using var w = new TestWindow(() => Div().SizeFull().OnAction<Open>(o => opened.Add(o.Name)));
        w.Window.Keymap = new Keymap().Bind("cmd-j", new Open("repo 1"));
        var pool = ObjC.PoolPush();
        var main = MacMenus.Build(w.Window, new NativeMenuBar(new NativeMenu("File",
            NativeMenuItem.Run("First", () => opened.Add("first")), NativeMenuItem.Of("Open Recent", Recent), NativeMenuItem.Run("Last", () => opened.Add("last")))), out _, out _);
        try
        {
            var file = Submenu(main, 0);
            var recent = Submenu(file, 1);
            Titles(file).Should().Equal("First", "Open Recent", "Last");
            Titles(recent).Should().BeEmpty();
            var target = ObjC.Send(recent, "delegate");
            HasKeyEquivalent(target, ObjC.Selector("menuHasKeyEquivalent:forEvent:target:action:"), recent, 0, 0, 0).Should().Be(0, "AppKit would make it to look for one");
            made.Should().Be(0);

            for (int i = 1; i <= 3; i++)
            {
                ObjC.Send(target, ObjC.Selector("menuNeedsUpdate:"), recent);
                made.Should().Be(i);
                Titles(recent).Should().Equal("Repo " + i, "", "More");
                inner.Should().Be(i - 1);
                var more = Submenu(recent, 2);
                ObjC.Send(target, ObjC.Selector("menuNeedsUpdate:"), more);
                Titles(more).Should().Equal("Inner " + i);
                Key(Item(recent, 0)).Should().Be(i == 1 ? "j" : "");
                Choose(target, Item(recent, 0));
                Choose(target, Item(more, 0));
            }

            Choose(target, Item(file, 0));
            Choose(target, Item(file, 2));
            opened.Should().Equal("repo 1", "inner 1", "repo 2", "inner 2", "repo 3", "inner 3", "first", "last");
            ObjC.Send(target, ObjC.Selector("menuNeedsUpdate:"), recent);
            Titles(recent).Should().BeEmpty();
        }
        finally
        {
            MacMenus.Forget(w.Window);
            ObjC.Release(main);
            ObjC.PoolPop(pool);
        }

        static IntPtr Item(IntPtr menu, nint i) => ObjC.SendInt(menu, ObjC.Selector("itemAtIndex:"), i);
        static IntPtr Submenu(IntPtr menu, nint i) => ObjC.Send(Item(menu, i), "submenu");
        static string Key(IntPtr item) => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(item, "keyEquivalent"), "UTF8String"))!;
        static void Choose(IntPtr target, IntPtr item) => ObjC.Send(target, ObjC.Selector("iodineInvoke:"), item);
        static string[] Titles(IntPtr menu) => [.. Enumerable.Range(0, (int)ObjC.GetInt(menu, ObjC.Selector("numberOfItems")))
            .Select(i => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(Item(menu, i), "title"), "UTF8String"))!)];
    });

    [Fact]
    public void Keys_in_a_macOS_submenu_act_only_while_it_shows() => TestWindow.Run(() =>
    {
        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSMenu is macOS's");
        }

        int made = 0;
        static NativeMenuItem Item(string name, string keys) => NativeMenuItem.Run(name, static () => { }).Shortcut(keys);
        using var w = new TestWindow(() => Div().SizeFull());
        var pool = ObjC.PoolPush();
        var main = MacMenus.Build(w.Window, new NativeMenuBar(new NativeMenu("File",
            Item("Always", "cmd-l"),
            NativeMenuItem.Of("Open Recent", () => new NativeMenu("", Item("Repo " + ++made, "cmd-j"), NativeMenuItem.Of(new NativeMenu("More", Item("Inside", "cmd-k"))))))), out _, out _);
        try
        {
            var recent = ObjC.Send(At(ObjC.Send(At(main, 0), "submenu"), 1), "submenu");
            var target = ObjC.Send(recent, "delegate");
            void Tell(string what) => ObjC.Send(target, ObjC.Selector(what), recent);
            Press('j').Should().BeFalse();
            Press('l').Should().BeTrue();
            for (int i = 1; i <= 2; i++)
            {
                Tell("menuNeedsUpdate:");
                Tell("menuWillOpen:");
                Press('j').Should().BeTrue("AppKit would run it in a menu that shows");
                Keys(At(recent, 0)).Should().Be("j");
                Tell("menuDidClose:");
                foreach (char key in "jkjk")
                {
                    Press(key).Should().BeFalse("its items are those of the last time it opened");
                }

                Press('l').Should().BeTrue("a menu that isn't made as it opens keeps its keys");
                made.Should().Be(i);
            }
        }
        finally
        {
            MacMenus.Forget(w.Window);
            ObjC.Release(main);
            ObjC.PoolPop(pool);
        }

        bool Press(char key)
        {
            var text = ObjC.NewString(key.ToString());
            var pressed = KeyEvent(ObjC.Class("NSEvent"), ObjC.Selector("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                10, 0, 0, 1 << 20, 0, 0, 0, text, text, 0, 0);
            ObjC.Release(text);
            return PerformKey(main, ObjC.Selector("performKeyEquivalent:"), pressed) != 0;
        }

        static IntPtr At(IntPtr menu, nint i) => ObjC.SendInt(menu, ObjC.Selector("itemAtIndex:"), i);
        static string Keys(IntPtr item) => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(item, "keyEquivalent"), "UTF8String"))!;
    });

    [Fact]
    public void A_Windows_bar_makes_it_as_it_opens() => TestWindow.Run(() =>
    {
        if (!OperatingSystem.IsWindows())
        {
            throw Xunit.Sdk.SkipException.ForSkip("menus of a window are Windows'");
        }

        const uint InitMenuPopup = 0x0117, Command = 0x0111;
        var opened = new List<string>();
        int made = 0;
        using var w = new TestWindow(() => Div().SizeFull().OnAction<Open>(o => opened.Add(o.Name)));
        var hwnd = CreateWindow(0, "STATIC", "", 0, 0, 0, 100, 100, 0, 0, 0, 0);
        hwnd.Should().NotBe(0);
        try
        {
            WinMenus.Set(w.Window, hwnd, null, new NativeMenuBar(new NativeMenu("File",
                NativeMenuItem.Run("First", () => opened.Add("first")),
                NativeMenuItem.Of("Open Recent", () => ++made is 3 ? null : made is 4 ? new NativeMenu("", NativeMenuItem.Separator()) : new NativeMenu("", NativeMenuItem.For("Repo " + made, new Open("repo " + made)),
                    NativeMenuItem.Of(new NativeMenu("More", NativeMenuItem.Run("Inside", () => opened.Add("inside"))))))),
                new NativeMenu("Edit", NativeMenuItem.Run("Last", () => opened.Add("last")))));
            var file = GetSubMenu(WinMenus.MenuOf(hwnd), 0);
            var recent = GetSubMenu(file, 1);
            made.Should().Be(0);
            for (int i = 1; i <= 2; i++)
            {
                SendMessage(hwnd, InitMenuPopup, recent, 1);
                made.Should().Be(i);
                GetMenuItemCount(recent).Should().Be(2);
                SendMessage(hwnd, Command, (nint)GetMenuItemID(recent, 0), 0);
                SendMessage(hwnd, Command, (nint)GetMenuItemID(GetSubMenu(recent, 1), 0), 0);
            }

            SendMessage(hwnd, InitMenuPopup, recent, 1);
            (made, GetMenuItemCount(recent), GetMenuItemID(recent, 0)).Should().Be((3, 1, 0u), "a menu with no items need not open again");
            SendMessage(hwnd, InitMenuPopup, recent, 1);
            (made, GetMenuItemCount(recent)).Should().Be((4, 1));
            GetMenuItemID(recent, 0).Should().Be(0, "a menu that holds only a line has no items either");
            SendMessage(hwnd, InitMenuPopup, recent, 1);
            (made, GetMenuItemCount(recent)).Should().Be((5, 2));
            SendMessage(hwnd, Command, (nint)GetMenuItemID(file, 0), 0);
            SendMessage(hwnd, Command, (nint)GetMenuItemID(GetSubMenu(WinMenus.MenuOf(hwnd), 1), 0), 0);
            opened.Should().Equal("repo 1", "inside", "repo 2", "inside", "first", "last");
        }
        finally
        {
            WinMenus.Set(w.Window, hwnd, null, null);
            DestroyWindow(hwnd);
        }
    });

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial byte HasKeyEquivalent(IntPtr self, IntPtr selector, IntPtr menu, IntPtr pressed, IntPtr target, IntPtr action);

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial byte PerformKey(IntPtr self, IntPtr selector, IntPtr pressed);

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial IntPtr KeyEvent(IntPtr self, IntPtr selector, nuint type, double x, double y, nuint modifiers, double time, nint window, IntPtr context,
        IntPtr text, IntPtr plain, byte repeated, ushort code);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateWindow(uint extended, string type, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr hwnd);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(IntPtr hwnd, uint message, nint first, nint second);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetSubMenu(IntPtr menu, int position);

    [LibraryImport("user32.dll")]
    private static partial int GetMenuItemCount(IntPtr menu);

    [LibraryImport("user32.dll")]
    private static partial uint GetMenuItemID(IntPtr menu, int position);
}
