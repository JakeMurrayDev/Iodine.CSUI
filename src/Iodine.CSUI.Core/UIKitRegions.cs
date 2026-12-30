using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Where the corners and the fold of the screen are in a window, and how round it is, on iOS. UIKit tells a view that asked for either while it was
/// laid out when to ask again, so a view nobody sees asks: a frame then only reads what it noted.
/// </summary>
internal sealed unsafe partial class UIKitRegions : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";
    const nint AcrossAxis = 1, DownAxis = 2;
    const nint AllCorners = -1;
    const nint FlexibleWidth = 1 << 1, FlexibleHeight = 1 << 4;

    [StructLayout(LayoutKind.Sequential)]
    struct EdgeInsets
    {
        public double Top, Left, Bottom, Right;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public double X, Y, Width, Height;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial EdgeInsets GetInsets(IntPtr receiver, IntPtr selector, IntPtr region);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial Rect GetRect(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial double GetRadius(IntPtr receiver, IntPtr selector, nint corner);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr InitFrame(IntPtr receiver, IntPtr selector, Rect frame);

    static readonly List<UIKitRegions> s_all = [];
    static readonly IntPtr s_insetsFor = ObjC.Selector("edgeInsetsForLayoutRegion:"), s_regionsOf = ObjC.Selector("reservedRegionsOfKind:"),
        s_radiusOf = ObjC.Selector("effectiveRadiusForCorner:");

    readonly PlatformWindow _window;
    readonly IntPtr _watch;
    readonly bool _saysCorners, _saysFold, _saysRadius;
    Edges _area;

    /// <summary>The safe area for a row at the top or bottom, clear of the corners by being shorter. In UIKit's points, as are the others.</summary>
    public Edges Row { get; private set; }

    /// <summary>The safe area for a column at a side.</summary>
    public Edges Column { get; private set; }

    /// <summary>The strip the window should divide at, while the phone is partly folded.</summary>
    public Bounds? Fold { get; private set; }

    /// <summary>How round the window's corners are: a view that fills it and asks for corners that go with what is around it is given them.</summary>
    public float Radius { get; private set; }

    public UIKitRegions(IntPtr view, PlatformWindow window)
    {
        _window = window;
        var cls = ObjC.DefineClass("UIView", "IodineRegionWatch", static c =>
            ObjC.AddMethod(c, "layoutSubviews", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&LaidOut, "v@:"));
        _watch = InitFrame(ObjC.Send(cls, "alloc"), ObjC.Selector("initWithFrame:"), GetRect(view, ObjC.Selector("bounds")));
        _saysCorners = ObjC.Responds(_watch, s_insetsFor);
        _saysFold = ObjC.Responds(_watch, s_regionsOf);
        _saysRadius = ObjC.Responds(_watch, s_radiusOf);
        if (_saysRadius)
        {
            var concentric = ObjC.Send(ObjC.Class("UICornerRadius"), "containerConcentricRadius");
            ObjC.Send(_watch, ObjC.Selector("setCornerConfiguration:"), ObjC.Send(ObjC.Class("UICornerConfiguration"), ObjC.Selector("configurationWithRadius:"), concentric));
        }

        s_all.Add(this);
        ObjC.SendInt(_watch, ObjC.Selector("setAutoresizingMask:"), FlexibleWidth | FlexibleHeight);
        ObjC.SendBool(_watch, ObjC.Selector("setUserInteractionEnabled:"), 0);
        ObjC.Send(view, ObjC.Selector("insertSubview:atIndex:"), _watch, 0);
        Read();
    }

    /// <summary>Asks again in the same frame when the safe area changed, before UIKit has laid the view out.</summary>
    public void Follow(Edges area)
    {
        if (area != _area)
        {
            _area = area;
            Read();
        }
    }

    /// <summary>Notes where they are now.</summary>
    /// <returns><see langword="true"/> if something changed; otherwise, <see langword="false"/>.</returns>
    bool Read()
    {
        var before = (Row, Column, Fold, Radius);
        if (_saysCorners)
        {
            (Row, Column) = (Corners(AcrossAxis), Corners(DownAxis));
        }

        if (_saysFold)
        {
            Fold = Division();
        }

        if (_saysRadius)
        {
            Radius = (float)GetRadius(_watch, s_radiusOf, AllCorners);
        }

        return before != (Row, Column, Fold, Radius);
    }

    Edges Corners(nint axis)
    {
        var region = ObjC.SendInt(ObjC.Class("UIViewLayoutRegion"), ObjC.Selector("safeAreaLayoutRegionWithCornerAdaptation:"), axis);
        var insets = GetInsets(_watch, s_insetsFor, region);
        return new Edges((float)insets.Top, (float)insets.Right, (float)insets.Bottom, (float)insets.Left);
    }

    Bounds? Division()
    {
        var regions = ObjC.Send(_watch, s_regionsOf, ObjC.Send(ObjC.Class("UIViewReservedRegionKind"), "divisionRegionKind"));
        nint count = regions == 0 ? 0 : ObjC.GetInt(regions, ObjC.Selector("count"));
        for (nint i = 0; i < count; i++)
        {
            var region = ObjC.SendInt(regions, ObjC.Selector("objectAtIndex:"), i);
            if (ObjC.GetBool(region, ObjC.Selector("isActive")) != 0)
            {
                var at = GetRect(region, ObjC.Selector("frame"));
                return new Bounds((float)at.X, (float)at.Y, (float)at.Width, (float)at.Height);
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void LaidOut(IntPtr self, IntPtr cmd)
    {
        try
        {
            foreach (var regions in s_all)
            {
                if (regions._watch == self && regions.Read())
                {
                    regions._window.RequestFrame();
                    MainRunLoop.Wake();
                }
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    public void Dispose()
    {
        if (s_all.Remove(this))
        {
            ObjC.Send(_watch, "removeFromSuperview");
            ObjC.Release(_watch);
        }
    }
}
