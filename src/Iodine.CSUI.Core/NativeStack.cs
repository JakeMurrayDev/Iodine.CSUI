using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Rendering;

using Silk.NET.WebGPU;

namespace Iodine.CSUI;

/// <summary>Defines what a <see cref="NativeStack"/> asks of its window, and tells it, in the system's points.</summary>
internal interface INativeStackHost
{
    /// <summary>Gets the item whose view a pointer meets at a point: the uppermost thing there.</summary>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <returns>The item, or <see langword="null"/> where something of the window's own takes the pointer.</returns>
    NativeItem? NativeUnder(double x, double y);

    /// <summary>A pointer went down on one of the views, which is about to get it.</summary>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="button">The button.</param>
    /// <param name="pointer">What pressed.</param>
    void NativePressed(double x, double y, MouseButton button, PointerKind pointer);

    /// <summary>Gets a value indicating whether the window draws the frames it asks for: not while nobody sees it.</summary>
    /// <value><see langword="true"/> if it does.</value>
    bool DrawsFrames { get; }
}

/// <summary>
/// The system's views a window shows over its own drawing, and the see-through Metal layers between and above them for what
/// the scene draws over them.
/// </summary>
/// <remarks>
/// <para>It is one view over the window's Metal view, under whatever types text. In it, from the back: the views of level 1,
/// what the scene draws at level 1, the views of level 2, and so on, as <see cref="Scene.LevelCount"/> has them. A level the
/// scene draws nothing at has no layer, so one exists only while something lies over a view.</para>
/// <para>Each hosted view sits in three of ours: one with the box it is clipped to, one with a rounded clip around it, and
/// one with its own box, corners, transform and opacity. They change with a frame, in the transaction that shows it.</para>
/// </remarks>
internal sealed unsafe class NativeStack : IDisposable
{
    static readonly List<NativeStack> s_stacks = [];
    static readonly IntPtr s_label = ObjC.Selector("accessibilityLabel"), s_setLabel = ObjC.Selector("setAccessibilityLabel:");

    readonly INativeStackHost _window;
    readonly GpuContext _gpu;
    readonly IntPtr _root;
    readonly List<Overlay> _overlays = [];
    readonly List<Shown> _shown = [];
    readonly Action<Scene> _place;
    readonly List<IntPtr> _order = [], _next = [];
    double _width, _height, _density;
    bool _resized, _disposed;
    int _stamp;
    bool _bright;

    /// <summary>A Metal layer over some of the views, and what is drawn into it this frame.</summary>
    sealed class Overlay
    {
        public IntPtr View, Layer;
        public Surface* Surface;
        public SurfaceTexture Got;
        public TextureView* Target;
        public int Width, Height;
        public TextureFormat Format;
        public bool Copyable, Used;
    }

    /// <summary>What a view was last given, so only what changed is sent to it.</summary>
    internal record struct Given(Bounds Box, Matrix3x2 Transform, float Opacity, Corners Radii, Bounds Mask, Bounds Clip, Corners ClipRadii, float Density);

    /// <summary>An item the stack shows, and the views it is shown with.</summary>
    internal sealed class Shown(NativeStack stack, NativeItem item)
    {
        public readonly NativeItem Item = item;
        public readonly NativeStack Stack = stack;

        /// <summary>The views from the outside in: the clip, the rounded clip, and the box. Glass in a group has the last alone.</summary>
        public IntPtr Mask, Clip, Box;
        public Shown? Group;
        public NativeGlassLook? Look;
        public float Spacing = -1;
        public bool Turned;
        public int Stamp;
        internal Given Last;

        /// <summary>Gets a value indicating whether the window will draw a frame in which the views can go, with what is drawn around them.</summary>
        /// <value><see langword="false"/> for a window nobody sees: a frame of it may never come.</value>
        public bool GoesWithFrame => Stack._window.DrawsFrames;
        WindowAccessibility? _heardBy;
        string? _label;

