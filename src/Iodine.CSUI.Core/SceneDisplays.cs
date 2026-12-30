using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// Has SDL make a window in each of the app's scenes on iOS. Everything SDL does for a window there is made for one of many:
/// its touches, its keyboard, its Metal view, its size. One check stands in the way, "Only one window allowed per display",
/// so each further window gets a display of its own: SDL is told that a screen was connected, by the message it takes that
/// from, and the screen it is given is a stand-in that passes every question on to the device's own.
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

    /// <summary>A display that SDL sees none of its windows on.</summary>
    static SDL_DisplayID FreeDisplay()
    {
        var taken = Taken();
        if (Find(taken) is { } free)
        {
            return free;
        }

        Connect();
        return Find(taken) ?? throw new InvalidOperationException("Iodine: SDL took no further display, so it can't make a window in another scene. "
            + "Does this version of the framework go with this version of SDL?");
    }

    static SDL_DisplayID? Find(HashSet<SDL_DisplayID> taken)
    {
        int count;
        var all = SDL_GetDisplays(&count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                if (!taken.Contains(all[i]))
                {
                    return all[i];
                }
            }

            return null;
        }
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
