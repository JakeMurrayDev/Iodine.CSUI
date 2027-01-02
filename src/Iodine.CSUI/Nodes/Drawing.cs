using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies how an image fills its box.</summary>
public enum ImageFit : byte
{
    /// <summary>Specifies the image as large as fits whole, centered: the box may show around it.</summary>
    Contain,

    /// <summary>Specifies the image as small as covers the box, centered: the image may be cut at two sides.</summary>
    Cover,

    /// <summary>Specifies the image stretched to the box.</summary>
    Fill,

    /// <summary>Specifies the image at its natural size, centered and cut by the box.</summary>
    None,

    /// <summary>Specifies <see cref="None"/>, or <see cref="Contain"/> when that is smaller.</summary>
    ScaleDown,
}

/// <summary>Specifies where <see cref="Node.ScrollIntoView"/> puts a node in each scroll view around it.</summary>
public enum ScrollAlign : byte
{
    /// <summary>Specifies scrolling the least that shows the node, and not at all if it already shows.</summary>
    /// <remarks>A node larger than the view aligns its start, unless it fills the view already.</remarks>
    Nearest,

    /// <summary>Specifies the node's start at the view's start.</summary>
    Start,

    /// <summary>Specifies the node's center at the view's center.</summary>
    Center,

    /// <summary>Specifies the node's end at the view's end.</summary>
    End,
}

/// <summary>
/// Represents what a canvas node draws into during paint: paths, rectangles and images in logical px from the
/// canvas's top-left.
/// </summary>
/// <remarks>A canvas is valid only inside the draw callback.</remarks>
public sealed class Canvas
{
    internal Scene Scene = null!;
    internal TextSystem Text = null!;
    internal Point Origin;
    internal float Scale;
    internal Bounds Mask;

    /// <summary>Initializes a new instance of the <see cref="Canvas"/> class.</summary>
    /// <remarks>
    /// A canvas node's draw callback is given the canvas to draw into. A canvas made here belongs to no window and has
    /// nothing to draw into.
    /// </remarks>
    public Canvas()
    {
    }

    /// <summary>Gets the canvas's size.</summary>
    /// <value>The size of the canvas's content box, in logical px.</value>
    public Size Size { get; internal set; }

    Matrix3x2 ToDevice => Matrix3x2.CreateScale(Scale) * Matrix3x2.CreateTranslation(Origin.X * Scale, Origin.Y * Scale);

    /// <summary>Fills a path.</summary>
    /// <param name="path">The path, in logical px from the canvas's top-left.</param>
    /// <param name="color">The fill color.</param>
    /// <param name="rule">The rule that decides which parts of the path are inside.</param>
    public void Fill(VectorPath path, Rgba color, FillRule rule = FillRule.NonZero) =>
        Text.Paths.Paint(Scene, path, ToDevice, color, Mask, rule);

    /// <summary>Strokes a path's outline.</summary>
    /// <param name="path">The path, in logical px from the canvas's top-left.</param>
    /// <param name="stroke">The stroke's width, joins and caps.</param>
    /// <param name="color">The stroke color.</param>
    public void Stroke(VectorPath path, StrokeStyle stroke, Rgba color) =>
        Text.Paths.Paint(Scene, path, ToDevice, color, Mask, stroke: stroke);

    /// <summary>Draws a line through points, with round corners and ends, such as a chart's.</summary>
    /// <param name="points">The points, in logical px from the canvas's top-left. They are read before this returns.</param>
    /// <param name="width">The line's width, in logical px.</param>
    /// <param name="color">The line's color.</param>
    /// <remarks>
    /// Unlike <see cref="Stroke"/> it makes no path and keeps none: the GPU draws the line from its points. So use it
    /// for a line that changes often, such as one that follows live data, where a path would be rasterized anew each time.
    /// </remarks>
    public void StrokeLine(ReadOnlySpan<Point> points, float width, Rgba color) => Scene.InsertLine(points, Origin, Scale, width, color, Mask);

    /// <summary>Fills the area between a line through points and a level, such as the one under a chart's line.</summary>
    /// <param name="points">
    /// The points, in logical px from the canvas's top-left, in order from left to right or from right to left. They are
    /// read before this returns.
    /// </param>
    /// <param name="level">How far below the canvas's top the level is, in logical px.</param>
    /// <param name="color">The fill color. One that is see-through comes out even.</param>
    /// <remarks>The GPU draws it from its points, as <see cref="StrokeLine"/> does a line. It may lie on both sides of the level.</remarks>
    public void FillArea(ReadOnlySpan<Point> points, float level, Rgba color) => Scene.InsertArea(points, level, Origin, Scale, color, Mask);

