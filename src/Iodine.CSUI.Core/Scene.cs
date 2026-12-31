using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents a rounded rectangle as the GPU reads it, filled with a color or a gradient and bordered on each side.</summary>
/// <remarks>
/// Its layout mirrors the shader's. Its bounds and corners are in device pixels in the space of its layer, before the
/// layer's transform; its content mask is in the window's device pixels, after it.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct QuadPrim
{
    /// <summary>Represents the rectangle, in device pixels in its layer's space.</summary>
    public Bounds Bounds;

    /// <summary>Represents the area of the window the quad is clipped to, in device pixels.</summary>
    public Bounds ContentMask;

    /// <summary>Represents the color the quad is filled with, unless <see cref="Gradient"/> names a gradient.</summary>
    public Rgba Background;

    /// <summary>Represents the color of the quad's border.</summary>
    public Rgba BorderColor;

    /// <summary>Represents the width of the border on each side, in device pixels.</summary>
    public Edges BorderWidths;

    /// <summary>Represents the radius of each corner, in device pixels; below 0 for a continuous corner.</summary>
    /// <remarks>The scene sets the sign, to its <see cref="Scene.Curve"/>, as the quad is inserted.</remarks>
    public Corners CornerRadii;

    /// <summary>Represents the layer the quad was inserted in, which gives its transform, opacity and exact clip.</summary>
    /// <remarks>The scene sets it as the quad is inserted.</remarks>
    public uint Layer;

    /// <summary>
    /// Represents the scene gradient that fills the quad, or 0 to fill it with <see cref="Background"/>, as it is also
    /// while <see cref="GradientCovered"/> is set.
    /// </summary>
    public uint Gradient;

    /// <summary>Represents the colors of the border's sides from <see cref="Scene.AddSideColors"/>, or 0 to draw them all in <see cref="BorderColor"/>.</summary>
    public uint SideColors;

    /// <summary>
    /// Represents what the quad draws: a box, or one of a canvas's shapes, which <see cref="Scene.InsertLine"/> and
    /// <see cref="Scene.InsertArea"/> describe with the fields a box has for its border and corners.
    /// </summary>
    public QuadShape Shape;

    /// <summary>Represents the bit of <see cref="Gradient"/> that fills the quad with <see cref="Background"/> and keeps the gradient for later.</summary>
    public const uint GradientCovered = 0x8000_0000;
}

/// <summary>Specifies what a <see cref="QuadPrim"/> draws inside its bounds. The values are the shader's.</summary>
internal enum QuadShape : uint
{
    /// <summary>Specifies a rounded rectangle with its border.</summary>
    Box,

    /// <summary>
    /// Specifies a piece of a line: its ends are the border widths, the points before and after it are the corner radii,
    /// and half its width is the border color's red.
    /// </summary>
    LinePiece,

    /// <summary>
    /// Specifies the area between a piece of a line and a level: the piece's ends are the border widths, left one first,
    /// and the corner radii are the level, then whether nothing is to its left, then to its right.
    /// </summary>
    AreaPiece,
}

/// <summary>
/// Represents a backdrop blur: what was drawn under a rounded rectangle before it, blurred, drawn back inside it. The
/// node's own background then draws over it as a tint, as CSS's <c>backdrop-filter: blur()</c> does.
/// </summary>
/// <remarks>The GPU reads its shape as a quad; the renderer reads the radius as it blurs.</remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct BackdropPrim
{
    /// <summary>Represents the rounded rectangle the blur shows in: its bounds, content mask, corner radii and layer.</summary>
    public QuadPrim Shape;

    /// <summary>Represents how far the blur spreads, in device pixels: about the standard deviation of a Gaussian blur.</summary>
    public float Radius;
}

/// <summary>Represents a blurred rounded rectangle as the GPU reads it: a box's shadow, or with <see cref="Inset"/>, the shadow inside one.</summary>
/// <remarks>
/// Its layout mirrors the shader's. Its bounds and corners are in device pixels in the space of its layer; its content
/// mask is in the window's device pixels.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct ShadowPrim
{
    /// <summary>
    /// Represents the shadow's rectangle before it is blurred, in device pixels in its layer's space; for an inset shadow,
    /// the box inside the border, which it is drawn in.
    /// </summary>
    public Bounds Bounds;

    /// <summary>Represents the area of the window the shadow is clipped to, in device pixels.</summary>
    public Bounds ContentMask;

    /// <summary>Represents the radius of each corner, in device pixels; below 0 for a continuous corner.</summary>
    /// <remarks>The scene sets the sign, to its <see cref="Scene.Curve"/>, as the shadow is inserted.</remarks>
    public Corners CornerRadii;

    /// <summary>Represents the shadow's color.</summary>
    public Rgba Color;

    /// <summary>Represents how far the shadow is blurred, in device pixels.</summary>
    public float Blur;

    /// <summary>Represents the layer the shadow was inserted in.</summary>
    /// <remarks>The scene sets it as the shadow is inserted.</remarks>
    public uint Layer;

    Half _insetX, _insetY, _insetSpread;
    ushort _inset;

    /// <summary>Gets a value indicating whether the shadow is drawn inside <see cref="Bounds"/>, around a hole.</summary>
    /// <value><see langword="true"/> if <see cref="SetInset"/> was called; otherwise, <see langword="false"/>.</value>
    public readonly bool Inset => _inset != 0;

    /// <summary>Makes the shadow an inset one: drawn inside <see cref="Bounds"/>, around a hole of the same shape.</summary>
    /// <param name="offset">How far the hole is moved, in device pixels.</param>
    /// <param name="spread">How much smaller the hole is than the bounds on every side, in device pixels.</param>
    public void SetInset(Point offset, float spread) =>
        (_insetX, _insetY, _insetSpread, _inset) = ((Half)offset.X, (Half)offset.Y, (Half)spread, 1);
}

/// <summary>Represents a textured rectangle as the GPU reads it: a glyph, a color glyph, a path's coverage or an image.</summary>
/// <remarks>
/// A glyph's coverage is tinted with <see cref="Color"/>. The texels drawn are a rectangle of whole texels in the
/// sprite's texture, packed two 16-bit numbers to a field.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct SpritePrim
{
    /// <summary>Represents the rectangle the texels are drawn into, in device pixels in its layer's space.</summary>
    public Bounds Bounds;

    /// <summary>Represents the area of the window the sprite is clipped to, in device pixels.</summary>
    public Bounds ContentMask;

    /// <summary>Represents the color a glyph's or a path's coverage is tinted with; for a color glyph or an image, its alpha scales theirs.</summary>
    public Rgba Color;

    /// <summary>Represents the left (low 16 bits) and top (high 16 bits) of the texel rectangle.</summary>
    public uint UvOrigin;

    /// <summary>Represents the width (low 16 bits) and height (high 16 bits) of the texel rectangle.</summary>
    public uint UvSize;

    /// <summary>Represents the layer the sprite was inserted in.</summary>
    /// <remarks>The scene sets it as the sprite is inserted.</remarks>
    public uint Layer;

    /// <summary>Represents what the sprite samples: for an image, the image page; for a path's coverage, <see cref="PathCoverage"/> and the gradient that fills it.</summary>
    /// <remarks>
    /// For a path's coverage the low bits hold the gradient it is filled with, an index from
    /// <see cref="Scene.AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/> whose opacity is the alpha of
    /// <see cref="Color"/>, or 0 to fill it with <see cref="Color"/>. Glyphs leave it 0: only they get text's coverage
    /// treatment.
    /// </remarks>
    public uint Texture;

    /// <summary>Represents the bit of <see cref="Texture"/> that marks a sprite as a path's coverage.</summary>
    public const uint PathCoverage = 0x8000_0000;

    /// <summary>Sets the rectangle of texels the sprite samples: [x, x + w) × [y, y + h).</summary>
    /// <param name="x">The left texel.</param>
    /// <param name="y">The top texel.</param>
    /// <param name="w">The width, in texels.</param>
    /// <param name="h">The height, in texels.</param>
    public void SetUv(int x, int y, int w, int h)
    {
        UvOrigin = (uint)x | (uint)y << 16;
        UvSize = (uint)w | (uint)h << 16;
    }
}

