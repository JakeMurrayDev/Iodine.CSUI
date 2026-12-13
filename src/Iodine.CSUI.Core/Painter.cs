namespace Iodine.CSUI;

/// <summary>Provides methods that turn a styled box into scene primitives.</summary>
/// <remarks>Every UI model paints through these methods, so the same box paints the same pixels in each.</remarks>
internal static class Painter
{
    /// <summary>Represents the result of a paint that drew no quad, because the box had nothing to fill or stroke.</summary>
    public const int NoQuad = -1;

    /// <summary>Represents the result of a paint whose quad fell entirely outside its content mask.</summary>
    public const int ClippedQuad = -2;

    /// <summary>Paints a box with its style's own background.</summary>
    /// <param name="scene">The scene to add the box's shadow and quad to.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="maskDevice">The content mask the box is clipped to, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered"><see langword="true"/> to paint the style's hover background, if it has one.</param>
    public static void PaintBox(Scene scene, in Style s, in Bounds logical, in Bounds maskDevice, float scale, bool hovered) =>
        PaintBox(scene, s, s.Background, logical, maskDevice, scale, hovered);

    /// <summary>Paints a box with a background in place of its style's own.</summary>
    /// <param name="scene">The scene to add the box's shadow and quad to.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The background to fill the box with, such as one set on the node rather than in its style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="maskDevice">The content mask the box is clipped to, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered"><see langword="true"/> to paint the style's hover background, if it has one, in place of <paramref name="background"/>.</param>
    /// <param name="reserve"><see langword="true"/> to give a box with nothing to draw a transparent quad anyway, so a later color change can restyle it in place.</param>
    /// <returns>The quad's index in the scene, <see cref="NoQuad"/> or <see cref="ClippedQuad"/>.</returns>
    public static int PaintBox(Scene scene, in Style s, Rgba background, in Bounds logical, in Bounds maskDevice, float scale, bool hovered, bool reserve = false)
        => PaintBox(scene, in s, background, in logical, in maskDevice, scale, hovered, reserve, backdrop: 0);

    /// <summary>Paints a box: its shadow, a backdrop blur, then its background and border as a quad.</summary>
    /// <param name="scene">The scene to add the primitives to.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The color the box is filled with.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="maskDevice">The content mask the box is clipped to, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered">Whether the box is hovered, so its hover background shows.</param>
    /// <param name="reserve">Whether to add a quad even when it would draw nothing, so it can be restyled in place.</param>
    /// <param name="backdrop">How far to blur what is under the box, in logical pixels; 0 for none.</param>
    /// <returns>The quad's index in the scene, <see cref="NoQuad"/> or <see cref="ClippedQuad"/>.</returns>
    public static int PaintBox(Scene scene, in Style s, Rgba background, in Bounds logical, in Bounds maskDevice, float scale, bool hovered, bool reserve, float backdrop)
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