    /// <summary>Fills a rectangle, with rounded corners and a border if given.</summary>
    /// <remarks>It draws the same quad a box draws, whose rounded corners turn as the canvas's do (see <see cref="Style.CornerCurve"/>).</remarks>
    /// <param name="rect">The rectangle, in logical px from the canvas's top-left.</param>
    /// <param name="color">The fill color.</param>
    /// <param name="corners">The corner radii, in logical px.</param>
    /// <param name="border">The border width, in logical px; 0 for none.</param>
    /// <param name="borderColor">The border color.</param>
    public void FillRect(Bounds rect, Rgba color, Corners corners = default, float border = 0, Rgba borderColor = default)
    {
        var b = rect.Offset(Origin).Scale(Scale);
        Scene.InsertQuad(new QuadPrim
        {
            Bounds = b,
            ContentMask = Mask,
            Background = color,
            BorderColor = borderColor,
            BorderWidths = border > 0 ? Edges.All(border * Scale) : default,
            CornerRadii = CornerCurves.Scaled(corners, Scale),
        });
    }

    /// <summary>Draws an image stretched over a rectangle.</summary>
    /// <param name="image">The image.</param>
    /// <param name="rect">The rectangle, in logical px from the canvas's top-left.</param>
    /// <param name="opacity">The opacity, from 0 to 1.</param>
    public void Image(ImageData image, Bounds rect, float opacity = 1) =>
        UiStore.PaintImage(Scene, Text, image, rect.Offset(Origin).Scale(Scale), Mask, opacity);
}

internal enum ContentKind : byte { Image, Svg, Canvas, Native }

/// <summary>What a content leaf (an image, an SVG drawing, a canvas or a view of the system's own) shows.</summary>
internal sealed class NodeContent
{
    public ContentKind Kind;
    public ImageData? Image;
    public ImageStream? Stream;
    public float PixelScale = 1;
    public SvgDocument? Svg;
    public ICanvasDraw? Draw;
    public NativeItem? Native;
    public ImageFit Fit = ImageFit.Contain;
    public CancellationTokenSource? Loading;

    public Size Natural => Kind switch
    {
        ContentKind.Image => Stream is { } s ? new Size(s.Width / PixelScale, s.Height / PixelScale) : Image is { } i ? new Size(i.Width / PixelScale, i.Height / PixelScale) : Size.Zero,
        ContentKind.Svg => Svg?.Size ?? Size.Zero,
        _ => Size.Zero,
    };
}

internal interface ICanvasDraw
{
    void Run(Canvas canvas);
}

sealed class CanvasDraw(Action<Canvas> draw) : ICanvasDraw
{
    public void Run(Canvas canvas) => draw(canvas);
}

/// <summary>A canvas drawn from a value a binding keeps current: no boxing, one object per canvas.</summary>
sealed class CanvasDraw<T>(Action<Canvas, T> draw) : ICanvasDraw
{
    public T Value = default!;
    public void Run(Canvas canvas) => draw(canvas, Value);
}

/// <summary>Per-node drawing effects few nodes have: opacity, a transform, being an overlay, drag-scrolling.</summary>
internal struct NodeEffects
{
    public float Opacity;
    public Transform? Transform;
    public bool KeepLayer;
    public bool Overlay, Snap;
    public int OverlayPriority;
    public bool DragScroll;

    /// <summary>Whether a finger pulls a scroll view past its ends though all it holds fits.</summary>
    public bool Stretches;
    public bool PassThrough;
    public bool Inert;

    /// <summary>Whether being inert takes in the popups built in it, as in a popup that closes or a screen that leaves.</summary>
    public bool InertWithPopups;

    /// <summary>Whether it is drawn over the window and not in what it was built in, so that this being inert doesn't reach it.</summary>
    public bool InFront;

    /// <summary>Whether it is a screen of a stack that moves: what pops up over it is drawn right after it, and while it is inert it keeps presses from what is under it.</summary>
    public bool Travels;
    public int Layer;
    public int LayerStamp;
    public bool Live;

    /// <summary>The app says where the transform comes to rest, which the store keeps.</summary>
    public bool HasGoal;

    /// <summary>The store lists the node among those with a transform.</summary>
    public bool Listed;
    public Bounds PaintBox;
    public float Backdrop;
    public bool Sticky;

    /// <summary>Whether it is drawn over the nodes beside it that follow it.</summary>
    public bool Over;
    public Edges StickTo;
    public GlassEffect? Glass;

    /// <summary>Whether it is among <see cref="UiStore.InMotion"/>, and whether its transform changed since a frame last looked.</summary>
    public bool InMotion, JustMoved;

    /// <summary>Whether whoever last changed its transform said that it moves it no further.</summary>
    public bool Arrived;

    /// <summary>Whether a transition of its transform began since a frame last looked.</summary>
    public bool Sets;

    /// <summary>When its transform last stopped where it was known to, and when a transition last set it on its way, or 0.</summary>
    public long Stopped, SetOut;

    /// <summary>The tick of the animations its transform last changed in, or 0 if something else changed it.</summary>
    public int MovedIn;

    /// <summary>How the node's layer moves what is drawn in <paramref name="b"/>: a press on its glass, then its transform.</summary>
    public readonly Matrix3x2 ToDevice(in Bounds b, float scale)
    {
        var m = Transform is { } t ? t.ToDevice(b, scale) : Matrix3x2.Identity;
        return Glass is { Moves: true } g && !Preferences.Still ? g.Press(in b, scale) * m : m;
    }

