using System.Globalization;
using System.Numerics;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// Represents a fill or stroke from SVG: a color, <c>currentColor</c> at an opacity, or a gradient at an opacity.
/// </summary>
/// <param name="Color">
/// The color to paint with. With <paramref name="Current"/> or a <paramref name="Gradient"/>, only its alpha counts, as
/// the opacity.
/// </param>
/// <param name="Current"><see langword="true"/> to paint with <c>currentColor</c>, the text color where the drawing is drawn; otherwise, <see langword="false"/>.</param>
/// <param name="Gradient">The gradient to paint with, or <see langword="null"/> to paint with a color.</param>
/// <param name="Space">
/// The map from the gradient's space to the document's user space for the shape it paints: its units, its
/// <c>gradientTransform</c> and the shape's transforms.
/// </param>
internal readonly record struct SvgPaint(Rgba Color, bool Current = false, SvgGradient? Gradient = null, Matrix3x2 Space = default)
{
    /// <summary>Works out the color the paint stands for, given the color <c>currentColor</c> stands for.</summary>
    /// <param name="current">The color <c>currentColor</c> stands for.</param>
    /// <returns>
    /// <paramref name="current"/> at the paint's opacity if the paint is <c>currentColor</c>; otherwise, <see cref="Color"/>.
    /// A gradient's colors come from its stops instead.
    /// </returns>
    public Rgba Resolve(Rgba current) => Current ? current.WithAlpha(current.A * Color.A) : Color;
}

/// <summary>Represents one stop of an SVG gradient.</summary>
/// <param name="Offset">Where the stop is along the gradient, from 0 to 1.</param>
/// <param name="Color">The stop's color and opacity, which may be <c>currentColor</c>.</param>
internal readonly record struct SvgStop(float Offset, SvgPaint Color);

/// <summary>
/// Represents an SVG <c>linearGradient</c> or <c>radialGradient</c>, with what it takes from the gradients its
/// <c>href</c> names filled in.
/// </summary>
/// <remarks>
/// Its lengths are fractions of the painted shape's box when <see cref="BoundingBoxUnits"/> is set, as SVG has by
/// default, and user units otherwise. A linear gradient runs from (<see cref="X1"/>, <see cref="Y1"/>) to
/// (<see cref="X2"/>, <see cref="Y2"/>). A radial gradient runs from its focal circle (<see cref="Fx"/>,
/// <see cref="Fy"/>, <see cref="Fr"/>) to its end circle (<see cref="Cx"/>, <see cref="Cy"/>, <see cref="R"/>). A
/// focal circle reaching outside the end circle is moved in, as SVG 1.1 does.
/// </remarks>
internal sealed class SvgGradient
{
    /// <summary>Gets whether the gradient is linear or radial.</summary>
    /// <value>The gradient's kind.</value>
    public GradientKind Kind { get; }

    /// <summary>Gets the x coordinate of a linear gradient's start.</summary>
    /// <value>The start's x coordinate, in the gradient's units.</value>
    public float X1 { get; }

    /// <summary>Gets the y coordinate of a linear gradient's start.</summary>
    /// <value>The start's y coordinate, in the gradient's units.</value>
    public float Y1 { get; }

    /// <summary>Gets the x coordinate of a linear gradient's end.</summary>
    /// <value>The end's x coordinate, in the gradient's units.</value>
    public float X2 { get; }

    /// <summary>Gets the y coordinate of a linear gradient's end.</summary>
    /// <value>The end's y coordinate, in the gradient's units.</value>
    public float Y2 { get; }

    /// <summary>Gets the x coordinate of the center of a radial gradient's end circle.</summary>
    /// <value>The center's x coordinate, in the gradient's units.</value>
    public float Cx { get; }

    /// <summary>Gets the y coordinate of the center of a radial gradient's end circle.</summary>
    /// <value>The center's y coordinate, in the gradient's units.</value>
    public float Cy { get; }

    /// <summary>Gets the radius of a radial gradient's end circle.</summary>
    /// <value>The radius, in the gradient's units.</value>
    public float R { get; }

    /// <summary>Gets the x coordinate of the center of a radial gradient's focal circle, where it starts.</summary>
    /// <value>The focal center's x coordinate, in the gradient's units, moved inside the end circle if it was outside.</value>
    public float Fx { get; }

    /// <summary>Gets the y coordinate of the center of a radial gradient's focal circle, where it starts.</summary>
    /// <value>The focal center's y coordinate, in the gradient's units, moved inside the end circle if it was outside.</value>
    public float Fy { get; }

    /// <summary>Gets the radius of a radial gradient's focal circle.</summary>
    /// <value>The focal radius, in the gradient's units, from 0 to <see cref="R"/>.</value>
    public float Fr { get; }

    /// <summary>Gets a value indicating whether the gradient's lengths are fractions of the painted shape's box.</summary>
    /// <value>
    /// <see langword="true"/> for <c>objectBoundingBox</c> units, SVG's default; <see langword="false"/> for
    /// <c>userSpaceOnUse</c>.
    /// </value>
    public bool BoundingBoxUnits { get; }

    /// <summary>Gets the gradient's <c>gradientTransform</c>.</summary>
    /// <value>The transform from the gradient's own space to the space of its units.</value>
    public Matrix3x2 Transform { get; }

    /// <summary>Gets how the gradient goes on past its ends.</summary>
    /// <value>The gradient's <c>spreadMethod</c>.</value>
    public GradientSpread Spread { get; }

    /// <summary>Gets the gradient's stops.</summary>
    /// <value>The stops in order of their offsets, each offset at least the one before it.</value>
    public IReadOnlyList<SvgStop> Stops => _stops;
    readonly SvgStop[] _stops;
    readonly GradientPrim _prim;

    internal SvgGradient(GradientKind kind, float x1, float y1, float x2, float y2, float cx, float cy, float r, float fx, float fy, float fr,
        bool boundingBox, Matrix3x2 transform, GradientSpread spread, SvgStop[] stops)
    {
        Kind = kind;
        (X1, Y1, X2, Y2) = (x1, y1, x2, y2);
        fr = Math.Clamp(fr, 0, r);
        float dx = fx - cx, dy = fy - cy, d = MathF.Sqrt(dx * dx + dy * dy), most = (r - fr) * 0.999f;
        if (d > most) { fx = cx + dx * most / d; fy = cy + dy * most / d; }
        (Cx, Cy, R, Fx, Fy, Fr) = (cx, cy, r, fx, fy, fr);
        BoundingBoxUnits = boundingBox;
        Transform = transform;
        Spread = spread;
        _stops = stops;
        _prim = new GradientPrim { Spread = (uint)spread };
        if (kind == GradientKind.Linear) { _prim.Kind = GradientPrim.Linear; _prim.X0 = x1; _prim.Y0 = y1; _prim.X1 = x2; _prim.Y1 = y2; }
        else if (fx == cx && fy == cy && fr == 0) { _prim.Kind = GradientPrim.Ellipse; _prim.X0 = cx; _prim.Y0 = cy; _prim.X1 = r; _prim.Y1 = r; }
        else { _prim.Kind = GradientPrim.TwoCircles; _prim.X0 = cx; _prim.Y0 = cy; _prim.X1 = r; _prim.Fx = fx; _prim.Fy = fy; _prim.Fr = fr; }
    }

    /// <summary>
    /// Where <paramref name="q"/> (in its own space) falls along it, before its spread: 0 at its start, 1 at its end
    /// (as the GPU works it out, for masks drawn on the CPU).
    /// </summary>
    internal float Along(Vector2 q)
    {
        if (_prim.Kind == GradientPrim.Linear)
        {
            var d = new Vector2(X2 - X1, Y2 - Y1);
            return Vector2.Dot(q - new Vector2(X1, Y1), d) / MathF.Max(d.LengthSquared(), 1e-12f);
        }
        if (_prim.Kind == GradientPrim.Ellipse)
        {
            return Vector2.Distance(q, new Vector2(Cx, Cy)) / MathF.Max(R, 1e-6f);
        }

        var cd = new Vector2(Cx - Fx, Cy - Fy);
        var pd = q - new Vector2(Fx, Fy);
        float dr = R - Fr, a = Vector2.Dot(cd, cd) - dr * dr, b = Vector2.Dot(pd, cd) + Fr * dr, c = Vector2.Dot(pd, pd) - Fr * Fr;
        return MathF.Abs(a) < 1e-6f ? c / MathF.Max(2 * b, 1e-6f) : (b - MathF.Sqrt(MathF.Max(b * b - a * c, 0))) / a;
    }

    /// <summary>A position along it, after its spread: 0 to 1.</summary>
    internal float Spreads(float t) => Spread switch
    {
        GradientSpread.Reflect => 1 - MathF.Abs((t * 0.5f - MathF.Floor(t * 0.5f)) * 2 - 1),
        GradientSpread.Repeat => t - MathF.Floor(t),
        _ => Math.Clamp(t, 0, 1),
    };

