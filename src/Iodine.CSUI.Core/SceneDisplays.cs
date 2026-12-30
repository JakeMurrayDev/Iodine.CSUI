using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// Has SDL make a window in each of the app's scenes on iOS. Everything SDL does for a window there is made for one of many:
/// its touches, its keyboard, its Metal view, its size. One check stands in the way, "Only one window allowed per display",
/// so each further window gets a display of its own: SDL is told that a screen was connected, by the message it takes that
/// from, and the screen it is given is a stand-in that passes every question on to the device's own. A display that is really
/// there is never taken for one: SDL would size and light a window on it by that, and it goes when it is unplugged.
/// </summary>
/// <remarks>
/// The check is in <c>UIKit_CreateWindow</c>, in the SDL this ships with and in the newest. Once it is gone, a window can be made
/// with the scene alone and this class can go. The screens made are kept: a window's place in SDL's row of displays decides
/// which one it is on, so taking one away could put two windows on one.
/// </remarks>
internal static unsafe class SceneDisplays
{
    /// <summary>SDL's position that centres a window on a display, whose number is added.</summary>
    const uint CenteredOn = 0x2FFF0000;

    /// <summary>Makes an SDL window in a scene.</summary>
    /// <param name="title">The title, in UTF-8, ending in 0.</param>
    /// <param name="flags">What the window is like.</param>
    /// <param name="scene">The scene, or 0 for the one in front, from which the window can move to another.</param>
    /// <returns>The window, or <see langword="null"/> if SDL made none and says why.</returns>
    public static SDL_Window* CreateWindow(byte* title, SDL_WindowFlags flags, IntPtr scene)
    {
        var display = FreeDisplay();
        bool ours = display != SDL_GetPrimaryDisplay();
        var props = SDL_CreateProperties();
        SDL_Window* window;
        try
        {
            fixed (byte* n = SDL_PROP_WINDOW_CREATE_TITLE_STRING)
            {
                SDL_SetStringProperty(props, n, title);
            }

            Number(props, SDL_PROP_WINDOW_CREATE_X_NUMBER, CenteredOn | (uint)display);
            Number(props, SDL_PROP_WINDOW_CREATE_Y_NUMBER, CenteredOn | (uint)display);
            Number(props, SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER, 1);
            Number(props, SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER, 1);
            Number(props, SDL_PROP_WINDOW_CREATE_FLAGS_NUMBER, (long)flags);
            fixed (byte* n = SDL_PROP_WINDOW_CREATE_WINDOWSCENE_POINTER)
            {
                SDL_SetPointerProperty(props, n, scene);
            }

            window = SDL_CreateWindowWithProperties(props);
        }
        finally { SDL_DestroyProperties(props); }

        if (window != null && ours)
        {
            SDL_SetWindowBordered(window, (flags & SDL_WindowFlags.SDL_WINDOW_BORDERLESS) == 0);
            SDL_SetWindowResizable(window, (flags & SDL_WindowFlags.SDL_WINDOW_RESIZABLE) != 0);
        }

        return window;
    }

    static void Number(SDL_PropertiesID props, ReadOnlySpan<byte> name, long value)
    {
        fixed (byte* n = name)
        {
            SDL_SetNumberProperty(props, n, value);
        }
    }

    /// <summary>The displays that stand in for the device's own, one for each window beside the first that was open at once.</summary>
    static readonly HashSet<SDL_DisplayID> s_ours = [];

    /// <summary>The device's own display or a stand-in, whichever SDL sees none of its windows on.</summary>
    static SDL_DisplayID FreeDisplay()
    {
        var taken = Taken();
        var before = All();
        if (Find(before, taken, SDL_GetPrimaryDisplay(), s_ours) is { } free)
        {
            return free;
        }

        Connect();
        foreach (var display in All())
        {
            if (!before.Contains(display))
            {
                s_ours.Add(display);
                return display;
            }
        }

        throw new InvalidOperationException("Iodine: SDL took no further display, so it can't make a window in another scene. "
            + "Does this version of the framework go with this version of SDL?");
    }

    /// <summary>A display for a further window.</summary>
    /// <param name="all">Every display SDL knows.</param>
    /// <param name="taken">Those with a window of SDL's on them.</param>
    /// <param name="own">The device's own.</param>
    /// <param name="standIns">Those made to stand in for it.</param>
    /// <returns>The display, or <see langword="null"/> if another stand-in is needed.</returns>
    internal static SDL_DisplayID? Find(IEnumerable<SDL_DisplayID> all, HashSet<SDL_DisplayID> taken, SDL_DisplayID own, HashSet<SDL_DisplayID> standIns)
    {
        foreach (var display in all)
        {
            if ((display == own || standIns.Contains(display)) && !taken.Contains(display))
            {
                return display;
            }
        }

        return null;
    }

    static List<SDL_DisplayID> All()
    {
        int count;
        var all = SDL_GetDisplays(&count);
        try { return [.. new ReadOnlySpan<SDL_DisplayID>(all, count)]; }
        finally { SDL_free(all); }
    }

    static HashSet<SDL_DisplayID> Taken()
    {
        var taken = new HashSet<SDL_DisplayID>();
        int count;
        var windows = SDL_GetWindows(&count);
        for (int i = 0; i < count; i++)
        {
            taken.Add(SDL_GetDisplayForWindow(windows[i]));
        }

        SDL_free(windows);
        return taken;
    }

    /// <summary>Tells SDL's own observer that a screen was connected. No other hears of it, as it would of a notification.</summary>
    static void Connect()
    {
        var watch = ObjC.Class("SDL_DisplayWatch");
        var connected = ObjC.Selector("screenConnected:");
        if (watch == 0 || !ObjC.Responds(watch, connected))
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.DefineClass("NSObject", "IodineSceneScreen", static c =>
                ObjC.AddMethod(c, "forwardingTargetForSelector:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&Forward, "@@::"));
            var screen = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
            var name = ObjC.NSString("UIScreenDidConnectNotification");
            ObjC.Send(watch, connected, ObjC.Send(ObjC.Class("NSNotification"), ObjC.Selector("notificationWithName:object:"), name, screen));
            ObjC.Release(screen);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Who answers for the stand-in: the device's screen.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Forward(IntPtr self, IntPtr cmd, IntPtr selector)
    {
        try { return ObjC.Send(ObjC.Class("UIScreen"), "mainScreen"); }
        catch (Exception e)
        {
            Platform.Fail(e);
            return 0;
        }
    }
}
