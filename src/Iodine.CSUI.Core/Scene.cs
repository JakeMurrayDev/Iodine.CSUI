using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

// Primitive layouts mirror the WGSL structs in Shaders.cs. All coordinates are device pixels: a primitive's
// own (bounds, corners, a gradient's geometry) in the space of its layer, before the layer's transform; its
// content mask in the window's, after it.

[StructLayout(LayoutKind.Sequential)]
public record struct QuadPrim
{
    public Bounds Bounds;
    public Bounds ContentMask;
    public Rgba Background;
    public Rgba BorderColor;
    public Edges BorderWidths;   // top, right, bottom, left
    public Corners CornerRadii;  // tl, tr, br, bl
    /// <summary>The layer it was inserted in (set by the scene): its transform, opacity and exact clip.</summary>
    public uint Layer;
    /// <summary>0 to fill with <see cref="Background"/>; otherwise the scene gradient that fills it.</summary>
    public uint Gradient;
    readonly uint _pad0, _pad1;
}

[StructLayout(LayoutKind.Sequential)]
public record struct ShadowPrim
{
    public Bounds Bounds;
    public Bounds ContentMask;
    public Corners CornerRadii;
    public Rgba Color;
    public float Blur;
    /// <summary>The layer it was inserted in (set by the scene).</summary>
    public uint Layer;
    readonly uint _pad0, _pad1;
}

/// <summary>
/// A textured rectangle: a glyph (coverage tinted with <see cref="Color"/>), a colour glyph, or an image. Its
/// texels are a rectangle of whole texels in its texture, packed two 16-bit numbers to a field.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct SpritePrim
{
    public Bounds Bounds;
    public Bounds ContentMask;
    public Rgba Color;
    /// <summary>The texel rectangle's left (low 16 bits) and top (high).</summary>
    public uint UvOrigin;
    /// <summary>The texel rectangle's width (low 16 bits) and height (high).</summary>
    public uint UvSize;
    /// <summary>The layer it was inserted in (set by the scene).</summary>
    public uint Layer;
    /// <summary>
    /// For an image: the image page it samples. For a path's coverage: <see cref="PathCoverage"/>, with the gradient
    /// it is filled with in the low bits (an index from <see cref="Scene.AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/>,
    /// its colour's alpha the opacity) or 0 for its colour. Glyphs leave it 0: only they get text's coverage treatment.
    /// </summary>
    public uint Texture;

    /// <summary>Marks a sprite as a path's coverage (see <see cref="Texture"/>).</summary>
    public const uint PathCoverage = 0x8000_0000;

    /// <summary>Sample texels [x, x + w) × [y, y + h).</summary>
    public void SetUv(int x, int y, int w, int h)
    {
        UvOrigin = (uint)x | (uint)y << 16;
        UvSize = (uint)w | (uint)h << 16;
    }
}

/// <summary>
/// What a run of primitives is drawn through: a 2D affine transform (device px to device px, as
/// <see cref="Matrix3x2"/>: x′ = x·M11 + y·M21 + M31), an opacity that scales everything drawn, and the exact
/// clip it is drawn inside (0 for none beyond the content mask). Layer 0 is the identity.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct LayerPrim
{
    public float M11, M12, M21, M22, M31, M32;
    public float Opacity;
    public uint Clip;

    public readonly Matrix3x2 Transform => new(M11, M12, M21, M22, M31, M32);
}

/// <summary>
/// A rounded rectangle clip in the space of the layer it was made in. A fragment maps its window position back
/// through <c>Inverse</c> and keeps what falls inside, antialiased, then does the same for the clip's parent:
/// nested rounded or rotated clips are exact.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct ClipPrim
{
    public Bounds Bounds;
    public Corners Radii;
    public float I11, I12, I21, I22, I31, I32;
    /// <summary>The clip this one is inside, or 0.</summary>
    public uint Parent;
    /// <summary>Device px per clip-space unit, for the width of the antialiased edge.</summary>
    public float Scale;
}

/// <summary>How a gradient goes on past its ends: its end colours held, or the gradient again, mirrored or not.</summary>
public enum GradientSpread : byte { Pad, Reflect, Repeat }

/// <summary>
/// A gradient fill as the GPU reads it. Its geometry is in the gradient's own space, which
/// <see cref="I11"/>…<see cref="I32"/> map to from the space of the primitive it fills (a quad's, or a path
/// sprite's: device px in its layer). Its stops sit in the scene's stop table (colours straight, interpolated
/// premultiplied); <see cref="Scene.AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/> sets where.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct GradientPrim
{
    /// <summary>Linear: the start (X0, Y0) and end (X1, Y1). Ellipse: the centre and the radii. Two circles: the end circle's centre and radius (X1).</summary>
    public float X0, Y0, X1, Y1;
    /// <summary>Two circles: the focal circle's centre and radius, where the gradient starts.</summary>
    public float Fx, Fy, Fr;
    public uint Spread;
    /// <summary>From the primitive's space to the gradient's (identity for a quad, whose geometry is set in its own space).</summary>
    public float I11, I12, I21, I22, I31, I32;
    /// <summary>0 linear, 1 an ellipse out from a centre, 2 between two circles (SVG's radial gradient).</summary>
    public uint Kind;
    public uint FirstStop;
    public uint StopCount;
    readonly uint _pad0, _pad1, _pad2;

    public const uint Linear = 0, Ellipse = 1, TwoCircles = 2;

    /// <summary>Set the map from the primitive's space to the gradient's.</summary>
    public void SetInverse(in Matrix3x2 m)
    {
        I11 = m.M11; I12 = m.M12; I21 = m.M21; I22 = m.M22; I31 = m.M31; I32 = m.M32;
    }
}

