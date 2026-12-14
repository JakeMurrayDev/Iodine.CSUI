using Iodine.CSUI;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Colour glyphs painted from COLR tables: version 1 paint graphs (fills, gradients, clips, transforms,
/// composites) and version 0 layers, and glyphs painted partly in the text colour. Uses the font
/// <see cref="TestColorFont"/> writes, at 100 px, where a font unit is a tenth of a pixel.
/// </summary>
public class ColorGlyphTests
{
    const float Size = 100;
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly FontFamily Family = Host.Text.Fonts.AddFile(TestColorFont.Path, "Iodine Test Color");

    /// <summary>A painted glyph: its box from the pen, and premultiplied RGBA.</summary>
    sealed record Painted(int Left, int Top, int Width, int Height, byte[] Rgba, bool TextColored)
    {
        /// <summary>The pixel holding the point (<paramref name="x"/>, <paramref name="y"/>) in font units.</summary>
        public (int R, int G, int B, int A) At(int x, int y)
        {
            int px = (int)MathF.Floor(x * Size / 1000) - Left, py = (int)MathF.Floor(-y * Size / 1000) - Top;
            if ((uint)px >= (uint)Width || (uint)py >= (uint)Height)
            {
                return (0, 0, 0, 0);
            }

            int o = (py * Width + px) * 4;
            return (Rgba[o], Rgba[o + 1], Rgba[o + 2], Rgba[o + 3]);
        }
    }

    static Painted Paint(char letter, uint textColor = 0xFF000000)
    {
        var fonts = Host.Text.Fonts;
        var inst = fonts.Slots[fonts.Resolve(Family, FontWeight.Normal, false, Size)];
        inst.Face.HasPaint.Should().BeTrue();
        HB.FontGetNominalGlyph(inst.Font, letter, out uint glyph);
        var painter = new ColorPainter(new GlyphRasterizer());
        painter.Paint(inst, glyph, Size, textColor, out int left, out int top, out int w, out int h, out bool textColored).Should().BeTrue();
        var px = new byte[w * h * 4];
        painter.CopyTo(px);
        return new Painted(left, top, w, h, px, textColored);
    }

    static void Near((int R, int G, int B, int A) expected, (int R, int G, int B, int A) actual, int within = 3)
    {
        bool ok = Math.Abs(expected.R - actual.R) <= within && Math.Abs(expected.G - actual.G) <= within
            && Math.Abs(expected.B - actual.B) <= within && Math.Abs(expected.A - actual.A) <= within;
        ok.Should().BeTrue($"expected {expected}, got {actual}");
    }

    [Fact]
    public void A_solid_fill_covers_its_glyph_and_nothing_else()
    {
        var a = Paint('A');
        a.At(500, 400).Should().Be((255, 0, 0, 255));
        a.At(105, 5).Should().Be((255, 0, 0, 255));
        a.At(95, 400).A.Should().Be(0);
        a.At(500, 805).A.Should().Be(0);
        a.TextColored.Should().BeFalse();
    }

    [Fact]
    public void Linear_gradients_run_from_their_start_to_their_end_and_pad_or_repeat_past_them()
    {
        var b = Paint('B');
        Near((128, 0, 127, 255), b.At(500, 400));
        Near((191, 0, 64, 255), b.At(300, 400), 4);
        Near((255, 0, 0, 255), b.At(102, 700), 4);
        Near((0, 0, 255, 255), b.At(898, 100), 4);

        var j = Paint('J');
        Near((121, 0, 134, 255), j.At(400, 400));
        Near((121, 0, 134, 255), j.At(800, 400));
    }

    [Fact]
    public void Radial_gradients_grow_from_the_inner_circle_to_the_outer_one()
    {
        var c = Paint('C');
        Near((0, 255, 0, 255), c.At(500, 400), 8);
        Near((0, 128, 0, 128), c.At(700, 400), 4);
        Near((0, 128, 0, 128), c.At(500, 200), 4);
        c.At(120, 20).A.Should().Be(0);
    }

    [Fact]
    public void Sweep_gradients_turn_counter_clockwise_from_the_x_axis()
    {
        var d = Paint('D');
        Near((0, 0, 255, 255), d.At(500, 700), 6);
        Near((0, 255, 0, 255), d.At(200, 400), 6);
        Near((255, 255, 0, 255), d.At(500, 100), 6);
        Near((128, 0, 127, 255), d.At(712, 612), 8);
    }

    [Fact]
    public void Layers_paint_in_order_and_the_text_colour_fills_its_entries()
    {
        var black = Paint('E');
        black.TextColored.Should().BeTrue();
        black.At(300, 400).Should().Be((0, 0, 0, 255));
        black.At(700, 400).Should().Be((0, 0, 255, 255));
        var white = Paint('E', 0xFFFFFFFF);
        white.At(300, 400).Should().Be((255, 255, 255, 255));
    }

    [Fact]
    public void Composites_blend_their_source_onto_their_backdrop()
    {
        var f = Paint('F');
        f.At(300, 400).Should().Be((0, 0, 0, 255));
        f.At(700, 400).Should().Be((255, 255, 0, 255));
    }

    [Fact]
    public void Transforms_and_clip_boxes_apply_to_what_they_hold()
    {
        var g = Paint('G');
        g.At(320, 580).Should().Be((0, 255, 0, 255));
        g.At(250, 400).A.Should().Be(0);
        g.At(500, 650).A.Should().Be(0);

        var i = Paint('I');
        i.At(300, 600).Should().Be((255, 0, 0, 255));
        i.At(300, 200).A.Should().Be(0);
        (i.Left + i.Width <= 51).Should().BeTrue();
    }

    [Fact]
    public void Only_composite_modes_are_blended_by_their_formulas()
    {
        var s = new System.Numerics.Vector4(0, 0, 0.5f, 0.5f);
        var d = new System.Numerics.Vector4(1, 1, 0, 1);
        ColorPainter.Composite(s, d, 3).Should().Be(new System.Numerics.Vector4(0.5f, 0.5f, 0.5f, 1));
        ColorPainter.Composite(s, d, 6).Should().Be(d * 0.5f);
        var multiply = ColorPainter.Composite(s, d, TestColorFont.Multiply);
        multiply.Should().Be(new System.Numerics.Vector4(0.5f, 0.5f, 0, 1));
    }

    [Fact]
    public void A_glyph_in_the_text_colour_draws_again_for_each_colour_but_not_for_each_alpha()
    {
        var color = new Signal<Rgba>(new Rgba(0, 0, 0, 1));
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().Child(UI.Text("AEH").Font(Family).TextSize(Size).TextColor(() => color.Value)));
        w.Draw();
        w.Scene.ColorSpriteCount.Should().Be(3);
        int tiles = Host.Text.ColorAtlas.TileCount;

        color.Value = new Rgba(0, 0, 0, 0.5f);
        w.Draw();
        Host.Text.ColorAtlas.TileCount.Should().Be(tiles);
        foreach (var sprite in w.Scene.SortedColorSprites.AsSpan(0, w.Scene.ColorSpriteCount))
        {
            sprite.Color.A.Should().Be(0.5f);
        }

        color.Value = new Rgba(1, 1, 1, 1);
        w.Draw();
        Host.Text.ColorAtlas.TileCount.Should().Be(tiles + 2);

        color.Value = new Rgba(0, 0, 0, 1);
        w.Draw();
        Host.Text.ColorAtlas.TileCount.Should().Be(tiles + 2);
        w.Dispose();
    }

    [Fact]
    public void An_exception_in_a_glyph_callback_comes_out_of_the_call_that_drew_the_glyph()
    {
        var fonts = Host.Text.Fonts;
        var inst = fonts.Slots[fonts.Resolve(FontFamily.SystemUI, FontWeight.Normal, false, Size)];
        HB.FontGetNominalGlyph(inst.Font, 'A', out uint glyph);
        var outline = new PathBuilder();
        GlyphOutline.Append(inst.Font, glyph, System.Numerics.Matrix3x2.Identity, outline);
        outline.ToPath().IsEmpty.Should().BeFalse("the glyph has an outline, so drawing it calls back");
        var draw = () => GlyphOutline.Append(inst.Font, glyph, System.Numerics.Matrix3x2.Identity, null!);
        draw.Should().Throw<NullReferenceException>("the callback keeps it, and the call that drew the glyph throws it once HarfBuzz returns");
        Paint('A').Width.Should().BeGreaterThan(0, "nothing kept from the failed call is thrown by the next");
    }
}
