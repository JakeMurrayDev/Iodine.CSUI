using System.Numerics;

namespace Iodine.CSUI.Testing;

/// <summary>Represents how well a node's text stands out from what is drawn behind it, where it stands out least.</summary>
/// <param name="Node">The accessibility node the text is in: a label, a button, a field.</param>
/// <param name="Color">The text's color as drawn there, over what is behind it.</param>
/// <param name="Background">The color behind it.</param>
/// <param name="Ratio">The contrast between them, as <see cref="Between"/> gives it.</param>
public readonly record struct TextContrast(AccessNode Node, Rgba Color, Rgba Background, double Ratio)
{
    /// <summary>Returns the contrast between two opaque colors, as WCAG 2 defines it.</summary>
    /// <param name="a">One color.</param>
    /// <param name="b">The other.</param>
    /// <returns>The ratio: 1 for the same color, up to 21 for black on white.</returns>
    public static double Between(Rgba a, Rgba b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static double Luminance(Rgba c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    static double Linear(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"{Ratio:0.00}:1, {Hex(Color)} on {Hex(Background)}: {Node}");

    static string Hex(Rgba c) => $"#{(int)MathF.Round(c.R * 255):X2}{(int)MathF.Round(c.G * 255):X2}{(int)MathF.Round(c.B * 255):X2}";

    /// <summary>
    /// Measures the text of a scene drawn three times: with its letters left out, which shows what is behind each, then in
    /// black and in white, which differ only where a letter shows. So a letter under another box, or outside its clip, counts
    /// for nothing, and one the color of what is behind it counts as the 1:1 it is.
    /// </summary>
    internal static List<TextContrast> Measure(AccessTree tree, Scene scene, Func<Picture> draw)
    {
        var letters = new List<(int Sprite, Rgba Color)>();
        for (int i = 0; i < scene.SpriteCount; i++)
        {
            ref readonly var sprite = ref scene.SpriteAt(i);
            if (sprite.Texture == 0 && sprite.Color.A > 0)
            {
                letters.Add((i, sprite.Color));
            }
        }

        if (letters.Count == 0)
        {
            return [];
        }

        Picture behind, black, white;
        try
        {
            behind = Draw(default);
            black = Draw(new Rgba(0, 0, 0, 1));
            white = Draw(new Rgba(1, 1, 1, 1));
        }
        finally
        {
            foreach (var (sprite, color) in letters)
            {
                scene.RecolorSprites(sprite, 1, color);
            }
        }

        Picture Draw(Rgba color)
        {
            foreach (var (sprite, _) in letters)
            {
                scene.RecolorSprites(sprite, 1, color);
            }

            return draw();
        }

        var nodes = new List<(AccessNode Node, Bounds Box)>();
        Place(tree.Root, nodes);
        var worst = new Dictionary<AccessNode, TextContrast>();
        foreach (var (sprite, color) in letters)
        {
            if (Letter(in scene.SpriteAt(sprite), scene, color, behind, black, white) is not { } found)
            {
                continue;
            }

            var at = new Point((found.Pixel % behind.Width + 0.5f) / behind.Scale, (found.Pixel / behind.Width + 0.5f) / behind.Scale);
            var node = nodes.FindLast(n => n.Box.Contains(at)).Node ?? tree.Root;
            if (!worst.TryGetValue(node, out var before) || found.Ratio < before.Ratio)
            {
                worst[node] = new TextContrast(node, found.Color, found.Behind, found.Ratio);
            }
        }

        return [.. nodes.Where(n => worst.ContainsKey(n.Node)).Select(n => worst[n.Node])];
    }

    /// <summary>The least contrast among the pixels a letter covers at least half of, or null if it doesn't show.</summary>
    static (int Pixel, Rgba Color, Rgba Behind, double Ratio)? Letter(in SpritePrim sprite, Scene scene, Rgba color, Picture behind, Picture black, Picture white)
    {
        ref readonly var layer = ref scene.Layers[sprite.Layer];
        if (layer.Opacity < 0.05f)
        {
            return null;
        }

        var (b, m) = (sprite.Bounds, layer.Transform);
        var p0 = Vector2.Transform(new Vector2(b.X, b.Y), m);
        var p1 = Vector2.Transform(new Vector2(b.Right, b.Y), m);
        var p2 = Vector2.Transform(new Vector2(b.X, b.Bottom), m);
        var p3 = Vector2.Transform(new Vector2(b.Right, b.Bottom), m);
        var min = Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3));
        var max = Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3));
        int left = Math.Max(0, (int)min.X), top = Math.Max(0, (int)min.Y);
        int right = Math.Min(behind.Width, (int)MathF.Ceiling(max.X)), bottom = Math.Min(behind.Height, (int)MathF.Ceiling(max.Y));

        float alpha = color.A * layer.Opacity, half = layer.Opacity / 2;
        (int, Rgba, Rgba, double)? least = null;
        double ratio = double.PositiveInfinity;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int pixel = y * behind.Width + x;
                if (white.Color(pixel).G - black.Color(pixel).G < half)
                {
                    continue;
                }

                var ground = behind.Color(pixel);
                var ink = new Rgba(Over(color.R, ground.R), Over(color.G, ground.G), Over(color.B, ground.B), 1);
                double here = Between(ink, ground);
                if (here < ratio)
                {
                    (ratio, least) = (here, (pixel, ink, ground, here));
                }
            }
        }

        return least;

        float Over(float ink, float ground) => ground + (ink - ground) * alpha;
    }

    /// <summary>Lists the nodes and where each is drawn, in the order they are: the last one at a point is the one on top there.</summary>
    static void Place(AccessNode node, List<(AccessNode, Bounds)> into)
    {
        if (node.Node.IsAlive)
        {
            var size = node.Node.Layout;
            Point a = node.Node.ToWindow(Point.Zero), b = node.Node.ToWindow(new Point(size.Width, 0));
            Point c = node.Node.ToWindow(new Point(0, size.Height)), d = node.Node.ToWindow(new Point(size.Width, size.Height));
            float x = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)), y = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
            float right = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X)), bottom = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
            into.Add((node, new Bounds(x, y, right - x, bottom - y)));
        }

        foreach (var child in node.Children)
        {
            Place(child, into);
        }
    }
}