/// <summary>A colour along a gradient as the GPU reads it, at <see cref="Offset"/> from 0 to 1.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct GradientStop(Rgba Color, float Offset)
{
    readonly uint _pad0, _pad1, _pad2;
}

/// <summary>Primitive kinds, in the order the batcher breaks ties at equal draw order.</summary>
public enum PrimitiveKind : byte { Shadow = 0, Quad = 1, Sprite = 2, ColorSprite = 3, Image = 4 }

public readonly record struct PrimitiveBatch(PrimitiveKind Kind, int Start, int Count);

/// <summary>
/// The output of a frame: flat arrays of GPU primitives. Ordering follows GPUI's approach: each
/// primitive gets a draw order one higher than anything it overlaps (tracked here with a coarse
/// grid instead of a BVH), then primitives are sorted by order and drawn in maximal batches of the
/// same kind. Non-overlapping content (e.g. every row background) collapses into one draw call.
/// Insertion order is kept in <see cref="_ops"/> so a later frame can replay a range (view caching).
///
/// A finished scene can also be kept and edited: <see cref="RestyleQuad"/> changes a quad's colours in
/// place, without moving it, so draw orders and batches stay valid. The scene remembers which sorted
/// range it touched, so a renderer that already holds this <see cref="Version"/> uploads only that range.
/// <see cref="SetLayerOpacity"/> likewise fades a layer, and everything drawn in it, by rewriting the layer table.
/// <para>Primitives are drawn through layers (<see cref="PushLayer"/>, <see cref="PushClip"/>): a transform, an
/// opacity and an exact clip, kept once in a table rather than on every primitive. Each primitive records the
/// layer current when it was inserted. Its draw order comes from its bounds in the window, after the transform.</para>
/// </summary>
public sealed class Scene
{
    static int s_nextId;

    /// <summary>Identifies this scene; with <see cref="Version"/> (bumped by <see cref="Begin"/>), its contents.</summary>
    public readonly int Id = Interlocked.Increment(ref s_nextId);
    public int Version { get; private set; }

    // Sorted quad range edited since the last upload (empty when Lo > Hi).
    int _dirtyLo = int.MaxValue, _dirtyHi = -1;
    int _spriteDirtyLo = int.MaxValue, _spriteDirtyHi = -1;

    readonly PrimList<QuadPrim> _quads = new();
    readonly PrimList<ShadowPrim> _shadows = new();
    readonly PrimList<SpritePrim> _sprites = new();
    readonly PrimList<SpritePrim> _colorSprites = new();   // colour glyphs (emoji), sampled from the colour atlas
    readonly PrimList<SpritePrim> _images = new();         // images, each sampling its page
    readonly List<(PrimitiveKind kind, int index)> _ops = new();

    // Sorted output (filled by Finish).
    public QuadPrim[] SortedQuads = [];
    public ShadowPrim[] SortedShadows = [];
    public SpritePrim[] SortedSprites = [];
    public SpritePrim[] SortedColorSprites = [];
    public SpritePrim[] SortedImages = [];

    /// <summary>
    /// The size a primitive buffer takes when first used. Buffers start empty, so a kind a window never draws
    /// costs nothing, and they double from here.
    /// </summary>
    internal const int FirstCapacity = 256;
    public readonly List<PrimitiveBatch> Batches = new();

    // Layers: what the GPU reads, then what only the scene needs (parent, own opacity, own transform, the end
    // of its subtree, whether it is live).
    public LayerPrim[] Layers = new LayerPrim[16];
    int[] _layerParent = new int[16];
    float[] _layerOpacity = new float[16];
    Matrix3x2[] _layerLocal = new Matrix3x2[16];
    Matrix3x2[] _layerToLive = new Matrix3x2[16];   // inside a live layer: from this layer's space to the live layer's
    int[] _layerEnd = new int[16];
    bool[] _layerLive = new bool[16];
    int _layerCount, _layer, _liveDepth;
    bool _transformed, _axisAligned = true, _layersEdited, _clipsEdited;
    public ClipPrim[] Clips = new ClipPrim[16];
    int[] _clipLayer = new int[16];   // the layer a clip starts, whose transform it inverts
    int _clipCount;
    public GradientPrim[] Gradients = new GradientPrim[16];
    int _gradientCount;
    public GradientStop[] GradientStops = new GradientStop[64];
    int _stopCount;

    readonly OrderGrid _grid = new();

    public int QuadCount => _quads.Count;
    public int ShadowCount => _shadows.Count;
    public int SpriteCount => _sprites.Count;
    public int ColorSpriteCount => _colorSprites.Count;
    public int ImageCount => _images.Count;
    public int OpCount => _ops.Count;
    /// <summary>Layers in the table, the identity at 0 included.</summary>
    public int LayerCount => _layerCount;
    /// <summary>Clips in the table, the empty one at 0 included.</summary>
    public int ClipCount => _clipCount;
    /// <summary>Gradients in the table, the unused one at 0 included.</summary>
    public int GradientCount => _gradientCount;
    /// <summary>Stops in the gradients' stop table.</summary>
    public int GradientStopCount => _stopCount;
    public Size ViewportDevice { get; private set; }

