using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;
using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The native app shell, checked from end to end in a real window: the menu bar as the OS holds it, chosen by the
/// OS's own calls and by a key press posted as the OS would, quitting through it, and windows closing. Run on the main
/// thread.
/// </summary>
static unsafe partial class ShellCheck
{
    static int s_failures;

    public static bool Run(TextSystem text, string? only = null)
    {
        s_failures = 0;
        if (only is "windows" or "lifecycle" or "dialogs" or "clipboard" or "desktop" or "colors" or "views" or "openings")
        {
            if (only == "windows")
            {
                WindowOptionChecks(text);
            }
            else if (only == "lifecycle")
            {
                LifecycleChecks(text);
            }
            else if (only == "colors")
            {
                ColorChecks(text);
            }
            else if (only == "views")
            {
                ViewChecks(text);
            }
            else if (only == "openings")
            {
                OpeningChecks();
            }
            else if (OperatingSystem.IsWindows() && only == "clipboard")
            {
                WinClipboardCheck.Run(Pump, Check);
            }
            else if (only == "desktop")
            {
                if (OperatingSystem.IsWindows())
                {
                    WinDesktopCheck.Run(PumpUntil, Check);
                }
                else
                {
                    Console.WriteLine("desktop: checked on Windows only");
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                var shown = new PlatformWindow($"Iodine {only} check", 600, 400, text);
                Pump(5);
                if (only == "clipboard")
                {
                    MacClipboard(shown);
                }
                else
                {
                    MacDialogs(shown);
                }

                shown.Dispose();
                Pump(2);
            }

            Console.WriteLine(s_failures == 0 ? $"{only} check passed" : $"{only} check: {s_failures} failed");
            return s_failures == 0;
        }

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
            MacClipboard(window);
        }
        else if (OperatingSystem.IsWindows())
        {
            WinClipboardCheck.Run(Pump, Check);
            WinDesktopCheck.Run(PumpUntil, Check);
        }

        if (OperatingSystem.IsMacOS())
        {
            MacMenus(window, page, () => sdlKeyDowns);
        }
        else if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("menus: Linux has no menu bar of its own");
        }

        TrayCheck(page);
        if (OperatingSystem.IsMacOS())
        {
            MacDragParts();
        }

