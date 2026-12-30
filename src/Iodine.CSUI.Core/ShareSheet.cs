using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents one thing to share: a text, a link, a file or a picture.</summary>
public readonly record struct ShareItem
{
    readonly object? _value;
    readonly Kinds _kind;

    enum Kinds : byte { None, Text, Link, File, Image }

    ShareItem(Kinds kind, object value)
    {
        _kind = kind;
        _value = value;
    }

    /// <summary>Makes an item of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The item.</returns>
    public static ShareItem Text(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return new(Kinds.Text, text);
    }

    /// <summary>Makes an item of a link, which the system shows with the page's title and picture.</summary>
    /// <param name="link">The link: an absolute one.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentException"><paramref name="link"/> isn't absolute.</exception>
    public static ShareItem Link(Uri link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.IsAbsoluteUri ? new(Kinds.Link, link.AbsoluteUri) : throw new ArgumentException("Iodine: Share an absolute link, such as https://example.com.", nameof(link));
    }

    /// <summary>Makes an item of a file.</summary>
    /// <param name="path">The file's path. It has to stay there until the sharing is over.</param>
    /// <returns>The item.</returns>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    public static ShareItem File(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Path.GetFullPath(path);
        return System.IO.File.Exists(path) ? new(Kinds.File, path) : throw new FileNotFoundException("Iodine: There is no such file to share.", path);
    }

    /// <summary>Makes an item of a picture.</summary>
    /// <param name="image">The picture. One that is a file already is better shared as a <see cref="File"/>, which keeps its name and format.</param>
    /// <returns>The item.</returns>
    public static ShareItem Image(ImageData image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new(Kinds.Image, image);
    }

    /// <summary>What the system is given for it, autoreleased: an NSString, an NSURL, or a picture of the class given.</summary>
    internal IntPtr ToNative(string imageClass)
    {
        switch (_kind)
        {
            case Kinds.Text:
                return ObjC.NSString((string)_value!);
            case Kinds.Link:
                return ObjC.Send(ObjC.Class("NSURL"), ObjC.Selector("URLWithString:"), ObjC.NSString((string)_value!));
            case Kinds.File:
                return PickedFiles.Url((string)_value!);
            case Kinds.Image:
                var data = Encoded((ImageData)_value!);
                return ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Class(imageClass), "alloc"), ObjC.Selector("initWithData:"), data), "autorelease");
            default:
                throw new ArgumentException("Iodine: Make what is to be shared with ShareItem.Text, Link, File or Image.");
        }
    }

    /// <summary>A picture as a PNG in an NSData, by way of a file, as the writer makes one.</summary>
    static IntPtr Encoded(ImageData image)
    {
        string folder = Directory.CreateTempSubdirectory("iodine-share-").FullName;
        try
        {
            string file = Path.Combine(folder, "Image.png");
            Png.Write(file, image.Width, image.Height, image.Straight());
            return ObjC.Send(ObjC.Class("NSData"), ObjC.Selector("dataWithContentsOfFile:"), ObjC.NSString(file));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}

/// <summary>Represents how sharing ended.</summary>
/// <param name="Completed">
/// Whether something took what was shared. On macOS it says that the person chose a service, as the system doesn't always say
/// what came of it.
/// </param>
/// <param name="Service">
/// What took it, or <see langword="null"/> if nothing did: on iOS the system's identifier, such as
/// <c>com.apple.UIKit.activity.CopyToPasteboard</c>; on macOS the name the person saw.
/// </param>
public readonly record struct ShareResult(bool Completed, string? Service);

/// <summary>Provides the system's share sheet, with which a person sends something to another app or another person.</summary>
/// <remarks>
/// iOS and macOS have one. <see cref="IsSupported"/> says so ahead, for an app that shows a Share button only where it does
/// something. Elsewhere, offer to copy or save instead.
/// </remarks>
public static class ShareSheet
{
    /// <summary>Gets a value indicating whether the platform has a share sheet.</summary>
    /// <value><see langword="true"/> on iOS and macOS; otherwise, <see langword="false"/>.</value>
    public static bool IsSupported => OperatingSystem.IsIOS() || OperatingSystem.IsMacOS();

    /// <summary>Shows the share sheet.</summary>
    /// <param name="items">What to share. Several go together, as a picture and a text about it.</param>
    /// <param name="owner">The window it belongs to, or <see langword="null"/> for the one in front.</param>
    /// <param name="anchor">
    /// What it points at, in the window's logical pixels: the button that opened it. An iPad and a Mac show it as a popover there.
    /// <see langword="null"/> has it in the middle of the window.
    /// </param>
    /// <returns>A task that completes on the UI thread once the person has shared it or closed the sheet.</returns>
    /// <remarks>
    /// The sheet for a node is <c>node.Share(items)</c>, which points at the node. Saving a picture to Photos is offered only if
    /// the app's <c>Info.plist</c> has <c>NSPhotoLibraryAddUsageDescription</c>, as iOS ends an app that does without.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="items"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">No window is open, or this isn't the UI thread.</exception>
    /// <exception cref="PlatformNotSupportedException">The platform has no share sheet.</exception>
    public static Task<ShareResult> Show(IReadOnlyList<ShareItem> items, PlatformWindow? owner = null, Bounds? anchor = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("Iodine: Name something to share.", nameof(items));
        }

        return OperatingSystem.IsIOS() ? ActivitySheet.Share(items, owner, anchor)
            : OperatingSystem.IsMacOS() ? MacSharePicker.Share(items, owner, anchor)
            : throw new PlatformNotSupportedException("Iodine: This platform has no share sheet. Look at ShareSheet.IsSupported first, and offer to copy or save instead.");
    }

    /// <summary>What the system is given for some items, in an NSArray.</summary>
    internal static IntPtr ToNative(IReadOnlyList<ShareItem> items, string imageClass)
    {
        var array = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        foreach (var item in items)
        {
            if (item.ToNative(imageClass) is var native and not 0)
            {
                ObjC.Send(array, ObjC.Selector("addObject:"), native);
            }
        }

        return array;
    }
}