    /// <summary>Whether its position is an affine function of the point (a linear gradient).</summary>
    internal bool IsLinear => _prim.Kind == GradientPrim.Linear;

    internal int StopCount => _stops.Length;
    internal float StopOffset(int i) => _stops[i].Offset;
    internal Rgba StopColor(int i, Rgba current) => _stops[i].Color.Resolve(current);

    /// <summary>Whether a stop is <c>currentColor</c>.</summary>
    internal bool UsesCurrentColor => _stops.Any(s => s.Color.Current);

    /// <summary>Whether it paints as one colour, its last stop's: a gradient of no length, or of one stop.</summary>
    internal bool IsSolid => _stops.Length == 1 || (Kind == GradientKind.Linear ? X1 == X2 && Y1 == Y2 : R <= 0);

    /// <summary>Adds the gradient to a scene, for a path drawn through a given transform.</summary>
    /// <param name="scene">The scene to add the gradient and its stops to.</param>
    /// <param name="toDevice">The transform from the gradient's space to the device pixels the path is drawn in.</param>
    /// <param name="current">The color <c>currentColor</c> stands for in the stops.</param>
    /// <returns>
    /// The gradient's index in the scene, to pass to <see cref="PathCache.Paint"/>; or 0 when it can't be drawn, because
    /// <paramref name="toDevice"/> squashes it flat.
    /// </returns>
    internal uint AddTo(Scene scene, in Matrix3x2 toDevice, Rgba current)
    {
        if (!Matrix3x2.Invert(toDevice, out var inverse))
        {
            return 0;
        }

        var g = _prim;
        g.SetInverse(inverse);
        uint index = scene.AddGradient(g, _stops.Length, out var into);
        for (int i = 0; i < _stops.Length; i++)
        {
            into[i] = new GradientStop(_stops[i].Color.Resolve(current), _stops[i].Offset);
        }

        return index;
    }
}

/// <summary>Represents one shape of an SVG document, with its paint and what clips and masks it.</summary>
/// <param name="Path">The shape's outline, in the document's user units, with its transforms applied.</param>
/// <param name="Fill">The shape's fill, or <see langword="null"/> if it isn't filled.</param>
/// <param name="Rule">The rule the fill covers points by; in a clip path, its <c>clip-rule</c>.</param>
/// <param name="Stroke">The shape's stroke, or <see langword="null"/> if it isn't stroked.</param>
/// <param name="StrokeStyle">How the shape is stroked, its width in the document's user units.</param>
/// <param name="Clip">The clip paths and masks the shape is drawn through, its own and its groups', or <see langword="null"/>.</param>
internal sealed record SvgShape(VectorPath Path, SvgPaint? Fill, FillRule Rule, SvgPaint? Stroke, StrokeStyle StrokeStyle, SvgClip? Clip = null);

/// <summary>
/// Represents what an SVG shape is drawn through, in the document's user units: clip paths, each the union of its
/// outlines, and masks, each the luminance of what it draws inside its region.
/// </summary>
/// <remarks>
/// Clips and masks multiply the shape's coverage when it is rasterized, so they cost nothing more once it is cached.
/// A group's clip or mask applies to each shape in it, which differs from clipping the group drawn whole only where
/// its shapes overlap at the clip's antialiased edge.
/// </remarks>
internal sealed class SvgClip
{
    internal readonly SvgShape[][] Clips;
    internal readonly (VectorPath Region, SvgShape[] Content)[] Masks;
    /// <summary>Whether a mask draws in <c>currentColor</c>, so the coverage differs with it.</summary>
    internal readonly bool UsesCurrentColor;

    internal SvgClip(SvgShape[][] clips, (VectorPath, SvgShape[])[] masks, bool usesCurrentColor)
    {
        Clips = clips;
        Masks = masks;
        UsesCurrentColor = usesCurrentColor;
    }

    /// <summary>Gets how many clip paths the shape is clipped by.</summary>
    /// <value>The number of clip paths, whose coverages are intersected.</value>
    public int ClipPathCount => Clips.Length;

    /// <summary>Gets how many masks the shape is masked by.</summary>
    /// <value>The number of masks, whose luminances are multiplied together.</value>
    public int MaskCount => Masks.Length;
}

/// <summary>Represents a static SVG drawing, in the subset of SVG that icons and simple illustrations use.</summary>
/// <remarks>
/// <para>Supported are <c>svg</c> (viewBox, width and height), <c>g</c>, <c>path</c>, <c>rect</c> (rounded too),
/// <c>circle</c>, <c>ellipse</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c>, and <c>text</c> with <c>tspan</c>.
/// They take fill, stroke and their opacities, fill-rule, stroke width, caps, joins and miter limit, opacity,
/// transforms, font family, size, weight and style, text-anchor, and the same as <c>style</c> declarations. Colors
/// are names, hex, <c>rgb()</c> and <c>rgba()</c>, <c>none</c> and <c>currentColor</c>.</para>
/// <para>Fills and strokes can be linear and radial gradients (<c>url(#id)</c>, with a fallback color) defined
/// anywhere in the document: stops, units, transforms, spread methods, focal points and <c>href</c> templates.
/// Shapes and groups can be clipped (<c>clip-path</c>, with <c>clipPathUnits</c> and <c>clip-rule</c>) and masked
/// (<c>mask</c>: luminance, with its region and units), the clip and mask defined anywhere; see
/// <see cref="SvgClip"/>. Shapes inside <c>defs</c> are not drawn.</para>
/// <para>Not supported are patterns, images, <c>use</c>, CSS stylesheets, dashes and filters: such parts are skipped,
/// as are clips and masks inside a clip path or mask. The XML reader is the framework's own: it reads no DTD and
/// fetches nothing.</para>
/// </remarks>
public sealed class SvgDocument
{
    /// <summary>Gets the user-space rectangle the drawing occupies.</summary>
    /// <value>The drawing's viewBox, or a rectangle at 0, 0 of its size if it has none.</value>
    public Bounds ViewBox { get; }

    /// <summary>Gets the drawing's natural size.</summary>
    /// <value>Its width and height, else its viewBox's.</value>
    public Size Size { get; }

    /// <summary>Gets the shapes the drawing is made of, in the order they are drawn.</summary>
    /// <value>The shapes; text shows here with empty outlines until <see cref="LayOutText"/> has run.</value>
    internal IReadOnlyList<SvgShape> Shapes => _shapes;
    SvgShape[] _shapes;
    Draft? _draft;
    readonly bool _hasText;

    SvgDocument(Bounds viewBox, Size size, List<SvgShape> shapes)
    {
        ViewBox = viewBox;
        Size = size;
        _shapes = shapes.ToArray();
        _hasText = false;
    }

    SvgDocument(Bounds viewBox, Size size, List<SvgShape> shapes, bool hasText) : this(viewBox, size, shapes) => _hasText = hasText;

    static readonly VectorPath s_noPath = new PathBuilder().ToPath();

