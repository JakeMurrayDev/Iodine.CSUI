using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// One of the system's own screens over an app's window on iOS: a picker or the share sheet. It is a view controller presented
/// over SDL's. The app's loop goes on under it, and what the person did arrives on the main thread, from which it goes through
/// <see cref="Platform.Post"/>, so an app hears of it in a turn of its loop like anything else.
/// </summary>
/// <remarks>One object of a class of ours is the delegate of whichever screen is up, and is kept until the screen has answered.</remarks>
internal abstract unsafe partial class UIKitSheet
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public double X, Y, Width, Height;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void PresentOver(IntPtr receiver, IntPtr selector, IntPtr controller, byte animated, IntPtr completion);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void Dismiss(IntPtr receiver, IntPtr selector, byte animated, IntPtr completion);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SetRect(IntPtr receiver, IntPtr selector, Rect rect);

    static readonly Dictionary<IntPtr, UIKitSheet> s_open = [];
    static readonly TimeSpan s_again = TimeSpan.FromMilliseconds(30);

    bool _answered;
    PlatformWindow? _over;

    /// <summary>The object the screen tells what the person did.</summary>
    protected IntPtr Delegate { get; private set; }

    /// <summary>How many screens haven't answered yet, for checks.</summary>
    internal static int Waiting => s_open.Count;

    /// <summary>The person closed the screen without choosing.</summary>
    protected abstract void Cancelled();

    /// <summary>The person chose files in the document picker: an array of NSURL.</summary>
    protected virtual void Picked(IntPtr urls) => Cancelled();

    /// <summary>The person chose photos: an array of PHPickerResult, which is empty if they cancelled.</summary>
    protected virtual void PickedPhotos(IntPtr results) => Cancelled();

    /// <summary>Makes the delegate, before the screen is made.</summary>
    protected UIKitSheet()
    {
        var cls = ObjC.DefineClass("NSObject", "IodineSheetDelegate", static c =>
        {
            ObjC.AddMethod(c, "documentPicker:didPickDocumentsAtURLs:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&DocumentsPicked, "v@:@@");
            ObjC.AddMethod(c, "documentPickerWasCancelled:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Closed, "v@:@");
            ObjC.AddMethod(c, "picker:didFinishPicking:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&PhotosPicked, "v@:@@");
            ObjC.AddMethod(c, "presentationControllerDidDismiss:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Closed, "v@:@");
        });
        Delegate = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        s_open.Add(Delegate, this);
    }

    /// <summary>The window a screen goes over: the one named, or the one in front.</summary>
    /// <exception cref="InvalidOperationException">No window is open, or this isn't the UI thread.</exception>
    public static PlatformWindow Under(PlatformWindow? owner)
    {
        if (!Platform.OnUIThread)
        {
            throw new InvalidOperationException("Iodine: Open the system's screens from the UI thread: the one the windows run on.");
        }

        return (owner ?? Platform.FrontWindow) is { UIWindow: not 0 } window ? window
            : throw new InvalidOperationException("Iodine: iOS shows its own screens over a window: open one first.");
    }

    /// <summary>
    /// Shows a screen over the window, or over what the system shows there already. While another one slides away none can come,
    /// so it waits for that: an app may open one as soon as the last one answered.
    /// </summary>
    /// <param name="controller">The view controller, which this takes over from its maker.</param>
    /// <param name="window">The window.</param>
    /// <param name="anchor">What a popover points at, in the window's logical pixels, or <see langword="null"/> for a screen that is never one.</param>
    protected void Present(IntPtr controller, PlatformWindow window, Bounds? anchor = null)
    {
        _over = window;
        var pool = ObjC.PoolPush();
        try
        {
            if (window.UIWindow == 0)
            {
                ObjC.Release(controller);
                Answered(Cancelled);
                return;
            }

            var over = window.RootController;
            var view = ObjC.Send(over, "view");
            while (ObjC.Send(over, "presentedViewController") is var next and not 0)
            {
                if (ObjC.GetBool(next, ObjC.Selector("isBeingDismissed")) != 0)
                {
                    Platform.Dispatcher!.After(s_again, () => Present(controller, window, anchor));
                    return;
                }

                over = next;
            }

            if (anchor is { } at && ObjC.Send(controller, "popoverPresentationController") is var popover and not 0)
            {
                float k = window.PointsPerPixel;
                ObjC.Send(popover, ObjC.Selector("setSourceView:"), view);
                SetRect(popover, ObjC.Selector("setSourceRect:"), new Rect { X = at.X * k, Y = at.Y * k, Width = at.Width * k, Height = at.Height * k });
            }

            PresentOver(over, ObjC.Selector("presentViewController:animated:completion:"), controller, 1, 0);
            if (ObjC.Send(controller, "presentationController") is var presentation and not 0 && ObjC.Send(presentation, "delegate") == 0)
            {
                ObjC.Send(presentation, ObjC.Selector("setDelegate:"), Delegate);
            }

            ObjC.Release(controller);
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Takes the first answer a screen gives, and lets the delegate go. A screen swiped away may answer twice.</summary>
    protected void Answered(Action answer)
    {
        if (!_answered)
        {
            _answered = true;
            answer();
            Forget();
        }
    }

    /// <summary>A window closes, and the screens over it with it. UIKit says nothing of that, so they were cancelled.</summary>
    public static void Leave(PlatformWindow window)
    {
        var pool = ObjC.PoolPush();
        try
        {
            foreach (var sheet in s_open.Values.Where(s => s._over == window).ToArray())
            {
                sheet.Answered(sheet.Cancelled);
            }
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Lets the delegate go, once UIKit is done with the message it is in.</summary>
    protected void Forget()
    {
        if (s_open.Remove(Delegate))
        {
            ObjC.Send(Delegate, "autorelease");
        }
    }

    /// <summary>Has a screen that doesn't close itself slide away.</summary>
    static void Close(IntPtr controller) => Dismiss(controller, ObjC.Selector("dismissViewControllerAnimated:completion:"), 1, 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void DocumentsPicked(IntPtr self, IntPtr cmd, IntPtr picker, IntPtr urls)
    {
        try
        {
            if (s_open.TryGetValue(self, out var sheet))
            {
                sheet.Answered(() => sheet.Picked(urls));
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void PhotosPicked(IntPtr self, IntPtr cmd, IntPtr picker, IntPtr results)
    {
        try
        {
            Close(picker);
            if (s_open.TryGetValue(self, out var sheet))
            {
                sheet.Answered(() => sheet.PickedPhotos(results));
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Closed(IntPtr self, IntPtr cmd, IntPtr controller)
    {
        try
        {
            if (s_open.TryGetValue(self, out var sheet))
            {
                sheet.Answered(sheet.Cancelled);
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