        /// <summary>
        /// Has assistive technology find a hosted view itself, or stop finding it, and calls it what the app calls its node if
        /// it has no name of its own.
        /// </summary>
        /// <param name="by">What names it there, or <see langword="null"/> if it isn't to be found.</param>
        /// <param name="label">What the app calls the node.</param>
        public void Hear(WindowAccessibility? by, string? label)
        {
            if (label != _label && Item.View != 0)
            {
                var pool = ObjC.PoolPush();
                try
                {
                    var own = ObjC.Send(Item.View, s_label);
                    if (own == 0 || (_label != null && UIKit.Text(own) == _label))
                    {
                        ObjC.Send(Item.View, s_setLabel, label == null ? 0 : UIKit.String(label));
                    }
                }
                finally { ObjC.PoolPop(pool); }

                _label = label;
            }

            if (by == _heardBy)
            {
                return;
            }

            _heardBy?.RemoveNativeView(Item.View);
            by?.AddNativeView(Item.View, first: false, Item);
            _heardBy = by;
        }

        /// <summary>Takes the views off the window, now, and lets go of them.</summary>
        public void Remove()
        {
            if (Box == 0)
            {
                return;
            }

            Hear(null, _label);
            if (Item.View != 0 && ObjC.Send(Item.View, "superview") == Box)
            {
                AppleView.Remove(Item.View);
            }

            Stack._shown.Remove(this);
            Stack._order.Remove(Mask);
            AppleView.Remove(Mask != 0 ? Mask : Box);
            ObjC.Release(Box);
            ObjC.Release(Clip);
            ObjC.Release(Mask);
            (Box, Clip, Mask) = (0, 0, 0);
            Item.Hidden();
        }
    }

    /// <summary>Puts an empty stack over a window's drawing.</summary>
    /// <param name="window">The window, which says what lies where.</param>
    /// <param name="gpu">The GPU the layers are drawn with.</param>
    /// <param name="parent">The view to put the stack in.</param>
    /// <param name="above">The view of <paramref name="parent"/>'s to put it right above, or 0 for under all of them.</param>
    public NativeStack(INativeStackHost window, GpuContext gpu, IntPtr parent, IntPtr above)
    {
        _window = window;
        _gpu = gpu;
        _place = Place;
        IntPtr hit = OperatingSystem.IsIOS()
            ? (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr, IntPtr>)&TouchHits
            : (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ObjC.CGPoint, IntPtr>)&PointerHits;
        _root = AppleView.New(AppleView.DefineStack(hit), default);
        AppleView.AddAt(parent, _root, 0, above);
        NativePresses.Watch(_root);
        s_stacks.Add(this);
    }

    /// <summary>Gets the view that holds all of it, which lies under whatever else the framework has over its drawing.</summary>
    /// <value>The view.</value>
    public IntPtr Root => _root;

    /// <summary>Gets a value indicating whether the last frame showed none of the system's views, so the window can do without the stack.</summary>
    /// <value><see langword="true"/> if it is empty.</value>
    public bool IsEmpty => _shown.Count == 0;

    /// <summary>Gets a value indicating whether one of the views, or something in one, has the keyboard.</summary>
    /// <value><see langword="true"/> if one has.</value>
    public bool HasKeyboard
    {
        get
        {
            var pool = ObjC.PoolPush();
            try { return AppleView.HasKeyboard(_root); }
            finally { ObjC.PoolPop(pool); }
        }
    }

    /// <summary>Takes the keyboard from the views, back to the window.</summary>
    public void TakeKeyboard() => AppleView.TakeKeyboard(_root);

    /// <summary>Gets the number of see-through layers there are now, for checks.</summary>
    /// <value>The number of layers.</value>
    public int LayerCount => _overlays.Count;