/// <summary>
/// Represents what a run of primitives is drawn through: a 2D affine transform, an opacity that scales everything
/// drawn, and the exact clip it is drawn inside.
/// </summary>
/// <remarks>
/// The transform maps device pixels to device pixels, as <see cref="Matrix3x2"/> does: x′ = x·M11 + y·M21 + M31.
/// Layer 0 is the identity.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct LayerPrim
{
    /// <summary>Represents an element of the layer's transform, from its space to the window's, as in <see cref="Matrix3x2"/>.</summary>
    public float M11, M12, M21, M22, M31, M32;

    /// <summary>Represents the opacity everything drawn in the layer is drawn at, those of the layers around it included.</summary>
    public float Opacity;

    /// <summary>Represents the exact clip the layer is drawn inside, or 0 for none beyond the content mask.</summary>
    public uint Clip;

    /// <summary>Gets the layer's transform as a matrix.</summary>
    /// <value>The transform from the layer's space to the window's, in device pixels.</value>
    public readonly Matrix3x2 Transform => new(M11, M12, M21, M22, M31, M32);
}

/// <summary>Represents a rounded rectangle clip as the GPU reads it, in the space of the layer it was made in.</summary>
/// <remarks>
/// A fragment maps its window position back through the inverse transform and keeps what falls inside,
/// antialiased, then does the same for the clip's parent, so nested rounded or rotated clips are exact.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct ClipPrim
{
    /// <summary>Represents the clip's rectangle, in its layer's space.</summary>
    public Bounds Bounds;

    /// <summary>Represents the radius of each corner of the clip; below 0 for a continuous corner.</summary>
    public Corners Radii;

    /// <summary>Represents an element of the inverse transform, from the window's device pixels to the clip's space.</summary>
    public float I11, I12, I21, I22, I31, I32;

    /// <summary>Represents the clip this one is inside, or 0.</summary>
    public uint Parent;

    /// <summary>Represents the number of device pixels per unit of the clip's space, which sets the width of the antialiased edge.</summary>
    public float Scale;
}

/// <summary>Specifies how a gradient goes on past its ends.</summary>
public enum GradientSpread : byte
{
    /// <summary>Specifies that the end colors hold.</summary>
    Pad,

    /// <summary>Specifies that the gradient repeats, mirrored each time.</summary>
    Reflect,

    /// <summary>Specifies that the gradient repeats.</summary>
    Repeat,
}

/// <summary>Represents a gradient fill as the GPU reads it.</summary>
/// <remarks>
/// Its geometry is in the gradient's own space, which <see cref="I11"/> to <see cref="I32"/> map to from the space
/// of the primitive it fills: a quad's, or a path sprite's, device pixels in its layer. Its stops sit in the scene's
/// stop table, their colors straight and interpolated premultiplied;
/// <see cref="Scene.AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/> sets where.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal record struct GradientPrim
{
    /// <summary>
    /// Represents the gradient's geometry: for <see cref="Linear"/>, its start (X0, Y0) and end (X1, Y1); for
    /// <see cref="Ellipse"/>, its center (X0, Y0) and radii (X1, Y1); for <see cref="TwoCircles"/>, the end circle's
    /// center (X0, Y0) and radius (X1).
    /// </summary>
    public float X0, Y0, X1, Y1;

    /// <summary>Represents the center (Fx, Fy) and radius (Fr) of a <see cref="TwoCircles"/> gradient's focal circle, where the gradient starts.</summary>
    public float Fx, Fy, Fr;

    /// <summary>Represents how the gradient goes on past its ends: a <see cref="GradientSpread"/> value.</summary>
    public uint Spread;

    /// <summary>Represents an element of the map from the primitive's space to the gradient's.</summary>
    /// <remarks>It is the identity for a quad, whose gradient geometry is set in the quad's own space.</remarks>
    public float I11, I12, I21, I22, I31, I32;

    /// <summary>Represents the gradient's shape: <see cref="Linear"/>, <see cref="Ellipse"/> or <see cref="TwoCircles"/>.</summary>
    public uint Kind;

    /// <summary>Represents the index of the gradient's first stop in the scene's stop table.</summary>
    public uint FirstStop;

    /// <summary>Represents the number of stops the gradient has in the scene's stop table.</summary>
    public uint StopCount;

    readonly uint _pad0, _pad1, _pad2;

    /// <summary>
    /// Represents a <see cref="Kind"/>: <see cref="Linear"/> runs along a line, <see cref="Ellipse"/> out from a
    /// center in ellipses, and <see cref="TwoCircles"/> between two circles, as SVG's radial gradient does.
    /// </summary>
    public const uint Linear = 0, Ellipse = 1, TwoCircles = 2;

    /// <summary>Sets the map from the primitive's space to the gradient's.</summary>
    /// <param name="m">The transform from the space of the primitive the gradient fills to the gradient's own space.</param>
    public void SetInverse(in Matrix3x2 m)
    {
        I11 = m.M11; I12 = m.M12; I21 = m.M21; I22 = m.M22; I31 = m.M31; I32 = m.M32;
    }
}

/// <summary>Represents a color for each side of a border.</summary>
/// <param name="Top">The color of the top side.</param>
/// <param name="Right">The color of the right side.</param>
/// <param name="Bottom">The color of the bottom side.</param>
/// <param name="Left">The color of the left side.</param>
internal readonly record struct SideColors(Rgba Top, Rgba Right, Rgba Bottom, Rgba Left)
{
    /// <summary>Copies the colors to four places of a scene's stop table.</summary>
    /// <param name="stops">The places, for the top, right, bottom and left colors.</param>
    public void CopyTo(Span<GradientStop> stops) =>
        (stops[0], stops[1], stops[2], stops[3]) = (new(Top, 0), new(Right, 0), new(Bottom, 0), new(Left, 0));
}

/// <summary>Represents a color along a gradient as the GPU reads it.</summary>
/// <param name="Color">The color at the stop, straight rather than premultiplied.</param>
/// <param name="Offset">Where the stop lies along the gradient, from 0 to 1.</param>
[StructLayout(LayoutKind.Sequential)]
internal record struct GradientStop(Rgba Color, float Offset)
{
    readonly uint _pad0, _pad1, _pad2;
}

/// <summary>Specifies a kind of primitive in a <see cref="Scene"/>.</summary>
/// <remarks>The kinds are in the order the batcher breaks ties at equal draw order.</remarks>
internal enum PrimitiveKind : byte
{
    /// <summary>Specifies a <see cref="ShadowPrim"/>.</summary>
    Shadow = 0,

    /// <summary>Specifies a <see cref="QuadPrim"/>.</summary>
    Quad = 1,

    /// <summary>Specifies a <see cref="SpritePrim"/> drawn from the monochrome atlas: a glyph or a path's coverage.</summary>
    Sprite = 2,

    /// <summary>Specifies a <see cref="SpritePrim"/> drawn from the color atlas: a color glyph, such as an emoji.</summary>
    ColorSprite = 3,

    /// <summary>Specifies a <see cref="SpritePrim"/> drawn from an image page.</summary>
    Image = 4,

    /// <summary>Specifies a <see cref="BackdropPrim"/>: the renderer ends its pass, blurs what is under it, and goes on.</summary>
    Backdrop = 5,

    /// <summary>Specifies a <see cref="GlassGroup"/>: the renderer ends its pass, copies what is under it, and draws it bent through the glass.</summary>
    Glass = 6,
}

/// <summary>Represents a run of primitives of one kind, drawn with one instanced draw call.</summary>
/// <param name="Kind">The kind of primitive the batch draws.</param>
/// <param name="Start">The index of the batch's first primitive in the scene's sorted list of that kind.</param>
/// <param name="Count">The number of primitives in the batch.</param>
internal readonly record struct PrimitiveBatch(PrimitiveKind Kind, int Start, int Count);

