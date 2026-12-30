using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

using static SDL.SDL3;

namespace Iodine.CSUI;

public sealed unsafe partial class PlatformWindow
{
    UIKitScroll? _scroll;
    UIKitPointer? _pointer;
    UIKitPen? _uiKitPen;
    UIKitDrag? _uiKitDrag;
    UIKitMenu? _uiKitMenu;
    Scene? _shown;

    /// <summary>What the window shows, which the system asks about places in it, or null before there is any.</summary>
    internal IWindowContent? Content { get; set; }

    /// <summary>Whether the window's pixels have blue first.</summary>
    internal bool IsBgra => _format is TextureFormat.Bgra8Unorm or TextureFormat.Bgra8UnormSrgb;

    /// <summary>UIKit's points to a logical pixel.</summary>
    internal float PointsPerPixel => 1 / _toLogical;

    /// <summary>
    /// Has a window on iOS hear what UIKit says beyond SDL, a trackpad's and a wheel's scrolling, and answer what it asks
    /// about a place, as how the pointer looks there.
    /// </summary>
    void HearUIKit(IntPtr uiWindow)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var view = ObjC.Send(ObjC.Send(uiWindow, "rootViewController"), "view");
            _scroll = new UIKitScroll(this, view);
            _pointer = new UIKitPointer(this, view);
            _uiKitPen = new UIKitPen(this, view);
            _uiKitDrag = new UIKitDrag(this, view);
            _uiKitMenu = new UIKitMenu(this, view);
        }
        finally { ObjC.PoolPop(pool); }
    }

    void LeaveUIKit()
    {
        _scroll?.Dispose();
        _pointer?.Dispose();
        _uiKitPen?.Dispose();
        _uiKitDrag?.Dispose();
        _uiKitMenu?.Dispose();
        _pointer = null;
        Content = null;
    }

    bool IWindowHost.AsksPointer => _pointer is not null;

    bool IWindowHost.TakesHolds => _uiKitDrag is not null;

    void IWindowHost.PointerStale() => _pointer?.Changed();

    /// <summary>Works out which of the window's pixels a part of it covers, for <see cref="ReadPart"/>.</summary>
    /// <param name="region">The part, in logical pixels.</param>
    /// <param name="x">The first pixel's column.</param>
    /// <param name="y">Its row.</param>
    /// <param name="width">How many pixels wide the part is.</param>
    /// <param name="height">How many pixels tall it is.</param>
    /// <returns><see langword="false"/> where nothing of the part is on the window, or nothing is drawn yet.</returns>
    internal bool PartOf(Bounds region, out int x, out int y, out int width, out int height)
    {
        var size = _shown?.ViewportDevice ?? default;
        var part = region.Scale(_scale);
        x = (int)MathF.Floor(MathF.Max(part.X, 0));
        y = (int)MathF.Floor(MathF.Max(part.Y, 0));
        width = (int)MathF.Min(MathF.Ceiling(part.X + part.Width), size.Width) - x;
        height = (int)MathF.Min(MathF.Ceiling(part.Y + part.Height), size.Height) - y;
        return width > 0 && height > 0 && !_renderer.Stale;
    }

    /// <summary>Reads the pixels of a part of the window as its last frame shows it, with what lies behind and over the part in them.</summary>
    /// <param name="x">The part's first column, as <see cref="PartOf"/> gave it.</param>
    /// <param name="y">Its first row.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <param name="pixels">Takes the pixels, 4 bytes each in the window's own format.</param>
    internal void ReadPart(int x, int y, int width, int height, Span<byte> pixels)
    {
        var scene = _shown!;
        using var target = new OffscreenTarget(Gpu, (uint)scene.ViewportDevice.Width, (uint)scene.ViewportDevice.Height, _format);
        _renderer.Render(scene, target.Texture, target.View, wait: false);
        target.ReadPixels((uint)x, (uint)y, (uint)width, (uint)height, pixels);
    }

    /// <summary>Who takes a file or text dropped at a place: a node, or the window's input where nothing is mounted in it.</summary>
    internal Action<string>? TakerAt(Point at, bool file) =>
        Content is { } content ? content.TakerAt(at, file) : s => Raise(file ? new FileDropEvent(at, s) : new TextDropEvent(at, s));

    /// <summary>A place UIKit gives in a window's view, in logical pixels.</summary>
    internal Point ToLogical(ObjC.CGPoint at) => ToLogical((float)at.X, (float)at.Y);

    /// <summary>A trackpad or a wheel scrolled, as UIKit tells it. A wheel's notch says nothing when it ends.</summary>
    /// <param name="at">
    /// Where the pointer is, in UIKit's points, or null if that isn't known. UIKit's own answer is off by the first few points
    /// of the scroll, so the pointer's last place is taken where it is as near.
    /// </param>
    /// <param name="by">How far the content moves.</param>
    /// <param name="speed">How fast it moves as the fingers lift, in points a second.</param>
    /// <param name="phase">Where in the gesture it comes.</param>
    /// <param name="precise">Whether it comes from a trackpad.</param>
    internal void Scrolled(ObjC.CGPoint? at, ObjC.CGPoint by, ObjC.CGPoint speed, ScrollPhase phase, bool precise)
    {
        var delta = ToLogical(by);
        if (!precise && delta == default)
        {
            return;
        }

        const float Near = 24;
        float x, y;
        SDL_GetMouseState(&x, &y);
        var position = at is { } told && (Math.Abs(told.X - x) > Near || Math.Abs(told.Y - y) > Near) ? ToLogical(told) : ToLogical(x, y);
        _link?.Touched(Clock.Now);
        var mods = SdlInput.Mods(SDL_GetModState());
        if (phase == ScrollPhase.Ended && precise && delta != default)
        {
            Raise(new ScrollWheelEvent(position, delta, mods, precise) { Phase = ScrollPhase.Changed });
            delta = default;
        }

        Raise(new ScrollWheelEvent(position, delta, mods, precise) { Phase = precise ? phase : ScrollPhase.None, Velocity = ToLogical(speed) });
        MainRunLoop.Wake();
    }
}