    /// <summary>
    /// Draws a frame into the window's surface and the layers over the system's views, and shows all of it at once. The
    /// window's surface has its drawable already, since <see cref="StepPresenter.Begin"/>.
    /// </summary>
    /// <param name="scene">The finished scene.</param>
    /// <param name="renderer">What draws it.</param>
    /// <param name="surface">The window's surface.</param>
    /// <param name="window">What the window's surface gave to draw into.</param>
    /// <param name="format">The format of the window's surface, which the layers share, as they share its pipelines.</param>
    /// <param name="width">The window's width in device pixels.</param>
    /// <param name="height">The window's height in device pixels.</param>
    /// <param name="density">The device pixels to one of the system's points.</param>
    /// <param name="stats">What the frame took.</param>
    /// <returns><see langword="true"/> if the frame shows; <see langword="false"/> if a layer has nothing to draw into now.</returns>
    public bool Show(Scene scene, SceneRenderer renderer, Surface* surface, in SceneTarget window, TextureFormat format, int width, int height, float density, out GpuFrameStats stats)
    {
        var targets = stackalloc SceneTarget[scene.LevelCount];
        targets[0] = window;
        stats = default;
        bool shown = false;
        var pool = ObjC.PoolPush();
        try
        {
            if (Acquire(scene, targets, format, width, height, density))
            {
                stats = renderer.Render(scene, targets, scene.LevelCount, wait: false);
                Present(scene, surface);
                shown = true;
            }
        }
        finally
        {
            if (!shown)
            {
                Cancel();
            }

            ObjC.PoolPop(pool);
        }

        return shown;
    }

    /// <summary>Gets a drawable for every level the scene draws at above the first, or returns <see langword="false"/> if one can't be had now.</summary>
    bool Acquire(Scene scene, SceneTarget* targets, TextureFormat format, int width, int height, float density)
    {
        Fit(width, height, density);
        int used = 0;
        for (int level = 1; level < scene.LevelCount; level++)
        {
            targets[level] = default;
            if (!scene.LevelDraws(level))
            {
                continue;
            }

            if (used == _overlays.Count)
            {
                _overlays.Add(NewOverlay());
            }

            var o = _overlays[used++];
            o.Used = true;
            bool reads = o.Copyable || scene.LevelReads(level);
            if (o.Width != width || o.Height != height || o.Copyable != reads || o.Format != format)
            {
                (o.Width, o.Height, o.Copyable, o.Format) = (width, height, reads, format);
                Configure(o, format);
            }

            StepPresenter.Follow(o.Layer, StepPresenter.Works);
            fixed (SurfaceTexture* got = &o.Got)
            {
                _gpu.Api.SurfaceGetCurrentTexture(o.Surface, got);
            }

            if (o.Got.Status != SurfaceGetCurrentTextureStatus.Success)
            {
                o.Width = 0;
                return false;
            }

            o.Target = _gpu.Api.TextureCreateView(o.Got.Texture, null);
            targets[level] = new SceneTarget { Texture = reads ? o.Got.Texture : null, View = o.Target };
        }

        return true;
    }

    /// <summary>
    /// Notes the size of the window, in device pixels. The views and layers take it with the frame that is drawn for it: a
    /// Metal layer has no view to keep Core Animation from sliding it to a size it is given outside of that transaction.
    /// </summary>
    internal void Fit(int width, int height, float density)
    {
        var (w, h) = (width / (double)density, height / (double)density);
        if (w != _width || h != _height || density != _density)
        {
            (_width, _height, _density, _resized) = (w, h, density, true);
        }
    }