    /// <summary>Reads and parses an SVG file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The parsed drawing.</returns>
    /// <exception cref="FormatException">The file is not an SVG document, or its XML is malformed.</exception>
    public static SvgDocument Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Parses SVG markup.</summary>
    /// <param name="xml">The SVG document's markup.</param>
    /// <returns>The parsed drawing.</returns>
    /// <exception cref="FormatException"><paramref name="xml"/> has no <c>svg</c> root, or its XML is malformed.</exception>
    /// <remarks>
    /// Path data that fails to parse partway is drawn as far as it parsed, as browsers do. A reference to a gradient,
    /// clip path or mask that doesn't exist is ignored, keeping a gradient's fallback color.
    /// </remarks>
    public static SvgDocument Parse(string xml)
    {
        var reader = new SvgXmlReader(xml);
        var shapes = new List<SvgShape>();
        var stack = new Stack<State>();
        var d = new Draft(shapes);
        GradientDef? gradient = null;
        ContentDef? content = null;
        TextDef? text = null;
        Position at = default;
        Bounds viewBox = Bounds.Empty;
        Size size = Size.Zero;
        bool root = true;
        int skipDepth = -1, defsDepth = -1, gradientDepth = -1, contentDepth = -1, textDepth = -1;
        while (reader.Read())
        {
            if (reader.NodeType == SvgXmlReader.Kind.Text)
            {
                if (skipDepth < 0 && text is not null) { text.Segments.Add(new Segment(reader.Value, stack.Peek(), at)); at = default; }
                continue;
            }
            if (reader.NodeType == SvgXmlReader.Kind.EndElement)
            {
                if (skipDepth == reader.Depth)
                {
                    skipDepth = -1;
                }
                else if (skipDepth < 0)
                {
                    if ((reader.LocalName is "svg" or "g" or "clipPath" or "mask" || (text is not null && reader.LocalName is "text" or "tspan" or "a")) && stack.Count > 0)
                    {
                        stack.Pop();
                    }

                    if (textDepth == reader.Depth)
                    {
                        reader.WantText = false;
                        text!.Close(viewBox);
                        if (text.Segments.Count > 0)
                        {
                            text.First = text.Target.Count;
                            for (int i = 0; i < text.Segments.Count; i++)
                            {
                                text.Target.Add(Styled(s_noPath, text.Segments[i].State, text.InClipPath));
                                if (text.Chain is not null && text.Drawn)
                                {
                                    Join(d.Groups!, text.Chain, text.First + i);
                                }
                            }
                            (d.Texts ??= new()).Add(text);
                        }
                        text = null;
                        textDepth = -1;
                        at = default;
                    }
                    if (defsDepth == reader.Depth)
                    {
                        defsDepth = -1;
                    }

                    if (contentDepth == reader.Depth) { contentDepth = -1; content = null; }
                    if (gradientDepth == reader.Depth) { gradientDepth = -1; gradient = null; }
                }
                continue;
            }
            if (reader.NodeType != SvgXmlReader.Kind.Element || skipDepth >= 0)
            {
                continue;
            }

            string name = reader.LocalName;
            if (gradient is not null)
            {
                if (name == "stop" && reader.Depth == gradientDepth + 1)
                {
                    gradient.Stops.Add(Stop(reader));
                }

                if (!reader.IsEmptyElement)
                {
                    skipDepth = reader.Depth;
                }

                continue;
            }
            var parent = stack.Count > 0 ? stack.Peek() : State.Initial;
            var st = parent.Inherit(reader);
            if (text is not null)
            {
                if (name is "tspan" or "a" && !reader.IsEmptyElement)
                {
                    at = at.Then(Position.Of(reader, viewBox));
                    stack.Push(st with { Own = null });
                }
                else if (!reader.IsEmptyElement)
                {
                    skipDepth = reader.Depth;
                }

                continue;
            }
            if (content is not null)
            {
                st = st with { Own = null };
            }
            else if (st.Own is { } own && name is "g" or "svg")
            {
                (d.Groups ??= new()).Add(new Group(st.Transform, new List<int>()));
                st = st with { Chain = new ClipChain(own.Clip, own.Mask, d.Groups.Count - 1, st.Chain), Own = null };
            }
            switch (name)
            {
                case "svg":
                    if (root)
                    {
                        root = false;
                        float w = Length(reader.GetAttribute("width")), h = Length(reader.GetAttribute("height"));
                        var vb = reader.GetAttribute("viewBox");
                        if (vb is not null)
                        {
                            var n = Numbers(vb);
                            if (n.Count == 4)
                            {
                                viewBox = new Bounds(n[0], n[1], n[2], n[3]);
                            }
                        }
                        if (viewBox.IsEmpty)
                        {
                            viewBox = new Bounds(0, 0, w > 0 ? w : 100, h > 0 ? h : 100);
                        }

                        size = new Size(w > 0 ? w : viewBox.Width, h > 0 ? h : viewBox.Height);
                    }
                    if (!reader.IsEmptyElement)
                    {
                        stack.Push(st);
                    }

                    break;
                case "g":
                    if (!reader.IsEmptyElement)
                    {
                        stack.Push(st);
                    }

                    break;
                case "defs":
                    if (!reader.IsEmptyElement && defsDepth < 0)
                    {
                        defsDepth = reader.Depth;
                    }

                    break;
                case "clipPath":
                case "mask":
                    {
                        if (content is not null) { if (!reader.IsEmptyElement) { skipDepth = reader.Depth; } break; }
                        var def = new ContentDef(name == "mask");
                        for (int i = 0; i < reader.AttributeCount; i++)
                        {
                            def.Attributes[reader.AttributeName(i)] = reader.AttributeValue(i).Trim();
                        }

                        if (reader.GetAttribute("id") is { Length: > 0 } id)
                        {
                            (d.Contents ??= new()).TryAdd(id, def);
                        }

                        if (reader.IsEmptyElement)
                        {
                            break;
                        }

                        content = def;
                        contentDepth = reader.Depth;
                        stack.Push(st with { Transform = reader.GetAttribute("transform") is { } t ? ParseTransform(t) : Matrix3x2.Identity, Chain = null });
                        break;
                    }
                case "text":
                    {
                        if ((defsDepth >= 0 && content is null) || reader.IsEmptyElement)
                        {
                            if (!reader.IsEmptyElement)
                            {
                                skipDepth = reader.Depth;
                            }

                            break;
                        }
                        var chain = st.Own is { } self ? new ClipChain(self.Clip, self.Mask, -1, st.Chain) : st.Chain;
                        text = new TextDef(content?.Shapes ?? shapes, chain, content is { Mask: false }, content is null, reader.GetAttribute("space") == "preserve");
                        textDepth = reader.Depth;
                        at = Position.Of(reader, viewBox);
                        stack.Push(st with { Own = null });
                        reader.WantText = true;
                        break;
                    }
                case "linearGradient":
                case "radialGradient":
                    {
                        var def = new GradientDef(name == "linearGradient" ? GradientKind.Linear : GradientKind.Radial);
                        for (int i = 0; i < reader.AttributeCount; i++)
                        {
                            string an = reader.AttributeName(i);
                            if (an is "xlink:href")
                            {
                                an = "href";
                            }

                            if (an is "id")
                            {
                                continue;
                            }

                            def.Attributes[an] = reader.AttributeValue(i).Trim();
                        }
                        if (reader.GetAttribute("id") is { Length: > 0 } id)
                        {
                            (d.Gradients ??= new()).TryAdd(id, def);
                        }

                        if (!reader.IsEmptyElement) { gradient = def; gradientDepth = reader.Depth; }
                        break;
                    }
                case "path":
                case "rect":
                case "circle":
                case "ellipse":
                case "line":
                case "polyline":
                case "polygon":
                    {
                        if (defsDepth >= 0 && content is null)
                        {
                            break;
                        }

                        var path = Shape(name, reader);
                        if (path is null || path.IsEmpty)
                        {
                            break;
                        }

                        var target = content?.Shapes ?? shapes;
                        var chain = st.Own is { } self ? new ClipChain(self.Clip, self.Mask, -1, st.Chain) : st.Chain;
                        if (st.FillUrl is not null || (st.StrokeUrl is not null && st.StrokeWidth > 0) || chain is not null)
                        {
                            Defer(d, target, target.Count, st, chain, path.GeometryBounds(), drawn: content is null);
                        }

                        if (chain is not null && content is null)
                        {
                            Join(d.Groups!, chain, shapes.Count);
                        }

                        target.Add(Styled(st.Transform.IsIdentity ? path : path.Transformed(st.Transform), st, content is { Mask: false }));
                        break;
                    }
                default:
                    if (!reader.IsEmptyElement)
                    {
                        skipDepth = reader.Depth;
                    }

                    break;
            }
        }
        if (root)
        {
            throw new FormatException("Iodine: Not an SVG document.");
        }

        d.ViewBox = viewBox;
        bool hasText = d.Texts is not null;
        if (!hasText)
        {
            d.Resolve();
        }

        return new SvgDocument(viewBox, size, shapes, hasText) { _draft = hasText ? d : null };
    }

    /// <summary>Gets a value indicating whether the drawing has text.</summary>
    /// <value>
    /// <see langword="true"/> if the drawing has text, which is shaped with the fonts of whatever draws it before it is
    /// first drawn; otherwise, <see langword="false"/>.
    /// </value>
    internal bool HasText => _hasText;

    /// <summary>Shapes the drawing's text into outlines in <see cref="Shapes"/>.</summary>
    /// <param name="text">The text system whose fonts shape the text.</param>
    /// <remarks>
    /// This also finds the gradients, clips and masks that depend on the text's box. Drawing does it the first time,
    /// with the drawing window's text system; until then the text is in <see cref="Shapes"/> with empty outlines. Later
    /// calls do nothing.
    /// </remarks>
    internal void LayOutText(TextSystem text)
    {
        if (_draft is not { } d)
        {
            return;
        }

        _draft = null;
        LayOutTexts(d, text);
        d.Resolve();
        _shapes = d.Shapes.ToArray();
    }

    /// <summary>Draws the drawing into a box, its viewBox fitted inside and centered, as SVG's <c>xMidYMid meet</c> does.</summary>
    /// <param name="scene">The scene to draw into.</param>
    /// <param name="cache">The path cache to rasterize the shapes with; its text system shapes any text not yet laid out.</param>
    /// <param name="box">The box to draw in, in logical pixels.</param>
    /// <param name="scale">The device pixels per logical pixel.</param>
    /// <param name="current">The color <c>currentColor</c> stands for.</param>
    /// <param name="mask">The content mask, in device pixels.</param>
    internal void Paint(Scene scene, PathCache cache, in Bounds box, float scale, Rgba current, in Bounds mask)
    {
        if (ViewBox.Width <= 0 || ViewBox.Height <= 0)
        {
            return;
        }

        if (_draft is not null)
        {
            LayOutText(cache.Text);
        }

        float k = MathF.Min(box.Width / ViewBox.Width, box.Height / ViewBox.Height);
        float x = box.X + (box.Width - ViewBox.Width * k) / 2, y = box.Y + (box.Height - ViewBox.Height * k) / 2;
        var m = Matrix3x2.CreateTranslation(-ViewBox.X, -ViewBox.Y) * Matrix3x2.CreateScale(k * scale)
              * Matrix3x2.CreateTranslation(x * scale, y * scale);
        foreach (var shape in _shapes)
        {
            if (shape.Fill is { } f)
            {
                PaintWith(scene, cache, shape, f, m, current, mask, default);
            }

            if (shape.Stroke is { } s)
            {
                PaintWith(scene, cache, shape, s, m, current, mask, shape.StrokeStyle);
            }
        }
    }