        page.Dispose();
        window.Dispose();
        Pump(2);
        WindowOptionChecks(text);
        ColorChecks(text);
        ViewChecks(text);
        OpeningChecks();
        LifecycleChecks(text);
        Console.WriteLine(s_failures == 0 ? "shell check passed" : $"shell check: {s_failures} failed");
        return s_failures == 0;
    }

    static void ViewChecks(TextSystem text)
    {
        if (OperatingSystem.IsMacOS())
        {
            MacViewsCheck.Run(text, Pump, PumpUntil, Check);
        }
        else
        {
            Console.WriteLine("views: checked on macOS only");
        }
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) <= 1;

    /// <summary>
    /// Windows closing and the app quitting: a closed window frees its renderer and turns secure entry off with no
    /// Dispose, handlers that dispose other windows leave the loop running, the last window's close button asks it
    /// first, and quitting asks every window, or the app's own handler.
    /// </summary>
    static void LifecycleChecks(TextSystem text)
    {
        Check("no window is open before the lifecycle checks", Platform.WindowCount == 0, $"{Platform.WindowCount} open");
        WakeFromAnotherThread();
        DesktopFingers(text);
        RealWindowFrames(text);
        ActivateChecks(text);
        ScreenChecks(text);
        int renderers = SceneRenderer.Live;
        var closes = Small("Closes", 0, text);
        Pump(2);
        Check("a window has a renderer of its own", SceneRenderer.Live == renderers + 1, $"{renderers} → {SceneRenderer.Live}");
        closes.StartTextInput(new Bounds(10, 10, 120, 20), 0, TextInputKind.Password);
        int secure = PlatformWindow.SecureKeyboards;
        closes.Close();
        Pump(2);
        Check("closing a window frees its renderer, with no Dispose", SceneRenderer.Live == renderers, $"{SceneRenderer.Live} live, {renderers} before");
        if (OperatingSystem.IsMacOS())
        {
            Check("closing a window whose password field had the keyboard turns secure entry off",
                secure == 1 && PlatformWindow.SecureKeyboards == 0, $"{secure} → {PlatformWindow.SecureKeyboards}");
        }

        var palette = Small("Palette", 0, text);
        var document = Small("Document", 1, text);
        document.Closed += palette.Dispose;
        Pump(2);
        document.Close();
        string thrown = Pumped(2);
        Check("a Closed handler that disposes another window leaves the loop running", thrown.Length == 0 && Platform.WindowCount == 0, thrown);

        var first = Small("First", 0, text);
        var second = Small("Second", 1, text);
        var third = Small("Third", 2, text);
        Pump(3);
        int thirdFrames = 0;
        second.Frame += first.Dispose;
        third.Frame += () => thirdFrames++;
        thrown = Pumped(1);
        Check("a window disposed in another's Frame doesn't cost a third its frame", thrown.Length == 0 && thirdFrames == 1, $"{thirdFrames} frames {thrown}");
        second.Dispose();
        third.Dispose();
        Pump(2);

        int asked = 0;
        var keeper = Small("Unsaved", 0, text);
        keeper.CloseRequested += () => asked++;
        Pump(3);
        if (OperatingSystem.IsMacOS())
        {
            ObjC.Send(keeper.NativeWindow, Sel("performClose:"), (IntPtr)0);
            bool running = StillRunningAfterASecond(keeper.Close);
            Check("the last window's close button asks its handler, and the app runs on while it says no",
                running && asked == 1, $"asked {asked}×, {(running ? "still running" : "Run returned")}");
            asked = 0;
            keeper = Small("Unsaved", 0, text);
            keeper.CloseRequested += () => asked++;
        }

        var saved = Small("Saved", 1, text);
        Pump(3);
        AskToQuit();
        int open = -1;
        bool kept = StillRunningAfterASecond(() =>
        {
            open = Platform.WindowCount;
            keeper.Close();
        });
        Check("quitting asks every window: one that says no keeps the app running, and the others close",
            kept && asked == 1 && open == 1 && !Platform.Quitting, $"asked {asked}×, {open} open, {(kept ? "still running" : "Run returned")}");

        int handled = 0, windowAsked = 0;
        Action handler = () =>
        {
            handled++;
            Platform.Quit();
        };
        Platform.QuitRequested += handler;
        var any = Small("Handled", 0, text);
        any.CloseRequested += () => windowAsked++;
        Pump(2);
        AskToQuit();
        Pump(3);
        Platform.QuitRequested -= handler;
        Check("with a QuitRequested handler, the handler decides and no window is asked",
            handled == 1 && windowAsked == 0 && Platform.Quitting && !any.IsClosing, $"handler {handled}×, window asked {windowAsked}×");
        any.Dispose();
        Pump(2);
        Check("every renderer the checks made is freed", SceneRenderer.Live == renderers, $"{SceneRenderer.Live} live, {renderers} before");
    }

    static PlatformWindow Small(string title, int slot, TextSystem text) =>
        new(new WindowOptions { Title = title, Size = new Size(240, 160), Position = new Point(60 + slot * 260, 120) }, text);

    /// <summary>Pump the loop, and say what it threw, if anything.</summary>
    static string Pumped(int passes)
    {
        try
        {
            Pump(passes);
            return "";
        }
        catch (Exception e)
        {
            return e.GetType().Name + ": " + e.Message;
        }
    }

    /// <summary>Ask to quit as the user does: the app menu's Quit on macOS, which AppKit sends SDL, or SDL's quit event elsewhere.</summary>
    static unsafe void AskToQuit()
    {
        if (OperatingSystem.IsMacOS())
        {
            ObjC.Send(App, Sel("terminate:"), (IntPtr)0);
            return;
        }

        SDL_Event e = default;
        e.type = (uint)SDL_EventType.SDL_EVENT_QUIT;
        SDL_PushEvent(&e);
    }

    /// <summary>
    /// A finger on a desktop's touch screen comes from SDL as itself and as the mouse. The mouse is what a window hears, so a tap
    /// presses once.
    /// </summary>
    static void DesktopFingers(TextSystem text)
    {
        var window = Small("Fingers", 0, text);
        Pump(2);
        int heard = 0;
        window.Input += e => heard += e is MouseDownEvent { Pointer: PointerKind.Touch } or MouseMoveEvent { Pointer: PointerKind.Touch } or MouseUpEvent { Pointer: PointerKind.Touch } ? 1 : 0;
        foreach (var type in new[] { SDL_EventType.SDL_EVENT_FINGER_DOWN, SDL_EventType.SDL_EVENT_FINGER_MOTION, SDL_EventType.SDL_EVENT_FINGER_UP })
        {
            SDL_Event e = default;
            e.tfinger.type = type;
            e.tfinger.fingerID = (SDL_FingerID)1;
            e.tfinger.windowID = SDL_GetWindowID(window.SdlWindow);
            (e.tfinger.x, e.tfinger.y) = (0.5f, 0.5f);
            SDL_PushEvent(&e);
        }

        Pump(2);
        Check("a finger on a desktop is heard as the mouse alone", heard == 0, $"{heard} events beside the mouse's");
        window.Dispose();
        Pump(2);
    }

    /// <summary>
    /// A real window's frames, with input posted from another thread as an app's would come: a wheel scroll, a row
    /// selected, every tenth label changed back and forth, or the counter, and the counter moving every frame. Once warm,
    /// nothing on the UI thread may allocate: not the loop, the input, the frame, nor taking a drawable and presenting it.
    /// The allocation gate drives its frames offscreen, so this is the part of the path it doesn't cover. Measured a
    /// second at a time, up to three times, keeping the least, as the gate does: another thread's large arrays are now
    /// and then counted on this one.
    /// </summary>
    static void RealWindowFrames(TextSystem text)
    {
        var window = new PlatformWindow(new WindowOptions { Title = "Iodine real-window frames", Size = new Size(960, 640) }, text);
        var app = new SignalsTableApp(window);
        app.Create(1000);
        int frames = 0;
        window.Frame += () =>
        {
            app.IncrementCounter();
            if (app.Draw())
            {
                frames++;
            }

            window.RequestFrame();
        };
        window.Input += app.Dispatch;
        window.RequestFrame();
        WarmUp(app);
        bool running = true;
        var poster = new Thread(() =>
        {
            var script = new Random(11);
            while (Volatile.Read(ref running))
            {
                Thread.Sleep(10 + script.Next(21));
                int kind = script.Next(4);
                int row = script.Next(20);
                float dy = script.Next(2) == 0 ? 120 : -120;
                Platform.Post(() =>
                {
                    switch (kind)
                    {
                        case 0: app.Dispatch(new ScrollWheelEvent(new Point(480, 400), new Point(0, dy), Precise: true)); break;
                        case 1: app.Select(row); break;
                        case 2: app.ToggleEvery10th(); break;
                        default: app.IncrementCounter(); break;
                    }
                });
            }
        }) { IsBackground = true };
        poster.Start();
        RunFor(TimeSpan.FromSeconds(1));
        long least = long.MaxValue;
        int counted = 0;
        for (int w = 0; w < 3 && least > 0; w++)
        {
            int from = frames;
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunFor(TimeSpan.FromSeconds(1));
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (bytes < least)
            {
                least = bytes;
                counted = frames - from;
            }
        }

        Volatile.Write(ref running, false);
        poster.Join();
        Pump(2);
        app.Dispose();
        window.Dispose();
        Pump(2);
        Check("a real window's frames, with input posted from another thread, allocate nothing on the UI thread",
            least == 0 && counted >= 30, $"{least} B over {counted} frames");
    }

    /// <summary>
    /// Do once what the input will do: select every row, change the labels both ways, and scroll to the end and back,
    /// drawing each step. The first time a row comes into view its glyphs go into the atlas and its words into the cache,
    /// which may grow; that is the first time, not the app in use.
    /// </summary>
    public static void WarmUp(SignalsTableApp app)
    {
        for (int r = 0; r < app.RowCount; r++)
        {
            app.Select(r);
            app.Draw();
        }

        app.ToggleEvery10th();
        app.Draw();
        app.ToggleEvery10th();
        app.Draw();
        for (int dir = -1; dir <= 1; dir += 2)
        {
            for (int i = 0; i < app.RowCount; i++)
            {
                app.Dispatch(new ScrollWheelEvent(new Point(480, 400), new Point(0, dir * 120), Precise: true));
                app.Draw();
            }
        }
    }

    /// <summary>
    /// Two windows. Opening a window doesn't take the keyboard from another app (run from a terminal, the check starts
    /// in the background), so the one opened last is activated first, and must get it. Activating the other then brings
    /// it in front and gives it the keyboard: as the OS holds it (the window with input focus, and on macOS AppKit's key
    /// window and the order of the app's windows) and as each window hears it (a focus event). A minimized window
    /// activated is shown again and takes the keyboard too.
    /// </summary>
    /// <remarks>
    /// macOS may keep another app in front while someone is using it: the app then never becomes active, and no window
    /// of it can have the keyboard. That is the OS's call, not a fault, so the check says so and checks what doesn't
    /// need the keyboard: the order of the app's windows, and a minimized window coming back. An active app whose
    /// activated window didn't get the keyboard is a fault. CI's runner has no one using it.
    /// </remarks>
    static void ActivateChecks(TextSystem text)
    {
        var back = Small("Back", 0, text);
        var front = Small("Front", 1, text);
        var heard = new List<string>();
        back.Input += e =>
        {
            if (e is WindowFocusEvent f)
            {
                heard.Add("back " + (f.Focused ? "took it" : "lost it"));
            }
        };
        front.Input += e =>
        {
            if (e is WindowFocusEvent f)
            {
                heard.Add("front " + (f.Focused ? "took it" : "lost it"));
            }
        };
        Pump(3);
        front.Activate();
        bool first = PumpUntil(() => front.IsActive && !back.IsActive);
        bool keyboard = first || !OperatingSystem.IsMacOS() || ObjC.GetBool(App, Sel("isActive")) == 1;
        if (keyboard)
        {
            Check("Activate gives a window the keyboard, from an app in the background too", first, $"front {front.IsActive}, back {back.IsActive}");
        }
        else
        {
            Console.WriteLine("note  macOS kept another app in front, as it may while someone uses it, so no window here can have the keyboard; the window order and a minimized window's return are still checked");
        }

        heard.Clear();
        back.Activate();
        bool took = !keyboard || PumpUntil(() => back.IsActive && !front.IsActive);
        string order = "";
        if (OperatingSystem.IsMacOS())
        {
            PumpUntil(() => MacOrder(back, front).Contains("back in front", StringComparison.Ordinal));
            order = MacOrder(back, front);
        }

        Check(keyboard ? "Activate brings the window behind to the front and gives it the keyboard" : "Activate brings the window behind to the front",
            took && (!OperatingSystem.IsMacOS() || order == (keyboard ? "key back, back in front of front" : "key neither, back in front of front")),
            $"back {back.IsActive}, front {front.IsActive} {order}");
        if (keyboard)
        {
            bool told = PumpUntil(() => heard.Contains("front lost it") && heard.Contains("back took it"));
            Check("the window that lost the keyboard hears it, and so does the one that took it", told, string.Join(", ", heard));
        }

        back.Minimize();
        bool minimized = PumpUntil(() => back.State == WindowState.Minimized);
        back.Activate();
        bool shown = PumpUntil(() => back.State == WindowState.Normal && (!keyboard || back.IsActive));
        Check(keyboard ? "Activate shows a minimized window again and gives it the keyboard" : "Activate shows a minimized window again",
            minimized && shown, $"minimized {minimized}, then {back.State}, active {back.IsActive}");
        back.Dispose();
        front.Dispose();
        Pump(2);
    }

    /// <summary>Which window AppKit holds as key, and which of the two is nearer the front in the app's window order.</summary>
    static string MacOrder(PlatformWindow back, PlatformWindow front)
    {
        var key = ObjC.Send(App, Sel("keyWindow"));
        var windows = ObjC.Send(App, Sel("orderedWindows"));
        int backAt = -1, frontAt = -1;
        for (nint i = 0, n = ObjC.GetInt(windows, Sel("count")); i < n; i++)
        {
            var w = ObjC.Send(windows, Sel("objectAtIndex:"), i);
            if (w == back.NativeWindow && backAt < 0)
            {
                backAt = (int)i;
            }
            else if (w == front.NativeWindow && frontAt < 0)
            {
                frontAt = (int)i;
            }
        }

        string keyName = key == back.NativeWindow ? "back" : key == front.NativeWindow ? "front" : "neither";
        string nearer = backAt >= 0 && (frontAt < 0 || backAt < frontAt) ? "back in front of front" : "front in front of back";
        return $"key {keyName}, {nearer}";
    }

    /// <summary>Run the loop for a time, allocating nothing itself: a <see cref="System.Diagnostics.Stopwatch"/> is an object.</summary>
    static void RunFor(TimeSpan time)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < time)
        {
            Platform.RunOnce(wait: true);
        }
    }

    /// <summary>
    /// With nothing to do, the loop sleeps for good. A wake asked for from another thread while it sleeps must reach it:
    /// the loop wakes by the time asked, not when something else happens to wake it (here a post three seconds on).
    /// </summary>
    static void WakeFromAnotherThread()
    {
        Pump(2);
        long asked = 0, due = 0;
        var asker = new Thread(() =>
        {
            Thread.Sleep(200);
            asked = Clock.Now;
            due = asked + System.Diagnostics.Stopwatch.Frequency * 3 / 10;
            Platform.WakeAt(due);
        }) { IsBackground = true };
        var backstop = new Thread(() =>
        {
            Thread.Sleep(3000);
            Platform.Post(static () => { });
        }) { IsBackground = true };
        asker.Start();
        backstop.Start();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while ((due == 0 || Clock.Now < due) && clock.ElapsedMilliseconds < 2900)
        {
            Platform.RunOnce(wait: true);
        }

        long woke = Clock.Now;
        asker.Join();
        double late = due == 0 ? double.NaN : (woke - due) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        Check("a wake asked for from another thread wakes the sleeping loop at its time", due != 0 && late >= -1 && late < 1000,
            $"{late:F0} ms after it was due");
        backstop.Join();
        Pump(2);
    }

    /// <summary>
    /// Run the loop as an app's Main does, and a second later note that it is still running and do <paramref name="then"/>,
    /// which should end it. False if <see cref="Platform.Run"/> returned before then.
    /// </summary>
    static bool StillRunningAfterASecond(Action then)
    {
        bool reached = false;
        var timer = new Thread(() =>
        {
            Thread.Sleep(1000);
            Platform.Post(() =>
            {
                reached = true;
                then();
            });
        }) { IsBackground = true };
        timer.Start();
        Platform.Run();
        bool still = reached;
        timer.Join();
        Pump(2);
        return still;
    }

    static void MacClipboard(PlatformWindow window)
    {
        var pasteboard = ObjC.Send(ObjC.Class("NSPasteboard"), Sel("generalPasteboard"));
        var saved = new List<List<(IntPtr Type, IntPtr Data)>>();
        var items = ObjC.Send(pasteboard, Sel("pasteboardItems"));
        for (nint i = 0, n = items == 0 ? 0 : ObjC.GetInt(items, Sel("count")); i < n; i++)
        {
            var item = ObjC.Send(items, Sel("objectAtIndex:"), i);
            var types = ObjC.Send(item, Sel("types"));
            var kept = new List<(IntPtr, IntPtr)>();
            for (nint t = 0, m = ObjC.GetInt(types, Sel("count")); t < m; t++)
            {
                var type = ObjC.Send(types, Sel("objectAtIndex:"), t);
                var data = ObjC.Send(item, Sel("dataForType:"), type);
                if (data != 0)
                {
                    kept.Add((ObjC.Send(type, Sel("retain")), ObjC.Send(data, Sel("retain"))));
                }
            }

            saved.Add(kept);
        }

        try
        {
            const string html = "<p><b>A card</b> to <i>do</i></p>";
            byte[] card = [1, 2, 3, 4];
            ((IClipboard)window).Set(ClipboardItem.Text("A card to do"), ClipboardItem.Html(html), new ClipboardItem("application/x-iodine-card", card));
            Pump(2);
            var types = ObjC.Send(pasteboard, Sel("types"));
            var names = new List<string>();
            for (nint t = 0, m = types == 0 ? 0 : ObjC.GetInt(types, Sel("count")); t < m; t++)
            {
                names.Add(ObjC.String(ObjC.Send(types, Sel("objectAtIndex:"), t)) ?? "");
            }

            string? plain = ObjC.String(ObjC.Send(pasteboard, Sel("stringForType:"), ObjC.NewString("public.utf8-plain-text")));
            string? asHtml = ObjC.String(ObjC.Send(pasteboard, Sel("stringForType:"), ObjC.NewString("public.html")));
            Check("text and HTML set together reach AppKit as its own types", plain == "A card to do" && asHtml == html, string.Join(", ", names));
            var formats = ((IClipboard)window).Formats;
            Check("the window reads back each kind it set, by MIME type",
                window.GetText() == "A card to do"
                && ((IClipboard)window).Get("text/html") is { } h && System.Text.Encoding.UTF8.GetString(h) == html
                && ((IClipboard)window).Get("application/x-iodine-card") is { } c && c.AsSpan().SequenceEqual(card)
                && formats.Contains("text/html") && formats.Contains("application/x-iodine-card"),
                string.Join(", ", formats));
            string file = Path.GetTempPath() + "a card.txt", listed = new Uri(file).AbsoluteUri;
            window.Set(ClipboardItem.Files(file));
            Pump(1);
            string? url = ObjC.String(ObjC.Send(pasteboard, Sel("stringForType:"), ObjC.NewString("public.file-url")));
            Check("files set reach AppKit as file URLs, as Finder pastes them", url == listed, url ?? "none");
            ObjC.Send(pasteboard, Sel("clearContents"));
            var copied = ObjC.Send(ObjC.Class("NSMutableArray"), Sel("array"));
            ObjC.Send(copied, Sel("addObject:"), ObjC.Send(ObjC.Class("NSURL"), Sel("URLWithString:"), ObjC.NewString(listed)));
            ObjC.Send(pasteboard, Sel("writeObjects:"), copied);
            var read = ((IClipboard)window).Get("text/uri-list") is { } list ? System.Text.Encoding.UTF8.GetString(list) : null;
            Check("files Finder copied are read as a list of them", read?.TrimEnd() == listed, read is null ? "none" : read.Replace("\0", "<0>", StringComparison.Ordinal));
            window.SetText("plain again");
            Pump(1);
            Check("text set alone replaces every kind", window.GetText() == "plain again" && ((IClipboard)window).Get("text/html") == null);
        }
        finally
        {
            ObjC.Send(pasteboard, Sel("clearContents"));
            var array = ObjC.Send(ObjC.Class("NSMutableArray"), Sel("array"));
            foreach (var kept in saved)
            {
                var item = ObjC.Send(ObjC.Send(ObjC.Class("NSPasteboardItem"), Sel("alloc")), Sel("init"));
                foreach (var (type, data) in kept)
                {
                    ObjC.Send(item, Sel("setData:forType:"), data, type);
                    ObjC.Release(type);
                    ObjC.Release(data);
                }

                ObjC.Send(array, Sel("addObject:"), item);
                ObjC.Release(item);
            }

            if (saved.Count > 0)
            {
                ObjC.Send(pasteboard, Sel("writeObjects:"), array);
            }
        }
    }

    static void WindowOptionChecks(TextSystem text)
    {
        var placed = new PlatformWindow(new WindowOptions
        {
            Title = "Placed", Size = new Size(640, 400), MinimumSize = new Size(400, 300), MaximumSize = new Size(1000, 800),
            Position = new Point(120, 140), Resizable = false, AlwaysOnTop = true,
        }, text);
        Pump(3);
        Check("a window opens at the size and place asked, its limits set",
            Near(placed.Size.Width, 640) && Near(placed.Size.Height, 400) && Near(placed.Position.X, 120) && Near(placed.Position.Y, 140)
            && !placed.Resizable && placed.AlwaysOnTop && placed.MinimumSize == new Size(400, 300),
            $"{placed.Size} at {placed.Position}, resizable {placed.Resizable}, on top {placed.AlwaysOnTop}");
        int moved = 0, changed = 0;
        placed.Moved += () => moved++;
        placed.StateChanged += () => changed++;
        placed.Size = new Size(200, 100);
        PumpUntil(() => placed.Size.Width != 640);
        Check("a size under the minimum is held at it", Near(placed.Size.Width, 400) && Near(placed.Size.Height, 300), placed.Size.ToString());
        placed.Size = new Size(640, 400);
        placed.Position = new Point(160, 180);
        PumpUntil(() => moved > 0);
        Check("moving it raises Moved and moves its placement", moved > 0 && Near(placed.Placement.Position.X, 160) && Near(placed.Placement.Position.Y, 180),
            $"{moved}×, {placed.Placement}");
        placed.Resizable = true;
        placed.AlwaysOnTop = false;
        Check("resizability and staying on top change", placed.Resizable && !placed.AlwaysOnTop);
        placed.State = WindowState.Maximized;
        PumpUntil(() => placed.State == WindowState.Maximized && changed > 0);
        Check("maximized, it says so, and its placement keeps the size it had", placed.State == WindowState.Maximized && changed > 0
            && placed.Placement.State == WindowState.Maximized && Near(placed.Placement.Size.Width, 640) && Near(placed.Placement.Size.Height, 400),
            $"{placed.State}, {changed}×, {placed.Placement}");
        placed.State = WindowState.Normal;
        PumpUntil(() => placed.State == WindowState.Normal && Near(placed.Size.Width, 640));
        Check("restored, it is back at its size", placed.State == WindowState.Normal && Near(placed.Size.Width, 640) && Near(placed.Size.Height, 400), placed.Size.ToString());
        placed.Dispose();
        Pump(2);

        var hidden = new PlatformWindow(new WindowOptions { Title = "Hidden title bar", Size = new Size(600, 360), TitleBar = TitleBarStyle.Hidden }, text);
        Node bar = default, button = default;
        var page = SignalWindow.Mount(hidden, () => Div().SizeFull().FlexCol().Children(
            bar = Div().H(40).FlexRow().ItemsCenter().Pl(80).WindowDrag().Children(
                Text("Title"),
                button = Div().W(60).H(24).OnClick(_ => { }).Child(Text("Go"))),
            Div().Flex1()));
        hidden.Frame += () => page.Draw();
        Pump(3);
        if (OperatingSystem.IsMacOS())
        {
            var controls = hidden.WindowControls;
            Check("with a hidden title bar the content runs under it, the window the size asked, and SDL measures it so",
                hidden.NativeFullSizeContent && Near(hidden.Size.Width, 600) && Near(hidden.Size.Height, 360) && hidden.SdlWindowSize == hidden.Size,
                $"{hidden.Size}, SDL {hidden.SdlWindowSize}");
            Check("the window's buttons sit over the content's top-left corner",
                controls is { } c && c.Origin.X > 0 && c.Origin.X < 30 && c.Origin.Y >= 0 && c.Origin.Y < 20 && c.Size.Width > 40 && c.Size.Width < 90,
                controls?.ToString() ?? "none");
            hidden.Resizable = false;
            Pump(2);
            Check("taking resizing away keeps the title bar hidden and the size, as SDL measures it too",
                hidden.NativeFullSizeContent && Near(hidden.Size.Width, 600) && Near(hidden.Size.Height, 360) && hidden.SdlWindowSize == hidden.Size,
                $"{hidden.Size}, SDL {hidden.SdlWindowSize}");
            hidden.Resizable = true;
        }

        var b = button.WindowPosition;
        Point onBar = new(300, 30), onButton = new(b.X + 10, b.Y + 10), below = new(300, 200);
        Check("a press on the title bar drags the window, one on its button and one below it don't",
            hidden.HitTestAt(onBar) == 1 && hidden.HitTestAt(onButton) == 0 && hidden.HitTestAt(below) == 0,
            $"{hidden.HitTestAt(onBar)} {hidden.HitTestAt(onButton)} {hidden.HitTestAt(below)} at {hidden.ScaleFactor}×");
        page.Dispose();
        hidden.Dispose();
        Pump(2);

        AppearanceChecks(text);
        var clear = new PlatformWindow(new WindowOptions { Title = "Transparent", Size = new Size(300, 200), Background = WindowBackground.Transparent }, text);
        var glass = new PlatformWindow(new WindowOptions { Title = "Material", Size = new Size(300, 200), Background = WindowBackground.Material }, text);
        Pump(3);
        if (OperatingSystem.IsMacOS())
        {
            Check("a transparent window isn't opaque, and its surface keeps alpha",
                clear.NativeTransparent && clear.AlphaMode != Silk.NET.WebGPU.CompositeAlphaMode.Auto && clear.AlphaMode != Silk.NET.WebGPU.CompositeAlphaMode.Opaque && !clear.NativeMaterial,
                clear.AlphaMode.ToString());
            Check("a window of material has the material behind its drawing", glass.NativeTransparent && glass.NativeMaterial);
        }

        clear.Dispose();
        glass.Dispose();
        Pump(2);

        var frosted = new PlatformWindow(new WindowOptions { Title = "Backdrop", Size = new Size(300, 200) }, text);
        int drawn = 0;
        var blurred = SignalWindow.Mount(frosted, () => Div().SizeFull().Bg(Rgba.Hex(0x2060C0)).Children(
            Div().Absolute().Left(20).Top(20).Size(80).Bg(Rgba.Hex(0xF0A020)),
            Div().Absolute().Left(40).Top(40).W(200).H(100).Rounded(12).BackdropBlur(12).Bg(Rgba.White.WithAlpha(0.2f))));
        frosted.Frame += () =>
        {
            blurred.Draw();
            drawn++;
        };
        Pump(3);
        blurred.InvalidatePaint();
        frosted.RequestFrame();
        Pump(3);
        Check("a backdrop blur makes the window's surface one it can copy from, and it goes on drawing",
            frosted.SurfaceCopyable && drawn >= 2 && blurred.LastStats.DrawCalls >= 3, $"{drawn} frames, {blurred.LastStats.DrawCalls} draw calls");
        blurred.Dispose();
        frosted.Dispose();
        Pump(2);
        DeviceLossCheck(text);
    }

    /// <summary>Two windows on one context lose its device: the next frames get a new one, and both draw again on it.</summary>
    static void DeviceLossCheck(TextSystem text)
    {
        var one = new PlatformWindow(new WindowOptions { Title = "Device lost", Size = new Size(300, 200) }, text);
        var two = new PlatformWindow(new WindowOptions { Title = "Same device", Size = new Size(300, 200), Background = WindowBackground.Transparent }, text);
        var first = SignalWindow.Mount(one, () => Div().SizeFull().Bg(Rgba.Hex(0x2060C0)).P(20).Child(Text("One")));
        var second = SignalWindow.Mount(two, () => Div().SizeFull().Bg(Rgba.Hex(0xC06020).WithAlpha(0.8f)).P(20).Child(Text("Two")));
        int recovered = 0, losses = 0, drewOne = 0, drewTwo = 0;
        one.Frame += () =>
        {
            if (first.Draw() && recovered > 0 && first.LastStats.DrawCalls > 0)
            {
                drewOne++;
            }
        };
        two.Frame += () =>
        {
            if (second.Draw() && recovered > 0 && second.LastStats.DrawCalls > 0)
            {
                drewTwo++;
            }
        };
        Pump(3);
        var gpu = one.Gpu;
        gpu.DeviceLost += _ => losses++;
        gpu.Recovered += () => recovered++;
        var message = "Device lost for the shell check"u8;
        fixed (byte* bytes = message)
        {
            GpuContext.LostEntry(Silk.NET.WebGPU.DeviceLostReason.Unknown, bytes, (void*)gpu.CallbackId);
        }

        one.RequestFrame();
        two.RequestFrame();
        PumpUntil(() => drewOne > 0 && drewTwo > 0);
        Check("a lost device is replaced at the next frame, and both windows on it draw again with nothing asked of the app",
            two.Gpu == gpu && losses == 1 && recovered == 1 && !gpu.IsLost && drewOne > 0 && drewTwo > 0,
            $"{losses} lost, {recovered} recovered, frames drawn after: {drewOne} and {drewTwo}");
        Check("once both have made their renderers again, the old device is released", gpu.RetiredDevices == 0, $"{gpu.RetiredDevices} held");
        if (!OperatingSystem.IsMacOS())
        {
            Check("on Vulkan each window makes its surface again for the new device rather than moving its swapchain",
                one.SurfacesMade == 1 && two.SurfacesMade == 1, $"{one.SurfacesMade} and {two.SurfacesMade}");
        }

        first.Dispose();
        second.Dispose();
        one.Dispose();
        two.Dispose();
        Pump(2);
        Check("both windows close after the recovery", Platform.WindowCount == 0, $"{Platform.WindowCount} open");
    }

    /// <summary>What AppKit draws of a window is light or dark as the app chose, from its first frame, and the app's choice isn't taken for the system's.</summary>
    static void AppearanceChecks(TextSystem text)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var mode = Themes.Mode;
        var system = Platform.Theme;
        bool dark = system == SystemTheme.Dark;
        foreach (var style in new[] { TitleBarStyle.Standard, TitleBarStyle.Hidden })
        {
            foreach (var chosen in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Themes.Mode = chosen;
                var window = new PlatformWindow(new WindowOptions { Title = $"{chosen}, {style}", Size = new Size(420, 160), TitleBar = style }, text);
                var opened = window.NativeAppearance;
                var page = SignalWindow.Mount(window, static () => Div().SizeFull());
                window.Frame += () => page.Draw();
                Pump(3);
                Check($"a window with a {style} title bar opened in {chosen} mode is {chosen} before its first frame, and after it",
                    opened == (chosen == ThemeMode.Dark, true) && window.NativeAppearance == opened, $"{opened}, {window.NativeAppearance}");
                Themes.Mode = chosen == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
                Pump(3);
                Check("open already, it changes with the mode, and the system's own mode stays what it was",
                    window.NativeAppearance == (chosen != ThemeMode.Dark, true) && Platform.Theme == system && Themes.System == system,
                    $"{window.NativeAppearance}, system {Platform.Theme}, {Themes.System}");
                Themes.Mode = ThemeMode.System;
                Pump(3);
                Check("left to the system, it is as the system is and has no say of its own", window.NativeAppearance == (dark, false), window.NativeAppearance.ToString());
                page.Dispose();
                window.Dispose();
                Pump(2);
            }
        }

        Themes.Mode = mode;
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

    /// <summary>
    /// A dialog given no owner: whether the call returns before the person chooses. Another thread ends AppKit's modal
    /// loop after a second and a half if the call is still in it, so the check can't hang.
    /// </summary>
    static void OwnerlessDialog(string folder)
    {
        int returned = 0;
        var app = App;
        var ender = new Thread(() =>
        {
            Thread.Sleep(1500);
            if (Volatile.Read(ref returned) == 0)
            {
                ObjC.Send(app, Sel("performSelectorOnMainThread:withObject:waitUntilDone:"), Sel("abortModal"), 0, 0);
            }
        }) { IsBackground = true };
        var backstop = new Thread(() =>
        {
            Thread.Sleep(10_000);
            if (Volatile.Read(ref returned) == 0)
            {
                Console.WriteLine("FAIL  a dialog with no owner: its modal loop didn't end");
                Environment.Exit(1);
            }
        }) { IsBackground = true };
        ender.Start();
        backstop.Start();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lone = Dialogs.OpenFile(location: folder);
        long took = clock.ElapsedMilliseconds;
        Volatile.Write(ref returned, 1);
        ender.Join();
        if (!lone.IsCompleted)
        {
            var windows = ObjC.Send(app, Sel("windows"));
            for (nint i = 0, n = ObjC.GetInt(windows, Sel("count")); i < n; i++)
            {
                var w = ObjC.Send(windows, Sel("objectAtIndex:"), i);
                if ((byte)ObjC.GetInt(w, Sel("isKindOfClass:"), ObjC.Class("NSSavePanel")) == 1)
                {
                    ObjC.Send(w, Sel("cancel:"), 0);
                }
            }
        }

        PumpUntil(() => lone.IsCompleted);
        Console.WriteLine($"note  a dialog with no owner returned after {took} ms, {(took >= 1000 ? "once its modal loop was ended" : "before anyone chose")}");
        Check("a dialog with no owner runs app-modal: the call returns once it closes, as the docs say", took >= 1000 && lone.IsCompletedSuccessfully && lone.Result == null,
            $"{took} ms, {lone.Status}");
    }

    static void MacDialogs(PlatformWindow window)
    {
        var folder = Path.Combine(Path.GetTempPath(), "iodine-shell-check-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        try
        {
            string expected = Path.Combine(folder, "picked.txt");
            var save = Dialogs.SaveFile([new FileFilter("Text", "txt")], expected, window, "Save the check");
            IntPtr sheet = 0;
            bool shown = PumpUntil(() => (sheet = ObjC.Send(window.NativeWindow, Sel("attachedSheet"))) != 0);
            Check("a save dialog opens as a sheet on its window", shown && !save.IsCompleted);
            if (!shown)
            {
                return;
            }

            ObjC.SendIntInt(window.NativeWindow, Sel("endSheet:returnCode:"), sheet, 1);
            PumpUntil(() => save.IsCompleted);
            Check("Save gives the path chosen, on the UI thread's next pass", save.IsCompletedSuccessfully
                && Path.GetFullPath(save.Result ?? "") == Path.GetFullPath(expected), save.IsCompletedSuccessfully ? save.Result ?? "null" : save.Status.ToString());
            PumpUntil(() => ObjC.Send(window.NativeWindow, Sel("attachedSheet")) == 0);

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

            var open = Dialogs.OpenFile([new FileFilter("Images", "png;jpg"), new FileFilter("Any file", "*")], folder, many: true, owner: window);
            shown = PumpUntil(() => (sheet = ObjC.Send(window.NativeWindow, Sel("attachedSheet"))) != 0);
            Check("an open dialog opens as a sheet", shown);
            if (!shown)
            {
                return;
            }

            nint multiple = ObjC.GetBool(sheet, Sel("allowsMultipleSelection"));
            ObjC.SendIntInt(window.NativeWindow, Sel("endSheet:returnCode:"), sheet, 0);
            PumpUntil(() => open.IsCompleted);
            Check("it takes several files, and Cancel gives null", multiple == 1 && open.IsCompletedSuccessfully && open.Result == null);
            PumpUntil(() => ObjC.Send(window.NativeWindow, Sel("attachedSheet")) == 0);

            bool threw = false;
            try { Dialogs.OpenFile([new FileFilter("Images", ".png")]); }
            catch (ArgumentException) { threw = true; }
            Check("a pattern with dots is refused before anything opens", threw);

            OwnerlessDialog(folder);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Submenus made as they open: a tray's, which follows the signals its function reads, and the macOS bar's, which a key pressed doesn't make.</summary>
    static void OpeningChecks()
    {
        Platform.Start();
        var pixels = new byte[32 * 32 * 4];
        Array.Fill(pixels, (byte)255);
        var names = new Signal<string[]>(["a", "b"]);
        var more = new Signal<bool>(false);
        var opened = new List<string>();
        int made = 0;
        var menu = new NativeMenu("Tray",
            NativeMenuItem.Of("Open Recent", () =>
            {
                made++;
                return names.Value.Length == 0 ? null : new NativeMenu("",
                [
                    .. names.Value.Select(name => NativeMenuItem.Run("Repo " + name, () => opened.Add(name))),
                    NativeMenuItem.Of("More", () => new NativeMenu("", NativeMenuItem.Run(more.Value ? "Much more" : "Inside", () => opened.Add("inside")).Enabled(() => more.Value))),
                ]);
            }),
            NativeMenuItem.Run("After", () => opened.Add("after")));
        Tray tray;
        try { tray = Tray.Create(ImageData.FromRgba(32, 32, pixels, premultiplied: true), "Iodine submenu check", menu); }
        catch (InvalidOperationException e)
        {
            Check("a tray icon is created", false, e.Message);
            return;
        }

        using (tray)
        {
            Check("a tray's submenu is made at once", made == 1 && tray.EntryState("Repo a").Found && tray.EntryState("Repo b").Index == 1 && tray.EntryState("Inside").Found, $"made {made}");
            names.Value = ["c"];
            Pump(1);
            Check("and again when a signal its function reads changes, in place of what it was",
                made == 2 && !tray.EntryState("Repo a").Found && !tray.EntryState("Repo b").Found && tray.EntryState("Repo c").Index == 0 && tray.EntryState("Inside").Found && tray.EntryState("After").Index == 1, $"made {made}");
            more.Value = true;
            Pump(1);
            Check("one inside it is made again alone", made == 2 && !tray.EntryState("Inside").Found && tray.EntryState("Much more") is { Found: true, Enabled: true }, $"made {made}");
            tray.Click("Repo c");
            tray.Click("Much more");
            tray.Click("After");
            Pump(2);
            Check("its items act", opened.SequenceEqual(["c", "inside", "after"]), string.Join(", ", opened));
            names.Value = [];
            Pump(1);
            Check("with nothing in it, it is empty", made == 3 && !tray.EntryState("Repo c").Found && !tray.EntryState("Much more").Found && tray.EntryState("After").Found, $"made {made}");
        }

        names.Value = ["d"];
        Pump(1);
        Check("a disposed tray makes none", made == 3, $"made {made}");
        if (OperatingSystem.IsMacOS())
        {
            MacOpening();
        }
    }

    static void MacOpening()
    {
        int made = 0, saved = 0;
        using var page = new TestWindow(static () => Div().SizeFull());
        page.Window.Keymap = new Keymap().Bind("cmd-j", new OpenRecent());
        var main = CSUI.MacMenus.Build(page.Window, new NativeMenuBar(new NativeMenu("File",
            NativeMenuItem.Of("Open Recent", () => { made++; return new NativeMenu("", NativeMenuItem.For("Repo", new OpenRecent())); }),
            NativeMenuItem.Run("Save", () => saved++).Shortcut("cmd-e"))), out _, out _);
        bool took = (byte)ObjC.Send(main, Sel("performKeyEquivalent:"), KeyPress("j", 38)) != 0;
        Check("a key bound to an item in a submenu made as it opens goes on to the window, and makes no submenu", !took && made == 0, $"taken {took}, made {made}");
        took = (byte)ObjC.Send(main, Sel("performKeyEquivalent:"), KeyPress("e", 14)) != 0;
        Check("another item's key still works", took && saved == 1, $"taken {took}, saved {saved}");
        CSUI.MacMenus.Forget(page.Window);
        ObjC.Release(main);

        static IntPtr KeyPress(string characters, ushort keyCode)
        {
            var chars = ObjC.NewString(characters);
            var e = ObjC.KeyEvent(ObjC.Class("NSEvent"),
                Sel("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                KeyDown, new ObjC.CGPoint(10, 10), CommandFlag, 0, 0, 0, chars, chars, 0, keyCode);
            ObjC.Release(chars);
            return e;
        }
    }

    sealed record OpenRecent;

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
            tray.Click("Resume");
            Pump(2);
            Check("an entry made again in its place still acts", !paused.Peek() && !tray.EntryState("Pause").Checked && !tray.EntryState("Resume").Enabled);
            tray.Tooltip = "changed";
            tray.SetIcon(icon);
        }
        Pump(2);
        paused.Value = false;
        Pump(1);
        Check("a disposed tray is gone and stops following", tray.EntryState("Pause").Found == false);
    }

    /// <summary>
    /// What a drag out of the app hands AppKit, short of starting it: a real session follows the real pointer and
    /// would drop wherever it is, so the drag itself is tried by hand (a card from the services board to TextEdit).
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

        int before = page.CardCount;
        ObjC.SendInt(file, Sel("performActionForItemAtIndex:"), IndexOf(file, "New Card"));
        Pump(2);
        Check("choosing New Card adds a card", page.CardCount == before + 1, $"{before} → {page.CardCount}");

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

        ObjC.SendBool(App, Sel("activateIgnoringOtherApps:"), 1);
        ObjC.Send(window.NativeWindow, Sel("makeKeyAndOrderFront:"), (IntPtr)0);
        Pump(5);
        before = page.CardCount;
        int keysBefore = sdlKeyDowns();
        Post(window, FlagsChanged, CommandFlag, "", 55);
        Post(window, KeyDown, CommandFlag, "n", 45);
        Post(window, KeyUp, CommandFlag, "n", 45);
        Post(window, FlagsChanged, 0, "", 55);
        Pump(5);
        Check("⌘N pressed adds one card, not two", page.CardCount == before + 1,
            $"{before} → {page.CardCount}; SDL delivered the press {sdlKeyDowns() - keysBefore}×");

        int quits = 0;
        Action quit = () => quits++;
        Platform.QuitRequested += quit;
        ObjC.SendInt(app, Sel("performActionForItemAtIndex:"), IndexOf(app, "Quit Iodine"));
        Pump(3);
        Platform.QuitRequested -= quit;
        Check("Quit asks the app's QuitRequested handler, and the window stays", quits == 1 && !window.IsClosing && !Platform.Quitting, $"{quits}×");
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
