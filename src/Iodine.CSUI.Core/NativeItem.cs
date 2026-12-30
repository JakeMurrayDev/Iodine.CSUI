namespace Iodine.CSUI;

/// <summary>Represents how the system's glass looks.</summary>
/// <param name="Clear"><see langword="true"/> for the clear variant.</param>
/// <param name="Dark"><see langword="true"/> for a dark theme.</param>
/// <param name="Tint">The tint; transparent for none.</param>
internal readonly record struct NativeGlassLook(bool Clear, bool Dark, Rgba Tint);

/// <summary>
/// Represents a view of the system's own that a node shows: one the app hosts by its handle, a piece of the system's glass,
/// or what holds the glass of a group. A scene says where it lies, and a window's <see cref="NativeStack"/> shows it there.
/// </summary>
internal sealed class NativeItem : IDisposable
{
    NativeItem()
    {
    }

    /// <summary>Makes an item that hosts a view of the app's.</summary>
    /// <param name="view">The <c>UIView</c> or <c>NSView</c>, which is kept until the item is disposed.</param>
    /// <returns>The new item.</returns>
    public static NativeItem Hosting(nint view)
    {
        if (view != 0 && IsSupported)
        {
            ObjC.Send(view, "retain");
        }

        return new NativeItem { View = view };
    }

    /// <summary>Makes an item that is a piece of the system's glass.</summary>
    /// <returns>The new item.</returns>
    public static NativeItem Glass() => new();

    /// <summary>Makes an item that holds the system's glass of a group.</summary>
    /// <param name="spacing">How near two pieces come before they flow together, in logical pixels.</param>
    /// <returns>The new item.</returns>
    public static NativeItem GlassGroup(float spacing) => new() { Spacing = spacing };

    /// <summary>Gets a value indicating whether windows here can hold the system's views.</summary>
    /// <value><see langword="true"/> on iOS and iPadOS, and on macOS; otherwise, <see langword="false"/>.</value>
    public static bool IsSupported { get; } = OperatingSystem.IsIOS() || OperatingSystem.IsMacOS();

    /// <summary>Gets a value indicating whether the system has glass of its own.</summary>
    /// <value><see langword="true"/> on iOS, iPadOS and macOS 26 and later; otherwise, <see langword="false"/>.</value>
    public static bool HasGlass { get; } = (OperatingSystem.IsIOS() && ObjC.Class("UIGlassEffect") != 0)
        || (OperatingSystem.IsMacOS() && ObjC.LoadAppKit() && ObjC.Class("NSGlassEffectView") != 0);

    /// <summary>Gets the view the app hosts.</summary>
    /// <value>The view, or 0 for glass.</value>
    public nint View { get; private set; }

    /// <summary>Gets how near two pieces of the group come before they flow together, in logical pixels.</summary>
    /// <value>The distance; less than 0 for anything but a group.</value>
    public float Spacing { get; set; } = -1;

    /// <summary>Gets or sets how the glass looks.</summary>
    /// <value>The look; without meaning for a hosted view.</value>
    public NativeGlassLook Look { get; set; }

    /// <summary>Gets a value indicating whether the node is gone, so that no frame will show the item again.</summary>
    /// <value><see langword="true"/> once it is disposed.</value>
    internal bool IsGone { get; private set; }

    /// <summary>Represents what the window that shows the item keeps with it.</summary>
    internal NativeStack.Shown? Shown;

    /// <summary>Asks the hosted view how large it would be.</summary>
    /// <param name="width">The width there is, in logical pixels, which may be infinite.</param>
    /// <returns>The size the view asks for; zero for one that has none.</returns>
    public Size Natural(float width) => View == 0 || !IsSupported ? Size.Zero : AppleView.Natural(View, width);

    /// <summary>
    /// Lets go of the view: once the window that shows it has drawn a frame without it, or now if it draws none, as nobody
    /// sees it. What the view does goes on until then, such as the sound of a video.
    /// </summary>
    public void Dispose()
    {
        IsGone = true;
        if (Shown == null)
        {
            Hidden();
        }
        else if (!Shown.GoesWithFrame)
        {
            Shown.Remove();
        }
    }

    /// <summary>Notes that no window shows the item any more.</summary>
    internal void Hidden()
    {
        Shown = null;
        if (IsGone && View != 0)
        {
            if (IsSupported)
            {
                ObjC.Release(View);
            }

            View = 0;
        }
    }
}