/// <summary>Represents the output of a frame: flat lists of GPU primitives, sorted into draw order and cut into batches.</summary>
/// <remarks>
/// <para>Ordering follows GPUI's approach: each primitive gets a draw order one higher than anything it overlaps,
/// tracked with a coarse grid rather than a bounding-volume tree. <see cref="Finish"/> then sorts primitives by
/// order and cuts them into the longest batches of one kind, so content that doesn't overlap, such as every row
/// background of a table, collapses into one draw call.</para>
/// <para>A finished scene can be kept and edited: <see cref="RestyleQuad"/> changes a quad's colors in place,
/// without moving it, so draw orders and batches stay valid. The scene remembers which sorted range it touched, so a
/// renderer that already holds this <see cref="Version"/> uploads only that range. <see cref="SetLayerOpacity"/>
/// likewise fades a layer, and everything drawn in it, by rewriting the layer table.</para>
/// <para>Primitives are drawn through layers (<see cref="PushLayer"/>, <see cref="PushClip"/>): a transform, an
/// opacity and an exact clip, kept once in a table rather than on every primitive. Each primitive records the layer
/// current when it was inserted. Its draw order comes from its bounds in the window, after the transform.</para>
/// <para>All coordinates are device pixels: a primitive's own bounds, corners and gradient geometry in the space of
/// its layer, before the layer's transform; its content mask in the window's, after it.</para>
/// </remarks>
internal sealed partial class Scene
{
    static int s_nextId;

    /// <summary>Represents the number that identifies this scene; with <see cref="Version"/>, it identifies the scene's contents.</summary>
    public readonly int Id = Interlocked.Increment(ref s_nextId);

    /// <summary>Gets the version of the scene's contents.</summary>
    /// <value>A number that <see cref="Begin"/> raises each time the scene is painted afresh.</value>
    public int Version { get; private set; }

    int _dirtyLo = int.MaxValue, _dirtyHi = -1;
    int _spriteDirtyLo = int.MaxValue, _spriteDirtyHi = -1;

    readonly PrimList<QuadPrim> _quads = new();
    readonly PrimList<ShadowPrim> _shadows = new();
    readonly PrimList<SpritePrim> _sprites = new();
    readonly PrimList<SpritePrim> _colorSprites = new();
    readonly PrimList<SpritePrim> _images = new();
    readonly PrimList<BackdropPrim> _backdrops = new();

    /// <summary>Represents the quads in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="QuadCount"/> entries are the scene's; the array is reused from frame to frame.</remarks>
    public QuadPrim[] SortedQuads = [];

    /// <summary>Represents the shadows in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="ShadowCount"/> entries are the scene's.</remarks>
    public ShadowPrim[] SortedShadows = [];

    /// <summary>Represents the monochrome sprites, glyphs and paths' coverage, in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="SpriteCount"/> entries are the scene's.</remarks>
    public SpritePrim[] SortedSprites = [];

    /// <summary>Represents the color glyphs in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="ColorSpriteCount"/> entries are the scene's.</remarks>
    public SpritePrim[] SortedColorSprites = [];

    /// <summary>Represents the images in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="ImageCount"/> entries are the scene's.</remarks>
    public SpritePrim[] SortedImages = [];

    /// <summary>Represents the backdrop blurs in draw order, as <see cref="Finish"/> sorted them.</summary>
    /// <remarks>Only the first <see cref="BackdropCount"/> entries are the scene's.</remarks>
    public BackdropPrim[] SortedBackdrops = [];

    /// <summary>
    /// The size a primitive buffer takes when first used. Buffers start empty, so a kind a window never draws
    /// costs nothing, and they double from here.
    /// </summary>
    internal const int FirstCapacity = 256;

    /// <summary>Represents the draw calls of the finished scene, in the order they are drawn.</summary>
    public readonly List<PrimitiveBatch> Batches = new();

    /// <summary>Represents the layer table the GPU reads, the identity at index 0 included.</summary>
    /// <remarks>Only the first <see cref="LayerCount"/> entries are the scene's.</remarks>
    public LayerPrim[] Layers = new LayerPrim[16];
    int[] _layerParent = new int[16];
    float[] _layerOpacity = new float[16];
    Matrix3x2[] _layerLocal = new Matrix3x2[16];
    Matrix3x2[] _layerToLive = new Matrix3x2[16];
    int[] _layerEnd = new int[16];
    bool[] _layerLive = new bool[16], _layerStays = new bool[16];
    int _layerCount, _layer, _liveDepth;
    bool _transformed, _axisAligned = true, _layersEdited, _clipsEdited, _fillsEdited;

    /// <summary>Represents the exact clip table the GPU reads, the empty clip at index 0 included.</summary>
    /// <remarks>Only the first <see cref="ClipCount"/> entries are the scene's.</remarks>
    public ClipPrim[] Clips = new ClipPrim[16];

    int[] _clipLayer = new int[16];
    int _clipCount;

    /// <summary>Represents the gradient table the GPU reads, the unused gradient at index 0 included.</summary>
    /// <remarks>Only the first <see cref="GradientCount"/> entries are the scene's.</remarks>
    public GradientPrim[] Gradients = new GradientPrim[16];

    int _gradientCount;

    /// <summary>Represents the stop table the gradients' stops sit in.</summary>
    /// <remarks>Only the first <see cref="GradientStopCount"/> entries are the scene's.</remarks>
    public GradientStop[] GradientStops = new GradientStop[64];

    int _stopCount;

    readonly OrderGrid _grid = new();

    /// <summary>Initializes a new instance of the <see cref="Scene"/> class.</summary>
    /// <remarks>The scene starts empty. Call <see cref="Begin"/> before inserting primitives.</remarks>
    public Scene()
    {
    }

    /// <summary>Gets the number of quads in the scene.</summary>
    /// <value>The number of quads inserted since <see cref="Begin"/>.</value>
    public int QuadCount => _quads.Count;

    /// <summary>Gets the number of shadows in the scene.</summary>
    /// <value>The number of shadows inserted since <see cref="Begin"/>.</value>
    public int ShadowCount => _shadows.Count;

    /// <summary>Gets the number of monochrome sprites in the scene: glyphs and paths' coverage.</summary>
    /// <value>The number of monochrome sprites inserted since <see cref="Begin"/>.</value>
    public int SpriteCount => _sprites.Count;

    /// <summary>Gets the number of color glyphs in the scene.</summary>
    /// <value>The number of color glyphs inserted since <see cref="Begin"/>.</value>
    public int ColorSpriteCount => _colorSprites.Count;

    /// <summary>Gets the number of images in the scene.</summary>
    /// <value>The number of images inserted since <see cref="Begin"/>.</value>
    public int ImageCount => _images.Count;

    /// <summary>Gets the number of backdrop blurs in the scene.</summary>
    /// <value>The number of backdrop blurs inserted since <see cref="Begin"/>.</value>
    public int BackdropCount => _backdrops.Count;

    /// <summary>Gets the number of layers in the layer table.</summary>
    /// <value>The number of layers, the identity at index 0 included.</value>
    public int LayerCount => _layerCount;

    /// <summary>Gets the number of exact clips in the clip table.</summary>
    /// <value>The number of clips, the empty one at index 0 included.</value>
    public int ClipCount => _clipCount;

    /// <summary>Gets the number of gradients in the gradient table.</summary>
    /// <value>The number of gradients, the unused one at index 0 included.</value>
    public int GradientCount => _gradientCount;

    /// <summary>Gets the number of stops in the gradients' stop table.</summary>
    /// <value>The number of stops every gradient in the scene holds together.</value>
    public int GradientStopCount => _stopCount;

    /// <summary>Gets the size of the area the scene is drawn for.</summary>
    /// <value>The viewport's size in device pixels, as given to <see cref="Begin"/>.</value>
    public Size ViewportDevice { get; private set; }

    /// <summary>Empties the scene to paint a new frame into it.</summary>
    /// <param name="viewportDevice">The size of the area the frame is drawn for, in device pixels.</param>
    /// <remarks>Raises <see cref="Version"/> and clears the edits a renderer was told of. The scene keeps its buffers, so a frame no larger than the last allocates nothing.</remarks>
    public void Begin(Size viewportDevice)
    {
        Version++;
        ClearEdits();
        ViewportDevice = viewportDevice;
        _quads.Clear(); _shadows.Clear(); _sprites.Clear(); _colorSprites.Clear(); _images.Clear(); _backdrops.Clear();
        ClearGlass();
        ClearNatives();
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
        Curve = CornerCurve.Circular;
        HasCurves = false;
        Clips[0] = default;
        _clipCount = 1;
        Gradients[0] = default;
        _gradientCount = 1;
        _stopCount = 0;
    }