    /// <summary>Shows a frame: the drawables of the window and of the layers, and the system's views where the scene has them, all at once.</summary>
    void Present(Scene scene, Surface* surface)
    {
        _gpu.Api.SurfacePresent(surface);
        foreach (var o in _overlays)
        {
            if (o.Used)
            {
                _gpu.Api.SurfacePresent(o.Surface);
            }
        }

        StepPresenter.Commit(_place, scene);
        Release();
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            if (_overlays[i].Used)
            {
                _overlays[i].Used = false;
            }
            else
            {
                Drop(_overlays[i]);
                _overlays.RemoveAt(i);
            }
        }
    }

    /// <summary>Takes off, now, what the window has let go of since its last frame, as it draws none until it is seen again.</summary>
    public void Rest()
    {
        for (int i = _shown.Count - 1; i >= 0; i--)
        {
            if (_shown[i].Item.IsGone)
            {
                _shown[i].Remove();
            }
        }
    }

    /// <summary>Has the layers configured again, for a device made after a loss.</summary>
    public void Renew()
    {
        foreach (var o in _overlays)
        {
            o.Width = 0;
        }
    }

    /// <summary>
    /// Nothing is shown after all: gives back every drawable. A layer that has one still can't be asked for the next, and
    /// one that has none can't be shown, and wgpu ends the process over either.
    /// </summary>
    void Cancel()
    {
        StepPresenter.Cancel();
        Release();
        foreach (var o in _overlays)
        {
            o.Used = false;
        }
    }

    void Release()
    {
        foreach (var o in _overlays)
        {
            if (o.Target != null)
            {
                _gpu.Api.TextureViewRelease(o.Target);
                o.Target = null;
            }

            if (o.Got.Texture != null)
            {
                _gpu.Api.TextureRelease(o.Got.Texture);
                o.Got = default;
            }
        }
    }

    Overlay NewOverlay()
    {
        var o = new Overlay { View = AppleView.New(AppleView.Plain, new AppleView.Rect(0, 0, _width, _height)) };
        o.Layer = AppleView.NewMetalLayer(o.View, _width, _height, _density);
        var metal = new SurfaceDescriptorFromMetalLayer
        {
            Chain = new ChainedStruct { SType = SType.SurfaceDescriptorFromMetalLayer },
            Layer = (void*)o.Layer,
        };
        var desc = new SurfaceDescriptor { NextInChain = &metal.Chain };
        o.Surface = _gpu.Api.InstanceCreateSurface(_gpu.Instance, &desc);
        return o;
    }

    void Configure(Overlay o, TextureFormat format)
    {
        var cfg = new SurfaceConfiguration
        {
            Device = _gpu.Device,
            Format = format,
            Usage = o.Copyable ? TextureUsage.RenderAttachment | TextureUsage.CopySrc : TextureUsage.RenderAttachment,
            Width = PlatformWindow.SurfaceSide(o.Width, _gpu.MaxTextureSide),
            Height = PlatformWindow.SurfaceSide(o.Height, _gpu.MaxTextureSide),
            PresentMode = PresentMode.Fifo,
            AlphaMode = CompositeAlphaMode.Unpremultiplied,
        };
        _gpu.Api.SurfaceConfigure(o.Surface, &cfg);
        DisplayColor.TagSrgb(o.Layer, extended: format == SceneRenderer.WideFormat);
        AppleScreen.SetExtended(o.Layer, _bright);
    }

    /// <summary>The lowest layer over the views, for checks.</summary>
    internal IntPtr FirstLayer => _overlays[0].Layer;

    /// <summary>Has the layers over the views show what is brighter than white, as the window's own does, or stop at it.</summary>
    internal void Brighten(bool on)
    {
        _bright = on;
        foreach (var o in _overlays)
        {
            AppleScreen.SetExtended(o.Layer, on);
        }
    }

    void Drop(Overlay o)
    {
        _gpu.Api.SurfaceRelease(o.Surface);
        AppleView.Remove(o.View);
        ObjC.Release(o.Layer);
        ObjC.Release(o.View);
    }

    /// <summary>Gives every view its place, adds those that came, takes away those that went, and stacks them.</summary>
    internal void Place(Scene scene)
    {
        _stamp++;
        _next.Clear();
        if (_resized)
        {
            _resized = false;
            AppleView.Fill(_root, _width, _height);
            foreach (var o in _overlays)
            {
                AppleView.Resize(o.View, o.Layer, _width, _height, _density);
            }
        }

        int level = 1, overlay = 0;
        foreach (ref readonly var n in scene.Natives)
        {
            for (; level < n.Level; level++)
            {
                Cover(scene, level, ref overlay);
            }

            Place(scene, in n);
        }

        for (; level < scene.LevelCount; level++)
        {
            Cover(scene, level, ref overlay);
        }

        for (int i = _shown.Count - 1; i >= 0; i--)
        {
            if (_shown[i].Stamp != _stamp)
            {
                _shown[i].Remove();
            }
        }

        for (int i = _order.Count - 1; i >= 0; i--)
        {
            if (!_next.Contains(_order[i]))
            {
                AppleView.Remove(_order[i]);
                _order.RemoveAt(i);
            }
        }

        for (int i = 0; i < _next.Count; i++)
        {
            if (i < _order.Count && _order[i] == _next[i])
            {
                continue;
            }

            AppleView.AddAt(_root, _next[i], i, i > 0 ? _next[i - 1] : 0);
            _order.Remove(_next[i]);
            _order.Insert(i, _next[i]);
        }
    }

    void Cover(Scene scene, int level, ref int overlay)
    {
        if (scene.LevelDraws(level))
        {
            _next.Add(_overlays[overlay++].View);
        }
    }

    void Place(Scene scene, in NativePrim n)
    {
        Shown? group = null;
        if (n.Group is { } holder)
        {
            group = holder.Shown is { } there && there.Stack == this ? there : Show(holder, null);
            if (group.Stamp != _stamp)
            {
                group.Stamp = _stamp;
                Hold(group, scene, in n);
                _next.Add(group.Mask);
            }
        }

        var shown = n.Item.Shown is { } was && was.Stack == this && was.Group == group ? was : Show(n.Item, group);
        shown.Stamp = _stamp;
        if (group == null)
        {
            _next.Add(shown.Mask);
        }

        ref readonly var layer = ref scene.Layers[n.Layer];
        var given = new Given(n.Bounds, layer.Transform, layer.Opacity, Within(n.CornerRadii, n.Bounds), default, default, default, (float)_density);
        if (group == null)
        {
            Clips(scene, in n, ref given);
        }

        bool glass = n.Item.View == 0;
        if (glass && shown.Look != n.Item.Look)
        {
            shown.Look = n.Item.Look;
            AppleView.Look(shown.Box, n.Item.Look);
        }

        ref var last = ref shown.Last;
        if (given == last)
        {
            return;
        }

        float density = (float)_density;
        bool all = last.Density != density;
        if (group == null && (all || given.Mask != last.Mask || given.Clip != last.Clip || given.ClipRadii != last.ClipRadii))
        {
            Clip(shown, in given);
        }

        if (all || given.Box != last.Box || given.Transform != last.Transform)
        {
            shown.Turned = AppleView.Place(shown.Box, given.Box, given.Transform, density, shown.Turned);
            if (!glass && (all || given.Box.Size != last.Box.Size))
            {
                AppleView.Fill(n.Item.View, given.Box.Width / density, given.Box.Height / density);
            }
        }

        if (all || given.Opacity != last.Opacity)
        {
            AppleView.Fade(shown.Box, given.Opacity);
        }

        if (all || given.Radii != last.Radii)
        {
            if (glass)
            {
                AppleView.Round(shown.Box, given.Radii, density);
            }
            else
            {
                AppleView.Clip(shown.Box, true, given.Radii, density);
            }
        }

        last = given;
    }

    /// <summary>Radii no larger than half of a box's shorter side, as the scene draws them. One that large makes a circle's corner, whatever the curve.</summary>
    static Corners Within(in Corners radii, in Bounds box)
    {
        float room = MathF.Min(box.Width, box.Height) / 2;
        return new(One(radii.TopLeft, room), One(radii.TopRight, room), One(radii.BottomRight, room), One(radii.BottomLeft, room));

        static float One(float radius, float room) => MathF.Abs(radius) >= room ? room : radius;
    }

    static void Clip(Shown shown, in Given given)
    {
        float density = given.Density;
        AppleView.Window(shown.Mask, given.Mask, density);
        AppleView.Clip(shown.Mask, true, default, density);
        AppleView.Window(shown.Clip, given.Clip, density);
        AppleView.Clip(shown.Clip, !given.ClipRadii.IsZero, given.ClipRadii, density);
    }

    /// <summary>Gives what holds a group's glass the whole window, less what clips its first piece.</summary>
    void Hold(Shown group, Scene scene, in NativePrim first)
    {
        float density = (float)_density;
        var given = new Given { Density = density, Box = new Bounds(0, 0, (float)(_width * _density), (float)(_height * _density)) };
        Clips(scene, in first, ref given);
        if (given != group.Last)
        {
            Clip(group, in given);
            AppleView.Fill(group.Box, _width, _height);
            group.Last = given;
        }

        if (group.Spacing != group.Item.Spacing)
        {
            group.Spacing = group.Item.Spacing;
            AppleView.Space(group.Box, group.Spacing);
        }

        if (group.Look?.Dark != first.Item.Look.Dark)
        {
            group.Look = first.Item.Look;
            AppleView.Theme(group.Box, first.Item.Look.Dark);
        }
    }

    /// <summary>
    /// Works out what of a view shows: its content mask inside every clip around it, and the innermost rounded one of them,
    /// each as the box around it if it is turned.
    /// </summary>
    void Clips(Scene scene, in NativePrim n, ref Given given)
    {
        var whole = new Bounds(0, 0, (float)(_width * _density), (float)(_height * _density));
        var mask = n.ContentMask.Intersect(whole);
        given.Clip = whole;
        for (uint i = scene.Layers[n.Layer].Clip; i != 0; i = scene.Clips[i].Parent)
        {
            ref readonly var clip = ref scene.Clips[i];
            Matrix3x2.Invert(new Matrix3x2(clip.I11, clip.I12, clip.I21, clip.I22, clip.I31, clip.I32), out var m);
            var box = Scene.Transform(clip.Bounds, m);
            mask = mask.Intersect(box);
            if (given.ClipRadii.IsZero && !clip.Radii.IsZero)
            {
                given.Clip = box;
                given.ClipRadii = Within(clip.Radii.Scale(MathF.Sqrt(MathF.Abs(m.GetDeterminant()))), box);
            }
        }

        given.Mask = mask;
    }

    Shown Show(NativeItem item, Shown? group)
    {
        item.Shown?.Remove();
        var frame = new AppleView.Rect(0, 0, _width, _height);
        var shown = new Shown(this, item) { Group = group, Box = item.View != 0 ? AppleView.New(AppleView.Plain, frame) : AppleView.NewGlass(item.Spacing >= 0) };
        if (item.View != 0)
        {
            AppleView.Add(shown.Box, item.View);
        }

        if (group != null)
        {
            AppleView.Add(AppleView.ContentOf(group.Box), shown.Box);
        }
        else
        {
            shown.Mask = AppleView.New(AppleView.Plain, frame);
            shown.Clip = AppleView.New(AppleView.Plain, frame);
            AppleView.Add(shown.Mask, shown.Clip);
            AppleView.Add(shown.Clip, shown.Box);
        }

        item.Shown = shown;
        _shown.Add(shown);
        return shown;
    }

    /// <summary>
    /// What of the stack a pointer meets: the view of the item the window says lies uppermost there, or nothing, which leaves
    /// the pointer to the window.
    /// </summary>
    static IntPtr Meets(IntPtr root, ObjC.CGPoint at, IntPtr e)
    {
        foreach (var stack in s_stacks)
        {
            if (stack._root == root)
            {
                return stack._window.NativeUnder(at.X, at.Y) is { Shown: { } shown } && shown.Stack == stack ? AppleView.Hit(root, shown.Box, at, e) : 0;
            }
        }

        return 0;
    }

    /// <summary>A pointer went down on one of the views, which takes it.</summary>
    /// <param name="root">The view around them all.</param>
    /// <param name="at">Where, in its coordinates.</param>
    /// <param name="button">The button.</param>
    /// <param name="pointer">What pressed.</param>
    internal static void Pressed(IntPtr root, ObjC.CGPoint at, MouseButton button, PointerKind pointer)
    {
        foreach (var stack in s_stacks)
        {
            if (stack._root == root)
            {
                stack._window.NativePressed(at.X, at.Y, button, pointer);
                return;
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr TouchHits(IntPtr self, IntPtr cmd, ObjC.CGPoint at, IntPtr e)
    {
        try
        {
            return Meets(self, at, e);
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr PointerHits(IntPtr self, IntPtr cmd, ObjC.CGPoint at)
    {
        try
        {
            return Meets(self, AppleView.FromAround(self, at), 0);
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 0;
    }

    /// <summary>Takes every view and layer off the window.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        s_stacks.Remove(this);
        while (_shown.Count > 0)
        {
            _shown[^1].Remove();
        }

        Release();
        foreach (var o in _overlays)
        {
            Drop(o);
        }

        _overlays.Clear();
        AppleView.Remove(_root);
        ObjC.Release(_root);
    }
}