    public void Begin(Size viewportDevice)
    {
        Version++;
        ClearEdits();
        ViewportDevice = viewportDevice;
        _quads.Clear(); _shadows.Clear(); _sprites.Clear(); _colorSprites.Clear(); _images.Clear(); _ops.Clear();
        Batches.Clear();
        _grid.Reset(viewportDevice);
        Layers[0] = new LayerPrim { M11 = 1, M22 = 1, Opacity = 1 };
        _layerParent[0] = 0;
        _layerOpacity[0] = 1;
        _layerLocal[0] = Matrix3x2.Identity;
        _layerLive[0] = false;
        _layerCount = 1;
        _layer = 0;
        _liveDepth = 0;
        _transformed = false;
        _axisAligned = true;
        Clips[0] = default;
        _clipCount = 1;
        Gradients[0] = default;
        _gradientCount = 1;
        _stopCount = 0;
    }

    // ---------------------------------------------------------------- layers

    /// <summary>The layer primitives inserted now are drawn through.</summary>
    public int CurrentLayer => _layer;

    /// <summary>Whether the current layer moves, scales or turns what is drawn in it.</summary>
    public bool IsTransformed => _transformed;

    /// <summary>Whether the current layer keeps rectangles axis-aligned (no rotation or skew), so a rectangular clip stays one.</summary>
    public bool IsAxisAligned => _axisAligned;

    /// <summary>The current layer's whole transform, from its space to the window's (device px).</summary>
    public Matrix3x2 LayerTransform => Layers[_layer].Transform;

    /// <summary>Whether primitives inserted now are inside a live layer (see <see cref="PushLayer"/>).</summary>
    public bool InLiveLayer => _liveDepth > 0;

    /// <summary>
    /// Inside a live layer, the box around <paramref name="local"/> (in the current layer's space) in the innermost
    /// live layer's own space. That does not change when the live layer moves, so what is culled or ordered by it
    /// is the same whether the layer was moved in place or drawn afresh where it is.
    /// </summary>
    public Bounds ToLiveSpace(in Bounds local)
    {
        ref readonly var m = ref _layerToLive[_layer];
        return m.IsIdentity ? local : Transform(local, m);
    }

    /// <summary>The exact clip primitives inserted now are drawn inside, or 0.</summary>
    public uint CurrentClip => Layers[_layer].Clip;

    /// <summary>
    /// Start a layer inside the current one: what is inserted until <see cref="PopLayer"/> is drawn through
    /// <paramref name="transform"/> (from the new layer's space to the current one's) and at
    /// <paramref name="opacity"/> times the current layer's. Returns the layer's index.
    /// <para>A <paramref name="live"/> layer's transform can change in the finished scene
    /// (<see cref="SetLayerTransform"/>). So nothing in it is culled by where it lies now, everything inserted
    /// in it draws above everything inserted before it, and everything inserted after draws above it: moved
    /// anywhere, it still draws in the order it was painted. Inside it, primitives are ordered by their overlaps
    /// as usual, since moving them all together cannot make two that miss each other meet.</para>
    /// </summary>
    public int PushLayer(in Matrix3x2 transform, float opacity, bool live = false)
    {
        ref readonly var parent = ref Layers[_layer];
        var m = transform * parent.Transform;
        if (live)
        {
            _grid.RaiseFloor();
            _liveDepth++;
        }
        return AddLayer(m, opacity, parent.Clip, transform, live);
    }

