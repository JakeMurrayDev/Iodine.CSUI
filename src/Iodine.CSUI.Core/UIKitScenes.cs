using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// The scenes of the app on iOS, each of which is a window to the person: opened, tiled and closed as the system has it. SDL's
/// scene delegate starts the app in the first. What it has to say of the others is said here: whose window goes in which, which
/// of them are seen, and what the system wants opened in each.
/// </summary>
/// <remarks>
/// The methods are put on SDL's own class, which any scene's delegate is of whatever the app's Info.plist says, as a category
/// would be in Objective-C. If a later SDL has no such class, one window works as it does without this.
/// </remarks>
internal static unsafe partial class UIKitScenes
{
    const string Runtime = "/usr/lib/libobjc.A.dylib", Delegate = "SDLUIKitSceneDelegate";
    const string ExternalRole = "UIWindowSceneSessionRoleExternalDisplay";

    /// <summary>The type of the activity a scene is asked for with, and what the framework calls its values there and in a session.</summary>
    const string Activity = "dev.iodine.window", Ticket = "IodineTicket", Key = "IodineRestoreKey";

    [StructLayout(LayoutKind.Sequential)]
    readonly struct CGSize(double width, double height)
    {
        public readonly double Width = width, Height = height;
    }

    [LibraryImport(Runtime, EntryPoint = "class_replaceMethod")] private static partial IntPtr ReplaceMethod(IntPtr cls, IntPtr selector, IntPtr imp, byte* types);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SetSize(IntPtr receiver, IntPtr selector, CGSize size);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial CGSize GetSize(IntPtr receiver, IntPtr selector);

    /// <summary>What this run of the app's tickets begin with: the system may start the app with one of the last run's.</summary>
    static readonly string s_run = Guid.NewGuid().ToString("N") + ":";

    /// <summary>What a window is asked for its parts with.</summary>
    internal static readonly IntPtr RootViewController = ObjC.Selector("rootViewController"), View = ObjC.Selector("view"), WindowScene = ObjC.Selector("windowScene");

    static readonly SceneBook<PlatformWindow> s_book = new();
    static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void> s_start;
    static SceneBook<PlatformWindow>.Place? s_launch;
    static (IntPtr Registration, IntPtr Controller) s_display;