    public static NodeEffects New => new() { Opacity = 1 };
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, NodeEffects> _effects = new();
    readonly Dictionary<int, NodeContent> _contents = new();

    /// <summary>A node's effects, made if it has none. Valid until the table next changes size.</summary>
    internal ref NodeEffects EffectsRef(int id)
    {
        ref var e = ref CollectionsMarshal.GetValueRefOrAddDefault(_effects, id, out bool exists);
        if (!exists)
        {
            e = NodeEffects.New;
            Ui[id].Flags |= UiFlags.Effects;
        }
        return ref e;
    }

    /// <summary>A node's effects, or a null reference when it has none.</summary>
    internal ref NodeEffects EffectsOf(int id)
    {
        if ((Ui[id].Flags & UiFlags.Effects) == 0)
        {
            return ref Unsafe.NullRef<NodeEffects>();
        }

        return ref CollectionsMarshal.GetValueRefOrNullRef(_effects, id);
    }

    internal NodeContent? ContentOf(int id) => (Ui[id].Flags & UiFlags.Content) != 0 ? _contents[id] : null;

    void FreeDrawing(int id, UiFlags f)
    {
        if ((f & UiFlags.Effects) != 0)
        {
            _effects.Remove(id, out var fx);
            fx.Glass?.Dispose();
            if (fx.HasGoal)
            {
                _transformGoals!.Remove(id);
            }
        }

        if ((f & UiFlags.Content) != 0 && _contents.Remove(id, out var c))
        {
            c.Loading?.Cancel();
            if (c.Native is { } native)
            {
                native.Dispose();
                ForgetNative(id);
            }
        }
    }

    internal void SetOpacity(Node n, float opacity, bool bound)
    {
        int id = Check(n);
        if (!OwnEffectWritten(id, opacity, null, isTransform: false))
        {
            return;
        }

        ShowOpacity(id, opacity, bound);
        TransitionWritten(id, StyleProps.Opacity);
    }

    /// <summary>Draw the node at <paramref name="opacity"/>: its layer rewritten if it has one, else a repaint gives it one.</summary>
    internal void ShowOpacity(int id, float opacity, bool keepLayer)
    {
        opacity = Math.Clamp(opacity, 0, 1);
        ref var e = ref EffectsRef(id);
        bool keep = e.KeepLayer || keepLayer;
        if (e.Opacity == opacity && e.KeepLayer == keep)
        {
            return;
        }

        bool hadLayer = e.Opacity != 1 || e.KeepLayer;
        e.Opacity = opacity;
        e.KeepLayer = keep;
        if (hadLayer && e.Layer > 0)
        {
            InvalidateBox(id);
        }
        else
        {
            InvalidatePaint(id);
        }
    }

    internal void SetTransform(Node n, Transform? t)
    {
        int id = Check(n);
        if (!OwnEffectWritten(id, null, t, isTransform: true))
        {
            return;
        }

        ShowTransform(id, t);
        TransitionWritten(id, StyleProps.Transform);
    }

    /// <summary>Draw the node through <paramref name="t"/>: its live layer moved, or a repaint makes it live.</summary>
    internal void ShowTransform(int id, Transform? t)
    {
        ref var e = ref EffectsRef(id);
        if (t is { IsIdentity: true })
        {
            t = null;
        }

        if (e.Transform == t)
        {
            return;
        }

        e.Transform = t;
        if (t is not null)
        {
            HasTransforms = true;
            NoteTransformed(id, ref e);
        }

        TransformMoved(id, ref e);
        if (e.Live && e.Layer > 0)
        {
            InvalidateBox(id);
        }
        else
        {
            if (Ui[id].PaintStamp != 0)
            {
                e.Live = true;
            }

            if (e.Glass is { } glass)
            {
                glass.MadeLive = false;
            }

            InvalidatePaint(id);
        }
    }

    internal void SetSticky(Node n, Edges edges)
    {
        int id = Check(n);
        bool on = !(float.IsNaN(edges.Top) && float.IsNaN(edges.Right) && float.IsNaN(edges.Bottom) && float.IsNaN(edges.Left));
        ref var e = ref EffectsOf(id);
        if (Unsafe.IsNullRef(ref e) ? !on : e.Sticky == on && e.StickTo.Equals(edges))
        {
            return;
        }

        ref var fx = ref EffectsRef(id);
        fx.Sticky = on;
        fx.StickTo = edges;
        HasSticky |= on;
        HasLate |= on;
        Tree.MarkMoved(id);
        InvalidatePaint(id);
    }

    internal void SetOver(Node n, bool on)
    {
        int id = Check(n);
        ref var e = ref EffectsOf(id);
        if (Unsafe.IsNullRef(ref e) ? !on : e.Over == on)
        {
            return;
        }

        EffectsRef(id).Over = on;
        HasOver |= on;
        HasLate |= on;
        InvalidatePaint(id);
    }

