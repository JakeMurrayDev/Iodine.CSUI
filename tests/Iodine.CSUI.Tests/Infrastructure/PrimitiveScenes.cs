using System.Numerics;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Scenes of random primitives of every kind, the same each time for a seed: on pixel edges and between them, larger
/// and smaller than their corners and borders, inside masks, rounded clips and layers that fade, move, scale, mirror
/// and turn them. With continuous corners, about half of what each group holds has them. With wide colors, about two in
/// three are beyond sRGB's, up to 8 times as bright as white.
/// </summary>
internal static class PrimitiveScenes
{
    public static readonly Size Viewport = new(640, 480);

    static readonly VectorPath s_star = VectorPath.Parse("M50 0 L61 35 L98 35 L68 57 L79 91 L50 70 L21 91 L32 57 L2 35 L39 35 Z");

    /// <summary>The numbers of a seed, and what the colors made of them may be.</summary>
    sealed class Dice(int seed, bool wide) : Random(seed)
    {
        public bool Wide => wide;
    }

    public static void Fill(Scene scene, TextSystem text, int seed, bool curves = false, bool wide = false)
    {
        var random = new Dice(seed, wide);
        ImageData[] pictures = wide ? [Picture(random), Photo(random)] : [Picture(random)];
        scene.Begin(Viewport);
        for (int group = 0; group < 14; group++)
        {
            scene.Curve = curves && group % 3 != 0 ? CornerCurve.Continuous : CornerCurve.Circular;
            int open = 0;
            while (open < 3 && random.Next(3) != 0)
            {
                if (random.Next(2) == 0)
                {
                    scene.PushClip(Box(random, 60, 420), Radii(random));
                }
                else
                {
                    scene.PushLayer(Placed(random), random.Next(3) == 0 ? random.NextSingle() : 1);
                }

                open++;
            }

            for (int i = 0; i < 9; i++)
            {
                if (curves && i == 5)
                {
                    scene.Curve = group % 2 == 0 ? CornerCurve.Continuous : CornerCurve.Circular;
                }

                Insert(scene, text, pictures[pictures.Length > 1 ? random.Next(2) : 0], random);
            }

            for (; open > 0; open--)
            {
                scene.PopLayer();
            }
        }

        scene.Finish();
    }

    /// <summary>
    /// Glass over a page: pieces alone, rows of like ones that touch or stand apart, and groups of any, in every look,
    /// clipped, faded, moved, stretched, mirrored and turned.
    /// </summary>
    public static void FillGlass(Scene scene, TextSystem text, int seed, bool curves)
    {
        var random = new Dice(seed, wide: false);
        scene.Begin(Viewport);
        scene.Curve = curves ? CornerCurve.Continuous : CornerCurve.Circular;
        var all = new Bounds(Point.Zero, Viewport);
        scene.InsertQuad(new QuadPrim { Bounds = all, ContentMask = all, Background = Color(random), Gradient = Gradient(scene, random) });
        for (int i = 0; i < 6; i++)
        {
            var mask = random.Next(4) == 0 ? Box(random, 80, 500) : all;
            var look = (GlassLook)random.Next(16);
            float scale = 1 + random.Next(3);
            text.Paint(scene, text.ShapeUncached("Quick 123 waltz " + random.Next(100), random.Next(9, 40)), new Point(Along(random, Viewport.Width), Along(random, Viewport.Height)), Color(random), all, 1);
            scene.InsertQuad(Quad(scene, random, all));
            bool moved = random.Next(2) == 0, grouped = random.Next(3) != 0;
            if (moved)
            {
                scene.PushLayer(Placed(random), random.Next(3) == 0 ? random.NextSingle() : 1);
            }

            if (grouped)
            {
                scene.BeginGlassGroup(random.Next(3) * 12);
            }

            var row = Box(random, 20, 200);
            float left = row.Origin.X;
            var radii = Corners.All(random.Next(60));
            bool alike = random.Next(3) != 0;
            for (int n = grouped ? 1 + random.Next(4) : 1; n > 0; n--)
            {
                var at = alike ? new Bounds(left, row.Origin.Y, row.Height + random.Next(60), row.Height) : Box(random, 8, 260);
                scene.InsertGlass(new GlassPrim
                {
                    Shape = new QuadPrim { Bounds = at, ContentMask = mask, CornerRadii = alike ? radii : Radii(random) },
                    Tint = random.Next(3) == 0 ? Color(random) : Rgba.Transparent,
                    Look = look,
                    Scale = scale,
                    Glow = random.Next(5) == 0 ? (new Point(at.Origin.X + 20, at.Origin.Y + 9), random.NextSingle()) : default,
                }, 42 * scale);
                left = at.Origin.X + at.Width + random.Next(3) * 20 + random.NextSingle();
            }

            if (grouped)
            {
                scene.EndGlassGroup();
            }

            if (moved)
            {
                scene.PopLayer();
            }
        }

        scene.Finish();
    }