    /// <summary>Follows the app's scenes. It is called before UIKit starts, which makes the first one's delegate.</summary>
    public static void Follow()
    {
        var cls = ObjC.Class(Delegate);
        if (cls == 0)
        {
            Diagnostics.Report(DiagnosticOrigin.Platform, "SDL has no scene delegate by the name the framework knows, so the app has one window.");
            return;
        }

        s_start = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)Replace(cls, "scene:willConnectToSession:options:",
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&Connecting, "v@:@@@");
        Replace(cls, "sceneWillEnterForeground:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Shown, "v@:@");
        Replace(cls, "sceneDidEnterBackground:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Hidden, "v@:@");
        Replace(cls, "sceneDidBecomeActive:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Activated, "v@:@");
        Replace(cls, "sceneWillResignActive:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Nothing, "v@:@");
        Replace(cls, "sceneDidDisconnect:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Disconnected, "v@:@");
        Replace(cls, "scene:openURLContexts:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&OpenURLs, "v@:@@");
        Replace(cls, "scene:continueUserActivity:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Continue, "v@:@@");
        Replace(cls, "handleURL:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&OpenAtStart, "v@:@");
        Replace(cls, "application:didDiscardSceneSessions:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Discarded, "v@:@@");
    }

    static IntPtr Replace(IntPtr cls, string selector, IntPtr imp, string types)
    {
        fixed (byte* t = Encoding.UTF8.GetBytes(types + "\0"))
        {
            return ReplaceMethod(cls, ObjC.Selector(selector), imp, t);
        }
    }

    /// <summary>Whether the system opens several windows for the app: on an iPad, unless the app's Info.plist says otherwise.</summary>
    public static bool AreMany => s_start != null && ObjC.GetBool(Application, ObjC.Selector("supportsMultipleScenes")) != 0;

    /// <summary>Whether the app goes on without a window, as the person may open one again.</summary>
    public static bool MayOpen => Platform.HearsWindowRequests && (AreMany || s_book.NextFree() is not null);

    static IntPtr Application => ObjC.Send(ObjC.Class("UIApplication"), "sharedApplication");

    /// <summary>Finds the scene a new window opens in.</summary>
    /// <param name="options">The window's options.</param>
    /// <param name="waits"><see langword="true"/> if there is none yet and the window has to ask for one or wait for a display.</param>
    /// <returns>The scene's place, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">The device shows one window of an app, and one is open.</exception>
    public static SceneBook<PlatformWindow>.Place? PlaceFor(WindowOptions options, out bool waits)
    {
        var place = s_book.For(options.RestoreKey, options.ExternalDisplay);
        bool many = AreMany;
        waits = place is null && (options.ExternalDisplay || many);
        if (place is null && !waits && Platform.WindowCount > 0)
        {
            throw new InvalidOperationException("Iodine: This device shows one window of the app at a time, and one is open. "
                + "Ask Platform.SupportsMultipleWindows before opening another.");
        }

        return place;
    }

    /// <summary>A window has opened: it goes in its place, or a scene is asked for.</summary>
    public static void Settle(PlatformWindow window, SceneBook<PlatformWindow>.Place? place, WindowOptions options, bool waits)
    {
        if (place is not null)
        {
            bool reused = place.IsLeaving;
            s_book.Put(window, place);
            window.Enter(place);
            if (reused)
            {
                Write(place);
            }

            Look(place.Scene);
            Deliver(place);
        }
        else if (waits)
        {
            if (options.ExternalDisplay)
            {
                s_book.Wait(window, isExternal: true);
            }
            else
            {
                Ask(window);
            }
        }

        AskForDisplay();
    }

    /// <summary>Remembers with a window's scene what the app calls what it shows. The system gives it back with the scene.</summary>
    public static void Remember(PlatformWindow window)
    {
        if (s_book.Of(window) is { } place && place.Key != window.RestoreKey)
        {
            place.Key = window.RestoreKey;
            Write(place);
        }
    }

    static void Write(SceneBook<PlatformWindow>.Place place)
    {
        var pool = ObjC.PoolPush();
        try
        {
            ObjC.Send(Session(place), ObjC.Selector("setUserInfo:"), place.Key is { } key ? Dictionary(Key, key) : 0);
        }
        finally { ObjC.PoolPop(pool); }
    }

    static IntPtr Dictionary(string key, string value) =>
        ObjC.Send(ObjC.Class("NSDictionary"), ObjC.Selector("dictionaryWithObject:forKey:"), ObjC.NSString(value), ObjC.NSString(key));

    /// <summary>
    /// Asks the system for a scene: the one that had what the window shows, if the person hasn't closed it and no other window
    /// has it, or a new one.
    /// </summary>
    static void Ask(PlatformWindow window)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var session = window.RestoreKey is { } key ? Kept(key) : 0;
            int ticket = s_book.Wait(window, isExternal: false, session == 0 ? null : IdOf(session));
            var activity = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("NSUserActivity"), "alloc"), ObjC.Selector("initWithActivityType:"), ObjC.NSString(Activity)), "autorelease");
            ObjC.Send(activity, ObjC.Selector("setUserInfo:"), Dictionary(Ticket, s_run + ticket.ToString(CultureInfo.InvariantCulture)));
            using var refused = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Refused, window);
            Activate(session, activity, refused.Pointer);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Brings a window's scene forward.</summary>
    public static void Activate(PlatformWindow window)
    {
        if (s_book.Of(window) is { IsExternal: false } place)
        {
            s_book.Coming = window;
            var pool = ObjC.PoolPush();
            try { Activate(Session(place), 0, 0); }
            finally { ObjC.PoolPop(pool); }
        }
    }

    static void Activate(IntPtr session, IntPtr activity, IntPtr refused)
    {
        var options = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("UISceneActivationRequestOptions"), "alloc"), "init"), "autorelease");
        if (Platform.FrontWindow is { } front && s_book.Of(front) is { Scene: not 0 } from)
        {
            ObjC.Send(options, ObjC.Selector("setRequestingScene:"), from.Scene);
        }

        var requests = ObjC.Class("UISceneSessionActivationRequest");
        if (requests == 0)
        {
            ObjC.Send(Application, ObjC.Selector("requestSceneSessionActivation:userActivity:options:errorHandler:"), session, activity, options, refused);
            return;
        }

        var request = session != 0 ? ObjC.Send(requests, ObjC.Selector("requestWithSession:"), session) : ObjC.Send(requests, "request");
        ObjC.Send(request, ObjC.Selector("setUserActivity:"), activity);
        ObjC.Send(request, ObjC.Selector("setOptions:"), options);
        ObjC.Send(Application, ObjC.Selector("activateSceneSessionForRequest:errorHandler:"), request, refused);
    }

    /// <summary>The session of a window the person had, which shows what a window is to show and is no other window's, or 0.</summary>
    static IntPtr Kept(string key)
    {
        foreach (var session in All(ObjC.Send(Application, "openSessions")))
        {
            if (ObjC.Send(session, "scene") == 0 && KeyOf(session) == key && !s_book.IsTaken(IdOf(session)))
            {
                return session;
            }
        }

        return 0;
    }

    /// <summary>
    /// The session of a place, or 0. A scene that is there is asked for its own: after a launch on which the system discarded
    /// the session it started the app in, that one isn't among those it calls open.
    /// </summary>
    static IntPtr Session(SceneBook<PlatformWindow>.Place place)
    {
        if (place.Scene != 0)
        {
            return ObjC.Send(place.Scene, "session");
        }

        foreach (var session in All(ObjC.Send(Application, "openSessions")))
        {
            if (IdOf(session) == place.Id)
            {
                return session;
            }
        }

        return 0;
    }

    static string IdOf(IntPtr session) => ObjC.String(ObjC.Send(session, "persistentIdentifier")) ?? "";

    static string? KeyOf(IntPtr session) => ObjC.String(ObjC.Send(ObjC.Send(session, "userInfo"), ObjC.Selector("objectForKey:"), ObjC.NSString(Key)));

    /// <summary>What a set holds.</summary>
    static IntPtr[] All(IntPtr set)
    {
        var array = ObjC.Send(set, "allObjects");
        var all = new IntPtr[array == 0 ? 0 : ObjC.GetInt(array, ObjC.Selector("count"))];
        for (int i = 0; i < all.Length; i++)
        {
            all[i] = ObjC.SendInt(array, ObjC.Selector("objectAtIndex:"), i);
        }

        return all;
    }

    /// <summary>
    /// A window closes: another opened before the loop goes on may have its scene, and the system is told that it no longer
    /// shows what the window did. An app that quits closes its windows, but nobody else did, so the system keeps them as they were.
    /// </summary>
    public static void Release(PlatformWindow window)
    {
        if (s_book.Release(window) is { } place && !Platform.Quitting)
        {
            Write(place);
        }
    }

    /// <summary>
    /// A window has closed, and the scene goes with it, unless another window took it. The last scene of an app that opens no
    /// window when asked stays, as the app ends or is about to open its next window there. The window used before comes forward,
    /// as on a desktop (<see cref="SceneBook{T}.Next"/>), and is asked for second: a scene that lies over it, asked to go
    /// after it was to come forward, stays with the system, which says nothing.
    /// </summary>
    /// <param name="place">The place the window had.</param>
    public static void End(SceneBook<PlatformWindow>.Place? place)
    {
        if (place is { Window: null, IsExternal: false } && !Platform.Quitting && AreMany && (s_book.HasWindows || Platform.HearsWindowRequests))
        {
            s_book.Forget(place);
            var pool = ObjC.PoolPush();
            try
            {
                if (Session(place) is var session and not 0)
                {
                    ObjC.Send(Application, ObjC.Selector("requestSceneSessionDestruction:options:errorHandler:"), session, 0, 0);
                }

                if (Platform.AppState != AppState.Background && s_book.Next(Platform.FrontWindow) is { } next)
                {
                    Activate(next);
                }
            }
            finally { ObjC.PoolPop(pool); }
        }

        AskForDisplay();
    }

    /// <summary>
    /// Sets what the system lists a window by, and the sizes it lets the person give it: the system's own where the window has
    /// no limit. A system that doesn't resize the app's windows has no sizes to set.
    /// </summary>
    public static void Describe(PlatformWindow window)
    {
        if (s_book.Of(window) is not { Scene: not 0 } place)
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            ObjC.Send(place.Scene, ObjC.Selector("setTitle:"), ObjC.NSString(window.Title));
            var sizes = ObjC.Send(place.Scene, "sizeRestrictions");
            if (sizes == 0 || place.Own is null && window is { MinimumSize: null, MaximumSize: null })
            {
                return;
            }

            IntPtr min = ObjC.Selector("setMinimumSize:"), max = ObjC.Selector("setMaximumSize:");
            if (place.Own is null)
            {
                CGSize least = GetSize(sizes, ObjC.Selector("minimumSize")), most = GetSize(sizes, ObjC.Selector("maximumSize"));
                place.Own = new SceneLimits(least.Width, least.Height, most.Width, most.Height);
            }

            var limits = place.Own.Value.With(window.MinimumSize, window.MaximumSize, window.PointsPerPixel);
            SetSize(sizes, min, default);
            SetSize(sizes, max, new CGSize(limits.MaxWidth, limits.MaxHeight));
            SetSize(sizes, min, new CGSize(limits.MinWidth, limits.MinHeight));
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>
    /// While a window waits for another display, says so to the system, which from iOS 27 mirrors the screen there otherwise,
    /// and does so again once no window is for one. A view controller says it, for as long as it shows, so another does once
    /// its window has closed.
    /// </summary>
    static void AskForDisplay()
    {
        if (!s_book.NeedsDisplay)
        {
            LeaveDisplay();
            return;
        }

        var front = s_book.WaitsForDisplay ? Platform.FrontWindow : null;
        var controller = front?.RootController ?? 0;
        if (controller == 0 || controller == s_display.Controller || !ObjC.Responds(controller, ObjC.Selector("registerSceneAccessory:")))
        {
            return;
        }

        LeaveDisplay();
        var pool = ObjC.PoolPush();
        try
        {
            var configuration = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class("UISceneConfiguration"), "alloc"), ObjC.Selector("initWithName:sessionRole:"),
                0, ObjC.NSString(ExternalRole + "NonInteractive")), "autorelease");
            ObjC.Send(configuration, ObjC.Selector("setDelegateClass:"), ObjC.Class(Delegate));
            var accessory = ObjC.Send(ObjC.Class("UISceneAccessory"), ObjC.Selector("externalNonInteractiveSceneAccessoryWithConfiguration:"), configuration);
            s_display = (ObjC.Send(ObjC.Send(controller, ObjC.Selector("registerSceneAccessory:"), accessory), "retain"), controller);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Takes back what the app said of another display. The controller that said it is still there: a window that goes says so first.</summary>
    static void LeaveDisplay()
    {
        if (s_display.Controller != 0)
        {
            ObjC.Send(s_display.Controller, ObjC.Selector("unregisterSceneAccessory:"), s_display.Registration);
            ObjC.Release(s_display.Registration);
            s_display = default;
        }
    }

    /// <summary>A window's view controller is about to go, so nothing may be asked of it any more.</summary>
    public static void Leave(PlatformWindow window)
    {
        if (s_display.Controller != 0 && s_display.Controller == window.RootController)
        {
            LeaveDisplay();
        }
    }

    /// <summary>Offers the app each scene the person opened, to open a window in. One it opens none in goes again.</summary>
    static void Offer()
    {
        while (s_book.NextFree() is { } place)
        {
            s_book.Offered = place;
            try { Platform.RequestWindow(new WindowRequest(place.Key)); }
            finally
            {
                s_book.Offered = null;
                Drop(place);
            }
        }
    }

    /// <summary>
    /// Lets a scene go that no window is for, unless one took it meanwhile. What was to be opened in it goes to the window in
    /// front, which comes forward.
    /// </summary>
    static void Drop(SceneBook<PlatformWindow>.Place place)
    {
        if (place.Window is not null)
        {
            return;
        }

        place.IsLeaving = true;
        End(place);
        if (Platform.FrontWindow is { } front)
        {
            front.Activate();
            while (place.Opens.TryDequeue(out var location))
            {
                Platform.Open(new OpenRequest(location, front));
            }
        }
    }

    static void Deliver(SceneBook<PlatformWindow>.Place place)
    {
        while (place.Window is { } window && place.Opens.TryDequeue(out var location))
        {
            var request = new OpenRequest(location, window);
            Platform.Post(() => Platform.Open(request));
        }
    }

    /// <summary>
    /// Notes what a URL opens in a scene: a link as it is, a document by its path, with the leave to read it, which only the
    /// URL the system passed carries, and none made from it.
    /// </summary>
    internal static void Open(SceneBook<PlatformWindow>.Place? place, IntPtr url)
    {
        if (url == 0)
        {
            return;
        }

        string location = ObjC.GetBool(url, ObjC.Selector("isFileURL")) != 0
            ? PickedFiles.Hold(url)
            : ObjC.String(ObjC.Send(url, "absoluteString")) ?? "";
        if (place is null)
        {
            Platform.Post(() => Platform.Open(new OpenRequest(location, Platform.FrontWindow)));
            return;
        }

        place.Opens.Enqueue(location);
        Deliver(place);
    }

    static void OpenAll(SceneBook<PlatformWindow>.Place? place, IntPtr contexts)
    {
        foreach (var context in All(contexts))
        {
            Open(place, ObjC.Send(context, "URL"));
        }
    }

    /// <summary>
    /// A scene comes. SDL starts the app in the first of the device's own. A further one is for the window that asked for it,
    /// or that was in it before; or the person opened it, and the app is asked what to show. One whose window closed before it
    /// came goes again.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Connecting(IntPtr self, IntPtr cmd, IntPtr scene, IntPtr session, IntPtr options)
    {
        try
        {
            if (!ObjC.Responds(scene, ObjC.Selector("sizeRestrictions")))
            {
                return;
            }

            bool isExternal = ObjC.String(ObjC.Send(session, "role"))?.StartsWith(ExternalRole, StringComparison.Ordinal) ?? false;
            var activities = All(ObjC.Send(options, "userActivities"));
            int ticket = 0;
            foreach (var activity in activities)
            {
                if (ObjC.String(ObjC.Send(activity, "activityType")) == Activity
                    && ObjC.String(ObjC.Send(ObjC.Send(activity, "userInfo"), ObjC.Selector("objectForKey:"), ObjC.NSString(Ticket))) is { } text
                    && text.StartsWith(s_run, StringComparison.Ordinal))
                {
                    _ = int.TryParse(text.AsSpan(s_run.Length), NumberStyles.None, CultureInfo.InvariantCulture, out ticket);
                }
            }

            var place = s_book.Connect(IdOf(session), scene, KeyOf(session), isExternal, ticket);
            if (s_launch is null && !isExternal)
            {
                s_launch = place;
                s_start(self, cmd, scene, session, options);
            }
            else
            {
                foreach (var activity in activities)
                {
                    Open(place, ObjC.Send(activity, "webpageURL"));
                }

                OpenAll(place, ObjC.Send(options, "URLContexts"));
            }

            if (place.Window is { } window)
            {
                window.Enter(place);
                Look(scene);
            }
            else if (place.IsLeaving)
            {
                Platform.Post(() => Drop(place));
            }
            else
            {
                Platform.Post(Offer);
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Shown(IntPtr self, IntPtr cmd, IntPtr scene)
    {
        try { See(scene, true); }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Hidden(IntPtr self, IntPtr cmd, IntPtr scene)
    {
        try { See(scene, false); }
        catch (Exception e) { Platform.Fail(e); }
    }

    static void See(IntPtr scene, bool shown)
    {
        if (s_book.At(scene) is { } place)
        {
            place.IsShown = shown;
            place.Window?.See(shown);
            Look(scene);
        }
    }

    /// <summary>
    /// A scene takes input. SDL took that for the app coming to the front, and the next for its leaving, though it is one scene
    /// of several: SDL hears of the app itself by UIKit's notifications, which come once whatever number of scenes there is.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Activated(IntPtr self, IntPtr cmd, IntPtr scene)
    {
        try { Look(scene); }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Nothing(IntPtr self, IntPtr cmd, IntPtr scene)
    {
    }

    /// <summary>
    /// Hears which window the person turns to. Every scene seen on an iPad is active, and every one has a key window, but the
    /// system draws only the window in front as active, and says so in a trait. Before iOS 17 it is asked as a scene comes to
    /// the front, and a press tells the rest.
    /// </summary>
    public static void Watch(IntPtr uiWindow)
    {
        var register = ObjC.Selector("registerForTraitChanges:withTarget:action:");
        if (!ObjC.Responds(uiWindow, register))
        {
            return;
        }

        if (s_looks == 0)
        {
            var cls = ObjC.DefineClass("NSObject", "IodineLookObserver", static c =>
                ObjC.AddMethod(c, "looked:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Looked, "v@:@"));
            s_looks = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        }

        var pool = ObjC.PoolPush();
        try
        {
            var traits = ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), ObjC.Class("UITraitActiveAppearance"));
            ObjC.Send(uiWindow, register, traits, s_looks, ObjC.Selector("looked:"));
        }
        finally { ObjC.PoolPop(pool); }
    }

    static IntPtr s_looks;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Looked(IntPtr self, IntPtr cmd, IntPtr uiWindow)
    {
        try { Look(ObjC.Send(uiWindow, WindowScene)); }
        catch (Exception e) { Platform.Fail(e); }
    }

    /// <summary>Takes a scene's window for the one the person uses, if the system draws it as that.</summary>
    static void Look(IntPtr scene)
    {
        const nint Inactive = 0;
        if (s_book.At(scene) is { IsExternal: false, IsShown: true, Window: { } window }
            && ObjC.GetInt(ObjC.Send(window.UIWindow, "traitCollection"), ObjC.Selector("activeAppearance")) != Inactive)
        {
            Platform.Used(window);
        }
    }

    /// <summary>The person turned to a window: none is on its way to the front any more, and this one has the keyboard.</summary>
    public static void Used(PlatformWindow window)
    {
        s_book.Coming = null;
        Focus(window);
    }

    /// <summary>
    /// Has SDL send the keys to the window the person turned to. SDL sends them to the last window it heard became key, which
    /// UIKit says once for each, as every scene has a key window of its own. As the app comes to the front, SDL gives the
    /// keyboard only to the window that had it before, if that is still there. It is taken from no window but ours: one that
    /// another library puts over a scene, to sign in or to show a message, keeps the keys UIKit gave it.
    /// </summary>
    public static void Focus(PlatformWindow window)
    {
        if (window.HasKeyboardFocus || window.UIWindow == 0 || Platform.AppState != AppState.Active || s_book.Of(window) is not { IsExternal: false, Scene: not 0 })
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var key = ObjC.Send(window.UIScene, "keyWindow");
            if (key != 0 && key != window.UIWindow)
            {
                return;
            }

            if (key == 0)
            {
                ObjC.Send(window.UIWindow, "makeKeyWindow");
            }

            if (!window.HasKeyboardFocus)
            {
                ObjC.Send(ObjC.Send(ObjC.Class("NSNotificationCenter"), "defaultCenter"), ObjC.Selector("postNotificationName:object:"),
                    ObjC.NSString("UIWindowDidBecomeKeyNotification"), window.UIWindow);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Disconnected(IntPtr self, IntPtr cmd, IntPtr scene)
    {
        try
        {
            var place = s_book.At(scene);
            s_book.Disconnect(scene)?.Lose();
            if (place is { IsDiscarded: true })
            {
                s_book.Discard(place.Id)?.Close();
            }

            AskForDisplay();
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    /// <summary>
    /// The person closed windows. The system asks nobody, so neither does this: they close. It isn't always true of a session
    /// (<see cref="SceneBook{T}.Discard"/>).
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Discarded(IntPtr self, IntPtr cmd, IntPtr application, IntPtr sessions)
    {
        try
        {
            foreach (var session in All(sessions))
            {
                s_book.Discard(IdOf(session))?.Close();
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OpenURLs(IntPtr self, IntPtr cmd, IntPtr scene, IntPtr contexts)
    {
        try { OpenAll(s_book.At(scene), contexts); }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Continue(IntPtr self, IntPtr cmd, IntPtr scene, IntPtr activity)
    {
        try { Open(s_book.At(scene), ObjC.Send(activity, "webpageURL")); }
        catch (Exception e) { Platform.Fail(e); }
    }

    /// <summary>SDL kept what the app was started with, and passes it on once the app runs.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OpenAtStart(IntPtr self, IntPtr cmd, IntPtr url)
    {
        try { Open(s_launch, url); }
        catch (Exception e) { Platform.Fail(e); }
    }

    /// <summary>The system opens no scene for a window. As nobody will see it, it closes.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Refused(IntPtr block, IntPtr error)
    {
        try
        {
            var window = NativeBlock.Target<PlatformWindow>(block);
            string why = ObjC.String(ObjC.Send(error, "localizedDescription")) ?? "it didn't say why";
            Platform.Post(() =>
            {
                Diagnostics.Report(DiagnosticOrigin.Platform, $"The system opened no window for \"{window.Title}\", which closes: {why}");
                window.Close();
            });
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
