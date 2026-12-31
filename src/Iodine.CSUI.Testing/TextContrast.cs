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
    public static double Between(Rgba a, Rgba b) => Contrast.Between(a, b);

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"{Ratio:0.00}:1, {Hex(Color)} on {Hex(Background)}: {Node}");

    static string Hex(Rgba c)
    {
        return $"#{Byte(c.R):X2}{Byte(c.G):X2}{Byte(c.B):X2}";

        static int Byte(float v) => (int)MathF.Round(Math.Clamp(v, 0, 1) * 255);
    }

    /// <summary>
    /// Measures the text of a scene drawn several times: with its letters left out, which shows what is behind each, then in
    /// black and in blue, which differ only where a letter shows, and then with each letter in colors that spell its number,
    /// which tell whose a pixel is where letters lie over each other. Blue, and not white, as the renderer draws a bright letter
    /// thicker than a black one, and blue is nearly as dark as black. So a letter under another box, or outside its clip,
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

        Picture behind, black, blue;
        var numbers = new List<Picture>();
        try
        {
            behind = Draw(static _ => default);
            black = Draw(static _ => new Rgba(0, 0, 0, 1));
            blue = Draw(static _ => new Rgba(0, 0, 1, 1));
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
            var none = black.Color(pixel);
            float lit = (blue.Color(pixel).B - none.B) / 2;
            int number = 0;
            for (int i = 0; i < numbers.Count; i++)
            {
                var here = numbers[i].Color(pixel);
                int bits = (here.R - none.R > lit ? 1 : 0) | (here.G - none.G > lit ? 2 : 0) | (here.B - none.B > lit ? 4 : 0);
                number |= bits << (3 * i);
            }

            return number;
        }

        var nodes = new List<(AccessNode Node, Bounds Box)>();
        Place(tree.Root, nodes);
        var worst = new Dictionary<AccessNode, TextContrast>();
        for (int i = 0; i < letters.Count; i++)
        {
            int number = i + 1;
            if (Letter(in scene.SpriteAt(letters[i].Sprite), scene, letters[i].Color, behind, black, blue, pixel => NumberAt(pixel) == number) is not { } found)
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

    /// <summary>The least contrast among the pixels a letter covers at least a third of, or null if it doesn't show.</summary>
    static (int Pixel, Rgba Color, Rgba Behind, double Ratio)? Letter(in SpritePrim sprite, Scene scene, Rgba color, Picture behind, Picture black, Picture blue, Func<int, bool> isOnTop)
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

        float alpha = color.A * layer.Opacity, third = layer.Opacity / 3;
        (int Pixel, Rgba Color, Rgba Behind, double Ratio)? least = null, veiled = null;
        float clearest = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int pixel = y * behind.Width + x;
                Rgba none = black.Color(pixel), seen = behind.Color(pixel);
                float cover = blue.Color(pixel).B - none.B;
                if (cover < third || !isOnTop(pixel))
                {
                    continue;
                }

                var beneath = new Rgba(Share(seen.R - none.R), Share(seen.G - none.G), Share(seen.B - none.B), 1);
                if (Near(beneath, seen, Rounding * layer.Opacity / cover))
                {
                    var here = Over(pixel, seen);
                    least = least is { } before && before.Ratio <= here.Ratio ? before : here;
                }
                else if (cover > clearest)
                {
                    (clearest, veiled) = (cover, Over(pixel, beneath));
                }

                float Share(float taken) => Math.Clamp(taken / cover, 0, 1);
            }
        }

        return least is null || veiled is { } v && v.Ratio < least.Value.Ratio ? veiled : least;

        (int, Rgba, Rgba, double Ratio) Over(int pixel, Rgba ground)
        {
            var ink = new Rgba(Mix(color.R, ground.R), Mix(color.G, ground.G), Mix(color.B, ground.B), 1);
            return (pixel, ink, ground, Between(ink, ground));
        }

        float Mix(float ink, float ground) => ground + (ink - ground) * alpha;

        static bool Near(Rgba a, Rgba b, float off) => MathF.Abs(a.R - b.R) <= off && MathF.Abs(a.G - b.G) <= off && MathF.Abs(a.B - b.B) <= off;
    }

    /// <summary>
    /// How far a color worked out from three pictures, each rounded to 256 steps, can be from the one drawn where a letter covers
    /// a pixel whole. Where it covers half of one it can be twice as far, which takes in how much thicker a blue letter is.
    /// </summary>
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