        if (backdrop > 0)
        {
            scene.InsertBackdrop(new BackdropPrim
            {
                Shape = new QuadPrim { Bounds = db, ContentMask = maskDevice, CornerRadii = s.CornerRadii.Scale(scale) },
                Radius = backdrop * scale,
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

    /// <summary>Paints an outline around a box, as a quad that draws only its border.</summary>
    /// <param name="scene">The scene to add the outline's quad to.</param>
    /// <param name="o">The outline's width, offset and color.</param>
    /// <param name="radii">The box's corner radii, in logical pixels.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="maskDevice">The content mask the outline is clipped to, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <returns>The quad's index in the scene, or <see cref="ClippedQuad"/>.</returns>
    /// <remarks>The quad is drawn even when the outline is clear, so <see cref="FillOutline"/> can show it later in place.</remarks>
    public static int PaintOutline(Scene scene, in Outline o, Corners radii, in Bounds logical, in Bounds maskDevice, float scale)
    {
        float grow = o.Offset + o.Width;
        var q = new QuadPrim { Bounds = logical.Dilate(grow).Scale(scale), ContentMask = maskDevice };
        FillOutline(ref q, o, radii, scale);
        int index = scene.InsertQuad(q);
        return index < 0 ? ClippedQuad : index;
    }

    /// <summary>Sets an outline quad's color, border width and corners again, keeping its bounds.</summary>
    /// <param name="q">The outline's quad, as <see cref="PaintOutline"/> painted it.</param>
    /// <param name="o">The outline's width, offset and color.</param>
    /// <param name="radii">The box's corner radii, in logical pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <remarks>
    /// The quad keeps its bounds, so a change of the outline's width or offset needs a repaint. Its corners follow the
    /// box's, grown by how far out the outline reaches; square ones stay square.
    /// </remarks>
    public static void FillOutline(ref QuadPrim q, in Outline o, Corners radii, float scale)
    {
        float grow = o.Offset + o.Width;
        static float Round(float r, float grow) => r > 0 ? MathF.Max(0, r + grow) : 0;
        q.Background = default;
        q.BorderColor = o.Color;
        q.BorderWidths = Edges.All(o.Width * scale);
        q.CornerRadii = new Corners(Round(radii.TopLeft, grow), Round(radii.TopRight, grow), Round(radii.BottomRight, grow), Round(radii.BottomLeft, grow)).Scale(scale);
    }

    /// <summary>Determines whether a box with a style and background draws a quad at all.</summary>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The box's background.</param>
    /// <param name="hovered"><see langword="true"/> if the box is hovered, so its style's hover background, if any, replaces <paramref name="background"/>.</param>
    /// <returns><see langword="true"/> if the box has a visible background, a gradient or a visible border; otherwise, <see langword="false"/>.</returns>
    public static bool HasQuad(in Style s, Rgba background, bool hovered)
    {
        var bg = hovered && s.HoverBackground is Rgba hb ? hb : background;
        return !bg.IsTransparent || !s.BackgroundGradient.IsNone || (!s.BorderWidths.IsZero && !s.BorderColor.IsTransparent);
    }

    /// <summary>Sets a painted quad's colors, border and corners again, keeping its bounds, mask, layer and gradient.</summary>
    /// <param name="q">The quad to fill.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The box's background.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered"><see langword="true"/> if the box is hovered, so its style's hover background, if any, replaces <paramref name="background"/>.</param>
    /// <remarks>A gradient that changes, or a hover over one, needs a repaint.</remarks>
    public static void Fill(ref QuadPrim q, in Style s, Rgba background, float scale, bool hovered)
    {
        bool border = !s.BorderWidths.IsZero && !s.BorderColor.IsTransparent;
        q.Background = hovered && s.HoverBackground is Rgba hb ? hb : background;
        q.BorderColor = s.BorderColor;
        q.BorderWidths = border ? s.BorderWidths.Scale(scale) : default;
        q.CornerRadii = s.CornerRadii.Scale(scale);
    }

    /// <summary>Computes the box inside a box's border, which a clipping box's content is clipped to.</summary>
    /// <param name="s">The box's style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <returns>The box inside the border, in logical pixels.</returns>
    public static Bounds Inner(in Style s, in Bounds logical)
    {
        var b = s.BorderWidths;
        return new Bounds(logical.X + b.Left, logical.Y + b.Top, logical.Width - b.Horizontal, logical.Height - b.Vertical);
    }

    /// <summary>Computes the corner radii of the box inside a box's border.</summary>
    /// <param name="s">The box's style.</param>
    /// <returns>Each outer radius less the thicker of the two borders meeting there, in logical pixels, as the border's inner edge is drawn.</returns>
    public static Corners InnerRadii(in Style s)
    {
        var r = s.CornerRadii;
        var b = s.BorderWidths;
        return new Corners(
            MathF.Max(0, r.TopLeft - MathF.Max(b.Top, b.Left)), MathF.Max(0, r.TopRight - MathF.Max(b.Top, b.Right)),
            MathF.Max(0, r.BottomRight - MathF.Max(b.Bottom, b.Right)), MathF.Max(0, r.BottomLeft - MathF.Max(b.Bottom, b.Left)));
    }

    /// <summary>Computes the content mask a box's children are clipped to.</summary>
    /// <param name="s">The box's style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="parentMaskDevice">The box's own content mask, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <returns>The area inside the border, within <paramref name="parentMaskDevice"/>, for a box that clips its content; otherwise, <paramref name="parentMaskDevice"/>. In device pixels.</returns>
    public static Bounds ChildMask(in Style s, in Bounds logical, in Bounds parentMaskDevice, float scale)
    {
        if (!s.ClipsContent)
        {
            return parentMaskDevice;
        }

        return Inner(s, logical).Scale(scale).Intersect(parentMaskDevice);
    }
}