    static void Insert(Scene scene, TextSystem text, ImageData picture, Random random)
    {
        var mask = random.Next(3) == 0 ? Box(random, 80, 500) : new Bounds(Point.Zero, Viewport);
        var at = new Point(Along(random, Viewport.Width), Along(random, Viewport.Height));
        switch (random.Next(12))
        {
            case 0:
                scene.InsertShadow(new ShadowPrim { Bounds = Box(random, 20, 200), ContentMask = mask, CornerRadii = Radii(random), Color = Color(random), Blur = random.Next(24) });
                break;
            case 1:
                scene.InsertLine([at, new Point(at.X + 90, at.Y + 40), new Point(at.X + 130, at.Y - 60)], Point.Zero, 1, random.Next(1, 12), Color(random), mask);
                break;
            case 2:
                scene.InsertArea([at, new Point(at.X + 60, at.Y + 30), new Point(at.X + 120, at.Y - 40)], at.Y + 50, Point.Zero, 1, Color(random), mask);
                break;
            case 3 or 4:
                text.Paint(scene, text.ShapeUncached("Quick 123 waltz " + random.Next(100), random.Next(9, 40)), at, Color(random), mask, 1);
                break;
            case 5:
                text.Paths.Paint(scene, s_star, Matrix3x2.CreateScale(0.4f + random.NextSingle()) * Matrix3x2.CreateTranslation(at.X, at.Y), Color(random), mask,
                    gradient: random.Next(2) == 0 ? Gradient(scene, random) : 0);
                break;
            case 6:
                var slot = text.Images.Place(picture);
                var image = new SpritePrim { Bounds = Box(random, 8, 220), ContentMask = mask, Color = picture.SpriteColor(random.NextSingle()), Texture = (uint)slot.Page };
                image.SetUv(slot.X, slot.Y, slot.Width, slot.Height);
                scene.InsertImage(image);
                break;
            default:
                scene.InsertQuad(Quad(scene, random, mask));
                break;
        }
    }

    static QuadPrim Quad(Scene scene, Random random, in Bounds mask)
    {
        float Side() => random.Next(2) == 0 ? 0 : random.NextSingle() * 9;
        uint gradient = random.Next(5) == 0 ? Gradient(scene, random) : 0;
        return new QuadPrim
        {
            Bounds = Box(random, 1, 320),
            ContentMask = mask,
            Background = random.Next(8) == 0 ? Rgba.Transparent : Color(random),
            BorderColor = Color(random),
            BorderWidths = random.Next(3) switch { 0 => new Edges(Side(), Side(), Side(), Side()), 1 => new Edges(2, 2, 2, 2), _ => Edges.Zero },
            CornerRadii = Radii(random),
            Gradient = gradient != 0 && random.Next(4) == 0 ? gradient | QuadPrim.GradientCovered : gradient,
            SideColors = random.Next(6) == 0 ? scene.AddSideColors(new SideColors(Color(random), Color(random), Color(random), Color(random))) : 0,
        };
    }

    static uint Gradient(Scene scene, Random random)
    {
        var g = new GradientPrim { Kind = (uint)random.Next(2), Spread = (uint)random.Next(3), X0 = 100, Y0 = 80, X1 = 260, Y1 = 200 };
        g.SetInverse(Matrix3x2.Identity);
        return scene.AddGradient(g, [new GradientStop(Color(random), 0), new GradientStop(Color(random), 0.4f), new GradientStop(Color(random), 1)]);
    }

    static Matrix3x2 Placed(Random random) => random.Next(6) switch
    {
        0 => Matrix3x2.CreateTranslation(random.Next(-40, 40), random.Next(-40, 40)),
        1 => Matrix3x2.CreateTranslation(random.NextSingle() * 40, random.NextSingle() * 40),
        2 => Matrix3x2.CreateScale(0.3f + random.NextSingle() * 2),
        3 => Matrix3x2.CreateScale(0.4f + random.NextSingle(), 0.4f + random.NextSingle() * 2),
        4 => Matrix3x2.CreateScale(-1, 1, new Vector2(Viewport.Width / 2, 0)),
        _ => Matrix3x2.CreateRotation(random.NextSingle() * 6, new Vector2(Viewport.Width / 2, Viewport.Height / 2)),
    };

    static float Along(Random random, float length) => random.Next(3) == 0 ? random.NextSingle() * length : random.Next((int)length);

    static Bounds Box(Random random, int least, int most) => new(
        Along(random, Viewport.Width) - 40, Along(random, Viewport.Height) - 40, least + Along(random, most - least), least + Along(random, most - least));

    static Corners Radii(Random random) => random.Next(4) switch
    {
        0 => default,
        1 => new Corners(8, 8, 8, 8),
        2 => new Corners(999, 999, 999, 999),
        _ => new Corners(random.Next(40), random.Next(40), random.NextSingle() * 40, random.Next(3) * 20),
    };

    static Rgba Color(Random random)
    {
        var c = new Rgba(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.Next(3) == 0 ? random.NextSingle() : 1);
        if (random is not Dice { Wide: true })
        {
            return c;
        }

        return random.Next(3) switch
        {
            0 => c,
            1 => Rgba.P3(c.R, c.G, c.B, c.A),
            _ => Rgba.P3(c.R, c.G, c.B, c.A).Brighten(1 + 7 * random.NextSingle()),
        };
    }

    static ImageData Photo(Random random)
    {
        var colors = new Rgba[48 * 32];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = Color(random);
        }

        return ImageData.FromColors(48, 32, colors);
    }

    static ImageData Picture(Random random)
    {
        var pixels = new byte[48 * 32 * 4];
        random.NextBytes(pixels);
        for (int i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;
        }

        return ImageData.FromRgba(48, 32, pixels, premultiplied: true);
    }
}