    /// <summary>Gets or sets how the corners of what is inserted now turn: of boxes, shadows, blurs, glass, clips and the system's views.</summary>
    /// <value>The curve. <see cref="Begin"/> sets it to <see cref="CornerCurve.Circular"/>.</value>
    public CornerCurve Curve
    {
        get => _curve;
        set
        {
            _curve = value;
            HasCurves |= value != CornerCurve.Circular;
        }
    }

    CornerCurve _curve;

    /// <summary>Gets or sets whether corners were continuous for any of the scene, which takes the pipelines that can draw them.</summary>
    /// <value>
    /// <see langword="true"/> from the first time <see cref="Curve"/> says so until <see cref="Begin"/>, whether or not
    /// what is inserted then has corners: an app's first scene may be all text, and its next have boxes.
    /// </value>
    public bool HasCurves { get; set; }

    /// <summary>Radii as the current curve has the shaders read them.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Corners Curved(in Corners radii) => _curve == CornerCurve.Circular ? radii : CornerCurves.Marked(radii);

    /// <summary>Gets the layer primitives inserted now are drawn through.</summary>
    /// <value>The index of the current layer in <see cref="Layers"/>; 0 outside every layer.</value>
    public int CurrentLayer => _layer;

    /// <summary>Gets a value indicating whether the current layer moves, scales or turns what is drawn in it.</summary>
    /// <value><see langword="true"/> if the current layer's transform isn't the identity; otherwise, <see langword="false"/>.</value>
    public bool IsTransformed => _transformed;

    /// <summary>Gets a value indicating whether the current layer keeps rectangles axis-aligned, so a rectangular clip stays one.</summary>
    /// <value><see langword="true"/> if the current layer's transform neither turns nor skews, other than by quarter turns; otherwise, <see langword="false"/>.</value>
    public bool IsAxisAligned => _axisAligned;

    /// <summary>Gets the current layer's whole transform.</summary>
    /// <value>The transform from the current layer's space to the window's, in device pixels.</value>
    public Matrix3x2 LayerTransform => Layers[_layer].Transform;

    /// <summary>Gets a value indicating whether primitives inserted now are inside a live layer.</summary>
    /// <value><see langword="true"/> if a layer pushed with <c>live</c> set to <see langword="true"/> is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>See <see cref="PushLayer"/> for what a live layer is.</remarks>
    public bool InLiveLayer => _liveDepth > 0;

    /// <summary>What the boxes that clip inside the innermost live layer leave to be seen of it, in its own space.</summary>
    internal Bounds LiveCull { get; set; } = Bounds.Infinite;

    /// <summary>Whether anything of a box of the current layer shows, or may once a live layer has moved, so that what is in it is worth drawing.</summary>
    /// <param name="local">A box in the current layer's space.</param>
    /// <param name="mask">The rectangle it is clipped to, in the window's.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MayShow(in Bounds local, in Bounds mask) => _transformed || _liveDepth > 0 ? MayShowMoved(local, mask) : local.Intersects(mask);

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool MayShowMoved(in Bounds local, in Bounds mask) => _liveDepth > 0 ? ToLiveSpace(local).Intersects(LiveCull) : ToWindow(local).Intersects(mask);

    /// <summary>Computes, inside a live layer, the box around a box of the current layer in the innermost live layer's own space.</summary>
    /// <param name="local">A box in the current layer's space.</param>
    /// <returns>The box around <paramref name="local"/> in the innermost live layer's space.</returns>
    /// <remarks>
    /// That space doesn't change when the live layer moves, so what is culled or ordered by it is the same whether the
    /// layer was moved in place or drawn afresh where it lies.
    /// </remarks>
    public Bounds ToLiveSpace(in Bounds local)
    {
        ref readonly var m = ref _layerToLive[_layer];
        return m.IsIdentity ? local : Transform(local, m);
    }

    /// <summary>Gets the exact clip primitives inserted now are drawn inside.</summary>
    /// <value>The index of the clip in <see cref="Clips"/>, or 0 for none.</value>
    public uint CurrentClip => Layers[_layer].Clip;

    /// <summary>Starts a layer inside the current one, which what is inserted until <see cref="PopLayer"/> is drawn through.</summary>
    /// <param name="transform">The layer's own transform, from its space to the current layer's.</param>
    /// <param name="opacity">The layer's own opacity, which multiplies the current layer's.</param>
    /// <param name="live"><see langword="true"/> to make a layer whose transform can change in the finished scene, through <see cref="SetLayerTransform"/>.</param>
    /// <param name="stays"><see langword="true"/> for a live layer that moves a few pixels and no further, outside any other transform: what is drawn in it is ordered by where it lies now.</param>
    /// <returns>The index of the new layer.</returns>
    /// <remarks>
    /// Nothing in a live layer is culled by where it lies now. Everything inserted in it draws above everything
    /// inserted before it, and everything inserted after draws above it, so moved anywhere, it still draws in the
    /// order it was painted. Inside it, primitives are ordered by their overlaps as usual, since moving them all
    /// together can't make two that miss each other meet.
    /// </remarks>
    public int PushLayer(in Matrix3x2 transform, float opacity, bool live = false, bool stays = false)
    {
        ref readonly var parent = ref Layers[_layer];
        var m = transform * parent.Transform;
        if (live)
        {
            _liveDepth++;
            if (!stays)
            {
                _grid.RaiseFloor();
                _grid.LiveDepth++;
            }
        }

        int layer = AddLayer(m, opacity, parent.Clip, transform, live);
        _layerStays[layer] = stays;
        return layer;
    }

    /// <summary>Clips what is inserted until <see cref="PopLayer"/> to a rounded rectangle, inside whatever clips it already.</summary>
    /// <param name="bounds">The clip's rectangle, in the current layer's space.</param>
    /// <param name="radii">The radius of each corner of the clip.</param>
    /// <returns>The index of the layer the clip starts.</returns>
    /// <remarks>The edge is antialiased, and exact under any transform.</remarks>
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
        _clipLayer[clip] = _liveDepth > 0 ? _layerCount : 0;
        Clips[clip] = new ClipPrim
        {
            Bounds = bounds,
            Radii = Curved(radii),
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
            Array.Resize(ref _layerStays, n);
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
        _layerStays[index] = false;
        if (_liveDepth > 0)
        {
            _layerLocal[index] = local;
            _layerToLive[index] = live ? Matrix3x2.Identity : local * _layerToLive[_layer];
        }
        _layerEnd[index] = int.MaxValue;
        Enter(index);
        return index;
    }

    /// <summary>Ends the current layer, so what is inserted next goes back to the layer it was started in.</summary>
    /// <exception cref="InvalidOperationException">No layer is open.</exception>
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
            if (!_layerStays[_layer])
            {
                _grid.RaiseFloor();
                _grid.LiveDepth--;
            }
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

    /// <summary>Changes a layer's own opacity in a finished scene, and so the opacity of the layers inside it.</summary>
    /// <param name="layer">The index of the layer, as <see cref="PushLayer"/> returned it.</param>
    /// <param name="opacity">The layer's new opacity, before those of the layers around it.</param>
    /// <remarks>
    /// It writes one table entry per layer and touches no primitive. A renderer that holds this version uploads the
    /// layer table again.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layer"/> is 0 or isn't a layer of the scene.</exception>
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

    /// <summary>Gets a layer's own opacity, before those of the layers it is inside.</summary>
    /// <param name="layer">The index of the layer.</param>
    /// <returns>The opacity the layer was pushed or last set with.</returns>
    public float LayerOpacity(int layer) => _layerOpacity[layer];

