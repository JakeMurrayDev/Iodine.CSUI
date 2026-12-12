using Iodine.CSUI;
using Iodine.CSUI.Apps.Signals;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The native app shell, checked from end to end in a real window: the menu bar as the OS holds it, chosen by the
/// OS's own calls and by a key press posted as the OS would, and quitting through it. Run on the main thread.
/// </summary>
static unsafe class ShellCheck
{
    static int s_failures;

    public static bool Run(TextSystem text)
    {
        s_failures = 0;
        var window = new PlatformWindow("Iodine shell check", 900, 600, text);
        var page = new SignalsServicesApp(window);
        int sdlKeyDowns = 0;
        window.Input += e =>
        {
            if (e is KeyDownEvent { Key: Key.N })
            {
                sdlKeyDowns++;
            }

            page.Dispatch(e);
        };
        window.Frame += () => page.Draw();
        page.Window.MenuBar = page.Menus("Iodine");
        Pump(5);

        if (OperatingSystem.IsMacOS())
        {
            MacDialogs(window);
        }

        if (OperatingSystem.IsMacOS())
        {
            MacMenus(window, page, () => sdlKeyDowns);
        }
        else
        {
            Console.WriteLine("menus: checked on macOS only; run the demo's services page to see them");
        }

        TrayCheck(page);
        if (OperatingSystem.IsMacOS())
        {
            MacDragParts();
        }

        page.Dispose();
        window.Dispose();
        Pump(2);
        Console.WriteLine(s_failures == 0 ? "shell check passed" : $"shell check: {s_failures} failed");
        return s_failures == 0;
    }

    static void Check(string what, bool ok, string detail = "")
    {
        if (!ok)
        {
            s_failures++;
        }

        Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  {what}{(detail.Length > 0 ? ": " + detail : "")}");
    }

    static void Pump(int passes)
    {
        for (int i = 0; i < passes; i++)
        {
            Platform.RunOnce(wait: false);
        }
    }

    /// <summary>Pump the loop until <paramref name="done"/> or about two seconds pass.</summary>
    static bool PumpUntil(Func<bool> done)
    {
        for (int i = 0; i < 200 && !done(); i++)
        {
            Platform.RunOnce(wait: false);
            Thread.Sleep(10);
        }
        return done();
    }