/// <summary>UIKit's share sheet.</summary>
internal sealed unsafe class ActivitySheet : UIKitSheet
{
    readonly TaskCompletionSource<ShareResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    IntPtr _controller;

    public static Task<ShareResult> Share(IReadOnlyList<ShareItem> items, PlatformWindow? owner, Bounds? anchor)
    {
        var window = Under(owner);
        var pool = ObjC.PoolPush();
        try
        {
            var native = ShareSheet.ToNative(items, "UIImage");
            var sheet = new ActivitySheet();
            var controller = sheet._controller = ObjC.Send(ObjC.Send(ObjC.Class("UIActivityViewController"), "alloc"),
                ObjC.Selector("initWithActivityItems:applicationActivities:"), native, 0);
            using (var ended = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr, void>)&Ended, sheet))
            {
                ObjC.Send(controller, ObjC.Selector("setCompletionWithItemsHandler:"), ended.Pointer);
            }

            if (!CanAddPhotos())
            {
                ObjC.Send(controller, ObjC.Selector("setExcludedActivityTypes:"),
                    ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), ObjC.NSString("com.apple.UIKit.activity.SaveToCameraRoll")));
            }

            sheet.Present(controller, window, anchor ?? Middle(window));
            return sheet._result.Task;
        }
        finally { ObjC.PoolPop(pool); }
    }

    static Bounds Middle(PlatformWindow window)
    {
        var clear = window.Insets.ClearArea(window.Size);
        return new Bounds(clear.X + clear.Width / 2, clear.Y + clear.Height / 2, 1, 1);
    }

    static bool CanAddPhotos() =>
        ObjC.Send(ObjC.Send(ObjC.Class("NSBundle"), "mainBundle"), ObjC.Selector("objectForInfoDictionaryKey:"), ObjC.NSString("NSPhotoLibraryAddUsageDescription")) != 0;

    protected override void Cancelled() => Platform.Post(() => _result.TrySetResult(default));

    /// <summary>
    /// A service took it, or the sheet closed. A service the person backed out of says so as well, but the sheet is still up
    /// then for them to choose another, so that is no answer yet.
    /// </summary>
    void End(string? service, bool completed)
    {
        bool stays = !completed && service is not null && ObjC.Send(_controller, "presentingViewController") != 0
            && ObjC.GetBool(_controller, ObjC.Selector("isBeingDismissed")) == 0;
        if (!stays)
        {
            Answered(() => Platform.Post(() => _result.TrySetResult(new ShareResult(completed, completed ? service : null))));
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Ended(IntPtr block, IntPtr service, byte completed, IntPtr returned, IntPtr error)
    {
        try { NativeBlock.Target<ActivitySheet>(block).End(ObjC.String(service), completed != 0); }
        catch (Exception e) { Platform.Fail(e); }
    }
}

/// <summary>AppKit's share menu.</summary>
internal static unsafe partial class MacSharePicker
{
    const nint Below = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct CGRect(double x, double y, double w, double h) { public double X = x, Y = y, W = w, H = h; }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void ShowAt(IntPtr receiver, IntPtr selector, CGRect rect, IntPtr view, nint edge);

    /// <summary>The pickers that are up, by their delegates, which AppKit doesn't keep.</summary>
    static readonly Dictionary<IntPtr, (IntPtr Picker, TaskCompletionSource<ShareResult> Result)> s_open = [];

    /// <summary>How many are up, for checks.</summary>
    internal static int Open => s_open.Count;

    public static Task<ShareResult> Share(IReadOnlyList<ShareItem> items, PlatformWindow? owner, Bounds? anchor)
    {
        if (!Platform.OnUIThread)
        {
            throw new InvalidOperationException("Iodine: Open the system's screens from the UI thread: the one the windows run on.");
        }

        var window = owner ?? Platform.FrontWindow ?? throw new InvalidOperationException("Iodine: The share menu belongs to a window: open one first.");
        var pool = ObjC.PoolPush();
        try
        {
            var size = window.Size;
            var at = anchor ?? new Bounds(size.Width / 2, size.Height / 2, 1, 1);
            float k = window.PointsPerPixel;
            var (target, picker) = Make(items, out var result);
            ShowAt(picker, ObjC.Selector("showRelativeToRect:ofView:preferredEdge:"),
                new CGRect(at.X * k, (size.Height - at.Y - at.Height) * k, at.Width * k, at.Height * k), ObjC.Send(window.NativeWindow, "contentView"), Below);
            return result;
        }
        finally { ObjC.PoolPop(pool); }
    }

    /// <summary>Makes a picker and what it answers to.</summary>
    internal static (IntPtr Target, IntPtr Picker) Make(IReadOnlyList<ShareItem> items, out Task<ShareResult> result)
    {
        ObjC.LoadAppKit();
        var native = ShareSheet.ToNative(items, "NSImage");
        var cls = ObjC.DefineClass("NSObject", "IodineShareDelegate", static c =>
            ObjC.AddMethod(c, "sharingServicePicker:didChooseSharingService:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Chosen, "v@:@@"));
        var target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        var picker = ObjC.Send(ObjC.Send(ObjC.Class("NSSharingServicePicker"), "alloc"), ObjC.Selector("initWithItems:"), native);
        ObjC.Send(picker, ObjC.Selector("setDelegate:"), target);
        var source = new TaskCompletionSource<ShareResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        s_open.Add(target, (picker, source));
        result = source.Task;
        return (target, picker);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Chosen(IntPtr self, IntPtr cmd, IntPtr picker, IntPtr service)
    {
        try
        {
            if (s_open.Remove(self, out var open))
            {
                var answer = service == 0 ? default : new ShareResult(true, ObjC.String(ObjC.Send(service, "title")));
                ObjC.Send(self, "autorelease");
                ObjC.Send(open.Picker, "autorelease");
                Platform.Post(() => open.Result.TrySetResult(answer));
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
