using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>How an image fills its box.</summary>
public enum ImageFit : byte
{
    /// <summary>As large as fits whole, centred: the box may show around it.</summary>
    Contain,
    /// <summary>As small as covers the box, centred: the image may be cut at two sides.</summary>
    Cover,
    /// <summary>Stretched to the box.</summary>
    Fill,
    /// <summary>At its natural size, centred, cut by the box.</summary>
    None,
    /// <summary>As <see cref="None"/>, or <see cref="Contain"/> when that is smaller.</summary>
    ScaleDown,
}

/// <summary>Where <see cref="Node.ScrollIntoView"/> puts a node in each scroll view around it.</summary>
public enum ScrollAlign : byte
{
    /// <summary>Scroll the least that shows it (none if it already shows); a node larger than the view aligns its start.</summary>
    Nearest,
    Start,
    Center,
    End,
}

/// <summary>
/// What a canvas node draws into, during paint: paths, rectangles and images in logical px from the canvas's
/// top-left. Valid only inside the draw callback.
/// </summary>
public sealed class Canvas
{
    internal Scene Scene = null!;
    internal TextSystem Text = null!;
    internal Point Origin;
    internal float Scale;
    internal Bounds Mask;

    /// <summary>The canvas's size (its content box, logical px).</summary>
    public Size Size { get; internal set; }

    Matrix3x2 ToDevice => Matrix3x2.CreateScale(Scale) * Matrix3x2.CreateTranslation(Origin.X * Scale, Origin.Y * Scale);

    /// <summary>Fill a path (in logical px from the canvas's top-left).</summary>
    public void Fill(VectorPath path, Rgba color, FillRule rule = FillRule.NonZero) =>
        Text.Paths.Paint(Scene, path, ToDevice, color, Mask, rule);

    /// <summary>Stroke a path's outline.</summary>
    public void Stroke(VectorPath path, StrokeStyle stroke, Rgba color) =>
        Text.Paths.Paint(Scene, path, ToDevice, color, Mask, stroke: stroke);

    /// <summary>Fill a rectangle, with rounded corners and a border if given: the same quad a box draws.</summary>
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
            CornerRadii = corners.Scale(Scale),
        });
    }

    /// <summary>Draw an image stretched over <paramref name="rect"/>.</summary>
    public void Image(ImageData image, Bounds rect, float opacity = 1) =>
        UiStore.PaintImage(Scene, Text, image, rect.Offset(Origin).Scale(Scale), Mask, opacity);
}

internal enum ContentKind : byte { Image, Svg, Canvas }

/// <summary>What a content leaf (an image, an SVG drawing or a canvas) shows.</summary>
internal sealed class NodeContent
{
    public ContentKind Kind;
    public ImageData? Image;
    public float PixelScale = 1;
    public SvgDocument? Svg;
    public ICanvasDraw? Draw;
    public ImageFit Fit = ImageFit.Contain;
    public CancellationTokenSource? Loading;

    public Size Natural => Kind switch
    {
        ContentKind.Image => Image is { } i ? new Size(i.Width / PixelScale, i.Height / PixelScale) : Size.Zero,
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
    public bool KeepLayer;       // opacity is bound: draw through a layer even when opaque, so a change only fades it
    public bool Overlay, Snap;
    public int OverlayPriority;
    public bool DragScroll;
    public bool PassThrough;     // the pointer passes through it and what it holds: painting leaves them no hitboxes
    public bool Inert;           // drawn, but the pointer, Tab and assistive technology pass it and what it holds by
    public int Layer;            // the layer the window's last repaint drew it through, or 0
    public int LayerStamp;       // that repaint's stamp
    public bool Live;            // its transform changed after it was drawn: drawn through a live layer, moved in place
    public Bounds PaintBox;      // where that repaint drew it, in its parent layer's space (logical px)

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
            _effects.Remove(id);
        }

