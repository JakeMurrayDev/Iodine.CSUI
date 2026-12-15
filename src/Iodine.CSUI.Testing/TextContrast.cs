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
    /// Measures the text of a scene drawn several times: with its letters left out, which shows what is behind each, then in
    /// black and in white, which differ only where a letter shows, and then with each letter in colors that spell its number,
    /// which tell whose a pixel is where letters lie over each other. So a letter under another box, or outside its clip,
    /// counts for nothing, and one the color of what is behind it counts as the 1:1 it is. Under a shadow or a dimming, the
    /// letter and what is behind it are compared as they are beneath it, worked out where the letter covers most.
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
        var numbers = new List<Picture>();
        try
        {
            behind = Draw(static _ => default);
            black = Draw(static _ => new Rgba(0, 0, 0, 1));
            white = Draw(static _ => new Rgba(1, 1, 1, 1));
            for (int bit = 0; letters.Count >> bit != 0; bit += 3)
            {
                int from = bit;
                numbers.Add(Draw(number => new Rgba(number >> from & 1, number >> (from + 1) & 1, number >> (from + 2) & 1, 1)));
            }
        }
        finally
        {
            foreach (var (sprite, color) in letters)
            {
                scene.RecolorSprites(sprite, 1, color);
            }
        }

        Picture Draw(Func<int, Rgba> colorOf)
        {
            for (int i = 0; i < letters.Count; i++)
            {
                scene.RecolorSprites(letters[i].Sprite, 1, colorOf(i + 1));
            }

            return draw();
        }

        int NumberAt(int pixel)
        {
            Rgba none = black.Color(pixel), all = white.Color(pixel);
            int number = 0;
            for (int i = 0; i < numbers.Count; i++)
            {
                var here = numbers[i].Color(pixel);
                int bits = (Lit(here.R, none.R, all.R) ? 1 : 0) | (Lit(here.G, none.G, all.G) ? 2 : 0) | (Lit(here.B, none.B, all.B) ? 4 : 0);
                number |= bits << (3 * i);
            }

            return number;

            static bool Lit(float here, float none, float all) => here - none > (all - none) / 2;
        }

        var nodes = new List<(AccessNode Node, Bounds Box)>();
        Place(tree.Root, nodes);
        var worst = new Dictionary<AccessNode, TextContrast>();
        for (int i = 0; i < letters.Count; i++)
        {
            int number = i + 1;
            if (Letter(in scene.SpriteAt(letters[i].Sprite), scene, letters[i].Color, behind, black, white, pixel => NumberAt(pixel) == number) is not { } found)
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
    static (int Pixel, Rgba Color, Rgba Behind, double Ratio)? Letter(in SpritePrim sprite, Scene scene, Rgba color, Picture behind, Picture black, Picture white, Func<int, bool> isOnTop)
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
        (int Pixel, Rgba Color, Rgba Behind, double Ratio)? least = null, veiled = null;
        float clearest = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int pixel = y * behind.Width + x;
                Rgba none = black.Color(pixel), all = white.Color(pixel), seen = behind.Color(pixel);
                float cover = all.G - none.G;
                if (cover < half || !isOnTop(pixel))
                {
                    continue;
                }

                var beneath = new Rgba(Share(seen.R, none.R, all.R), Share(seen.G, none.G, all.G), Share(seen.B, none.B, all.B), 1);
                if (Near(beneath, seen))
                {
                    var here = Over(pixel, seen);
                    least = least is { } before && before.Ratio <= here.Ratio ? before : here;
                }
                else if (cover > clearest)
                {
                    (clearest, veiled) = (cover, Over(pixel, beneath));
                }
            }
        }

        return least is null || veiled is { } v && v.Ratio < least.Value.Ratio ? veiled : least;

        (int, Rgba, Rgba, double Ratio) Over(int pixel, Rgba ground)
        {
            var ink = new Rgba(Mix(color.R, ground.R), Mix(color.G, ground.G), Mix(color.B, ground.B), 1);
            return (pixel, ink, ground, Between(ink, ground));
        }

        float Mix(float ink, float ground) => ground + (ink - ground) * alpha;

        static bool Near(Rgba a, Rgba b) => MathF.Abs(a.R - b.R) <= Rounding && MathF.Abs(a.G - b.G) <= Rounding && MathF.Abs(a.B - b.B) <= Rounding;

        static float Share(float seen, float none, float all) => all > none ? Math.Clamp((seen - none) / (all - none), 0, 1) : seen;
    }

    /// <summary>How far a color worked out from three pictures, each rounded to 256 steps, can be from the one drawn.</summary>
    const float Rounding = 5 / 255f;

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