    /// <summary>
    /// Clip what is inserted until <see cref="PopLayer"/> to a rounded rectangle in the current layer's space,
    /// inside whatever clips it already. The edge is antialiased, and exact under any transform. Returns the
    /// index of the layer it starts.
    /// </summary>
    public int PushClip(in Bounds bounds, in Corners radii)
    {
        ref readonly var parent = ref Layers[_layer];
        var m = parent.Transform;
        Matrix3x2.Invert(m, out var inv);
        if (_clipCount == Clips.Length)
        {
            Array.Resize(ref Clips, _clipCount * 2);
            Array.Resize(ref _clipLayer, _clipCount * 2);
        }
        int clip = _clipCount++;
        _clipLayer[clip] = _liveDepth > 0 ? _layerCount : 0;   // inside a live layer: the layer AddLayer makes next
        Clips[clip] = new ClipPrim
        {
            Bounds = bounds,
            Radii = radii,
            I11 = inv.M11,
            I12 = inv.M12,
            I21 = inv.M21,
            I22 = inv.M22,
            I31 = inv.M31,
            I32 = inv.M32,
            Parent = parent.Clip,
            Scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant())),
        };
        return AddLayer(m, 1, (uint)clip, Matrix3x2.Identity, false);
    }

    int AddLayer(in Matrix3x2 m, float opacity, uint clip, in Matrix3x2 local, bool live)
    {
        if (_layerCount == Layers.Length)
        {
            int n = _layerCount * 2;
            Array.Resize(ref Layers, n);
            Array.Resize(ref _layerParent, n);
            Array.Resize(ref _layerOpacity, n);
            Array.Resize(ref _layerLocal, n);
            Array.Resize(ref _layerToLive, n);
            Array.Resize(ref _layerEnd, n);
            Array.Resize(ref _layerLive, n);
        }
        int index = _layerCount++;
        Layers[index] = new LayerPrim
        {
            M11 = m.M11,
            M12 = m.M12,
            M21 = m.M21,
            M22 = m.M22,
            M31 = m.M31,
            M32 = m.M32,
            Opacity = opacity * Layers[_layer].Opacity,
            Clip = clip,
        };
        _layerParent[index] = _layer;
        _layerOpacity[index] = opacity;
        _layerLive[index] = live;
        if (_liveDepth > 0)
        {
            // Only a live layer and the layers inside it are moved again or culled in its space.
            _layerLocal[index] = local;
            _layerToLive[index] = live ? Matrix3x2.Identity : local * _layerToLive[_layer];
        }
        _layerEnd[index] = int.MaxValue;
        Enter(index);
        return index;
    }

    /// <summary>End the current layer: what is inserted next goes back to the layer it was started in.</summary>
    public void PopLayer()
    {
        if (_layer == 0)
        {
            throw new InvalidOperationException("Iodine: No layer to pop.");
        }

        _layerEnd[_layer] = _layerCount;
        if (_layerLive[_layer])
        {
            _liveDepth--;
            _grid.RaiseFloor();
        }
        Enter(_layerParent[_layer]);
    }

    void Enter(int layer)
    {
        _layer = layer;
        var m = Layers[layer].Transform;
        _transformed = !m.IsIdentity;
        _axisAligned = (m.M12 == 0 && m.M21 == 0) || (m.M11 == 0 && m.M22 == 0);
    }

    /// <summary>
    /// Change a layer's own opacity in a finished scene, and so the opacity of the layers inside it: one table
    /// write per layer, no primitive touched. A renderer that holds this version uploads the layer table again.
    /// </summary>
    public void SetLayerOpacity(int layer, float opacity)
    {
        if (layer <= 0 || layer >= _layerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(layer));
        }

        if (_layerOpacity[layer] == opacity)
        {
            return;
        }

        _layerOpacity[layer] = opacity;
        int end = Math.Min(_layerEnd[layer], _layerCount);
        for (int i = layer; i < end; i++)
        {
            Layers[i].Opacity = _layerOpacity[i] * Layers[_layerParent[i]].Opacity;
        }

        _layersEdited = true;
    }

    /// <summary>A layer's own opacity (before those it is inside).</summary>
    public float LayerOpacity(int layer) => _layerOpacity[layer];

    /// <summary>A layer's own transform, from its space to its parent layer's.</summary>
    public Matrix3x2 LayerLocalTransform(int layer) => _layerLocal[layer];

    /// <summary>The layers inside <paramref name="layer"/>, itself included, are [layer, LayerEnd(layer)).</summary>
    public int LayerEnd(int layer) => Math.Min(_layerEnd[layer], _layerCount);

    /// <summary>
    /// Change a live layer's own transform in a finished scene (from its space to its parent layer's, as
    /// <see cref="PushLayer"/> took it). The layers and exact clips inside it follow; no primitive is touched,
    /// and draw order stays valid. A renderer that holds this version uploads the layer and clip tables again.
    /// </summary>
    public void SetLayerTransform(int layer, in Matrix3x2 transform)
    {
        if (layer <= 0 || layer >= _layerCount || !_layerLive[layer])
        {
            throw new ArgumentOutOfRangeException(nameof(layer), "Only a live layer's transform can change in place.");
        }

        if (_layerLocal[layer] == transform)
        {
            return;
        }

        _layerLocal[layer] = transform;
        int end = LayerEnd(layer);
        for (int i = layer; i < end; i++)
        {
            var m = _layerLocal[i] * Layers[_layerParent[i]].Transform;
            ref var l = ref Layers[i];
            l.M11 = m.M11; l.M12 = m.M12; l.M21 = m.M21; l.M22 = m.M22; l.M31 = m.M31; l.M32 = m.M32;
        }
        for (int c = 1; c < _clipCount; c++)
        {
            int at = _clipLayer[c];
            if (at < layer || at >= end)
            {
                continue;
            }

            var m = Layers[at].Transform;
            Matrix3x2.Invert(m, out var inv);
            ref var clip = ref Clips[c];
            clip.I11 = inv.M11; clip.I12 = inv.M12; clip.I21 = inv.M21; clip.I22 = inv.M22; clip.I31 = inv.M31; clip.I32 = inv.M32;
            clip.Scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant()));
            _clipsEdited = true;
        }
        _layersEdited = true;
    }

    /// <summary>Whether a window point (device px) falls inside exact clip <paramref name="clip"/> and every clip it is in.</summary>
    public bool InsideClips(uint clip, Vector2 point)
    {
        for (uint c = clip; c != 0; c = Clips[c].Parent)
        {
            ref readonly var k = ref Clips[c];
            var p = new Vector2(point.X * k.I11 + point.Y * k.I21 + k.I31, point.X * k.I12 + point.Y * k.I22 + k.I32);
            var b = k.Bounds;
            if (p.X < b.X || p.Y < b.Y || p.X >= b.Right || p.Y >= b.Bottom)
            {
                return false;
            }
            // In a corner's square, outside its quarter circle.
            float r = p.X < b.X + b.Width / 2
                ? (p.Y < b.Y + b.Height / 2 ? k.Radii.TopLeft : k.Radii.BottomLeft)
                : (p.Y < b.Y + b.Height / 2 ? k.Radii.TopRight : k.Radii.BottomRight);
            if (r <= 0)
            {
                continue;
            }

            float cx = p.X < b.X + r ? b.X + r : p.X > b.Right - r ? b.Right - r : p.X;
            float cy = p.Y < b.Y + r ? b.Y + r : p.Y > b.Bottom - r ? b.Bottom - r : p.Y;
            float dx = p.X - cx, dy = p.Y - cy;
            if (dx * dx + dy * dy > r * r)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The window-space box around <paramref name="local"/>, a box in the current layer's space.</summary>
    public Bounds ToWindow(in Bounds local) => _transformed ? Transform(local, Layers[_layer].Transform) : local;

    /// <summary>The axis-aligned box around <paramref name="b"/> moved through <paramref name="m"/>.</summary>
    public static Bounds Transform(in Bounds b, in Matrix3x2 m)
    {
        var p0 = Vector2.Transform(new Vector2(b.X, b.Y), m);
        var p1 = Vector2.Transform(new Vector2(b.Right, b.Y), m);
        var p2 = Vector2.Transform(new Vector2(b.X, b.Bottom), m);
        var p3 = Vector2.Transform(new Vector2(b.Right, b.Bottom), m);
        var min = Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3));
        var max = Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3));
        return new Bounds(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    /// <summary>
    /// Add a gradient for a quad (<see cref="QuadPrim.Gradient"/>) or a path sprite (<see cref="SpritePrim.Texture"/>)
    /// to fill with, through <paramref name="stops"/>. Returns its index.
    /// </summary>
    public uint AddGradient(in GradientPrim g, ReadOnlySpan<GradientStop> stops)
    {
        uint index = AddGradient(g, stops.Length, out var into);
        stops.CopyTo(into);
        return index;
    }

    /// <summary>Add a gradient whose <paramref name="count"/> stops the caller writes into <paramref name="stops"/>.</summary>
    public uint AddGradient(in GradientPrim g, int count, out Span<GradientStop> stops)
    {
        if (_gradientCount == Gradients.Length)
        {
            Array.Resize(ref Gradients, _gradientCount * 2);
        }

        if (_stopCount + count > GradientStops.Length)
        {
            Array.Resize(ref GradientStops, Math.Max(GradientStops.Length * 2, _stopCount + count));
        }

        ref var slot = ref Gradients[_gradientCount];
        slot = g;
        slot.FirstStop = (uint)_stopCount;
        slot.StopCount = (uint)count;
        stops = GradientStops.AsSpan(_stopCount, count);
        _stopCount += count;
        return (uint)_gradientCount++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool Visible(in Bounds b, in Bounds mask, out Bounds clipped)
    {
        if (_liveDepth > 0)
        {
            return VisibleLive(b, out clipped);
        }

        clipped = (_transformed ? Transform(b, Layers[_layer].Transform) : b).Intersect(mask);
        return !clipped.IsEmpty;
    }

    /// <summary>
    /// In a live layer a primitive may move into view: keep it, ordered by where it lies in the layer. Everything in
    /// the layer orders above the floor raised when it began, so its own space need not match the window's.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    bool VisibleLive(in Bounds b, out Bounds clipped)
    {
        clipped = ToLiveSpace(b);
        return true;
    }

    /// <summary>Add a quad. Returns its index for <see cref="RestyleQuad"/>, or -1 if it is clipped away.</summary>
    public int InsertQuad(in QuadPrim q)
    {
        if (!Visible(q.Bounds, q.ContentMask, out var c))
        {
            return -1;
        }

        uint order = _grid.Insert(c);
        int index = _quads.Count;
        _ops.Add((PrimitiveKind.Quad, index));
        _quads.Add(q, order);
        _quads.Items[index].Layer = (uint)_layer;
        return index;
    }

    /// <summary>
    /// Insert a quad that may move later, anywhere inside <paramref name="area"/> (<see cref="MoveQuad"/>): a text
    /// field's caret. It takes its draw order as if it covered all of the area, so it draws above whatever lies under
    /// any part of it, and what is inserted after it over the area draws above it, wherever it moves. -1 if the quad
    /// is out of view.
    /// </summary>
    public int InsertMovableQuad(in QuadPrim q, in Bounds area)
    {
        if (!Visible(q.Bounds, q.ContentMask, out _) || !Visible(area, q.ContentMask, out var c))
        {
            return -1;
        }

        uint order = _grid.Insert(c);
        int index = _quads.Count;
        _ops.Add((PrimitiveKind.Quad, index));
        _quads.Add(q, order);
        _quads.Items[index].Layer = (uint)_layer;
        return index;
    }

    /// <summary>
    /// Move a quad from <see cref="InsertMovableQuad"/> to new bounds inside the area it was inserted with, and
    /// change its paint if asked. Its draw order and batch stay; its content mask and layer must not change.
    /// </summary>
    public void MoveQuad(int index, in QuadPrim q)
    {
        ref var item = ref _quads.Items[index];
        if (q.ContentMask != item.ContentMask || q.Layer != item.Layer)
        {
            ThrowMoved();
        }

        item = q;
        int at = _quads.SortedIndex(index);
        SortedQuads[at] = q;
        if (at < _dirtyLo)
        {
            _dirtyLo = at;
        }

        if (at > _dirtyHi)
        {
            _dirtyHi = at;
        }
    }

    /// <summary>The quad inserted at <paramref name="index"/> in this version.</summary>
    public ref readonly QuadPrim Quad(int index) => ref _quads.Items[index];

    /// <summary>
    /// Change the paint of a finished scene's quad: colours, border widths, corner radii. Its bounds and
    /// content mask must not change, since they decided its draw order and batch.
    /// </summary>
    public void RestyleQuad(int index, in QuadPrim q)
    {
        ref var item = ref _quads.Items[index];
        if (q.Bounds != item.Bounds || q.ContentMask != item.ContentMask || q.Layer != item.Layer)
        {
            ThrowMoved();
        }

        item = q;
        int at = _quads.SortedIndex(index);
        SortedQuads[at] = q;
        if (at < _dirtyLo)
        {
            _dirtyLo = at;
        }

        if (at > _dirtyHi)
        {
            _dirtyHi = at;
        }
    }

    static void ThrowMoved() => throw new InvalidOperationException("Iodine: RestyleQuad cannot move a quad; repaint the scene instead.");

    /// <summary>The colour of the monochrome sprite at <paramref name="index"/> (in insertion order).</summary>
    public Rgba SpriteColor(int index) => _sprites.Items[index].Color;

    /// <summary>
    /// Give monochrome sprites [<paramref name="first"/>, <paramref name="first"/> + <paramref name="count"/>) (in insertion
    /// order) a new colour in place: same tiles, same places, same draw order. For a text colour that changed.
    /// </summary>
    public void RecolorSprites(int first, int count, Rgba color)
    {
        for (int i = first; i < first + count; i++)
        {
            _sprites.Items[i].Color = color;
            int at = _sprites.SortedIndex(i);
            SortedSprites[at].Color = color;
            if (at < _spriteDirtyLo)
            {
                _spriteDirtyLo = at;
            }

            if (at > _spriteDirtyHi)
            {
                _spriteDirtyHi = at;
            }
        }
    }

    /// <summary>The sorted monochrome sprites edited since <see cref="ClearEdits"/>, as [start, start + count).</summary>
    public bool TryGetEditedSprites(out int start, out int count)
    {
        start = _spriteDirtyLo;
        count = _spriteDirtyHi - _spriteDirtyLo + 1;
        return _spriteDirtyHi >= _spriteDirtyLo;
    }

    /// <summary>Whether the layer table changed since <see cref="ClearEdits"/> (a layer faded or moved in place).</summary>
    public bool LayersEdited => _layersEdited;

    /// <summary>Whether the clip table changed since <see cref="ClearEdits"/> (a live layer holding clips moved).</summary>
    public bool ClipsEdited => _clipsEdited;

    /// <summary>The sorted quads edited since <see cref="ClearEdits"/>, as [start, start + count).</summary>
    public bool TryGetEditedQuads(out int start, out int count)
    {
        start = _dirtyLo;
        count = _dirtyHi - _dirtyLo + 1;
        return _dirtyHi >= _dirtyLo;
    }

    /// <summary>Called by a renderer once it has uploaded the edits.</summary>
    public void ClearEdits() { _dirtyLo = int.MaxValue; _dirtyHi = -1; _spriteDirtyLo = int.MaxValue; _spriteDirtyHi = -1; _layersEdited = false; _clipsEdited = false; }

    public void InsertShadow(in ShadowPrim s)
    {
        var expanded = s.Bounds.Dilate(s.Blur * 3);
        if (!Visible(expanded, s.ContentMask, out var c))
        {
            return;
        }

        uint order = _grid.Insert(c);
        int index = _shadows.Count;
        _ops.Add((PrimitiveKind.Shadow, index));
        _shadows.Add(s, order);
        _shadows.Items[index].Layer = (uint)_layer;
    }

    public void InsertSprite(in SpritePrim s) => Insert(_sprites, PrimitiveKind.Sprite, s);

    /// <summary>
    /// Add a run of glyph sprites drawn one after another, as a line's are. They take one draw order, worked out
    /// once from what lies under all of them, where each alone would look under itself: each gets that order or a
    /// later one, so what overlaps still draws in the order it was added, and a line costs one overlap search
    /// instead of one a glyph.
    /// </summary>
    public void InsertSprites(ReadOnlySpan<SpritePrim> run)
    {
        Bounds all = default;
        bool any = false;
        for (int i = 0; i < run.Length; i++)
        {
            if (!Visible(run[i].Bounds, run[i].ContentMask, out var c))
            {
                continue;
            }

            all = any ? all.Union(c) : c;
            any = true;
        }
        if (!any)
        {
            return;
        }

        uint order = _grid.Insert(all);
        for (int i = 0; i < run.Length; i++)
        {
            if (!Visible(run[i].Bounds, run[i].ContentMask, out _))
            {
                continue;
            }

            int index = _sprites.Count;
            _ops.Add((PrimitiveKind.Sprite, index));
            _sprites.Add(run[i], order);
            _sprites.Items[index].Layer = (uint)_layer;
        }
    }

    /// <summary>Add a colour glyph: its colour's alpha scales the glyph's own (premultiplied) colours.</summary>
    public void InsertColorSprite(in SpritePrim s) => Insert(_colorSprites, PrimitiveKind.ColorSprite, s);

    /// <summary>
    /// Add an image: texels of image page <see cref="SpritePrim.Texture"/>, premultiplied, their alpha scaled
    /// by the colour's. Its edges are antialiased when its layer turns it.
    /// </summary>
    public void InsertImage(in SpritePrim s) => Insert(_images, PrimitiveKind.Image, s);

    void Insert(PrimList<SpritePrim> list, PrimitiveKind kind, in SpritePrim s)
    {
        if (!Visible(s.Bounds, s.ContentMask, out var c))
        {
            return;
        }

        uint order = _grid.Insert(c);
        int index = list.Count;
        _ops.Add((kind, index));
        list.Add(s, order);
        list.Items[index].Layer = (uint)_layer;
    }

    /// <summary>Re-insert primitives that <paramref name="previous"/> recorded in op range [start, end).</summary>
    public void Replay(Scene previous, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            var (kind, idx) = previous._ops[i];
            switch (kind)
            {
                case PrimitiveKind.Quad: InsertQuad(previous._quads.Items[idx]); break;
                case PrimitiveKind.Shadow: InsertShadow(previous._shadows.Items[idx]); break;
                case PrimitiveKind.ColorSprite: InsertColorSprite(previous._colorSprites.Items[idx]); break;
                case PrimitiveKind.Image: InsertImage(previous._images.Items[idx]); break;
                default: InsertSprite(previous._sprites.Items[idx]); break;
            }
        }
    }

    /// <summary>Sort primitives by order and compute draw batches.</summary>
    public void Finish()
    {
        // A layer left open ends here, so a fade reaches everything inserted after it.
        for (int i = _layer; i != 0; i = _layerParent[i])
        {
            _layerEnd[i] = _layerCount;
        }

        _quads.SortInto(ref SortedQuads);
        _shadows.SortInto(ref SortedShadows);
        _sprites.SortInto(ref SortedSprites);
        _colorSprites.SortInto(ref SortedColorSprites);
        _images.SortInto(ref SortedImages);

        // Merge the sorted streams into maximal same-kind batches (GPUI's BatchIterator):
        // a batch of kind K continues while (order, K) < (order, kind) of the best other stream.
        const int Kinds = 5;
        Span<int> pos = stackalloc int[Kinds];
        Span<int> cnt = stackalloc int[Kinds];
        cnt[0] = _shadows.Count; cnt[1] = _quads.Count; cnt[2] = _sprites.Count; cnt[3] = _colorSprites.Count; cnt[4] = _images.Count;
        while (true)
        {
            ulong best = ulong.MaxValue, second = ulong.MaxValue;
            int bestKind = -1;
            for (int k = 0; k < Kinds; k++)
            {
                if (pos[k] >= cnt[k])
                {
                    continue;
                }

                uint o = SortedOrdersOf(k)[pos[k]];
                ulong key = ((ulong)o << 3) | (uint)k;
                if (key < best) { second = best; best = key; bestKind = k; }
                else if (key < second)
                {
                    second = key;
                }
            }
            if (bestKind < 0)
            {
                break;
            }

            int start = pos[bestKind];
            var orders = SortedOrdersOf(bestKind);
            int i = start + 1;
            while (i < cnt[bestKind] && (((ulong)orders[i] << 3) | (uint)bestKind) < second)
            {
                i++;
            }

            pos[bestKind] = i;
            Batches.Add(new PrimitiveBatch((PrimitiveKind)bestKind, start, i - start));
        }
    }

    uint[] SortedOrdersOf(int kind) => kind switch
    {
        0 => _shadows.SortedOrders,
        1 => _quads.SortedOrders,
        2 => _sprites.SortedOrders,
        3 => _colorSprites.SortedOrders,
        _ => _images.SortedOrders,
    };

    sealed class PrimList<T> where T : struct
    {
        public T[] Items = [];
        public uint[] Orders = [];
        public uint[] SortedOrders = [];
        int[] _counts = [];
        int[] _sortedIndex = [];   // insertion index -> sorted index, unless _identity
        bool _identity;
        public int Count;

        public void Clear() => Count = 0;

        public int SortedIndex(int insertion) => _identity ? insertion : _sortedIndex[insertion];

        static int Capacity(int n) => (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(n, FirstCapacity));

        public void Add(in T item, uint order)
        {
            if (Count == Items.Length)
            {
                int n = Capacity(Count + 1);
                Array.Resize(ref Items, n);
                Array.Resize(ref Orders, n);
            }
            Items[Count] = item;
            Orders[Count] = order;
            Count++;
        }

        /// <summary>
        /// Stable sort by draw order. An order is 1 + the highest order of the primitives it overlaps
        /// (see <see cref="OrderGrid"/>), so it never exceeds the scene's primitive count. That makes
        /// this a counting sort: O(n + max order), no comparisons, and no allocation once its bucket
        /// buffer has grown. (A comparison sort through <c>Array.Sort</c> also allocates on some
        /// runtimes: on .NET 11 without dynamic code, as under Native AOT, it creates a comparison
        /// delegate per call.)
        /// </summary>
        public void SortInto(ref T[] dest)
        {
            // Buffers grow to a power of two, so a frame with one primitive more than the last does not grow
            // them again. The counting sort's scratch grows with the rest even when this frame is already in
            // order, so a scene does its growing on its first frame, not on the first frame that needs a sort.
            // An order never exceeds the primitive count, so Count + 2 buckets always suffice.
            if (dest.Length < Count)
            {
                dest = new T[Capacity(Count)];
            }

            if (SortedOrders.Length < Count)
            {
                SortedOrders = new uint[Capacity(Count)];
            }

            if (_sortedIndex.Length < Count)
            {
                _sortedIndex = new int[Capacity(Count)];
            }

            if (_counts.Length < Count + 2)
            {
                _counts = new int[Capacity(Count + 2)];
            }
            // Fast path: already sorted (common when primitives are inserted in order).
            bool sorted = true;
            uint max = 0;
            for (int i = 0; i < Count; i++)
            {
                uint o = Orders[i];
                if (o > max)
                {
                    max = o;
                }

                if (i > 0 && o < Orders[i - 1])
                {
                    sorted = false;
                }
            }
            _identity = sorted;
            if (sorted)
            {
                Array.Copy(Items, dest, Count);
                Array.Copy(Orders, SortedOrders, Count);
                return;
            }
            int buckets = (int)max + 2;
            var counts = _counts;
            Array.Clear(counts, 0, buckets);
            for (int i = 0; i < Count; i++)
            {
                counts[Orders[i] + 1]++;
            }

            for (int b = 1; b < buckets; b++)
            {
                counts[b] += counts[b - 1];   // counts[o] = first slot for order o
            }

            for (int i = 0; i < Count; i++)
            {
                uint o = Orders[i];
                int at = counts[o]++;
                dest[at] = Items[i];
                SortedOrders[at] = o;
                _sortedIndex[i] = at;
            }
        }
    }

    /// <summary>
    /// Exact overlap tracker (stand-in for GPUI's BoundsTree): a uniform grid whose cells link to
    /// the primitives touching them. A primitive's order is 1 + the max order of primitives that
    /// truly intersect it; each cell also keeps its max order so most cells are skipped.
    /// </summary>
    sealed class OrderGrid
    {
        const float CellSize = 128f;
        int[] _head = Array.Empty<int>();
        uint[] _cellMax = Array.Empty<uint>();
        int _cols, _rows;
        Bounds[] _eb = [];
        uint[] _eo = [];
        int _ec;
        int[] _linkEntry = [];
        int[] _linkNext = [];
        int _lc;
        uint _floor, _max;   // every order from here on is at least _floor; the highest order given

        /// <summary>What is inserted from now on draws above everything inserted so far.</summary>
        public void RaiseFloor() => _floor = _max + 1;

        public void Reset(Size viewport)
        {
            _cols = Math.Max(1, (int)MathF.Ceiling(viewport.Width / CellSize));
            _rows = Math.Max(1, (int)MathF.Ceiling(viewport.Height / CellSize));
            int n = _cols * _rows;
            if (_head.Length < n) { _head = new int[n]; _cellMax = new uint[n]; }
            Array.Fill(_head, -1, 0, n);
            Array.Clear(_cellMax, 0, n);
            _ec = 0; _lc = 0;
            _floor = 0; _max = 0;
        }

        public uint Insert(in Bounds b)
        {
            int c0 = Math.Clamp((int)(b.X / CellSize), 0, _cols - 1);
            int c1 = Math.Clamp((int)((b.Right - 0.001f) / CellSize), 0, _cols - 1);
            int r0 = Math.Clamp((int)(b.Y / CellSize), 0, _rows - 1);
            int r1 = Math.Clamp((int)((b.Bottom - 0.001f) / CellSize), 0, _rows - 1);
            uint max = 0;
            for (int r = r0; r <= r1; r++)
            {
                for (int c = c0; c <= c1; c++)
                {
                    int cell = r * _cols + c;
                    if (_cellMax[cell] <= max)
                    {
                        continue;
                    }

                    for (int l = _head[cell]; l >= 0; l = _linkNext[l])
                    {
                        int e = _linkEntry[l];
                        if (_eo[e] <= max)
                        {
                            continue;
                        }

                        ref readonly var o = ref _eb[e];
                        if (o.X < b.Right && b.X < o.Right && o.Y < b.Bottom && b.Y < o.Bottom)
                        {
                            max = _eo[e];
                        }
                    }
                }
            }
            uint order = Math.Max(max + 1, _floor);
            if (order > _max)
            {
                _max = order;
            }

            if (_ec == _eb.Length) { int n = Math.Max(FirstCapacity, _ec * 2); Array.Resize(ref _eb, n); Array.Resize(ref _eo, n); }
            int entry = _ec++;
            _eb[entry] = b; _eo[entry] = order;
            for (int r = r0; r <= r1; r++)
            {
                for (int c = c0; c <= c1; c++)
                {
                    int cell = r * _cols + c;
                    if (_lc == _linkEntry.Length) { int n = Math.Max(4 * FirstCapacity, _lc * 2); Array.Resize(ref _linkEntry, n); Array.Resize(ref _linkNext, n); }
                    _linkEntry[_lc] = entry;
                    _linkNext[_lc] = _head[cell];
                    _head[cell] = _lc++;
                    if (order > _cellMax[cell])
                    {
                        _cellMax[cell] = order;
                    }
                }
            }
            return order;
        }
    }
}
