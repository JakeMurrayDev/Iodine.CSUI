namespace Iodine.CSUI;

/// <summary>Turns a styled box into scene primitives. Shared so both prototypes paint identically.</summary>
public static class Painter
{
    /// <summary><see cref="PaintBox(Scene, in Style, Rgba, in Bounds, in Bounds, float, bool, bool)"/> drew no quad: there was nothing to fill or stroke.</summary>
    public const int NoQuad = -1;
    /// <summary>The box's quad fell entirely outside its content mask.</summary>
    public const int ClippedQuad = -2;

    public static void PaintBox(Scene scene, in Style s, in Bounds logical, in Bounds maskDevice, float scale, bool hovered) =>
        PaintBox(scene, s, s.Background, logical, maskDevice, scale, hovered);

    /// <summary>
    /// Paint with <paramref name="background"/> in place of the style's own (a node-level override).
    /// With <paramref name="reserve"/>, a box with nothing to draw still gets a (transparent) quad, so a
    /// later colour change can restyle it in place. Returns the quad's index in the scene,
    /// <see cref="NoQuad"/> or <see cref="ClippedQuad"/>.
    /// </summary>
    public static int PaintBox(Scene scene, in Style s, Rgba background, in Bounds logical, in Bounds maskDevice, float scale, bool hovered, bool reserve = false)
    {
        var db = logical.Scale(scale);
        if (s.Shadow is BoxShadow sh)
        {
            scene.InsertShadow(new ShadowPrim
            {
                Bounds = db.Offset(sh.Offset * scale).Dilate(sh.Spread * scale),
                ContentMask = maskDevice,
                CornerRadii = s.CornerRadii.Scale(scale),
                Color = sh.Color,
                Blur = sh.Blur * scale,
            });
        }
        if (!reserve && !HasQuad(s, background, hovered))
        {
            return NoQuad;
        }

        var q = new QuadPrim { Bounds = db, ContentMask = maskDevice };
        Fill(ref q, s, background, scale, hovered);
        if (!s.BackgroundGradient.IsNone && !(hovered && s.HoverBackground.HasValue))
        {
            q.Gradient = s.BackgroundGradient.AddTo(scene, db);
        }

        int index = scene.InsertQuad(q);
        return index < 0 ? ClippedQuad : index;
    }

    /// <summary>
    /// An outline around the box at <paramref name="logical"/>, as a quad drawing only its border; returns its index
    /// as <see cref="PaintBox"/> does. Drawn even when clear, so it can be shown later by <see cref="FillOutline"/>.
    /// </summary>
    public static int PaintOutline(Scene scene, in Outline o, Corners radii, in Bounds logical, in Bounds maskDevice, float scale)
    {
        float grow = o.Offset + o.Width;
        var q = new QuadPrim { Bounds = logical.Dilate(grow).Scale(scale), ContentMask = maskDevice };
        FillOutline(ref q, o, radii, scale);
        int index = scene.InsertQuad(q);
        return index < 0 ? ClippedQuad : index;
    }

    /// <summary>Recompute an outline quad's colour, width and corners, keeping its bounds (so not its width or offset).</summary>
    public static void FillOutline(ref QuadPrim q, in Outline o, Corners radii, float scale)
    {
        // Its corners follow the box's, grown by how far out it reaches; square ones stay square.
        float grow = o.Offset + o.Width;
        static float Round(float r, float grow) => r > 0 ? MathF.Max(0, r + grow) : 0;
        q.Background = default;
        q.BorderColor = o.Color;
        q.BorderWidths = Edges.All(o.Width * scale);
        q.CornerRadii = new Corners(Round(radii.TopLeft, grow), Round(radii.TopRight, grow), Round(radii.BottomRight, grow), Round(radii.BottomLeft, grow)).Scale(scale);
    }

    /// <summary>Whether a box with this style and background draws a quad at all.</summary>
    public static bool HasQuad(in Style s, Rgba background, bool hovered)
    {
        var bg = hovered && s.HoverBackground is Rgba hb ? hb : background;
        return !bg.IsTransparent || !s.BackgroundGradient.IsNone || (!s.BorderWidths.IsZero && !s.BorderColor.IsTransparent);
    }

    /// <summary>
    /// Recompute a painted quad's colours, border and corners, keeping its bounds, mask, layer and gradient.
    /// (A gradient that changes, or a hover over one, needs a repaint.)
    /// </summary>
    public static void Fill(ref QuadPrim q, in Style s, Rgba background, float scale, bool hovered)
    {
        bool border = !s.BorderWidths.IsZero && !s.BorderColor.IsTransparent;
        q.Background = hovered && s.HoverBackground is Rgba hb ? hb : background;
        q.BorderColor = s.BorderColor;
        q.BorderWidths = border ? s.BorderWidths.Scale(scale) : default;
        q.CornerRadii = s.CornerRadii.Scale(scale);
    }

    /// <summary>The box inside the border: what a clipping box's content is clipped to (logical px).</summary>
    public static Bounds Inner(in Style s, in Bounds logical)
    {
        var b = s.BorderWidths;
        return new Bounds(logical.X + b.Left, logical.Y + b.Top, logical.Width - b.Horizontal, logical.Height - b.Vertical);
    }

    /// <summary>
    /// The corners of the box inside the border (logical px): each outer radius less the thicker of the two
    /// borders meeting there, as the border's inner edge is drawn.
    /// </summary>
    public static Corners InnerRadii(in Style s)
    {
        var r = s.CornerRadii;
        var b = s.BorderWidths;
        return new Corners(
            MathF.Max(0, r.TopLeft - MathF.Max(b.Top, b.Left)), MathF.Max(0, r.TopRight - MathF.Max(b.Top, b.Right)),
            MathF.Max(0, r.BottomRight - MathF.Max(b.Bottom, b.Right)), MathF.Max(0, r.BottomLeft - MathF.Max(b.Bottom, b.Left)));
    }

    /// <summary>The content mask children of a clipping box should use (device px).</summary>
    public static Bounds ChildMask(in Style s, in Bounds logical, in Bounds parentMaskDevice, float scale)
    {
        if (!s.ClipsContent)
        {
            return parentMaskDevice;
        }

        return Inner(s, logical).Scale(scale).Intersect(parentMaskDevice);
    }
}