    static void PaintWith(Scene scene, PathCache cache, SvgShape shape, in SvgPaint paint, in Matrix3x2 m, Rgba current, in Bounds mask, StrokeStyle stroke)
    {
        if (paint.Gradient is not { } g)
        {
            cache.Paint(scene, shape.Path, m, paint.Resolve(current), mask, shape.Rule, stroke, 0, shape.Clip, current);
            return;
        }
        if (paint.Color.IsTransparent)
        {
            return;
        }

        uint index = g.AddTo(scene, paint.Space * m, current);
        if (index != 0)
        {
            cache.Paint(scene, shape.Path, m, paint.Color, mask, shape.Rule, stroke, index, shape.Clip, current);
        }
    }

    /// <summary>
    /// The parsed document before its gradients, clips and masks are found (they may need its text's box). Each
    /// collection is made when the document first needs it: most icons need none.
    /// </summary>
    sealed class Draft(List<SvgShape> shapes)
    {
        public readonly List<SvgShape> Shapes = shapes;
        public List<TextDef>? Texts;
        public List<PendingPaint>? Pending;
        public Dictionary<string, GradientDef>? Gradients;
        public List<Clipped>? Clipped;
        public List<Group>? Groups;
        public Dictionary<string, ContentDef>? Contents;
        public Bounds ViewBox;

        public void Resolve()
        {
            if (Pending is not null)
            {
                ResolvePaints(Pending, Gradients ?? new(), ViewBox);
            }

            if (Clipped is not null)
            {
                ResolveClips(Shapes, Clipped, Groups ?? new(), Contents ?? new(), ViewBox);
            }
        }
    }

    /// <summary>Where a span's first character goes: absolutely (x, y: a new chunk, for text-anchor) and moved by dx, dy.</summary>
    readonly record struct Position(float? X, float? Y, float Dx, float Dy)
    {
        /// <summary>An element's x, y, dx and dy (the first of each list; percentages of the viewBox).</summary>
        public static Position Of(SvgXmlReader r, Bounds viewBox)
        {
            static float? First(string? v, float viewport)
            {
                if (string.IsNullOrWhiteSpace(v))
                {
                    return null;
                }

                var t = v.Trim();
                int end = t.IndexOfAny([' ', ',', '\t', '\n', '\r']);
                if (end > 0)
                {
                    t = t[..end];
                }

                return t.EndsWith('%') ? Length(t[..^1]) / 100 * viewport : Length(t);
            }
            return new Position(First(r.GetAttribute("x"), viewBox.Width), First(r.GetAttribute("y"), viewBox.Height),
                First(r.GetAttribute("dx"), viewBox.Width) ?? 0, First(r.GetAttribute("dy"), viewBox.Height) ?? 0);
        }

        /// <summary>This, then <paramref name="inner"/> (a span inside, for the same first character).</summary>
        public Position Then(Position inner) => new(inner.X ?? X, inner.Y ?? Y, Dx + inner.Dx, Dy + inner.Dy);
    }

    /// <summary>A run of a text element's characters in one style: its own shape.</summary>
    readonly record struct Segment(string Text, State State, Position At);

    /// <summary>A text element: its runs, where their shapes go, and the clips and masks on it.</summary>
    sealed class TextDef(List<SvgShape> target, ClipChain? chain, bool inClipPath, bool drawn, bool preserve)
    {
        public readonly List<SvgShape> Target = target;
        public readonly ClipChain? Chain = chain;
        public readonly bool InClipPath = inClipPath, Drawn = drawn;
        public readonly List<Segment> Segments = new();
        public int First;

        /// <summary>
        /// Collapse white space as CSS does (each run of it to one space, across runs, none at either end), or with
        /// <c>xml:space="preserve"</c> only make line breaks and tabs spaces. Runs left empty give their position to the next.
        /// </summary>
        public void Close(Bounds viewBox)
        {
            var kept = new List<Segment>(Segments.Count);
            bool space = true;
            Position carry = default;
            var sb = new System.Text.StringBuilder();
            foreach (var seg in Segments)
            {
                sb.Clear();
                foreach (char c in seg.Text)
                {
                    bool white = c is ' ' or '\t' or '\n' or '\r';
                    if (preserve) { sb.Append(white ? ' ' : c); continue; }
                    if (white) { if (!space) { sb.Append(' '); } space = true; }
                    else { sb.Append(c); space = false; }
                }
                var at = carry.Then(seg.At);
                if (sb.Length == 0) { carry = at; continue; }
                kept.Add(seg with { Text = sb.ToString(), At = at });
                carry = default;
            }
            if (!preserve)
            {
                for (int i = kept.Count - 1; i >= 0; i--)
                {
                    if (!kept[i].Text.EndsWith(' '))
                    {
                        break;
                    }

                    var t = kept[i].Text[..^1];
                    if (t.Length > 0) { kept[i] = kept[i] with { Text = t }; break; }
                    kept.RemoveAt(i);
                }
            }

            Segments.Clear();
            Segments.AddRange(kept);
        }
    }

    enum TextAnchor : byte { Start, Middle, End }

    /// <summary>
    /// Lay out each text element along a line: its runs one after another, each shaped in its font at its size
    /// (in user units), a run with x or y starting a new chunk that its text-anchor places; each run's glyph
    /// outlines become its shape. Gradients, clips and masks in fractions of the box use the text's box: its runs'
    /// advances, from their fonts' ascent to their descent.
    /// </summary>
    static void LayOutTexts(Draft d, TextSystem system)
    {
        var shaper = system.Shaper;
        var fonts = system.Fonts;
        var families = new Dictionary<string, FontFamily>();
        var pieces = new LinePiece[8];
        foreach (var t in d.Texts!)
        {
            int n = t.Segments.Count;
            var local = new VectorPath[n];
            var cells = new Bounds[n];
            var chunkOf = new int[n];
            var chunks = new List<(float Start, float End, TextAnchor Anchor)>();
            float x = 0, y = 0;
            for (int i = 0; i < n; i++)
            {
                var seg = t.Segments[i];
                var st = seg.State;
                if (seg.At.X is { } ax)
                {
                    x = ax;
                }

                if (seg.At.Y is { } ay)
                {
                    y = ay;
                }

                x += seg.At.Dx;
                y += seg.At.Dy;
                if (i == 0 || seg.At.X is not null || seg.At.Y is not null)
                {
                    chunks.Add((x, x, st.Anchor));
                }

                chunkOf[i] = chunks.Count - 1;
                var b = new PathBuilder();
                float width = 0;
                if (st.FontSize > 0)
                {
                    var font = new TextFont(FamilyOf(st.Family, st.Weight, st.Italic, fonts, families), st.Weight, st.Italic);
                    var p = shaper.Shape(seg.Text, font, st.FontSize);
                    var glyphs = shaper.Glyphs.AsSpan(0, shaper.GlyphCount);
                    width = p.Width;
                    var line = new TextLine { GlyphStart = 0, GlyphEnd = glyphs.Length, TextStart = 0, TextEnd = seg.Text.Length, Width = p.Width, PenStart = 0, PenEnd = p.Width };
                    int count = TextLayout.VisualPieces(seg.Text, glyphs, line, p.BaseLevel, ref pieces);
                    float pen = x;
                    for (int k = 0; k < count; k++)
                    {
                        var piece = pieces[k];
                        float pieceStart = glyphs[piece.Start].X;
                        for (int g = piece.Start; g < piece.End; g++)
                        {
                            var glyph = glyphs[g];
                            if (glyph.Font == FontCollection.NoFont)
                            {
                                continue;
                            }

                            var inst = fonts.Slots[glyph.Font];
                            float unit = inst.Scale(st.FontSize);
                            GlyphOutline.Append(inst.Font, glyph.Id,
                                new Matrix3x2(unit, 0, 0, -unit, pen + glyph.X - pieceStart + glyph.Dx / 64f, y + glyph.Dy / 64f), b);
                        }
                        pen += (piece.End < glyphs.Length ? glyphs[piece.End].X : p.Width) - pieceStart;
                    }
                    var primary = fonts.Slots[p.PrimaryFont];
                    float em = primary.Scale(st.FontSize);
                    cells[i] = new Bounds(x, y - primary.Ascender * em, width, (primary.Ascender - primary.Descender) * em);
                }
                local[i] = b.ToPath();
                x += width;
                chunks[^1] = chunks[^1] with { End = x };
            }
            Bounds box = Bounds.Empty;
            for (int i = 0; i < n; i++)
            {
                var (start, end, anchor) = chunks[chunkOf[i]];
                float shift = anchor switch { TextAnchor.Middle => -(end - start) / 2, TextAnchor.End => -(end - start), _ => 0 };
                var st = t.Segments[i].State;
                var path = local[i].IsEmpty ? local[i] : local[i].Transformed(Matrix3x2.CreateTranslation(shift, 0) * st.Transform);
                t.Target[t.First + i] = t.Target[t.First + i] with { Path = path };
                if (cells[i].Height > 0)
                {
                    var cell = cells[i] with { X = cells[i].X + shift };
                    box = box.IsEmpty ? cell : box.Union(cell);
                }
            }
            for (int i = 0; i < n; i++)
            {
                var st = t.Segments[i].State;
                if (st.FillUrl is not null || (st.StrokeUrl is not null && st.StrokeWidth > 0) || t.Chain is not null)
                {
                    Defer(d, t.Target, t.First + i, st, t.Chain, box, t.Drawn);
                }
            }
        }
    }