    /// <summary>Gets a live layer's own transform, from its space to its parent layer's.</summary>
    /// <param name="layer">The index of the layer.</param>
    /// <returns>The transform the layer was pushed or last set with.</returns>
    /// <remarks>Only a live layer and the layers inside it keep their own transform; for any other layer the result is meaningless.</remarks>
    public Matrix3x2 LayerLocalTransform(int layer) => _layerLocal[layer];

    /// <summary>Gets the end of the range of layers inside a layer.</summary>
    /// <param name="layer">The index of the layer.</param>
    /// <returns>The index after the last layer inside <paramref name="layer"/>: the layers inside it, itself included, are [<paramref name="layer"/>, the result).</returns>
    public int LayerEnd(int layer) => Math.Min(_layerEnd[layer], _layerCount);

    /// <summary>Changes a live layer's own transform in a finished scene.</summary>
    /// <param name="layer">The index of a layer pushed with <c>live</c> set to <see langword="true"/>.</param>
    /// <param name="transform">The layer's new transform, from its space to its parent layer's, as <see cref="PushLayer"/> took it.</param>
    /// <remarks>
    /// The layers and exact clips inside it follow. No primitive is touched, and draw order stays valid. A renderer
    /// that holds this version uploads the layer and clip tables again.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layer"/> isn't a live layer of the scene.</exception>
    public void SetLayerTransform(int layer, in Matrix3x2 transform)
    {
        if (layer <= 0 || layer >= _layerCount || !_layerLive[layer])
        {
            throw new ArgumentOutOfRangeException(nameof(layer), "Iodine: Only a live layer's transform can change in place.");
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

    /// <summary>Determines whether a point of the window falls inside an exact clip and every clip that one is inside.</summary>
    /// <param name="clip">The index of the clip in <see cref="Clips"/>; 0 for none.</param>
    /// <param name="point">The point, in the window's device pixels.</param>
    /// <returns><see langword="true"/> if the point is inside every clip in the chain, rounded corners included; otherwise, <see langword="false"/>.</returns>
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

            bool left = p.X < b.X + b.Width / 2, top = p.Y < b.Y + b.Height / 2;
            float r = left ? (top ? k.Radii.TopLeft : k.Radii.BottomLeft) : (top ? k.Radii.TopRight : k.Radii.BottomRight);
            if (CornerCurves.LeavesOut(left ? p.X - b.X : b.Right - p.X, top ? p.Y - b.Y : b.Bottom - p.Y, r, MathF.Min(b.Width, b.Height) / 2))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Computes the box in the window around a box of the current layer.</summary>
    /// <param name="local">A box in the current layer's space.</param>
    /// <returns>The axis-aligned box around <paramref name="local"/> in the window's device pixels.</returns>
    public Bounds ToWindow(in Bounds local) => _transformed ? Transform(local, Layers[_layer].Transform) : local;

    /// <summary>Computes the axis-aligned box around a box moved through a transform.</summary>
    /// <param name="b">The box.</param>
    /// <param name="m">The transform.</param>
    /// <returns>The smallest axis-aligned box holding the four corners of <paramref name="b"/> moved through <paramref name="m"/>.</returns>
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

    /// <summary>Adds a gradient for a quad or a path sprite to fill with.</summary>
    /// <param name="g">The gradient's geometry, spread and kind; the scene sets where its stops are.</param>
    /// <param name="stops">The gradient's stops, copied into the scene's stop table.</param>
    /// <returns>The gradient's index, for <see cref="QuadPrim.Gradient"/> or <see cref="SpritePrim.Texture"/>.</returns>
    public uint AddGradient(in GradientPrim g, ReadOnlySpan<GradientStop> stops)
    {
        uint index = AddGradient(g, stops.Length, out var into);
        stops.CopyTo(into);
        return index;
    }

    /// <summary>Adds a gradient whose stops the caller writes into the scene's stop table.</summary>
    /// <param name="g">The gradient's geometry, spread and kind; the scene sets where its stops are.</param>
    /// <param name="count">The number of stops the gradient has.</param>
    /// <param name="stops">When this method returns, the place in the stop table for the <paramref name="count"/> stops, which the caller fills.</param>
    /// <returns>The gradient's index, for <see cref="QuadPrim.Gradient"/> or <see cref="SpritePrim.Texture"/>.</returns>
    /// <remarks>Write the stops before anything else is added to the scene: a later gradient can grow the stop table and move it.</remarks>
    public uint AddGradient(in GradientPrim g, int count, out Span<GradientStop> stops)
    {
        if (_gradientCount == Gradients.Length)
        {
            Array.Resize(ref Gradients, _gradientCount * 2);
        }

        int first = AddStops(count);
        ref var slot = ref Gradients[_gradientCount];
        slot = g;
        slot.FirstStop = (uint)first;
        slot.StopCount = (uint)count;
        stops = GradientStops.AsSpan(first, count);
        return (uint)_gradientCount++;
    }

    int AddStops(int count)
    {
        int first = _stopCount;
        if (first + count > GradientStops.Length)
        {
            Array.Resize(ref GradientStops, Math.Max(GradientStops.Length * 2, first + count));
        }

        _stopCount += count;
        return first;
    }

    /// <summary>Puts another gradient in the place of one, in a finished scene.</summary>
    /// <param name="index">The gradient's index, as <see cref="AddGradient(in GradientPrim, ReadOnlySpan{GradientStop})"/> returned it.</param>
    /// <param name="g">The new gradient's geometry, spread and kind.</param>
    /// <param name="stops">The new gradient's stops, as many as the one it replaces has.</param>
    /// <remarks>Every quad and path the gradient fills draws with the new one. One that is the same leaves nothing to upload.</remarks>
    public void ChangeGradient(uint index, in GradientPrim g, ReadOnlySpan<GradientStop> stops)
    {
        ref var slot = ref Gradients[index];
        var next = g;
        next.FirstStop = slot.FirstStop;
        next.StopCount = slot.StopCount;
        if (next != slot)
        {
            slot = next;
            _fillsEdited = true;
        }

        ChangeStops((int)slot.FirstStop, stops);
    }

    void ChangeStops(int first, ReadOnlySpan<GradientStop> stops)
    {
        var held = GradientStops.AsSpan(first, stops.Length);
        if (!stops.SequenceEqual(held))
        {
            stops.CopyTo(held);
            _fillsEdited = true;
        }
    }

    /// <summary>Adds a color for each side of a quad's border.</summary>
    /// <param name="sides">The colors of the top, right, bottom and left sides.</param>
    /// <returns>What <see cref="QuadPrim.SideColors"/> holds to draw them.</returns>
    /// <remarks>They sit in the gradients' stop table, where the shader can read them by index.</remarks>
    public uint AddSideColors(in SideColors sides)
    {
        int first = AddStops(4);
        sides.CopyTo(GradientStops.AsSpan(first, 4));
        return (uint)first + 1;
    }

    /// <summary>Gives a quad's border other side colors, in a finished scene.</summary>
    /// <param name="index">What <see cref="AddSideColors"/> returned.</param>
    /// <param name="sides">The new colors of the top, right, bottom and left sides.</param>
    public void ChangeSideColors(uint index, in SideColors sides)
    {
        Span<GradientStop> stops = stackalloc GradientStop[4];
        sides.CopyTo(stops);
        ChangeStops((int)index - 1, stops);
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

    /// <summary>Adds a quad to the current layer.</summary>
    /// <param name="q">The quad. The scene sets its <see cref="QuadPrim.Layer"/>, and rounds its corners as <see cref="Curve"/> says.</param>
    /// <returns>The quad's index, for <see cref="RestyleQuad"/>, or -1 if it is clipped away.</returns>
    public int InsertQuad(in QuadPrim q)
    {
        if (!Visible(q.Bounds, q.ContentMask, out var c))
        {
            return -1;
        }

        uint order = _grid.Insert(c);
        int index = _quads.Count;
        _quads.Add(q, order);
        ref var added = ref _quads.Items[index];
        added.Layer = (uint)_layer;
        added.CornerRadii = Curved(added.CornerRadii);
        return index;
    }

    /// <summary>Adds a line through points, with round joins and ends, a quad for each piece between two of them.</summary>
    /// <param name="points">The points, in logical pixels.</param>
    /// <param name="origin">Where the points are from, in logical pixels.</param>
    /// <param name="scale">The device pixels in a logical one.</param>
    /// <param name="width">The line's width, in logical pixels.</param>
    /// <param name="color">The line's color.</param>
    /// <param name="mask">The content mask, in device pixels.</param>
    /// <remarks>
    /// A pixel that two pieces meeting at a point both cover is drawn by the nearer one alone, so a see-through line is
    /// no darker where it bends. The pieces take one draw order, as a line of glyphs does.
    /// </remarks>
    public void InsertLine(ReadOnlySpan<Point> points, Point origin, float scale, float width, Rgba color, in Bounds mask)
    {
        float wide = width * scale;
        if (points.IsEmpty || !(wide > 0) || color.IsTransparent)
        {
            return;
        }

        if (wide < 1)
        {
            (color, wide) = (color.WithAlpha(color.A * wide), 1);
        }

        float reach = wide / 2 + 1;
        var box = BoxOf(points).Offset(origin).Scale(scale);
        box = new Bounds(box.X - reach, box.Y - reach, box.Width + 2 * reach, box.Height + 2 * reach);
        if (!Visible(box, mask, out var clipped))
        {
            return;
        }

        uint order = _grid.Insert(clipped);
        var quad = new QuadPrim { ContentMask = mask, Background = color, BorderColor = new Rgba(wide / 2, 0, 0, 0), Shape = QuadShape.LinePiece };
        Point before = At(points, 0), from = before;
        int next = After(points, 0, from);
        var to = next < points.Length ? At(points, next) : from;
        while (true)
        {
            next = After(points, next, to);
            bool last = next >= points.Length;
            var after = last ? to : At(points, next);
            quad.Bounds = new Bounds(MathF.Min(from.X, to.X) - reach, MathF.Min(from.Y, to.Y) - reach, MathF.Abs(to.X - from.X) + 2 * reach, MathF.Abs(to.Y - from.Y) + 2 * reach);
            quad.BorderWidths = new Edges(from.X, from.Y, to.X, to.Y);
            quad.CornerRadii = new Corners(before.X, before.Y, after.X, after.Y);
            AddAt(quad, order);
            if (last)
            {
                return;
            }

            (before, from, to) = (from, to, after);
        }

        Point At(ReadOnlySpan<Point> all, int i) => new((all[i].X + origin.X) * scale, (all[i].Y + origin.Y) * scale);

        int After(ReadOnlySpan<Point> all, int i, Point here)
        {
            while (++i < all.Length && At(all, i) == here)
            {
            }

            return i;
        }
    }

    /// <summary>Fills the area between a line through points and a level, a quad for each piece between two of them.</summary>
    /// <param name="points">The points, each further along than the one before, in logical pixels.</param>
    /// <param name="level">The level's distance from the top, in logical pixels.</param>
    /// <param name="origin">Where the points and the level are from, in logical pixels.</param>
    /// <param name="scale">The device pixels in a logical one.</param>
    /// <param name="color">The area's color.</param>
    /// <param name="mask">The content mask, in device pixels.</param>
    public void InsertArea(ReadOnlySpan<Point> points, float level, Point origin, float scale, Rgba color, in Bounds mask)
    {
        if (points.Length < 2 || color.IsTransparent)
        {
            return;
        }

        float at = (level + origin.Y) * scale;
        var box = BoxOf(points).Offset(origin).Scale(scale);
        box = new Bounds(box.X - 1, MathF.Min(box.Y, at) - 1, box.Width + 2, MathF.Max(box.Bottom, at) - MathF.Min(box.Y, at) + 2);
        if (!Visible(box, mask, out var clipped))
        {
            return;
        }

        uint order = _grid.Insert(clipped);
        bool leftwards = points[^1].X < points[0].X;
        var (start, end) = leftwards ? (points[^1].X, points[0].X) : (points[0].X, points[^1].X);
        var quad = new QuadPrim { ContentMask = mask, Background = color, Shape = QuadShape.AreaPiece };
        for (int i = 1; i < points.Length; i++)
        {
            var (left, right) = leftwards ? (points[i], points[i - 1]) : (points[i - 1], points[i]);
            if (!(right.X > left.X))
            {
                continue;
            }

            bool first = left.X == start, last = right.X == end;
            left = new Point((left.X + origin.X) * scale, (left.Y + origin.Y) * scale);
            right = new Point((right.X + origin.X) * scale, (right.Y + origin.Y) * scale);
            float top = MathF.Min(at, MathF.Min(left.Y, right.Y)) - 1, bottom = MathF.Max(at, MathF.Max(left.Y, right.Y)) + 1;
            quad.Bounds = new Bounds(left.X - 1, top, right.X - left.X + 2, bottom - top);
            quad.BorderWidths = new Edges(left.X, left.Y, right.X, right.Y);
            quad.CornerRadii = new Corners(at, first ? 1 : 0, last ? 1 : 0, 0);
            AddAt(quad, order);
        }
    }

    void AddAt(in QuadPrim quad, uint order)
    {
        if (Visible(quad.Bounds, quad.ContentMask, out _))
        {
            int index = _quads.Count;
            _quads.Add(quad, order);
            _quads.Items[index].Layer = (uint)_layer;
        }
    }

    static Bounds BoxOf(ReadOnlySpan<Point> points)
    {
        var (left, top, right, bottom) = (points[0].X, points[0].Y, points[0].X, points[0].Y);
        foreach (var p in points)
        {
            (left, top, right, bottom) = (MathF.Min(left, p.X), MathF.Min(top, p.Y), MathF.Max(right, p.X), MathF.Max(bottom, p.Y));
        }

        return new Bounds(left, top, right - left, bottom - top);
    }

    /// <summary>Adds a quad that may later move anywhere inside an area, such as a text field's caret.</summary>
    /// <param name="q">The quad. The scene sets its <see cref="QuadPrim.Layer"/>.</param>
    /// <param name="area">The area the quad may move in with <see cref="MoveQuad"/>, in the current layer's space.</param>
    /// <returns>The quad's index, for <see cref="MoveQuad"/>, or -1 if the quad is out of view.</returns>
    /// <remarks>
    /// The quad takes its draw order as if it covered all of <paramref name="area"/>, so it draws above whatever lies
    /// under any part of it, and what is inserted after it over the area draws above it, wherever it moves.
    /// </remarks>
    public int InsertMovableQuad(in QuadPrim q, in Bounds area)
    {
        if (!Visible(q.Bounds, q.ContentMask, out _) || !Visible(area, q.ContentMask, out var c))
        {
            return -1;
        }

        uint order = _grid.Insert(c);
        int index = _quads.Count;
        _quads.Add(q, order);
        _quads.Items[index].Layer = (uint)_layer;
        return index;
    }

    /// <summary>Moves a quad added with <see cref="InsertMovableQuad"/> to new bounds inside its area, and changes its paint if asked.</summary>
    /// <param name="index">The quad's index, as <see cref="InsertMovableQuad"/> returned it.</param>
    /// <param name="q">The quad with its new bounds and paint; its content mask and layer must be as they were.</param>
    /// <remarks>Its draw order and batch stay as they are, so the new bounds must lie inside the area it was added with.</remarks>
    /// <exception cref="InvalidOperationException"><paramref name="q"/> has another content mask or layer.</exception>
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

    /// <summary>Gets a quad of this version of the scene.</summary>
    /// <param name="index">The quad's index, as <see cref="InsertQuad"/> returned it.</param>
    /// <returns>A reference to the quad, as inserted or last restyled.</returns>
    public ref readonly QuadPrim Quad(int index) => ref _quads.Items[index];

    /// <summary>Changes the paint of a finished scene's quad: its colors, border widths and corner radii.</summary>
    /// <param name="index">The quad's index, as <see cref="InsertQuad"/> returned it.</param>
    /// <param name="q">The quad with its new paint; its bounds, content mask and layer must be as they were.</param>
    /// <remarks>
    /// Its bounds and content mask decided its draw order and batch, so they can't change; repaint the scene to move it. Its
    /// corners keep the curve they were inserted with.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><paramref name="q"/> has other bounds, another content mask or another layer.</exception>
    public void RestyleQuad(int index, in QuadPrim q)
    {
        ref var item = ref _quads.Items[index];
        if (q.Bounds != item.Bounds || q.ContentMask != item.ContentMask || q.Layer != item.Layer)
        {
            ThrowMoved();
        }

        bool curved = CornerCurves.IsMarked(item.CornerRadii);
        item = q;
        if (curved)
        {
            item.CornerRadii = CornerCurves.Marked(q.CornerRadii);
        }

        int at = _quads.SortedIndex(index);
        SortedQuads[at] = item;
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

    /// <summary>Gets the color of a monochrome sprite.</summary>
    /// <param name="index">The sprite's index, in the order monochrome sprites were inserted.</param>
    /// <returns>The sprite's color.</returns>
    public Rgba SpriteColor(int index) => _sprites.Items[index].Color;

    /// <summary>Gets a monochrome sprite.</summary>
    /// <param name="index">The sprite's index, in the order monochrome sprites were inserted.</param>
    /// <returns>The sprite, in place.</returns>
    public ref readonly SpritePrim SpriteAt(int index) => ref _sprites.Items[index];

    /// <summary>Gives a range of monochrome sprites a new color in place, as when a text color changes.</summary>
    /// <param name="first">The index of the first sprite, in the order monochrome sprites were inserted.</param>
    /// <param name="count">The number of sprites.</param>
    /// <param name="color">The sprites' new color.</param>
    /// <remarks>The sprites keep their tiles, places and draw order.</remarks>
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

    /// <summary>Gets the range of sorted monochrome sprites edited since <see cref="ClearEdits"/>.</summary>
    /// <param name="start">When this method returns, the index of the first edited sprite in <see cref="SortedSprites"/>.</param>
    /// <param name="count">When this method returns, the number of sprites from <paramref name="start"/> that hold every edit.</param>
    /// <returns><see langword="true"/> if any sprite was edited; otherwise, <see langword="false"/>.</returns>
    public bool TryGetEditedSprites(out int start, out int count)
    {
        start = _spriteDirtyLo;
        count = _spriteDirtyHi - _spriteDirtyLo + 1;
        return _spriteDirtyHi >= _spriteDirtyLo;
    }

    /// <summary>Gets a value indicating whether the layer table changed since <see cref="ClearEdits"/>.</summary>
    /// <value><see langword="true"/> if a layer faded or moved in place; otherwise, <see langword="false"/>.</value>
    public bool LayersEdited => _layersEdited;

    /// <summary>Gets a value indicating whether the clip table changed since <see cref="ClearEdits"/>.</summary>
    /// <value><see langword="true"/> if a live layer holding clips moved; otherwise, <see langword="false"/>.</value>
    public bool ClipsEdited => _clipsEdited;

    /// <summary>Gets a value indicating whether the gradient or stop table changed since <see cref="ClearEdits"/>.</summary>
    /// <value><see langword="true"/> if a gradient or a border's side colors changed in place; otherwise, <see langword="false"/>.</value>
    public bool FillsEdited => _fillsEdited;

    /// <summary>Gets the range of sorted quads edited since <see cref="ClearEdits"/>.</summary>
    /// <param name="start">When this method returns, the index of the first edited quad in <see cref="SortedQuads"/>.</param>
    /// <param name="count">When this method returns, the number of quads from <paramref name="start"/> that hold every edit.</param>
    /// <returns><see langword="true"/> if any quad was edited; otherwise, <see langword="false"/>.</returns>
    public bool TryGetEditedQuads(out int start, out int count)
    {
        start = _dirtyLo;
        count = _dirtyHi - _dirtyLo + 1;
        return _dirtyHi >= _dirtyLo;
    }

    /// <summary>Forgets the edits made to the finished scene, once a renderer has uploaded them.</summary>
    public void ClearEdits() { _dirtyLo = int.MaxValue; _dirtyHi = -1; _spriteDirtyLo = int.MaxValue; _spriteDirtyHi = -1; _layersEdited = false; _clipsEdited = false; _fillsEdited = false; }

    /// <summary>Adds a shadow to the current layer.</summary>
    /// <param name="s">The shadow. The scene sets its <see cref="ShadowPrim.Layer"/>, and rounds its corners as <see cref="Curve"/> says.</param>
    /// <remarks>A shadow clipped away is dropped.</remarks>
    public void InsertShadow(in ShadowPrim s)
    {
        var expanded = s.Inset ? s.Bounds : s.Bounds.Dilate(s.Blur * 3 + 1);
        if (!Visible(expanded, s.ContentMask, out var c))
        {
            return;
        }

        uint order = _grid.Insert(c);
        int index = _shadows.Count;
        _shadows.Add(s, order);
        ref var added = ref _shadows.Items[index];
        added.Layer = (uint)_layer;
        added.CornerRadii = Curved(added.CornerRadii);
    }

    /// <summary>Adds a backdrop blur to the current layer: what was drawn under its shape is blurred inside it.</summary>
    /// <param name="b">The blur. The scene sets its shape's <see cref="QuadPrim.Layer"/>.</param>
    /// <remarks>
    /// It takes its draw order from what lies under it and within three radii of it, where the blur reads from, so
    /// all of that is drawn, and blurred, before it; what is inserted after it there draws above it, a node's
    /// background among them.
    /// </remarks>
    public void InsertBackdrop(in BackdropPrim b)
    {
        if (b.Radius <= 0 || !Visible(b.Shape.Bounds, b.Shape.ContentMask, out var c))
        {
            return;
        }

        uint order = _grid.Insert(c.Dilate(3 * b.Radius));
        int index = _backdrops.Count;
        _backdrops.Add(b, order);
        ref var shape = ref _backdrops.Items[index].Shape;
        shape.Layer = (uint)_layer;
        shape.CornerRadii = Curved(shape.CornerRadii);
    }

    /// <summary>Adds a monochrome sprite to the current layer: a glyph or a path's coverage.</summary>
    /// <param name="s">The sprite. The scene sets its <see cref="SpritePrim.Layer"/>.</param>
    /// <remarks>A sprite clipped away is dropped.</remarks>
    public void InsertSprite(in SpritePrim s) => Insert(_sprites, s);

    /// <summary>Adds a run of glyph sprites drawn one after another, as a line's are.</summary>
    /// <param name="run">The sprites, in the order they are drawn. The scene sets their <see cref="SpritePrim.Layer"/>.</param>
    /// <remarks>
    /// The sprites take one draw order, worked out once from what lies under all of them, where each alone would look
    /// under itself. What overlaps them still draws in the order it was added, and a line costs one overlap search
    /// instead of one a glyph. Sprites clipped away are dropped.
    /// </remarks>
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
            _sprites.Add(run[i], order);
            _sprites.Items[index].Layer = (uint)_layer;
        }
    }

    /// <summary>Adds a color glyph, such as an emoji, to the current layer.</summary>
    /// <param name="s">The sprite; its color's alpha scales the glyph's own premultiplied colors. The scene sets its <see cref="SpritePrim.Layer"/>.</param>
    public void InsertColorSprite(in SpritePrim s) => Insert(_colorSprites, s);

    /// <summary>Adds an image to the current layer.</summary>
    /// <param name="s">The sprite, sampling premultiplied texels of image page <see cref="SpritePrim.Texture"/>; its color's alpha scales theirs. The scene sets its <see cref="SpritePrim.Layer"/>.</param>
    /// <remarks>Its edges are antialiased when its layer turns it.</remarks>
    public void InsertImage(in SpritePrim s) => Insert(_images, s);

    void Insert(PrimList<SpritePrim> list, in SpritePrim s)
    {
        if (!Visible(s.Bounds, s.ContentMask, out var c))
        {
            return;
        }

        uint order = _grid.Insert(c);
        int index = list.Count;
        list.Add(s, order);
        list.Items[index].Layer = (uint)_layer;
    }

    /// <summary>Sorts the primitives into draw order and cuts them into <see cref="Batches"/>.</summary>
    /// <remarks>A layer left open ends here, so a fade reaches everything inserted after it.</remarks>
    public void Finish()
    {
        for (int i = _layer; i != 0; i = _layerParent[i])
        {
            _layerEnd[i] = _layerCount;
        }

        if (_nativeCount > 0)
        {
            SortNatives();
        }

        _quads.SortInto(ref SortedQuads);
        _shadows.SortInto(ref SortedShadows);
        _sprites.SortInto(ref SortedSprites);
        _colorSprites.SortInto(ref SortedColorSprites);
        _images.SortInto(ref SortedImages);
        _backdrops.SortInto(ref SortedBackdrops);
        SortGlass();

        int level = 0;
        Span<int> pos = stackalloc int[Kinds];
        Span<int> cnt = stackalloc int[Kinds];
        cnt[0] = _shadows.Count; cnt[1] = _quads.Count; cnt[2] = _sprites.Count; cnt[3] = _colorSprites.Count; cnt[4] = _images.Count;
        cnt[5] = _backdrops.Count; cnt[6] = GlassGroupCount;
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
            if (_nativeCount > 0)
            {
                level = LevelOf(orders[start], level);
                second = Math.Min(second, (ulong)_levelEnd[level] << 3);
            }

            while (i < cnt[bestKind] && (((ulong)orders[i] << 3) | (uint)bestKind) < second
                && (bestKind != (int)PrimitiveKind.Glass || orders[i] == orders[start]))
            {
                i++;
            }

            pos[bestKind] = i;
            Batches.Add(new PrimitiveBatch((PrimitiveKind)bestKind, start, i - start));
        }

        while (++level < LevelCount)
        {
            _levelBatch[level] = Batches.Count;
        }
    }

    /// <summary>The kinds of primitive the batcher merges, as many as <see cref="PrimitiveKind"/> has.</summary>
    const int Kinds = 7;

    uint[] SortedOrdersOf(int kind) => kind switch
    {
        0 => _shadows.SortedOrders,
        1 => _quads.SortedOrders,
        2 => _sprites.SortedOrders,
        3 => _colorSprites.SortedOrders,
        4 => _images.SortedOrders,
        5 => _backdrops.SortedOrders,
        _ => _glassOrders,
    };

    sealed class PrimList<T> where T : struct
    {
        public T[] Items = [];
        public uint[] Orders = [];
        public uint[] SortedOrders = [];
        int[] _counts = [];
        int[] _sortedIndex = [];
        bool _identity;
        public int Count;

        public void Clear() => Count = 0;

        /// <summary>The draw orders as inserted.</summary>
        public Span<uint> Unsorted => Orders.AsSpan(0, Count);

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
        /// (see <see cref="OrderGrid"/>), so it never exceeds the scene's primitive count and levels. That makes
        /// this a counting sort: O(n + max order), no comparisons, and no allocation once its bucket
        /// buffer has grown. (A comparison sort through <c>Array.Sort</c> also allocates on some
        /// runtimes: on .NET 11 without dynamic code, as under Native AOT, it creates a comparison
        /// delegate per call.)
        /// </summary>
        public void SortInto(ref T[] dest)
        {
            if (Count == 0)
            {
                _identity = true;
                return;
            }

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
            if (_counts.Length < buckets)
            {
                _counts = new int[Capacity(buckets)];
            }

            var counts = _counts;
            Array.Clear(counts, 0, buckets);
            for (int i = 0; i < Count; i++)
            {
                counts[Orders[i] + 1]++;
            }

            for (int b = 1; b < buckets; b++)
            {
                counts[b] += counts[b - 1];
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
    /// Exact overlap tracker: a uniform grid whose cells link to
    /// the primitives touching them. A primitive's order is 1 + the max order of primitives that
    /// truly intersect it; each cell also keeps its max order so most cells are skipped.
    /// </summary>
    internal sealed class OrderGrid
    {
        const float CellSize = 128f;
        int[] _head = Array.Empty<int>();
        uint[] _cellMax = Array.Empty<uint>();
        int _cols, _rows;
        Bounds[] _eb = [];
        uint[] _eo = [];
        bool[] _live = [];
        int _ec;
        int[] _linkEntry = [];
        int[] _linkNext = [];
        int _lc;
        uint _floor, _max;

        /// <summary>What is inserted from now on draws above everything inserted so far.</summary>
        public void RaiseFloor() => _floor = _max + 1;

        /// <summary>Represents how many live layers what is inserted now is in, whose own space its boxes are in.</summary>
        public int LiveDepth;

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
            LiveDepth = 0;
        }

        /// <summary>A place in the order above everything so far and below all that is inserted from now on.</summary>
        public uint Reserve()
        {
            uint order = _max + 1;
            _max = order;
            _floor = order + 1;
            return order;
        }

        public uint Insert(in Bounds b)
        {
            int c0 = Math.Clamp((int)(b.X / CellSize), 0, _cols - 1);
            int c1 = Math.Clamp((int)((b.Right - 0.001f) / CellSize), 0, _cols - 1);
            int r0 = Math.Clamp((int)(b.Y / CellSize), 0, _rows - 1);
            int r1 = Math.Clamp((int)((b.Bottom - 0.001f) / CellSize), 0, _rows - 1);
            uint order = Math.Max(Under(b, c0, c1, r0, r1) + 1, _floor);
            if (order > _max)
            {
                _max = order;
            }

            Add(b, order, c0, c1, r0, r1);
            return order;
        }

        /// <summary>The start of the first level above all that <paramref name="b"/> overlaps, for one of the system's views to lie at.</summary>
        public uint InsertLevel(in Bounds b)
        {
            int c0 = Math.Clamp((int)(b.X / CellSize), 0, _cols - 1);
            int c1 = Math.Clamp((int)((b.Right - 0.001f) / CellSize), 0, _cols - 1);
            int r0 = Math.Clamp((int)(b.Y / CellSize), 0, _rows - 1);
            int r1 = Math.Clamp((int)((b.Bottom - 0.001f) / CellSize), 0, _rows - 1);
            uint order = After(Math.Max(Under(b, c0, c1, r0, r1), _floor));
            Add(b, order, c0, c1, r0, r1);
            return order;
        }

        /// <summary>The start of a level above everything so far.</summary>
        public uint InsertLevel() => After(_max);

        uint After(uint under)
        {
            uint order = ((under >> LevelShift) + 1) << LevelShift;
            _max = Math.Max(_max, order);
            return order;
        }

        /// <summary>The highest draw order that <paramref name="b"/> overlaps.</summary>
        uint Under(in Bounds b, int c0, int c1, int r0, int r1)
        {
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
                            if (max >= _cellMax[cell])
                            {
                                break;
                            }
                        }
                    }
                }
            }

            return max;
        }