    /// <summary>Whether a node with effects is drawn after the nodes beside it: it sticks to its scroll view's edges, or lies over them.</summary>
    internal bool IsLate(int id)
    {
        ref var e = ref EffectsOf(id);
        return !Unsafe.IsNullRef(ref e) && (e.Sticky || e.Over);
    }

    /// <summary>The nearest node from <paramref name="id"/> up that is drawn over the nodes beside it, or 0.</summary>
    internal int OverAround(int id)
    {
        while (id != 0 && !((Ui[id].Flags & UiFlags.Effects) != 0 && EffectsOf(id).Over))
        {
            id = Tree.Parent(id);
        }

        return id;
    }

    internal void SetBackdrop(Node n, float radius)
    {
        int id = Check(n);
        radius = Math.Max(0, radius);
        ref var e = ref EffectsOf(id);
        if (Unsafe.IsNullRef(ref e) ? radius == 0 : e.Backdrop == radius)
        {
            return;
        }

        EffectsRef(id).Backdrop = radius;
        InvalidatePaint(id);
    }

    /// <summary>How far the node blurs what is under it, or 0.</summary>
    internal float BackdropOf(int id)
    {
        ref var e = ref EffectsOf(id);
        return Unsafe.IsNullRef(ref e) ? 0 : e.Backdrop;
    }

    internal void SetOverlay(Node n, bool overlay, int priority, bool snap)
    {
        int id = Check(n);
        ref var e = ref EffectsRef(id);
        e.Overlay = overlay;
        e.OverlayPriority = priority;
        e.Snap = snap;
        Tree.MarkMoved(id);
        InvalidatePaint(id);
    }

    internal void SetPassThrough(Node n, bool on)
    {
        int id = Check(n);
        if (!on && !_effects.ContainsKey(id))
        {
            return;
        }

        ref var e = ref EffectsRef(id);
        if (e.PassThrough == on)
        {
            return;
        }

        e.PassThrough = on;
        InvalidatePaint(id);
    }

    internal void SetInert(Node n, bool on, bool withPopups = false)
    {
        int id = Check(n);
        if (!on && !_effects.ContainsKey(id))
        {
            return;
        }

        ref var e = ref EffectsRef(id);
        if (e.Inert == on && e.InertWithPopups == (on && withPopups))
        {
            return;
        }

        (e.Inert, e.InertWithPopups) = (on, on && withPopups);
        InvalidatePaint(id);
        AccessRef(n).Inert = on;
    }

    internal bool IsInert(int id, UiFlags flags) => (flags & UiFlags.Effects) != 0 && EffectsOf(id).Inert;

    internal void SetDragScroll(Node n, bool on)
    {
        int id = Check(n);
        EffectsRef(id).DragScroll = on;
        GainHandler(id, UiFlags.None);
    }

    internal void SetStretches(Node n, bool on) => EffectsRef(Check(n)).Stretches = on;

    internal Node NewContent(NodeContent content)
    {
        var n = NewNode();
        Tree.SetLeaf(n.Id, 0);
        Ui[n.Id].Flags |= UiFlags.Content;
        _contents[n.Id] = content;
        return n;
    }

    /// <summary>Show <paramref name="image"/> (or nothing): a new natural size lays out again, a new image repaints.</summary>
    internal void SetImage(Node n, ImageData? image)
    {
        int id = Check(n);
        var c = ContentOf(id) ?? throw new InvalidOperationException("Iodine: Not an image node.");
        if (ReferenceEquals(c.Image, image))
        {
            return;
        }

        var before = c.Natural;
        c.Image = image;
        ContentChanged(id, c, before);
    }

    internal void SetSvg(Node n, SvgDocument? svg)
    {
        int id = Check(n);
        var c = ContentOf(id)!;
        if (ReferenceEquals(c.Svg, svg))
        {
            return;
        }

        var before = c.Natural;
        c.Svg = svg;
        ContentChanged(id, c, before);
    }

    /// <summary>A node shows something else: it is drawn again, and laid out again if its natural size is another.</summary>
    void ContentChanged(int id, NodeContent c, Size before)
    {
        if (c.Natural != before)
        {
            Tree.MarkDirty(id);
            PartChanged(id);
        }

        InvalidatePaint(id);
    }