    /// <summary>
    /// The first family of a font-family list that the system has (generic names map to the platform's), else
    /// serif: what browsers draw SVG text in when it names none.
    /// </summary>
    static FontFamily FamilyOf(string list, FontWeight weight, bool italic, FontCollection fonts, Dictionary<string, FontFamily> known)
    {
        if (known.TryGetValue(list, out var family))
        {
            return family;
        }

        family = FontFamily.Serif;
        foreach (var part in list.Split(','))
        {
            var name = part.Trim().Trim('"', '\'').Trim();
            FontFamily? found = name.ToLowerInvariant() switch
            {
                "" or "cursive" or "fantasy" => null,
                "sans-serif" or "system-ui" or "-apple-system" or "blinkmacsystemfont" or "ui-sans-serif" => FontFamily.SystemUI,
                "serif" or "ui-serif" => FontFamily.Serif,
                "monospace" or "ui-monospace" => FontFamily.Monospace,
                _ => fonts.System.Find(name, (int)weight, italic) is not null ? FontFamily.Named(name) : null,
            };
            if (found is { } f) { family = f; break; }
        }
        known[list] = family;
        return family;
    }

    sealed class GradientDef(GradientKind kind)
    {
        public readonly GradientKind Kind = kind;
        public readonly Dictionary<string, string> Attributes = new();
        public readonly List<SvgStop> Stops = new();
    }

    readonly record struct PendingPaint(List<SvgShape> Target, int Shape, bool Stroke, string Id, float Opacity, Bounds Box, Matrix3x2 Transform);

    /// <summary>
    /// A shape in its state's paint: fill and stroke at their opacities (gradients are put in later), its rule
    /// (in a clip path, its clip-rule: only the outline counts there) and its stroke in document units.
    /// </summary>
    static SvgShape Styled(VectorPath path, in State st, bool inClipPath)
    {
        float scale = MathF.Sqrt(MathF.Abs(st.Transform.GetDeterminant()));
        float fillOpacity = st.FillOpacity * st.Opacity, strokeOpacity = st.StrokeOpacity * st.Opacity;
        var fill = st.Fill is { } f ? f.Paint(fillOpacity) : (SvgPaint?)null;
        var stroke = st.Stroke is { } s && st.StrokeWidth > 0 ? s.Paint(strokeOpacity) : (SvgPaint?)null;
        return new SvgShape(path, fill, inClipPath ? st.ClipRule : st.Rule, stroke, new StrokeStyle(st.StrokeWidth * scale, st.Cap, st.Join, st.MiterLimit));
    }

    /// <summary>Note the gradients and clips a shape needs, to be found once the whole document is read.</summary>
    static void Defer(Draft d, List<SvgShape> target, int index, in State st, ClipChain? chain, Bounds box, bool drawn)
    {
        if (st.FillUrl is { } fu)
        {
            (d.Pending ??= new()).Add(new PendingPaint(target, index, false, fu, st.FillOpacity * st.Opacity, box, st.Transform));
        }

        if (st.StrokeUrl is { } su && st.StrokeWidth > 0)
        {
            (d.Pending ??= new()).Add(new PendingPaint(target, index, true, su, st.StrokeOpacity * st.Opacity, box, st.Transform));
        }

        if (chain is not null && drawn)
        {
            (d.Clipped ??= new()).Add(new Clipped(index, chain, box, st.Transform));
        }
    }

    /// <summary>Count a drawn shape in each clipped or masked group around it (their boxes are around their shapes).</summary>
    static void Join(List<Group> groups, ClipChain chain, int shape)
    {
        for (var c = chain; c is not null; c = c.Next)
        {
            if (c.Group >= 0)
            {
                groups[c.Group].Members.Add(shape);
            }
        }
    }

    static SvgStop Stop(SvgXmlReader r)
    {
        string? offset = null, color = null, opacity = null;
        for (int i = 0; i < r.AttributeCount; i++)
        {
            string name = r.AttributeName(i), value = r.AttributeValue(i);
            if (name == "style")
            {
                foreach (var decl in value.Split(';'))
                {
                    int colon = decl.IndexOf(':');
                    if (colon <= 0)
                    {
                        continue;
                    }

                    switch (decl[..colon].Trim())
                    {
                        case "stop-color": color = decl[(colon + 1)..].Trim(); break;
                        case "stop-opacity": opacity = decl[(colon + 1)..].Trim(); break;
                    }
                }
            }
            else if (name == "offset")
            {
                offset = value.Trim();
            }
            else if (name == "stop-color")
            {
                color ??= value.Trim();
            }
            else if (name == "stop-opacity")
            {
                opacity ??= value.Trim();
            }
        }
        float at = offset is null ? 0 : Math.Clamp(offset.EndsWith('%') ? Length(offset[..^1]) / 100 : Length(offset), 0, 1);
        float alpha = opacity is null ? 1 : Opacity01(opacity);
        SvgPaint c = color switch
        {
            null or "" => new SvgPaint(Rgba.Black),
            "currentColor" => new SvgPaint(Rgba.White, Current: true),
            _ => TryColor(color, out var rgba) ? new SvgPaint(rgba) : new SvgPaint(Rgba.Black),
        };
        return new SvgStop(at, c with { Color = c.Color.WithAlpha(c.Color.A * alpha) });
    }

    /// <summary>Give each shape painted with <c>url(#id)</c> its gradient, or keep its fallback when there is none.</summary>
    static void ResolvePaints(List<PendingPaint> pending, Dictionary<string, GradientDef> defs, Bounds viewBox)
    {
        var resolved = new Dictionary<string, SvgGradient?>();
        foreach (var p in pending)
        {
            if (!resolved.TryGetValue(p.Id, out var g))
            {
                resolved[p.Id] = g = Resolve(p.Id, defs, viewBox);
            }

            if (g is null)
            {
                continue;
            }

            SvgPaint? paint;
            if (g.Stops.Count == 0)
            {
                paint = null;
            }
            else if (g.IsSolid)
            {
                var c = g.Stops[^1].Color;
                paint = c with { Color = c.Color.WithAlpha(c.Color.A * p.Opacity) };
            }
            else if (g.BoundingBoxUnits && (p.Box.Width <= 0 || p.Box.Height <= 0))
            {
                paint = null;
            }
            else
            {
                var units = g.BoundingBoxUnits ? new Matrix3x2(p.Box.Width, 0, 0, p.Box.Height, p.Box.X, p.Box.Y) : Matrix3x2.Identity;
                paint = new SvgPaint(Rgba.White.WithAlpha(p.Opacity), Gradient: g, Space: g.Transform * units * p.Transform);
            }
            var shapes = p.Target;
            shapes[p.Shape] = p.Stroke ? shapes[p.Shape] with { Stroke = paint } : shapes[p.Shape] with { Fill = paint };
        }
    }

    sealed class ContentDef(bool mask)
    {
        public readonly bool Mask = mask;
        public readonly Dictionary<string, string> Attributes = new();
        public readonly List<SvgShape> Shapes = new();
    }

    /// <summary>A clip path and mask (by id) set on an element, and those of the groups around it.</summary>
    sealed record ClipChain(string? Clip, string? Mask, int Group, ClipChain? Next);

    readonly record struct OwnClip(string? Clip, string? Mask);
    readonly record struct Group(Matrix3x2 Transform, List<int> Members);
    readonly record struct Clipped(int Shape, ClipChain Chain, Bounds Box, Matrix3x2 Transform);

    static Matrix3x2 BoxMap(Bounds b) => new(b.Width, 0, 0, b.Height, b.X, b.Y);