        /// <summary>
        /// Whether something drawn between two levels' starts lies in <paramref name="b"/>, or may once a live layer moves. An
        /// order at a level's very start is one of the system's views, which isn't drawn.
        /// </summary>
        public bool Meets(in Bounds b, uint from, uint to)
        {
            for (int i = 0; i < _ec; i++)
            {
                uint order = _eo[i];
                if (order > from && order < to && (order & LevelMask) != 0 && (_live[i] || _eb[i].Intersects(b)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Says that something drawn at <paramref name="order"/> covers <paramref name="b"/>, for what is inserted later.</summary>
        public void Note(in Bounds b, uint order)
        {
            int c0 = Math.Clamp((int)(b.X / CellSize), 0, _cols - 1);
            int c1 = Math.Clamp((int)((b.Right - 0.001f) / CellSize), 0, _cols - 1);
            int r0 = Math.Clamp((int)(b.Y / CellSize), 0, _rows - 1);
            int r1 = Math.Clamp((int)((b.Bottom - 0.001f) / CellSize), 0, _rows - 1);
            Add(b, order, c0, c1, r0, r1);
        }

        void Add(in Bounds b, uint order, int c0, int c1, int r0, int r1)
        {
            if (_ec == _eb.Length) { int n = Math.Max(FirstCapacity, _ec * 2); Array.Resize(ref _eb, n); Array.Resize(ref _eo, n); Array.Resize(ref _live, n); }
            int entry = _ec++;
            _eb[entry] = b; _eo[entry] = order; _live[entry] = LiveDepth > 0;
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
        }
    }
}