    /// <summary>Load an image file on the thread pool, then show it (on this thread). A newer load wins.</summary>
    internal void LoadImage(Node n, string path, ColorRange range)
    {
        int id = Check(n);
        var c = ContentOf(id)!;
        c.Loading?.Cancel();
        var cts = c.Loading = new CancellationTokenSource();
        var dispatcher = Dispatcher.Current;
        var task = ImageData.LoadAsync(path, range, cts.Token);
        task.ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully)
            {
                dispatcher.Post(() =>
                {
                    if (cts.IsCancellationRequested || !n.IsAlive)
                    {
                        return;
                    }

                    SetImage(n, t.Result);
                });
            }
            else if (t.Exception?.InnerException is { } error)
            {
                dispatcher.Post(() =>
                {
                    if (!cts.IsCancellationRequested && n.IsAlive)
                    {
                        Diagnostics.Report(DiagnosticOrigin.Image, "The image " + path + " could not be loaded: " + error.Message, error);
                    }
                });
            }
        }, TaskScheduler.Default);
    }

    Size MeasureContent(int id, float availableWidth)
    {
        var c = _contents[id];
        if (c.Native is { } native)
        {
            var size = native.Natural(availableWidth);
            return new Size(MathF.Min(size.Width, availableWidth), size.Height);
        }

        var natural = c.Natural;
        if (natural.Width <= 0 || natural.Height <= 0)
        {
            return Size.Zero;
        }
        if (float.IsFinite(availableWidth) && availableWidth < natural.Width)
        {
            return new Size(MathF.Max(0, availableWidth), natural.Height * MathF.Max(0, availableWidth) / natural.Width);
        }

        return natural;
    }

    /// <summary>Draw an image's texels over <paramref name="device"/> (device px).</summary>
    internal static void PaintImage(Scene scene, TextSystem text, ImageData image, in Bounds device, in Bounds mask, float opacity)
    {
        if (device.Width > 0 && device.Height > 0)
        {
            PaintSlot(scene, text.Images.Place(image), device, mask, image.SpriteColor(opacity));
        }
    }

    /// <summary>Draw a stream over <paramref name="device"/> (device px): whichever frame is the newest as the window presents.</summary>
    internal static void PaintStream(Scene scene, TextSystem text, ImageStream stream, in Bounds device, in Bounds mask)
    {
        if (device.Width > 0 && device.Height > 0)
        {
            PaintSlot(scene, text.Images.Place(stream), device, mask, Rgba.White);
        }
    }

    static void PaintSlot(Scene scene, ImageSlot slot, in Bounds device, in Bounds mask, Rgba color)
    {
        var s = new SpritePrim
        {
            Bounds = device,
            ContentMask = mask,
            Color = color,
            Texture = (uint)slot.Page,
        };
        s.SetUv(slot.X, slot.Y, slot.Width, slot.Height);
        scene.InsertImage(s);
    }

    /// <summary>Where an image of <paramref name="natural"/> size goes in <paramref name="box"/> for <paramref name="fit"/>.</summary>
    internal static Bounds Fit(in Bounds box, Size natural, ImageFit fit)
    {
        if (natural.Width <= 0 || natural.Height <= 0)
        {
            return box;
        }

        float sx = box.Width / natural.Width, sy = box.Height / natural.Height;
        float k = fit switch
        {
            ImageFit.Contain => MathF.Min(sx, sy),
            ImageFit.Cover => MathF.Max(sx, sy),
            ImageFit.None => 1,
            ImageFit.ScaleDown => MathF.Min(1, MathF.Min(sx, sy)),
            _ => float.NaN,
        };
        if (float.IsNaN(k))
        {
            return box;
        }

        float w = natural.Width * k, h = natural.Height * k;
        return new Bounds(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }
}

/// <summary>Provides extension methods that set how a node is drawn: its opacity, transform, overlay and fit.</summary>
public static class NodeDrawing
{
    /// <summary>Draws the node and what it holds at an opacity, as one.</summary>
    /// <remarks>Each primitive under the node fades by the opacity.</remarks>
    /// <param name="n">The node.</param>
    /// <param name="opacity">The opacity, from 0 to 1.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Opacity(this Node n, float opacity)
    {
        n.Store.Declare(n, Declared.Opacity);
        n.Store.SetOpacity(n, opacity, bound: false);
        return n;
    }

    /// <summary>Binds the node's opacity to a computation.</summary>
    /// <remarks>
    /// The node draws through a layer of its own, so a change rewrites one entry in the scene's layer table: no repaint,
    /// nothing re-sorted, however much the node holds.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="opacity">Computes the opacity, from 0 to 1, read as a signal.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Opacity(this Node n, Func<float> opacity)
    {
        n.Store.Declare(n, Declared.Opacity, opacity, static (node, v) => node.Store.SetOpacity(node, v, bound: true));
        return n;
    }

    /// <summary>Transforms how the node and what it holds are drawn and hit, without changing layout.</summary>
    /// <remarks>
    /// The transform moves, scales, turns or skews about an origin, the node's center by default. Text and paths keep
    /// their rasterized size and are scaled by the GPU.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="transform">The transform.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Transform(this Node n, Transform transform)
    {
        n.Store.Declare(n, Declared.Transform);
        n.Store.SetTransform(n, transform);
        return n;
    }