    /// <summary>Give each clipped or masked shape its clip paths and masks, in the document's units.</summary>
    static void ResolveClips(List<SvgShape> shapes, List<Clipped> clipped, List<Group> groups, Dictionary<string, ContentDef> defs, Bounds viewBox)
    {
        var groupBoxes = new Bounds?[groups.Count];
        Bounds GroupBox(int g)
        {
            if (groupBoxes[g] is { } known)
            {
                return known;
            }

            Matrix3x2.Invert(groups[g].Transform, out var back);
            Bounds box = Bounds.Empty;
            foreach (int i in groups[g].Members)
            {
                var b = shapes[i].Path.Transformed(back).GeometryBounds();
                box = box.IsEmpty ? b : box.Union(b);
            }
            groupBoxes[g] = box;
            return box;
        }
        foreach (var c in clipped)
        {
            var clips = new List<SvgShape[]>();
            var masks = new List<(VectorPath, SvgShape[])>();
            bool current = false;
            for (var link = c.Chain; link is not null; link = link.Next)
            {
                var (box, owner) = link.Group < 0 ? (c.Box, c.Transform) : (GroupBox(link.Group), groups[link.Group].Transform);
                if (link.Clip is { } cid && defs.TryGetValue(cid, out var clip) && !clip.Mask)
                {
                    bool byBox = clip.Attributes.GetValueOrDefault("clipPathUnits") == "objectBoundingBox";
                    var toDoc = (byBox ? BoxMap(box) : Matrix3x2.Identity) * owner;
                    clips.Add(byBox && (box.Width <= 0 || box.Height <= 0) ? [] : clip.Shapes.Select(s => s with { Path = s.Path.Transformed(toDoc) }).ToArray());
                }
                if (link.Mask is { } mid && defs.TryGetValue(mid, out var mask) && mask.Mask)
                {
                    bool regionByBox = mask.Attributes.GetValueOrDefault("maskUnits") != "userSpaceOnUse";
                    bool contentByBox = mask.Attributes.GetValueOrDefault("maskContentUnits") == "objectBoundingBox";
                    float L(string name, string fallback, float viewport)
                    {
                        var v = mask.Attributes.GetValueOrDefault(name) ?? fallback;
                        return v.EndsWith('%') ? Length(v[..^1]) / 100 * (regionByBox ? 1 : viewport) : Length(v);
                    }
                    var rect = new Bounds(L("x", "-10%", viewBox.Width), L("y", "-10%", viewBox.Height), L("width", "120%", viewBox.Width), L("height", "120%", viewBox.Height));
                    var region = new PathBuilder().AddRect(rect).ToPath().Transformed((regionByBox ? BoxMap(box) : Matrix3x2.Identity) * owner);
                    var toDoc = (contentByBox ? BoxMap(box) : Matrix3x2.Identity) * owner;
                    float k = MathF.Sqrt(MathF.Abs(toDoc.GetDeterminant()));
                    SvgPaint? Move(SvgPaint? p)
                    {
                        if (p is not { } q)
                        {
                            return null;
                        }

                        current |= q.Current || q.Gradient is { UsesCurrentColor: true };
                        return q.Gradient is null ? q : q with { Space = q.Space * toDoc };
                    }
                    var drawn = mask.Shapes.Select(s => s with
                    {
                        Path = s.Path.Transformed(toDoc),
                        Fill = Move(s.Fill),
                        Stroke = Move(s.Stroke),
                        StrokeStyle = s.StrokeStyle with { Width = s.StrokeStyle.Width * k },
                    }).ToArray();
                    masks.Add((region, drawn));
                }
            }
            if (clips.Count > 0 || masks.Count > 0)
            {
                shapes[c.Shape] = shapes[c.Shape] with { Clip = new SvgClip(clips.ToArray(), masks.ToArray(), current) };
            }
        }
    }

    /// <summary>A gradient with what its <c>href</c> chain gives it filled in, or null if there is none by that id.</summary>
    static SvgGradient? Resolve(string id, Dictionary<string, GradientDef> defs, Bounds viewBox)
    {
        if (!defs.TryGetValue(id, out var self))
        {
            return null;
        }

        var chain = new List<GradientDef> { self };
        for (var d = self; chain.Count < 16 && d.Attributes.TryGetValue("href", out var href) && href.StartsWith('#')
             && defs.TryGetValue(href[1..], out var next) && !chain.Contains(next); d = next)
        {
            chain.Add(next);
        }
        string? A(string name, bool geometry = false)
        {
            foreach (var d in chain)
            {
                if ((!geometry || d.Kind == self.Kind) && d.Attributes.TryGetValue(name, out var v))
                {
                    return v;
                }
            }

            return null;
        }
        bool box = A("gradientUnits") != "userSpaceOnUse";
        float diagonal = MathF.Sqrt((viewBox.Width * viewBox.Width + viewBox.Height * viewBox.Height) / 2);
        float L(string name, string fallback, float viewport)
        {
            var v = A(name, geometry: true) ?? fallback;
            if (v.EndsWith('%'))
            {
                return Length(v[..^1]) / 100 * (box ? 1 : viewport);
            }

            return Length(v);
        }
        var stops = chain.FirstOrDefault(d => d.Stops.Count > 0)?.Stops ?? [];
        var ordered = new SvgStop[stops.Count];
        float last = 0;
        for (int i = 0; i < ordered.Length; i++)
        {
            last = MathF.Max(last, stops[i].Offset);
            ordered[i] = stops[i] with { Offset = last };
        }
        var transform = A("gradientTransform") is { } t ? ParseTransform(t) : Matrix3x2.Identity;
        var spread = A("spreadMethod") switch { "reflect" => GradientSpread.Reflect, "repeat" => GradientSpread.Repeat, _ => GradientSpread.Pad };
        if (self.Kind == GradientKind.Linear)
        {
            return new SvgGradient(GradientKind.Linear, L("x1", "0%", viewBox.Width), L("y1", "0%", viewBox.Height), L("x2", "100%", viewBox.Width), L("y2", "0%", viewBox.Height),
                0, 0, 0, 0, 0, 0, box, transform, spread, ordered);
        }

        float cx = L("cx", "50%", viewBox.Width), cy = L("cy", "50%", viewBox.Height), r = L("r", "50%", diagonal);
        float fx = A("fx", geometry: true) is null ? cx : L("fx", "0", viewBox.Width);
        float fy = A("fy", geometry: true) is null ? cy : L("fy", "0", viewBox.Height);
        return new SvgGradient(GradientKind.Radial, 0, 0, 0, 0, cx, cy, r, fx, fy, L("fr", "0%", diagonal), box, transform, spread, ordered);
    }

    /// <summary>
    /// A fill or stroke as parsing carries it down the tree: a colour or <c>currentColor</c>. A gradient is named
    /// by its url beside it and found at the end, so the state, copied for every element, stays small.
    /// </summary>
    readonly record struct Ink(Rgba Color, bool Current)
    {
        public static Ink? Of(SvgPaint? p) => p is { } q ? new Ink(q.Color, q.Current) : null;
        public SvgPaint Paint(float opacity) => new(Color.WithAlpha(Color.A * opacity), Current);
    }

    readonly record struct State(
        Ink? Fill, Ink? Stroke, FillRule Rule, float StrokeWidth, LineCap Cap, LineJoin Join, float MiterLimit,
        float FillOpacity, float StrokeOpacity, float Opacity, Matrix3x2 Transform, string? FillUrl = null, string? StrokeUrl = null,
        FillRule ClipRule = FillRule.NonZero, OwnClip? Own = null, ClipChain? Chain = null,
        string Family = "", float FontSize = 16, FontWeight Weight = FontWeight.Normal, bool Italic = false, TextAnchor Anchor = TextAnchor.Start)
    {
        public static readonly State Initial = new(new Ink(Rgba.Black, false), null, FillRule.NonZero, 1, LineCap.Butt, LineJoin.Miter, 4, 1, 1, 1, Matrix3x2.Identity);

        public State Inherit(SvgXmlReader r)
        {
            var s = this with { Opacity = Opacity, Own = null };
            float ownOpacity = 1;
            string? clip = null, mask = null;
            float parentSize = FontSize;
            var parentWeight = Weight;
            void Apply(string name, string value)
            {
                value = value.Trim();
                switch (name)
                {
                    case "fill": s = s with { Fill = Ink.Of(Paint(value, out var fu)), FillUrl = fu }; break;
                    case "stroke": s = s with { Stroke = Ink.Of(Paint(value, out var su)), StrokeUrl = su }; break;
                    case "fill-rule": s = s with { Rule = value == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero }; break;
                    case "stroke-width": s = s with { StrokeWidth = Length(value) }; break;
                    case "stroke-linecap": s = s with { Cap = value switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt } }; break;
                    case "stroke-linejoin": s = s with { Join = value switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter } }; break;
                    case "stroke-miterlimit": s = s with { MiterLimit = Length(value) }; break;
                    case "fill-opacity": s = s with { FillOpacity = Opacity01(value) }; break;
                    case "stroke-opacity": s = s with { StrokeOpacity = Opacity01(value) }; break;
                    case "opacity": ownOpacity = Opacity01(value); break;
                    case "clip-rule": s = s with { ClipRule = value == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero }; break;
                    case "clip-path": Paint(value, out clip); break;
                    case "mask": Paint(value, out mask); break;
                    case "font-family": s = s with { Family = value }; break;
                    case "font-size": s = s with { FontSize = FontSizeOf(value, parentSize) }; break;
                    case "font-weight": s = s with { Weight = WeightOf(value, parentWeight) }; break;
                    case "font-style": s = s with { Italic = value is "italic" || value.StartsWith("oblique", StringComparison.Ordinal) }; break;
                    case "text-anchor": s = s with { Anchor = value switch { "middle" => TextAnchor.Middle, "end" => TextAnchor.End, _ => TextAnchor.Start } }; break;
                }
            }
            for (int i = 0; i < r.AttributeCount; i++)
            {
                string name = r.AttributeName(i), value = r.AttributeValue(i);
                if (name == "transform")
                {
                    s = s with { Transform = ParseTransform(value) * Transform };
                }
                else if (name == "style")
                {
                    foreach (var decl in value.Split(';'))
                    {
                        int colon = decl.IndexOf(':');
                        if (colon > 0)
                        {
                            Apply(decl[..colon].Trim(), decl[(colon + 1)..]);
                        }
                    }
                }
                else
                {
                    Apply(name, value);
                }
            }
            if (clip is not null || mask is not null)
            {
                s = s with { Own = new OwnClip(clip, mask) };
            }