        if ((f & UiFlags.Content) != 0 && _contents.Remove(id, out var c))
        {
            c.Loading?.Cancel();
        }
    }

    internal void SetOpacity(Node n, float opacity, bool bound)
    {
        int id = Check(n);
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
        // Drawn through a layer already: only the layer's opacity changes. Otherwise a repaint adds one.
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
        // The first change after the node was drawn makes it live: one repaint draws it through a live layer,
        // and from then on a change only moves that layer. A transform set before it is ever drawn costs nothing.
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

            InvalidatePaint(id);
        }
    }

    internal void SetOverlay(Node n, bool overlay, int priority, bool snap)
    {
        int id = Check(n);
        ref var e = ref EffectsRef(id);
        e.Overlay = overlay;
        e.OverlayPriority = priority;
        e.Snap = snap;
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

    internal void SetInert(Node n, bool on)
    {
        int id = Check(n);
        if (!on && !_effects.ContainsKey(id))
        {
            return;
        }

        ref var e = ref EffectsRef(id);
        if (e.Inert == on)
        {
            return;
        }

        e.Inert = on;
        InvalidatePaint(id);
        AccessRef(n).Inert = on;
    }

    // Whether the node is inert: drawn, and passed by. Read where Tab looks for stops.
    internal bool IsInert(int id, UiFlags flags) => (flags & UiFlags.Effects) != 0 && EffectsOf(id).Inert;

    internal void SetDragScroll(Node n, bool on)
    {
        int id = Check(n);
        EffectsRef(id).DragScroll = on;
        GainHandler(id, UiFlags.None);
    }

    // ---------------------------------------------------------------- content leaves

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
        if (c.Natural != before)
        {
            Tree.MarkDirty(id);
        }

        InvalidatePaint(id);
    }

    /// <summary>Load an image file on the thread pool, then show it (on this thread). A newer load wins.</summary>
    internal void LoadImage(Node n, string path)
    {
        int id = Check(n);
        var c = ContentOf(id)!;
        c.Loading?.Cancel();
        var cts = c.Loading = new CancellationTokenSource();
        var dispatcher = Dispatcher.Current;
        var task = ImageData.LoadAsync(path, cts.Token);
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
        }, TaskScheduler.Default);
    }

    Size MeasureContent(int id, float availableWidth)
    {
        var c = _contents[id];
        var natural = c.Natural;
        if (natural.Width <= 0 || natural.Height <= 0)
        {
            return Size.Zero;
        }
        // As large as it is, unless the box is narrower: then scaled down, keeping its shape.
        if (float.IsFinite(availableWidth) && availableWidth < natural.Width)
        {
            return new Size(MathF.Max(0, availableWidth), natural.Height * MathF.Max(0, availableWidth) / natural.Width);
        }

        return natural;
    }

    /// <summary>Draw an image's texels over <paramref name="device"/> (device px).</summary>
    internal static void PaintImage(Scene scene, TextSystem text, ImageData image, in Bounds device, in Bounds mask, float opacity)
    {
        if (device.Width <= 0 || device.Height <= 0)
        {
            return;
        }

        var slot = text.Images.Place(image);
        var s = new SpritePrim
        {
            Bounds = device,
            ContentMask = mask,
            Color = new Rgba(1, 1, 1, opacity),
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

public static class NodeDrawing
{
    /// <summary>Draw the node and what it holds at <paramref name="opacity"/> (0 to 1), as one: each primitive fades by it.</summary>
    public static Node Opacity(this Node n, float opacity)
    {
        n.Store.SetOpacity(n, opacity, bound: false);
        return n;
    }

    /// <summary>
    /// Opacity bound to a computation. The node draws through a layer of its own, so a change rewrites one
    /// entry in the scene's layer table: no repaint, nothing re-sorted, however much the node holds.
    /// </summary>
    public static Node Opacity(this Node n, Func<float> opacity)
    {
        Reactive.Bind(n, opacity, static (node, v) => node.Store.SetOpacity(node, v, bound: true));
        return n;
    }

    /// <summary>
    /// Transform how the node and what it holds are drawn and hit (moved, scaled, turned, skewed about an origin,
    /// its centre by default), without changing layout. Text and paths keep their rasterized size and are scaled
    /// by the GPU.
    /// </summary>
    public static Node Transform(this Node n, Transform transform)
    {
        n.Store.SetTransform(n, transform);
        return n;
    }

    /// <summary>A transform bound to a computation. A change repaints the window (draw order may change with it).</summary>
    public static Node Transform(this Node n, Func<Transform> transform)
    {
        Reactive.Bind(n, transform, static (node, v) => node.Store.SetTransform(node, v));
        return n;
    }

    /// <summary>
    /// Let the pointer pass through the node and what it holds, to whatever is drawn under them: they are not hovered,
    /// pressed or scrolled, as CSS's <c>pointer-events: none</c>. A popup closing, or one only to be read, says so.
    /// </summary>
    public static Node PointerPassThrough(this Node n, bool on = true)
    {
        n.Store.SetPassThrough(n, on);
        return n;
    }

    /// <summary>Pass the pointer through while <paramref name="on"/> says so.</summary>
    public static Node PointerPassThrough(this Node n, Func<bool> on)
    {
        Reactive.Bind(n, on, static (node, v) => node.Store.SetPassThrough(node, v));
        return n;
    }

    /// <summary>
    /// Draw the node above everything else in its window, outside its ancestors' clips, transforms and opacity,
    /// where layout put it: for menus, popovers and tooltips. Overlays of higher <paramref name="priority"/> draw
    /// above lower ones, then in tree order. It is hit first, and a press on it reaches the nodes around it in
    /// the tree, not those drawn under it. With <paramref name="snapToWindow"/> it is moved, never resized, to
    /// stay inside the window.
    /// </summary>
    public static Node Overlay(this Node n, int priority = 0, bool snapToWindow = true)
    {
        n.Store.SetOverlay(n, true, priority, snapToWindow);
        return n;
    }

    /// <summary>
    /// Let a press and drag on a scroll container's content scroll it, as on a touch screen (SDL turns touches
    /// into such presses). Let go while moving and it coasts, slowing as a phone's lists do.
    /// </summary>
    public static Node DragScroll(this Node n, bool on = true)
    {
        n.Store.SetDragScroll(n, on);
        return n;
    }

    /// <summary>How the image fills its box (<see cref="ImageFit.Contain"/> unless set).</summary>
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
    /// <summary>
    /// An image. Its natural size, at <paramref name="pixelScale"/> image pixels to a logical pixel (2 for an
    /// image made for 2× displays), sizes its box unless the style does; narrowed, it keeps its shape. Round its
    /// corners with <c>.Rounded(…)</c>: the image is clipped to them.
    /// </summary>
    public static Node Image(ImageData image, ImageFit fit = ImageFit.Contain, float pixelScale = 1) =>
        UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Image, Image = image, Fit = fit, PixelScale = pixelScale });

    /// <summary>An image read and decoded from a file on the thread pool. Until it arrives the box is empty (and sized by its style).</summary>
    public static Node Image(string path, ImageFit fit = ImageFit.Contain, float pixelScale = 1)
    {
        var store = UiStore.Current;
        var n = store.NewContent(new NodeContent { Kind = ContentKind.Image, Fit = fit, PixelScale = pixelScale });
        store.LoadImage(n, path);
        return n;
    }

    /// <summary>An image bound to a computation (null shows nothing).</summary>
    public static Node Image(Func<ImageData?> image, ImageFit fit = ImageFit.Contain, float pixelScale = 1)
    {
        var n = UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Image, Fit = fit, PixelScale = pixelScale });
        Reactive.Bind(n, image, static (node, v) => node.Store.SetImage(node, v));
        return n;
    }

    /// <summary>
    /// An SVG drawing, fitted into its box (its natural size unless the style sizes it). <c>currentColor</c> in it
    /// is the node's text colour, so a monochrome icon follows <c>.TextColor(…)</c>.
    /// </summary>
    public static Node Svg(SvgDocument svg) => UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Svg, Svg = svg });

    /// <summary>An SVG drawing parsed from markup.</summary>
    public static Node Svg(string markup) => Svg(SvgDocument.Parse(markup));

    /// <summary>
    /// A box drawn by <paramref name="draw"/> whenever the window repaints: paths, rectangles and images. Size it
    /// with its style. Call <c>InvalidatePaint()</c> on it when what it draws changes, or use the overload that
    /// binds a value.
    /// </summary>
    public static Node Canvas(Action<Canvas> draw) =>
        UiStore.Current.NewContent(new NodeContent { Kind = ContentKind.Canvas, Draw = new CanvasDraw(draw) });

    /// <summary>A canvas drawn from <paramref name="data"/>: when what it reads changes, the canvas redraws with the new value.</summary>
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