    /// <summary>
    /// Keeps the node inside the view that scrolls it, the given distance from that view's edges, while the box that
    /// holds it is in view: a table's header row, or the heading of a list's section.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is CSS's <c>position: sticky</c>. The node is laid out where it is; while scrolling would carry it past an
    /// edge given, it is drawn and hit at that edge instead, but never outside the box that holds it, so a section's
    /// heading is pushed away by the next section's. Without a view that scrolls it, the window's edges count.
    /// </para>
    /// <para>
    /// It is worked out as the window paints, so a scroll lays nothing out. A sticky node draws after the nodes beside
    /// it, as CSS draws positioned boxes after the others, so the rows it holds still over stay under it.
    /// </para>
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="top">The distance to keep from the view's top edge, or <see langword="null"/> not to stick to it.</param>
    /// <param name="right">The distance to keep from the view's right edge, or <see langword="null"/> not to stick to it.</param>
    /// <param name="bottom">The distance to keep from the view's bottom edge, or <see langword="null"/> not to stick to it.</param>
    /// <param name="left">The distance to keep from the view's left edge, or <see langword="null"/> not to stick to it.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Sticky(this Node n, float? top = null, float? right = null, float? bottom = null, float? left = null)
    {
        n.Store.SetSticky(n, new Edges(top ?? float.NaN, right ?? float.NaN, bottom ?? float.NaN, left ?? float.NaN));
        return n;
    }

    /// <summary>Draws the node over the nodes beside it, those that follow it too, where otherwise the last lies on top.</summary>
    /// <remarks>
    /// It is for what is read first and lies on top, such as a bar whose page scrolls under it: Tab, a screen reader and
    /// layout go by the order of the tree, and so the bar comes before the page. The pointer goes by what is drawn. Several
    /// of these beside each other are drawn in their own order, a <see cref="Sticky"/> one among them.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="on"><see langword="true"/> to draw it over the others; <see langword="false"/> to draw it in its turn.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node OverSiblings(this Node n, bool on = true)
    {
        n.Store.SetOver(n, on);
        return n;
    }

    /// <summary>
    /// Blurs what is drawn under the node, inside its rounded box, as frosted glass does: the node's own background then
    /// tints the blur, so a translucent one shows it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is CSS's <c>backdrop-filter: blur()</c>: everything drawn before the node where it lies is blurred, the window's
    /// content under an overlay included, and nothing drawn after it, its own children included. The radius is about
    /// the standard deviation of a Gaussian blur.
    /// </para>
    /// <para>
    /// The renderer ends its pass at the node's place in draw order, blurs that part of what it has drawn on the GPU,
    /// and goes on, so each backdrop costs a few small passes. A window on screen and an offscreen host blur; a host
    /// that draws nothing ignores it.
    /// </para>
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="radius">How far the blur spreads, in logical pixels; 0 for none.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node BackdropBlur(this Node n, float radius)
    {
        n.Store.Declare(n, Declared.BackdropBlur);
        n.Store.SetBackdrop(n, radius);
        return n;
    }

    /// <summary>Binds how far the node blurs what is drawn under it to a computation.</summary>
    /// <remarks>A change repaints the window; see <see cref="BackdropBlur(Node, float)"/>.</remarks>
    /// <param name="n">The node.</param>
    /// <param name="radius">Computes the radius, in logical pixels, read as a signal.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node BackdropBlur(this Node n, Func<float> radius)
    {
        n.Store.Declare(n, Declared.BackdropBlur, radius, static (node, v) => node.Store.SetBackdrop(node, v));
        return n;
    }

    /// <summary>Says where the node's transform comes to rest while something the framework doesn't know the end of moves it, such as a spring.</summary>
    /// <remarks>
    /// Assistive technology is told that place as soon as it is said, and not each one on the way, so what opens can be found where it
    /// will be from its first frame. Nothing is drawn or pressed by it. The framework knows the end of a transition, of
    /// <see cref="NodeStates.Starting"/> and of a screen's way in a stack by itself. Without a goal, what moves is told once it rests.
    /// It is the goal of the node's own transform: while a state style sets another, that one is told.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="goal">The transform it comes to rest at, or <see langword="null"/> while nobody knows, as when a finger has it.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node TransformGoal(this Node n, Transform? goal)
    {
        n.Store.SetTransformGoal(n, goal);
        return n;
    }

    /// <summary>Binds the node's transform to a computation.</summary>
    /// <remarks>
    /// The first change after the node is drawn repaints the window once, to draw the node through a live layer; from
    /// then on a change moves that layer in place.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="transform">Computes the transform, read as a signal.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Transform(this Node n, Func<Transform> transform)
    {
        n.Store.Declare(n, Declared.Transform, transform, static (node, v) => node.Store.SetTransform(node, v));
        return n;
    }

    /// <summary>Lets the pointer pass through the node and what it holds, to whatever is drawn under them.</summary>
    /// <remarks>
    /// The node and what it holds are not hovered, pressed or scrolled, as with CSS's <c>pointer-events: none</c>. A
    /// popup that is closing, or one only to be read, says so.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="on"><see langword="true"/> to let the pointer through; <see langword="false"/> to stop.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node PointerPassThrough(this Node n, bool on = true)
    {
        n.Store.Declare(n, Declared.PointerPassThrough);
        n.Store.SetPassThrough(n, on);
        return n;
    }