            return s with { Opacity = Opacity * ownOpacity };
        }
    }

    /// <summary>A font size: a length, a share of the parent's (em, %), or a keyword.</summary>
    static float FontSizeOf(string v, float parent)
    {
        static float Number(ReadOnlySpan<char> n) => float.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : float.NaN;
        float size = v switch
        {
            "xx-small" => 9,
            "x-small" => 10,
            "small" => 13,
            "medium" => 16,
            "large" => 18,
            "x-large" => 24,
            "xx-large" => 32,
            "smaller" => parent / 1.2f,
            "larger" => parent * 1.2f,
            _ when v.EndsWith("rem", StringComparison.Ordinal) => Number(v.AsSpan(0, v.Length - 3)) * 16,
            _ when v.EndsWith("em", StringComparison.Ordinal) => Number(v.AsSpan(0, v.Length - 2)) * parent,
            _ when v.EndsWith('%') => Number(v.AsSpan(0, v.Length - 1)) / 100 * parent,
            _ => Length(v),
        };
        return float.IsFinite(size) && size >= 0 ? size : parent;
    }

    /// <summary>A font weight: a number, a keyword, or bolder or lighter than the parent's (CSS's table).</summary>
    static FontWeight WeightOf(string v, FontWeight parent) => v switch
    {
        "normal" => FontWeight.Normal,
        "bold" => FontWeight.Bold,
        "bolder" => (int)parent < 350 ? FontWeight.Normal : (int)parent < 550 ? FontWeight.Bold : FontWeight.Black,
        "lighter" => (int)parent < 550 ? FontWeight.Thin : (int)parent < 750 ? FontWeight.Normal : FontWeight.Bold,
        _ => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w is >= 1 and <= 1000 ? (FontWeight)w : parent,
    };

    static VectorPath? Shape(string name, SvgXmlReader r)
    {
        float A(string a) => Length(r.GetAttribute(a));
        var b = new PathBuilder();
        switch (name)
        {
            case "path":
                var d = r.GetAttribute("d");
                if (string.IsNullOrWhiteSpace(d))
                {
                    return null;
                }

                try { b.AppendSvg(d); }
                catch (FormatException) { }
                break;
            case "rect":
                {
                    float x = A("x"), y = A("y"), w = A("width"), h = A("height");
                    if (w <= 0 || h <= 0)
                    {
                        return null;
                    }

                    string? rxs = r.GetAttribute("rx"), rys = r.GetAttribute("ry");
                    float rx = rxs is null ? (rys is null ? 0 : Length(rys)) : Length(rxs);
                    float ry = rys is null ? rx : Length(rys);
                    rx = MathF.Min(rx, w / 2); ry = MathF.Min(ry, h / 2);
                    if (rx <= 0 || ry <= 0)
                    {
                        b.AddRect(new Bounds(x, y, w, h));
                    }
                    else
                    {
                        b.MoveTo(x + rx, y).LineTo(x + w - rx, y).ArcTo(rx, ry, 0, false, true, x + w, y + ry)
                         .LineTo(x + w, y + h - ry).ArcTo(rx, ry, 0, false, true, x + w - rx, y + h)
                         .LineTo(x + rx, y + h).ArcTo(rx, ry, 0, false, true, x, y + h - ry)
                         .LineTo(x, y + ry).ArcTo(rx, ry, 0, false, true, x + rx, y).Close();
                    }
                    break;
                }
            case "circle":
                {
                    float rr = A("r");
                    if (rr <= 0)
                    {
                        return null;
                    }

                    b.AddCircle(A("cx"), A("cy"), rr);
                    break;
                }
            case "ellipse":
                {
                    float rx = A("rx"), ry = A("ry");
                    if (rx <= 0 || ry <= 0)
                    {
                        return null;
                    }

                    b.AddEllipse(A("cx"), A("cy"), rx, ry);
                    break;
                }
            case "line":
                b.MoveTo(A("x1"), A("y1")).LineTo(A("x2"), A("y2"));
                break;
            default:
                {
                    var n = Numbers(r.GetAttribute("points") ?? "");
                    if (n.Count < 4)
                    {
                        return null;
                    }

                    b.MoveTo(n[0], n[1]);
                    for (int i = 2; i + 1 < n.Count; i += 2)
                    {
                        b.LineTo(n[i], n[i + 1]);
                    }

                    if (name == "polygon")
                    {
                        b.Close();
                    }

                    break;
                }
        }
        return b.ToPath();
    }

    static float Length(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return 0;
        }

        s = s.Trim();
        int end = s.Length;
        while (end > 0 && char.IsLetter(s[end - 1]))
        {
            end--;
        }

        if (end > 0 && s[end - 1] == '%')
        {
            return 0;
        }

        return float.TryParse(s.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    static float Opacity01(string s) => Math.Clamp(s.EndsWith('%') ? Length(s[..^1]) / 100 : Length(s), 0, 1);

    static List<float> Numbers(string s)
    {
        var list = new List<float>();
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ','))
            {
                i++;
            }

            int start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+'))
            {
                i++;
            }

            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || ((s[i] == '-' || s[i] == '+') && (s[i - 1] == 'e' || s[i - 1] == 'E'))))
            {
                i++;
            }

            if (i == start) { i++; continue; }
            if (float.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            {
                list.Add(v);
            }
        }
        return list;
    }

    static Matrix3x2 ParseTransform(string s)
    {
        var m = Matrix3x2.Identity;
        int i = 0;
        while (i < s.Length)
        {
            int open = s.IndexOf('(', i);
            if (open < 0)
            {
                break;
            }

            int close = s.IndexOf(')', open);
            if (close < 0)
            {
                break;
            }

            string fn = s[i..open].Trim().TrimStart(',').Trim();
            var a = Numbers(s[(open + 1)..close]);
            float Arg(int k, float fallback = 0) => k < a.Count ? a[k] : fallback;
            var t = fn switch
            {
                "matrix" when a.Count == 6 => new Matrix3x2(a[0], a[1], a[2], a[3], a[4], a[5]),
                "translate" => Matrix3x2.CreateTranslation(Arg(0), Arg(1)),
                "scale" => Matrix3x2.CreateScale(Arg(0, 1), Arg(1, Arg(0, 1))),
                "rotate" => Matrix3x2.CreateRotation(Arg(0) * MathF.PI / 180f, new Vector2(Arg(1), Arg(2))),
                "skewX" => Matrix3x2.CreateSkew(Arg(0) * MathF.PI / 180f, 0),
                "skewY" => Matrix3x2.CreateSkew(0, Arg(0) * MathF.PI / 180f),
                _ => Matrix3x2.Identity,
            };
            m = t * m;
            i = close + 1;
        }
        return m;
    }

    /// <summary>A paint, or for <c>url(#id)</c> the id and its fallback colour (none if not given).</summary>
    static SvgPaint? Paint(string v, out string? url)
    {
        url = null;
        if (v.StartsWith("url(", StringComparison.Ordinal))
        {
            int close = v.IndexOf(')');
            if (close < 0)
            {
                return null;
            }

            var target = v[4..close].Trim().Trim('\'', '"');
            if (target.StartsWith('#'))
            {
                url = target[1..];
            }

            return Paint(v[(close + 1)..].Trim(), out _);
        }
        if (v is "none" or "")
        {
            return null;
        }

        if (v == "currentColor")
        {
            return new SvgPaint(Rgba.White, Current: true);
        }

        return TryColor(v, out var c) ? new SvgPaint(c) : new SvgPaint(Rgba.Black);
    }

    static bool TryColor(string v, out Rgba c)
    {
        c = Rgba.Black;
        if (v.StartsWith('#'))
        {
            var hex = v.AsSpan(1);
            if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint n))
            {
                return false;
            }

            switch (hex.Length)
            {
                case 3: c = Rgba.Hex(((n >> 8 & 0xF) * 0x11 << 16) | ((n >> 4 & 0xF) * 0x11 << 8) | ((n & 0xF) * 0x11)); return true;
                case 4: c = Rgba.Hex(((n >> 12 & 0xF) * 0x11 << 16) | ((n >> 8 & 0xF) * 0x11 << 8) | ((n >> 4 & 0xF) * 0x11)).WithAlpha((n & 0xF) / 15f); return true;
                case 6: c = Rgba.Hex(n); return true;
                case 8: c = Rgba.Hex(n >> 8).WithAlpha((n & 0xFF) / 255f); return true;
                default: return false;
            }
        }
        if (v.StartsWith("rgb"))
        {
            int open = v.IndexOf('('), close = v.IndexOf(')');
            if (open < 0 || close < open)
            {
                return false;
            }

            var parts = v[(open + 1)..close].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                return false;
            }

            static float Channel(string p) => p.EndsWith('%') ? Length(p[..^1]) / 100 : Length(p) / 255;
            c = new Rgba(Math.Clamp(Channel(parts[0]), 0, 1), Math.Clamp(Channel(parts[1]), 0, 1), Math.Clamp(Channel(parts[2]), 0, 1),
                parts.Length > 3 ? Opacity01(parts[3]) : 1);
            return true;
        }
        uint? named = v.ToLowerInvariant() switch
        {
            "black" => 0x000000,
            "white" => 0xFFFFFF,
            "red" => 0xFF0000,
            "green" => 0x008000,
            "blue" => 0x0000FF,
            "yellow" => 0xFFFF00,
            "orange" => 0xFFA500,
            "purple" => 0x800080,
            "gray" or "grey" => 0x808080,
            "silver" => 0xC0C0C0,
            "lime" => 0x00FF00,
            "navy" => 0x000080,
            "teal" => 0x008080,
            "maroon" => 0x800000,
            "olive" => 0x808000,
            "aqua" or "cyan" => 0x00FFFF,
            "fuchsia" or "magenta" => 0xFF00FF,
            _ => null,
        };
        if (v == "transparent") { c = Rgba.Transparent; return true; }
        if (named is uint u) { c = Rgba.Hex(u); return true; }
        return false;
    }
}

