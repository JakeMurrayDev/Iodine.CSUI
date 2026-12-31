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

    /// <summary>Paints a box: the shadows under it, a backdrop blur, its background and border as a quad, then the shadows inside it.</summary>
    /// <param name="scene">The scene to add the primitives to.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The color the box is filled with.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="maskDevice">The content mask the box is clipped to, in device pixels.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered">Whether the box is hovered, so its hover background shows.</param>
    /// <param name="reserve">Whether to add a quad even when it would draw nothing, so it can be restyled in place.</param>
    /// <param name="backdrop">How far to blur what is under the box, in logical pixels; 0 for none.</param>
    /// <param name="shadowed">Whether the shadows under the box are drawn already.</param>
    /// <returns>The quad's index in the scene, <see cref="NoQuad"/> or <see cref="ClippedQuad"/>.</returns>
    public static int PaintBox(Scene scene, in Style s, Rgba background, in Bounds logical, in Bounds maskDevice, float scale, bool hovered, bool reserve, float backdrop, bool shadowed = false)
    {
        var db = logical.Scale(scale);
        if (!s.Shadows.IsNone && !shadowed)
        {
            PaintShadows(scene, in s, in logical, in maskDevice, scale, inset: false);
        }

        if (backdrop > 0)
        {
            scene.InsertBackdrop(new BackdropPrim
            {
                Shape = new QuadPrim { Bounds = db, ContentMask = maskDevice, CornerRadii = CornerCurves.Scaled(s.CornerRadii, scale) },
                Radius = backdrop * scale,
            });
        }
        int index = NoQuad;
        if (reserve || HasQuad(s, background, hovered))
        {
            var q = new QuadPrim { Bounds = db, ContentMask = maskDevice };
            if (!s.BackgroundGradient.IsNone)
            {
                q.Gradient = s.BackgroundGradient.AddTo(scene, db);
            }

            if (s.BorderPaint(out _) == BorderPaint.Sides)
            {
                q.SideColors = scene.AddSideColors(SidesOf(s));
            }

            Fill(ref q, s, background, scale, hovered);
            index = scene.InsertQuad(q);
            if (index < 0)
            {
                index = ClippedQuad;
            }
        }

        if (!s.Shadows.IsNone)
        {
            PaintShadows(scene, in s, in logical, in maskDevice, scale, inset: true);
        }

        return index;
    }

    /// <summary>Paints a box's shadows under it, or those inside it, the last first.</summary>
    internal static void PaintShadows(Scene scene, in Style s, in Bounds logical, in Bounds maskDevice, float scale, bool inset)
    {
        for (int i = s.Shadows.Count - 1; i >= 0; i--)
        {
            var sh = s.Shadows[i];
            if (sh.Inset != inset)
            {
                continue;
            }

            var p = new ShadowPrim { ContentMask = maskDevice, Color = sh.Color, Blur = sh.Blur * scale };
            if (inset)
            {
                p.Bounds = Inner(s, logical).Scale(scale);
                p.CornerRadii = InnerRadii(s).Scale(scale);
                p.SetInset(sh.Offset * scale, sh.Spread * scale);
                var around = scene.Curve;
                scene.Curve = InnerCurve(around, in s, in logical);
                scene.InsertShadow(p);
                scene.Curve = around;
                continue;
            }

            p.Bounds = logical.Scale(scale).Offset(sh.Offset * scale).Dilate(sh.Spread * scale);
            p.CornerRadii = Grown(s.CornerRadii, sh.Spread).Scale(scale);
            scene.InsertShadow(p);
        }
    }

    static SideColors SidesOf(in Style s) =>
        new(s.BorderTopColor ?? s.BorderColor, s.BorderRightColor ?? s.BorderColor, s.BorderBottomColor ?? s.BorderColor, s.BorderLeftColor ?? s.BorderColor);

    /// <summary>The corners of a shape <paramref name="by"/> larger on every side: round ones grow with it, square ones stay square.</summary>
    static Corners Grown(Corners r, float by)
    {
        return new Corners(One(r.TopLeft, by), One(r.TopRight, by), One(r.BottomRight, by), One(r.BottomLeft, by));

        static float One(float r, float by) => r > 0 ? MathF.Max(0, r + by) : 0;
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
        q.Background = default;
        q.BorderColor = o.Color;
        q.BorderWidths = Edges.All(o.Width * scale);
        q.CornerRadii = Grown(radii, grow).Scale(scale);
    }

    /// <summary>Determines whether a box with a style and background draws a quad at all.</summary>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The box's background.</param>
    /// <param name="hovered"><see langword="true"/> if the box is hovered, so its style's hover background, if any, replaces <paramref name="background"/>.</param>
    /// <returns><see langword="true"/> if the box has a visible background, a gradient or a visible border; otherwise, <see langword="false"/>.</returns>
    public static bool HasQuad(in Style s, Rgba background, bool hovered)
    {
        var bg = hovered && s.HoverBackground is Rgba hb ? hb : background;
        return !bg.IsTransparent || !s.BackgroundGradient.IsNone || s.BorderPaint(out _) != BorderPaint.None;
    }

    /// <summary>Changes a painted quad in a finished scene to what its box draws now: its colors, gradient, border and corners.</summary>
    /// <param name="scene">The finished scene the quad is in.</param>
    /// <param name="q">The quad, to give to <see cref="Scene.RestyleQuad"/> after.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="background">The box's background.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered"><see langword="true"/> if the box is hovered, so its style's hover background, if any, replaces <paramref name="background"/>.</param>
    /// <returns>
    /// <see langword="false"/> if the box needs a repaint instead: it was painted with no gradient, or with a border of one
    /// color, and now has a gradient, or a color a side, which the scene has no room for.
    /// </returns>
    public static bool TryRestyle(Scene scene, ref QuadPrim q, in Style s, Rgba background, float scale, bool hovered)
    {
        if (!s.BackgroundGradient.IsNone)
        {
            if (q.Gradient == 0)
            {
                return false;
            }

            s.BackgroundGradient.Change(scene, q.Gradient & ~QuadPrim.GradientCovered, q.Bounds);
        }

        if (s.BorderPaint(out _) == BorderPaint.Sides)
        {
            if (q.SideColors == 0)
            {
                return false;
            }

            scene.ChangeSideColors(q.SideColors, SidesOf(s));
        }
        else if (q.SideColors != 0)
        {
            s.BorderPaint(out var one);
            scene.ChangeSideColors(q.SideColors, new(one, one, one, one));
        }

        Fill(ref q, s, background, scale, hovered);
        return true;
    }

    /// <summary>Sets a painted quad's colors, border and corners again, keeping its bounds, mask, layer, gradient and side colors.</summary>
    /// <param name="q">The quad to fill.</param>
    /// <param name="s">The box's style, with the gradient and side colors it was painted with.</param>
    /// <param name="background">The box's background.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    /// <param name="hovered"><see langword="true"/> if the box is hovered, so its style's hover background, if any, replaces <paramref name="background"/> and the gradient.</param>
    public static void Fill(ref QuadPrim q, in Style s, Rgba background, float scale, bool hovered)
    {
        bool covered = hovered && s.HoverBackground.HasValue;
        q.Background = covered ? s.HoverBackground!.Value : background;
        if (q.Gradient != 0)
        {
            q.Gradient = covered || s.BackgroundGradient.IsNone ? q.Gradient | QuadPrim.GradientCovered : q.Gradient & ~QuadPrim.GradientCovered;
        }

        q.BorderWidths = s.BorderPaint(out var border) != BorderPaint.None ? s.BorderWidths.Scale(scale) : default;
        q.BorderColor = border;
        q.CornerRadii = CornerCurves.Scaled(s.CornerRadii, scale);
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

    /// <summary>
    /// How the corners inside a box's border turn. A side without a border leaves a pill's more room than the pill's own
    /// have, and a continuous corner takes what it has: they are circular then, or whenever that is nearer to the box's own.
    /// </summary>
    /// <param name="curve">How the box's corners turn.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    internal static CornerCurve InnerCurve(CornerCurve curve, in Style s, in Bounds logical)
    {
        if (curve == CornerCurve.Circular || s.CornerRadii.IsZero || s.BorderWidths == default)
        {
            return curve;
        }

        var (outer, inner, within) = (s.CornerRadii, InnerRadii(s), Inner(s, logical));
        float room = MathF.Min(logical.Width, logical.Height) / 2, inside = MathF.Min(within.Width, within.Height) / 2;
        float off = Off(outer.TopLeft, inner.TopLeft) + Off(outer.TopRight, inner.TopRight) + Off(outer.BottomRight, inner.BottomRight) + Off(outer.BottomLeft, inner.BottomLeft);
        return off > 0 ? CornerCurve.Circular : curve;

        float Off(float r, float ir)
        {
            float reach = CornerCurves.ReachOf(r, room);
            return MathF.Min(ir, inside) * (MathF.Abs(CornerCurves.ReachOf(ir, inside) - reach) - (reach - 1));
        }
    }

    /// <summary>Clips what follows to the inside of a box's border, until <see cref="Scene.PopLayer"/>.</summary>
    /// <param name="scene">The scene to clip in.</param>
    /// <param name="s">The box's style.</param>
    /// <param name="logical">The box, in logical pixels.</param>
    /// <param name="inner">What of it to clip to: the inside of its border, or less.</param>
    /// <param name="scale">The number of device pixels per logical pixel.</param>
    internal static void PushClip(Scene scene, in Style s, in Bounds logical, in Bounds inner, float scale)
    {
        var around = scene.Curve;
        scene.Curve = InnerCurve(around, in s, in logical);
        scene.PushClip(inner.Scale(scale), InnerRadii(s).Scale(scale));
        scene.Curve = around;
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