    /// <summary>Lets the pointer pass through the node and what it holds while a computation says so.</summary>
    /// <param name="n">The node.</param>
    /// <param name="on">Computes whether the pointer passes through, read as a signal.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node PointerPassThrough(this Node n, Func<bool> on)
    {
        n.Store.Declare(n, Declared.PointerPassThrough, on, static (node, v) => node.Store.SetPassThrough(node, v));
        return n;
    }

    /// <summary>
    /// Draws the node above everything else in its window, outside its ancestors' clips, transforms and opacity, where
    /// layout put it.
    /// </summary>
    /// <remarks>
    /// Overlays are for menus, popovers and tooltips. Overlays of higher <paramref name="priority"/> draw above lower
    /// ones, then in tree order. An overlay is hit first, and a press on it reaches the nodes around it in the tree, not
    /// those drawn under it.
    /// </remarks>
    /// <param name="n">The node.</param>
    /// <param name="priority">The overlay's priority: higher draws above lower.</param>
    /// <param name="snapToWindow"><see langword="true"/> to move the node, never resizing it, to stay inside the window.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node Overlay(this Node n, int priority = 0, bool snapToWindow = true)
    {
        n.Store.SetOverlay(n, true, priority, snapToWindow);
        return n;
    }

    /// <summary>Lets a mouse scroll a scroll container by dragging its content, as a finger always does.</summary>
    /// <remarks>
    /// Let go while moving, the content coasts, slowing as the platform's lists do. Several fingers scroll it together, by
    /// the middle between them. Where the platform's views stretch (<see cref="PlatformConventions.ElasticScroll"/>), a
    /// finger pulls it past its end and it springs back; a mouse stops at the end.
    /// </remarks>
    /// <param name="n">The scroll container.</param>
    /// <param name="on"><see langword="true"/> to scroll by a mouse's drag too; <see langword="false"/> to leave that to fingers.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node DragScroll(this Node n, bool on = true)
    {
        n.Store.SetDragScroll(n, on);
        return n;
    }

    /// <summary>Lets a finger pull a scroll container past its ends, from where it springs back, even when all it holds fits.</summary>
    /// <remarks>
    /// Without it a view with nothing to scroll leaves the drag to what is around it. It is for a page or a list that people
    /// expect to give way whatever its length, one pulled down to load it again above all, as <c>alwaysBounceVertical</c> is
    /// on an iPhone. A node that wants the drag itself has it first. It does nothing where the platform's views don't stretch
    /// (<see cref="PlatformConventions.ElasticScroll"/>).
    /// </remarks>
    /// <param name="n">The scroll container.</param>
    /// <param name="on"><see langword="true"/> to always give way; <see langword="false"/> to do so only with something to scroll.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    public static Node AlwaysStretches(this Node n, bool on = true)
    {
        n.Store.SetStretches(n, on);
        return n;
    }

    /// <summary>Sets how an image or SVG node fills its box.</summary>
    /// <remarks>A node's fit is <see cref="ImageFit.Contain"/> unless set.</remarks>
    /// <param name="n">The image or SVG node.</param>
    /// <param name="fit">How the content fills the box.</param>
    /// <returns><paramref name="n"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="n"/> is not an image, SVG or canvas node.</exception>
    public static Node Fit(this Node n, ImageFit fit)
    {
        var store = n.Store;
        var c = store.ContentOf(store.Check(n)) ?? throw new InvalidOperationException("Iodine: Only image and SVG nodes have a fit.");
        if (c.Fit != fit)
        {
            c.Fit = fit;
            store.InvalidatePaint(n.Id);
        }
        return n;
    }
}

