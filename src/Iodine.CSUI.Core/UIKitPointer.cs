using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// An iPad's pointer over a window: a circle that becomes an I-beam over text, grows arrows where something is resized, and
/// takes the shape of a button. UIKit asks for each place it comes to, and the window's nodes answer.
/// </summary>
internal sealed unsafe partial class UIKitPointer : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    struct Rect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    readonly struct Place(double offset, double angle)
    {
        public readonly double Offset = offset, Angle = angle;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint GetPoint(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithRect(IntPtr receiver, IntPtr selector, Rect rect, IntPtr identifier);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithRect(IntPtr receiver, IntPtr selector, Rect rect, double radius);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Beam(IntPtr receiver, IntPtr selector, double length, nuint axis);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithPlace(IntPtr receiver, IntPtr selector, Place place);

    static readonly List<UIKitPointer> s_all = [];
    static readonly IntPtr s_location = ObjC.Selector("location"), s_identifier = ObjC.Selector("identifier"), s_number = ObjC.Selector("longLongValue");

    readonly PlatformWindow _window;
    readonly IntPtr _view, _delegate, _interaction;
    PointerLook _look;

    /// <summary>The region UIKit was given for the look, the number it knows it by, and the view with a picture of the node, while the pointer is there.</summary>
    IntPtr _region, _picture;
    (float Width, float Height) _pictured;
    nint _number;
    long _shownAt;
    bool _stale;

    /// <summary>Takes over the pointer of a view, which SDL shows or hides and no more.</summary>
    /// <param name="window">The window whose nodes say how it looks.</param>
    /// <param name="view">The window's view.</param>
    public UIKitPointer(PlatformWindow window, IntPtr view)
    {
        _window = window;
        _view = view;
        var kind = ObjC.Class("UIPointerInteraction");
        var interactions = ObjC.Send(view, "interactions");
        for (nint i = ObjC.GetInt(interactions, ObjC.Selector("count")) - 1; i >= 0; i--)
        {
            var one = ObjC.SendInt(interactions, ObjC.Selector("objectAtIndex:"), i);
            if (ObjC.Send(one, "class") == kind)
            {
                ObjC.Send(view, ObjC.Selector("removeInteraction:"), one);
            }
        }

        var cls = ObjC.DefineClass("NSObject", "IodinePointer", static c =>
        {
            ObjC.AddMethod(c, "pointerInteraction:regionForRequest:defaultRegion:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&RegionFor, "@@:@@@");
            ObjC.AddMethod(c, "pointerInteraction:styleForRegion:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)&StyleFor, "@@:@@");
            ObjC.AddMethod(c, "pointerInteraction:willExitRegion:animator:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&Exits, "v@:@@@");
            ObjC.AddProtocol(c, ObjC.Protocol("UIPointerInteractionDelegate"));
        });
        _delegate = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        _interaction = ObjC.Send(ObjC.Send(kind, "alloc"), ObjC.Selector("initWithDelegate:"), _delegate);
        ObjC.Send(view, ObjC.Selector("addInteraction:"), _interaction);
        s_all.Add(this);
    }

    /// <summary>Has UIKit ask again: the node under a pointer that stands still is another, or asks for another shape.</summary>
    public void Changed()
    {
        var pool = ObjC.PoolPush();
        try { ObjC.Send(_interaction, "invalidate"); }
        finally { ObjC.PoolPop(pool); }
    }

    static UIKitPointer? Of(IntPtr self)
    {
        foreach (var p in s_all)
        {
            if (p._delegate == self)
            {
                return p;
            }
        }

        return null;
    }

    /// <summary>UIKit asks this with every move, so the region it was given last is given again while the answer stays.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr RegionFor(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr request, IntPtr whole)
    {
        try
        {
            if (Of(self) is { } p)
            {
                var look = p._window.Content?.PointerAt(p._window.ToLogical(GetPoint(request, s_location))) ?? default;
                if (look != p._look)
                {
                    p.Turn(look);
                }

                return p._region != 0 ? p._region : whole;
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return whole;
    }

    /// <summary>The pointer is to look another way. A node that only moved or changed its size, as in a list that scrolls under the pointer, keeps its picture.</summary>
    void Turn(in PointerLook look)
    {
        if (look with { Region = _look.Region } != _look)
        {
            LetPictureGo();
        }

        ObjC.Release(_region);
        _region = 0;
        _look = look;
        if (look.Node != 0)
        {
            _number = look.GetHashCode();
            var number = ObjC.SendInt(ObjC.Class("NSNumber"), ObjC.Selector("numberWithLongLong:"), _number);
            _region = ObjC.Send(WithRect(ObjC.Class("UIPointerRegion"), ObjC.Selector("regionWithRect:identifier:"), InPoints(look.Region), number), "retain");
        }
    }

    void LetPictureGo()
    {
        ObjC.Release(_picture);
        _picture = 0;
    }

    /// <summary>
    /// The pointer leaves a region: the picture there isn't kept up to date any longer. UIKit asks for the next region first,
    /// so the one it leaves may not be the last it was given.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Exits(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr region, IntPtr animator)
    {
        try
        {
            if (Of(self) is { } p && ObjC.GetInt(ObjC.Send(region, s_identifier), s_number) == p._number)
            {
                p.LetPictureGo();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>
    /// A frame of the window is done: a picture of a node shows the node as it is now, such as pressed. It is read back from
    /// the GPU, so one is made at most every twentieth of a second.
    /// </summary>
    /// <param name="presented">Whether the frame drew anything.</param>
    /// <returns><see langword="true"/> if the picture is still to be made, with a later frame.</returns>
    public bool Drawn(bool presented)
    {
        _stale |= presented;
        if (_picture == 0 || !_stale)
        {
            return false;
        }

        long now = Clock.Now;
        if (now - _shownAt < Stopwatch.Frequency / 20)
        {
            return true;
        }

        _shownAt = now;
        _stale = false;
        var pool = ObjC.PoolPush();
        try { UIKitPreview.Show(_window, _look.Region, _picture); }
        finally { ObjC.PoolPop(pool); }

        return false;
    }

    Rect InPoints(Bounds b)
    {
        float k = _window.PointsPerPixel;
        return new(b.X * k, b.Y * k, b.Width * k, b.Height * k);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr StyleFor(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr region)
    {
        try
        {
            if (Of(self) is { } p && p._look.Node != 0)
            {
                return p._look.Effect != PointerEffect.None ? p.Around(p._look) : Shaped(p._look, p._window.PointsPerPixel);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    /// <summary>A pointer of a shape. The system has no hand and no sign for what can't be done, and shows its circle for those.</summary>
    internal static IntPtr Shaped(in PointerLook look, float scale)
    {
        const nuint Vertical = 2;
        var style = ObjC.Class("UIPointerStyle");
        switch (look.Cursor)
        {
            case CursorStyle.Text:
                var beam = Beam(ObjC.Class("UIPointerShape"), ObjC.Selector("beamWithPreferredLength:axis:"), look.Line * scale, Vertical);
                return ObjC.Send(style, ObjC.Selector("styleWithShape:constrainedAxes:"), beam, 0);
            case CursorStyle.Crosshair:
                const double Arm = 11, Half = 0.75;
                var path = Rounded(new Rect(-Half, -Arm, 2 * Half, 2 * Arm), Half);
                ObjC.Send(path, ObjC.Selector("appendPath:"), Rounded(new Rect(-Arm, -Half, 2 * Arm, 2 * Half), Half));
                return ObjC.Send(style, ObjC.Selector("styleWithShape:constrainedAxes:"), ObjC.Send(ObjC.Class("UIPointerShape"), ObjC.Selector("shapeWithPath:"), path), 0);
            case CursorStyle.Move: return Arrowed(0, 90, 180, 270);
            case CursorStyle.ResizeEW: return Arrowed(90, 270);
            case CursorStyle.ResizeNS: return Arrowed(0, 180);
            case CursorStyle.ResizeNWSE: return Arrowed(135, 315);
            case CursorStyle.ResizeNESW: return Arrowed(45, 225);
            default: return 0;
        }
    }

    static IntPtr Rounded(Rect rect, double radius) =>
        WithRect(ObjC.Class("UIBezierPath"), ObjC.Selector("bezierPathWithRoundedRect:cornerRadius:"), rect, radius);

    /// <summary>The system's circle with arrows around it, by their angles clockwise from the top.</summary>
    static IntPtr Arrowed(params ReadOnlySpan<int> angles)
    {
        const double Away = 17;
        var arrows = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        foreach (int angle in angles)
        {
            ObjC.Send(arrows, ObjC.Selector("addObject:"), WithPlace(ObjC.Class("UIPointerAccessory"), ObjC.Selector("arrowAccessoryWithPosition:"), new Place(Away, angle * Math.PI / 180)));
        }

        var style = ObjC.Send(ObjC.Class("UIPointerStyle"), "systemPointerStyle");
        ObjC.Send(style, ObjC.Selector("setAccessories:"), arrows);
        return style;
    }

    /// <summary>
    /// A pointer that does something with a node. UIKit does it to a view, so one stands where the node is: a clear one for a
    /// highlight, which shows the node through it, and a picture of the node where it is to rise or grow.
    /// </summary>
    IntPtr Around(in PointerLook look)
    {
        var at = InPoints(look.Region);
        var effect = look.Effect;
        if (effect == PointerEffect.Automatic)
        {
            const double Small = 60, Large = 160;
            effect = at.Height > Small || at.Width > Large ? PointerEffect.Hover : PointerEffect.Highlight;
        }

        var view = effect == PointerEffect.Highlight ? UIKitPreview.View(_window, look.Region, false) : Pictured(look.Region);
        var preview = UIKitPreview.Of(_window, _view, look.Region, look.Radius, view);
        var made = ObjC.Send(ObjC.Class(effect switch
        {
            PointerEffect.Lift => "UIPointerLiftEffect",
            PointerEffect.Hover => "UIPointerHoverEffect",
            _ => "UIPointerHighlightEffect",
        }), ObjC.Selector("effectWithPreview:"), preview);
        var shape = effect == PointerEffect.Highlight ? WithRect(ObjC.Class("UIPointerShape"), ObjC.Selector("shapeWithRoundedRect:cornerRadius:"), at, look.Radius * _window.PointsPerPixel) : 0;
        return ObjC.Send(ObjC.Class("UIPointerStyle"), ObjC.Selector("styleWithEffect:shape:"), made, shape);
    }

    /// <summary>
    /// The view with the picture of the node. A node that a view's edge cuts off as it scrolls has another size with each
    /// frame, so a view of another size starts with the picture there was, and a frame brings the new one when it is due.
    /// </summary>
    IntPtr Pictured(Bounds region)
    {
        if (_picture != 0 && _pictured == (region.Width, region.Height))
        {
            return _picture;
        }

        bool first = _picture == 0;
        var view = first ? UIKitPreview.View(_window, region, true) : UIKitPreview.Resized(_window, region, _picture);
        LetPictureGo();
        _picture = ObjC.Send(view, "retain");
        _pictured = (region.Width, region.Height);
        _stale = !first;
        if (first)
        {
            _shownAt = Clock.Now;
        }
        else
        {
            _window.RequestFrame();
        }

        return view;
    }

    public void Dispose()
    {
        if (s_all.Remove(this))
        {
            ObjC.Send(_view, ObjC.Selector("removeInteraction:"), _interaction);
            ObjC.Release(_interaction);
            ObjC.Release(_delegate);
            ObjC.Release(_region);
            LetPictureGo();
        }
    }
}