/// <summary>
/// The part of XML an SVG file uses, read forwards: elements and their attributes (entities decoded), and their
/// text (with CDATA) while <see cref="WantText"/> is set; comments, processing instructions and a DOCTYPE are
/// skipped. No DTD is read and nothing is fetched.
/// Small on purpose: the framework's own reader instead of the BCL's, which would add megabytes to an AOT app.
/// </summary>
internal sealed class SvgXmlReader(string xml)
{
    public enum Kind : byte { None, Element, EndElement, Text }

    /// <summary>Whether text between tags is read (as <see cref="Kind.Text"/>, in <see cref="Value"/>) rather than skipped.</summary>
    public bool WantText;
    /// <summary>A text node's characters, entities decoded.</summary>
    public string Value { get; private set; } = "";

    int _pos;
    int _open;
    readonly List<(string Name, string Value)> _attrs = new();

    public Kind NodeType { get; private set; }
    /// <summary>The element's name without a namespace prefix.</summary>
    public string LocalName { get; private set; } = "";
    public bool IsEmptyElement { get; private set; }
    /// <summary>How many elements hold this one (0 for the root); an end tag has its start tag's depth.</summary>
    public int Depth { get; private set; }
    public int AttributeCount => _attrs.Count;
    public string AttributeName(int i) => _attrs[i].Name;
    public string AttributeValue(int i) => _attrs[i].Value;

    public string? GetAttribute(string name)
    {
        foreach (var (n, v) in _attrs)
        {
            if (n == name)
            {
                return v;
            }
        }

        return null;
    }

    /// <summary>Move to the next start or end tag. False at the end of the text.</summary>
    public bool Read()
    {
        if (NodeType == Kind.Element && !IsEmptyElement)
        {
            _open++;
        }

        _attrs.Clear();
        IsEmptyElement = false;
        while (true)
        {
            int lt = xml.IndexOf('<', _pos);
            int textEnd = lt < 0 ? xml.Length : lt;
            if (WantText && textEnd > _pos)
            {
                Value = Decode(xml.AsSpan(_pos, textEnd - _pos));
                _pos = textEnd;
                Depth = _open;
                NodeType = Kind.Text;
                return true;
            }
            if (lt < 0) { NodeType = Kind.None; return false; }
            _pos = lt + 1;
            if (Starts("!--")) { Skip("-->"); continue; }
            if (Starts("![CDATA["))
            {
                if (!WantText) { Skip("]]>"); continue; }
                int start = _pos + 8, end = xml.IndexOf("]]>", start, StringComparison.Ordinal);
                if (end < 0)
                {
                    end = xml.Length;
                }

                Value = xml[start..end];
                _pos = Math.Min(end + 3, xml.Length);
                Depth = _open;
                NodeType = Kind.Text;
                return true;
            }
            if (Starts("?")) { Skip("?>"); continue; }
            if (Starts("!")) { SkipDeclaration(); continue; }
            if (Starts("/"))
            {
                _pos++;
                LocalName = Local(Name());
                Skip(">");
                _open--;
                Depth = _open;
                NodeType = Kind.EndElement;
                return true;
            }
            LocalName = Local(Name());
            Depth = _open;
            NodeType = Kind.Element;
            while (true)
            {
                SkipSpace();
                if (_pos >= xml.Length)
                {
                    throw new FormatException("Iodine: An SVG element is not closed.");
                }

                char c = xml[_pos];
                if (c == '>') { _pos++; break; }
                if (c == '/') { IsEmptyElement = true; Skip(">"); break; }
                string attr = Name();
                if (attr.Length == 0)
                {
                    throw new FormatException($"Iodine: Unexpected '{c}' in an SVG element.");
                }

                SkipSpace();
                if (_pos >= xml.Length || xml[_pos] != '=') { _attrs.Add((Local(attr), "")); continue; }
                _pos++;
                SkipSpace();
                char quote = _pos < xml.Length ? xml[_pos] : '\0';
                if (quote is not ('"' or '\''))
                {
                    throw new FormatException("Iodine: An SVG attribute's value is not quoted.");
                }

                int end = xml.IndexOf(quote, _pos + 1);
                if (end < 0)
                {
                    throw new FormatException("Iodine: An SVG attribute's value is not closed.");
                }

                _attrs.Add((Local(attr), Decode(xml.AsSpan(_pos + 1, end - _pos - 1))));
                _pos = end + 1;
            }
            return true;
        }
    }

    bool Starts(string s) => string.CompareOrdinal(xml, _pos, s, 0, s.Length) == 0;

    void Skip(string end)
    {
        int at = xml.IndexOf(end, _pos, StringComparison.Ordinal);
        _pos = at < 0 ? xml.Length : at + end.Length;
    }

    /// <summary>A DOCTYPE or other declaration, with any bracketed internal subset in it.</summary>
    void SkipDeclaration()
    {
        int depth = 0;
        for (; _pos < xml.Length; _pos++)
        {
            char c = xml[_pos];
            if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth--;
            }
            else if (c == '>' && depth <= 0) { _pos++; return; }
        }
    }

    void SkipSpace()
    {
        while (_pos < xml.Length && char.IsWhiteSpace(xml[_pos]))
        {
            _pos++;
        }
    }

    string Name()
    {
        int start = _pos;
        while (_pos < xml.Length && !char.IsWhiteSpace(xml[_pos]) && xml[_pos] is not ('>' or '/' or '='))
        {
            _pos++;
        }

        return xml[start.._pos];
    }

    static string Local(string name)
    {
        int colon = name.IndexOf(':');
        return colon < 0 ? name : name[(colon + 1)..];
    }

    static string Decode(ReadOnlySpan<char> s)
    {
        if (s.IndexOf('&') < 0)
        {
            return s.ToString();
        }

        var sb = new System.Text.StringBuilder(s.Length);
        while (s.Length > 0)
        {
            int amp = s.IndexOf('&');
            if (amp < 0) { sb.Append(s); break; }
            sb.Append(s[..amp]);
            s = s[amp..];
            int semi = s.IndexOf(';');
            if (semi < 0) { sb.Append(s); break; }
            var entity = s[1..semi];
            switch (entity)
            {
                case "amp": sb.Append('&'); break;
                case "lt": sb.Append('<'); break;
                case "gt": sb.Append('>'); break;
                case "quot": sb.Append('"'); break;
                case "apos": sb.Append('\''); break;
                default:
                    if (entity.Length > 1 && entity[0] == '#'
                        && (entity[1] is 'x' or 'X'
                            ? int.TryParse(entity[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code)
                            : int.TryParse(entity[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
                        && code is >= 0 and <= 0x10FFFF)
                    {
                        sb.Append(char.ConvertFromUtf32(code));
                    }
                    else
                    {
                        sb.Append(s[..(semi + 1)]);
                    }

                    break;
            }
            s = s[(semi + 1)..];
        }
        return sb.ToString();
    }
}