public static partial class UI
{
    /// <summary>Makes a node that shows an image.</summary>
    /// <remarks>
    /// The image's natural size sizes its box unless the style does; narrowed, it keeps its shape. Round its corners
    /// with <c>.Rounded(…)</c>: the image is clipped to them.
    /// </remarks>
    /// <param name="image">The image.</param>
    /// <param name="fit">How the image fills its box.</param>
    /// <param name="pixelScale">The image pixels to a logical pixel: 2 for an image made for 2× displays.</param>
    /// <returns>The new node.</returns>
    public static Node Image(ImageData image, ImageFit fit = ImageFit.Contain, float pixelScale = 1) =>
        UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Image, Image = image, Fit = fit, PixelScale = pixelScale });

    /// <summary>Makes a node that shows an image read and decoded from a file on the thread pool.</summary>
    /// <remarks>
    /// Until the image arrives, the box is empty and sized by its style. One that cannot be read or decoded leaves the
    /// box empty and says why through <see cref="Diagnostics.Message"/>.
    /// </remarks>
    /// <param name="path">The image file's path.</param>
    /// <param name="fit">How the image fills its box.</param>
    /// <param name="pixelScale">The image pixels to a logical pixel: 2 for an image made for 2× displays.</param>
    /// <returns>The new node.</returns>
    public static Node Image(string path, ImageFit fit = ImageFit.Contain, float pixelScale = 1) => LoadedImage(path, ColorRange.Standard, fit, pixelScale);

    /// <summary>Makes a node that shows an image read and decoded from a file on the thread pool, which keeps its colors beyond sRGB.</summary>
    /// <remarks>
    /// Until the image arrives, and when it cannot be read, it is as the overload without a range. Fit it with
    /// <see cref="NodeDrawing.Fit(Node, ImageFit)"/>.
    /// </remarks>
    /// <param name="path">The image file's path.</param>
    /// <param name="range">The colors to keep: more than sRGB's for a photo in a window that shows them, by its <see cref="PlatformWindow.ColorRange"/>.</param>
    /// <returns>The new node.</returns>
    public static Node Image(string path, ColorRange range) => LoadedImage(path, range, ImageFit.Contain, 1);

    static Node LoadedImage(string path, ColorRange range, ImageFit fit, float pixelScale)
    {
        var store = UiStore.Current;
        var n = store.NewContent(new NodeContent { Kind = ContentKind.Image, Fit = fit, PixelScale = pixelScale });
        store.LoadImage(n, path, range);
        return n;
    }

    /// <summary>Makes a node that shows an image bound to a computation.</summary>
    /// <param name="image">Computes the image, read as a signal; <see langword="null"/> shows nothing.</param>
    /// <param name="fit">How the image fills its box.</param>
    /// <param name="pixelScale">The image pixels to a logical pixel: 2 for an image made for 2× displays.</param>
    /// <returns>The new node.</returns>
    public static Node Image(Func<ImageData?> image, ImageFit fit = ImageFit.Contain, float pixelScale = 1)
    {
        var n = UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Image, Fit = fit, PixelScale = pixelScale });
        Reactive.Bind(n, image, static (node, v) => node.Store.SetImage(node, v));
        return n;
    }

    /// <summary>Makes a node that shows a stream of frames, such as a video, always the newest.</summary>
    /// <remarks>
    /// It is sized, fitted and rounded as an image is, with a frame's pixel a logical pixel. A new frame repaints nothing:
    /// it is uploaded as the window next presents. While the node is out of sight, new frames don't wake the window.
    /// </remarks>
    /// <param name="stream">The stream.</param>
    /// <returns>The new node.</returns>
    public static Node Image(ImageStream stream) => UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Image, Stream = stream });

    /// <summary>Makes a node that shows an SVG drawing, fitted into its box.</summary>
    /// <remarks>
    /// The box takes the drawing's natural size unless the style sizes it. <c>currentColor</c> in the drawing is the
    /// node's text color, so a monochrome icon follows <c>.TextColor(…)</c>.
    /// </remarks>
    /// <param name="svg">The drawing.</param>
    /// <returns>The new node.</returns>
    public static Node Svg(SvgDocument svg) => UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Svg, Svg = svg });

    /// <summary>Makes a node that shows an SVG drawing parsed from markup.</summary>
    /// <param name="markup">The SVG markup.</param>
    /// <returns>The new node.</returns>
    public static Node Svg(string markup) => Svg(SvgDocument.Parse(markup));

    /// <summary>Makes a node that shows an SVG drawing bound to a computation, such as the icon of a list's row.</summary>
    /// <remarks>
    /// A drawing of another size lays the node out again unless the style sizes it; one of the same size only draws it
    /// again. Parse each drawing once and keep it: the computation then picks one, and allocates nothing.
    /// </remarks>
    /// <param name="svg">Computes the drawing, read as a signal; <see langword="null"/> shows nothing.</param>
    /// <returns>The new node.</returns>
    public static Node Svg(Func<SvgDocument?> svg)
    {
        var n = UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Svg });
        Reactive.Bind(n, svg, static (node, v) => node.Store.SetSvg(node, v));
        return n;
    }

    /// <summary>Makes a box that a function draws into whenever the window repaints.</summary>
    /// <remarks>
    /// The function draws paths, rectangles and images. Size the box with its style. Call
    /// <see cref="Node.InvalidatePaint"/> on it when what it draws changes, or use
    /// <see cref="Canvas{T}(Func{T}, Action{Canvas, T})"/>, which binds a value.
    /// </remarks>
    /// <param name="draw">Draws the canvas.</param>
    /// <returns>The new node.</returns>
    public static Node Canvas(Action<Canvas> draw) =>
        UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Canvas, Draw = new CanvasDraw(draw) });

    /// <summary>Makes a canvas drawn from a value: when what the value reads changes, the canvas redraws with the new one.</summary>
    /// <typeparam name="T">The type of the value drawn.</typeparam>
    /// <param name="data">Computes the value, read as a signal.</param>
    /// <param name="draw">Draws the canvas from the value.</param>
    /// <returns>The new node.</returns>
    public static Node Canvas<T>(Func<T> data, Action<Canvas, T> draw)
    {
        var d = new CanvasDraw<T>(draw);
        var n = UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Canvas, Draw = d });
        Reactive.Bind(n, data, (node, v) =>
        {
            d.Value = v;
            node.InvalidatePaint();
        });
        return n;
    }
}