    static void MacDialogs(PlatformWindow window)
    {
        var folder = Path.Combine(Path.GetTempPath(), "iodine-shell-check-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try
        {
            // Save: the sheet opens on the window, offering the name given; Save gives its path.
            string expected = Path.Combine(folder, "picked.txt");
            var save = Dialogs.SaveFile([new FileFilter("Text", "txt")], expected, window, "Save the check");
            IntPtr sheet = 0;
            bool shown = PumpUntil(() => (sheet = ObjC.Send(window.NativeWindow, Sel("attachedSheet"))) != 0);
            Check("a save dialog opens as a sheet on its window", shown && !save.IsCompleted);
            if (!shown)
            {
                return;
            }

            ObjC.SendIntInt(window.NativeWindow, Sel("endSheet:returnCode:"), sheet, 1);   // NSModalResponseOK, as Save does
            PumpUntil(() => save.IsCompleted);
            Check("Save gives the path chosen, on the UI thread's next pass", save.IsCompletedSuccessfully
                && Path.GetFullPath(save.Result ?? "") == Path.GetFullPath(expected), save.IsCompletedSuccessfully ? save.Result ?? "null" : save.Status.ToString());
            PumpUntil(() => ObjC.Send(window.NativeWindow, Sel("attachedSheet")) == 0);

            // Given a folder, it starts there.
            save = Dialogs.SaveFile(location: folder, owner: window);
            shown = PumpUntil(() => (sheet = ObjC.Send(window.NativeWindow, Sel("attachedSheet"))) != 0);
            string? directory = shown ? ObjC.String(ObjC.Send(ObjC.Send(sheet, Sel("directoryURL")), Sel("path"))) : null;
            if (shown)
            {
                ObjC.SendIntInt(window.NativeWindow, Sel("endSheet:returnCode:"), sheet, 0);
            }

            PumpUntil(() => save.IsCompleted);
            Check("given a folder, Save starts in it", directory != null && Path.GetFullPath(directory).TrimEnd('/') == Path.GetFullPath(folder).TrimEnd('/')
                && save.IsCompletedSuccessfully && save.Result == null, directory ?? "no sheet");
            PumpUntil(() => ObjC.Send(window.NativeWindow, Sel("attachedSheet")) == 0);

            // Open, cancelled: null.
            var open = Dialogs.OpenFile([new FileFilter("Images", "png;jpg"), new FileFilter("Any file", "*")], folder, many: true, owner: window);
            shown = PumpUntil(() => (sheet = ObjC.Send(window.NativeWindow, Sel("attachedSheet"))) != 0);
            Check("an open dialog opens as a sheet", shown);
            if (!shown)
            {
                return;
            }

            nint multiple = ObjC.GetBool(sheet, Sel("allowsMultipleSelection"));
            ObjC.SendIntInt(window.NativeWindow, Sel("endSheet:returnCode:"), sheet, 0);   // NSModalResponseCancel
            PumpUntil(() => open.IsCompleted);
            Check("it takes several files, and Cancel gives null", multiple == 1 && open.IsCompletedSuccessfully && open.Result == null);
            PumpUntil(() => ObjC.Send(window.NativeWindow, Sel("attachedSheet")) == 0);

            bool threw = false;
            try { Dialogs.OpenFile([new FileFilter("Images", ".png")]); }
            catch (ArgumentException) { threw = true; }
            Check("a pattern with dots is refused before anything opens", threw);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    static void TrayCheck(SignalsServicesApp page)
    {
        var pixels = new byte[32 * 32 * 4];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                if ((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f) < 196) { int i = (y * 32 + x) * 4; pixels[i] = 40; pixels[i + 1] = 120; pixels[i + 2] = 220; pixels[i + 3] = 255; }
            }
        }

        var icon = ImageData.FromRgba(32, 32, pixels, premultiplied: true);
        int shown = 0;
        var paused = new Signal<bool>(false);
        var clicks = new Signal<int>(0);
        var menu = new NativeMenu("Tray",
            NativeMenuItem.Run("Show Board", () => shown++),
            NativeMenuItem.Press("New Card", "secondary-n"),
            NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pause", () => paused.Value = !paused.Value).Checked(() => paused.Value),
            NativeMenuItem.Run("Resume", () => paused.Value = false).Enabled(() => paused.Value),
            NativeMenuItem.Run("Count", () => clicks.Value++).Label(() => $"Clicked {clicks.Value}×"),
            NativeMenuItem.Of(new NativeMenu("More", NativeMenuItem.Run("Inside", () => shown += 10))),
            NativeMenuItem.Separator(),
            NativeMenuItem.Standard(MenuRole.Quit, "Quit"));
        Tray tray;
        try { tray = Tray.Create(icon, "Iodine shell check", menu, page.Window); }
        catch (InvalidOperationException e)
        {
            Check("a tray icon is created", false, e.Message);
            return;
        }
        using (tray)
        {
            Check("a tray icon is created with its entries", tray.EntryState("Show Board").Found && tray.EntryState("Quit").Found && tray.EntryState("Inside").Found);
            tray.Click("Show Board");
            tray.Click("Inside");
            Pump(2);
            Check("a run item runs, in a submenu too", shown == 11, shown.ToString());
            int before = page.CardCount;
            tray.Click("New Card");
            Pump(2);
            Check("a press item presses its keys in the target window", page.CardCount == before + 1, $"{before} → {page.CardCount}");
            int resumeAt = tray.EntryState("Resume").Index;
            Check("state is read as the entry is made", !tray.EntryState("Pause").Checked && !tray.EntryState("Resume").Enabled && tray.EntryState("Clicked 0×").Found);
            tray.Click("Pause");
            tray.Click("Clicked 0×");
            Pump(2);
            Check("entries follow the signals their state reads", tray.EntryState("Pause").Checked && tray.EntryState("Resume").Enabled && tray.EntryState("Clicked 1×").Found
                && tray.EntryState("Resume").Index == resumeAt,
                $"paused {paused.Peek()}, Pause checked {tray.EntryState("Pause").Checked}, Resume enabled {tray.EntryState("Resume").Enabled}, clicks {clicks.Peek()}, label found {tray.EntryState("Clicked 1×").Found}");
            tray.Click("Resume");   // made again on macOS: it still runs
            Pump(2);
            Check("an entry made again in its place still acts", !paused.Peek() && !tray.EntryState("Pause").Checked && !tray.EntryState("Resume").Enabled);
            tray.Tooltip = "changed";
            tray.SetIcon(icon);
        }
        Pump(2);
        paused.Value = false;   // its effects went with it: nothing to update, nothing thrown
        Pump(1);
        Check("a disposed tray is gone and stops following", tray.EntryState("Pause").Found == false);
    }

    /// <summary>
    /// What a drag out of the app hands AppKit, short of starting it: a real session follows the real pointer and
    /// would drop wherever it is, so the drag itself is tried by hand (a card from the demo's board to TextEdit).
    /// </summary>
    static void MacDragParts()
    {
        var pool = ObjC.PoolPush();
        try
        {
            string file = typeof(ShellCheck).Assembly.Location;
            var items = Iodine.CSUI.MacDrag.Items(DragData.Files(file), new ObjC.CGPoint(100, 100));
            var textItems = Iodine.CSUI.MacDrag.Items(DragData.Text("A card"), new ObjC.CGPoint(100, 100));
            IntPtr first = ObjC.SendInt(items, Sel("objectAtIndex:"), 0), text = ObjC.SendInt(textItems, Sel("objectAtIndex:"), 0);
            var url = ObjC.Send(first, Sel("item"));
            Check("a dragged file is an item writing its file URL, shown as its icon",
                ObjC.GetInt(items, Sel("count")) == 1 && ObjC.ClassName(url) is { } cls && cls.Contains("URL")
                && ObjC.String(ObjC.Send(url, Sel("path"))) == file && ObjC.Send(first, Sel("imageComponents")) != 0, ObjC.ClassName(url) ?? "");
            Check("dragged text is an item writing the string", ObjC.String(ObjC.Send(text, Sel("item"))) == "A card");
            var source = Iodine.CSUI.MacDrag.Source;
            Check("the drag's source answers what AppKit asks of an NSDraggingSource",
                Responds(source, "draggingSession:sourceOperationMaskForDraggingContext:") && Responds(source, "draggingSession:endedAtPoint:operation:")
                && ObjC.Send(source, Sel("conformsToProtocol:"), ObjC.Protocol("NSDraggingSource")) != 0);
        }
        finally { ObjC.PoolPop(pool); }

        static bool Responds(IntPtr o, string selector) => ObjC.Send(o, Sel("respondsToSelector:"), ObjC.Selector(selector)) != 0;
    }

    static IntPtr Sel(string s) => ObjC.Selector(s);
    static IntPtr App => ObjC.Send(ObjC.Class("NSApplication"), Sel("sharedApplication"));
    static string Title(IntPtr item) => ObjC.String(ObjC.Send(item, Sel("title"))) ?? "";
    static IntPtr Item(IntPtr menu, int i) => ObjC.SendInt(menu, Sel("itemAtIndex:"), i);
    static int Count(IntPtr menu) => (int)ObjC.GetInt(menu, Sel("numberOfItems"));

    static IntPtr Submenu(string title)
    {
        var main = ObjC.Send(App, Sel("mainMenu"));
        for (int i = 0; i < Count(main); i++)
        {
            var sub = ObjC.Send(Item(main, i), Sel("submenu"));
            if (sub != 0 && ObjC.String(ObjC.Send(sub, Sel("title"))) == title)
            {
                return sub;
            }
        }
        return 0;
    }

    static int IndexOf(IntPtr menu, string title)
    {
        for (int i = 0; i < Count(menu); i++)
        {
            if (Title(Item(menu, i)) == title)
            {
                return i;
            }
        }

        return -1;
    }

    static void MacMenus(PlatformWindow window, SignalsServicesApp page, Func<int> sdlKeyDowns)
    {
        var main = ObjC.Send(App, Sel("mainMenu"));
        Check("the window's bar is the application's main menu", main != 0 && main == CSUI.MacMenus.MainMenu);
        var titles = new List<string>();
        for (int i = 0; i < Count(main); i++)
        {
            titles.Add(ObjC.String(ObjC.Send(ObjC.Send(Item(main, i), Sel("submenu")), Sel("title"))) ?? "");
        }

        Check("its menus", titles.SequenceEqual(["Iodine", "File", "Edit", "View", "Window"]), string.Join(", ", titles));

        var file = Submenu("File");
        var newCard = Item(file, IndexOf(file, "New Card"));
        string key = ObjC.String(ObjC.Send(newCard, Sel("keyEquivalent"))) ?? "";
        nint mask = ObjC.GetInt(newCard, Sel("keyEquivalentModifierMask"));
        Check("New Card shows the keymap's ⌘N", key == "n" && mask == 1 << 20, $"\"{key}\" mask {mask:x}");
        var view = Submenu("View");
        var toggle = Item(view, IndexOf(view, "Switch Theme"));
        Check("Switch Theme, bound to a sequence, has no key equivalent", (ObjC.String(ObjC.Send(toggle, Sel("keyEquivalent"))) ?? "x") == "");
        var app = Submenu("Iodine");
        Check("the app menu has the standard items",
            IndexOf(app, "About Iodine") >= 0 && IndexOf(app, "Hide Iodine") >= 0 && IndexOf(app, "Quit Iodine") >= 0 && IndexOf(app, "Services") >= 0);
        Check("the Window menu is the one AppKit lists windows in", ObjC.Send(App, Sel("windowsMenu")) == Submenu("Window"));

        // Chosen as a click does: AppKit calls the item's action.
        int before = page.CardCount;
        ObjC.SendInt(file, Sel("performActionForItemAtIndex:"), IndexOf(file, "New Card"));
        Pump(2);
        Check("choosing New Card adds a card", page.CardCount == before + 1, $"{before} → {page.CardCount}");

        // Opening a menu validates its items: check marks follow the theme, enabled follows the handlers.
        Themes.Mode = ThemeMode.Dark;
        ObjC.Send(view, Sel("update"));
        nint dark = ObjC.GetInt(Item(view, IndexOf(view, "Dark Theme")), Sel("state"));
        nint light = ObjC.GetInt(Item(view, IndexOf(view, "Light Theme")), Sel("state"));
        Check("the theme items' check marks follow the theme", dark == 1 && light == 0, $"dark {dark}, light {light}");
        ObjC.SendInt(view, Sel("performActionForItemAtIndex:"), IndexOf(view, "Light Theme"));
        Pump(2);
        Check("choosing Light Theme dispatches its action", Themes.Mode == ThemeMode.Light);
        ObjC.Send(file, Sel("update"));
        Check("New Card is enabled: the page handles it", ObjC.GetBool(newCard, Sel("isEnabled")) != 0);

        // A key press as the OS delivers one: the menu's key equivalent and SDL may both see it; the page acts once.
        ObjC.SendBool(App, Sel("activateIgnoringOtherApps:"), 1);
        ObjC.Send(window.NativeWindow, Sel("makeKeyAndOrderFront:"), (IntPtr)0);
        Pump(5);
        before = page.CardCount;
        int keysBefore = sdlKeyDowns();
        Post(window, FlagsChanged, CommandFlag, "", 55);   // ⌘ goes down (kVK_Command)
        Post(window, KeyDown, CommandFlag, "n", 45);       // N (kVK_ANSI_N)
        Post(window, KeyUp, CommandFlag, "n", 45);
        Post(window, FlagsChanged, 0, "", 55);             // ⌘ comes up
        Pump(5);
        Check("⌘N pressed adds one card, not two", page.CardCount == before + 1,
            $"{before} → {page.CardCount}; SDL delivered the press {sdlKeyDowns() - keysBefore}×");

        // Quit, as the app menu's item does.
        ObjC.SendInt(app, Sel("performActionForItemAtIndex:"), IndexOf(app, "Quit Iodine"));
        Pump(3);
        Check("Quit asks the loop to end", Platform.QuitRequested);
    }

    const nuint KeyDown = 10, KeyUp = 11, FlagsChanged = 12, CommandFlag = 1 << 20;

    /// <summary>Post a key event to the window as the OS delivers one, to the front of AppKit's queue in order.</summary>
    static void Post(PlatformWindow window, nuint type, nuint flags, string characters, ushort keyCode)
    {
        var chars = ObjC.NewString(characters);
        nint number = ObjC.GetInt(window.NativeWindow, Sel("windowNumber"));
        var e = ObjC.KeyEvent(ObjC.Class("NSEvent"),
            Sel("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
            type, new ObjC.CGPoint(10, 10), flags, 0, number, 0, chars, chars, 0, keyCode);
        ObjC.Send(App, Sel("postEvent:atStart:"), e, 0);
        ObjC.Release(chars);
    }
}
