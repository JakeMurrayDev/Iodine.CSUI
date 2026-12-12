using System.Text;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Writes a small OpenType font with colour glyphs, so the colour paths can be tested without a font file from
/// elsewhere. It has the tables a browser's font checker asks for (so the same file can be compared against a
/// browser's rendering) and a COLR table with version 1 paint graphs and one version 0 glyph, over a CPAL palette.
/// Units per em are 1000; every glyph advances 1000. Outlines (glyph ids 1 to 4):
/// <list type="bullet">
/// <item>1, Box: the rectangle (100, 0) to (900, 800).</item>
/// <item>2, Left: its left half, (100, 0) to (500, 800).</item>
/// <item>3, Top: its top half, (100, 400) to (900, 800).</item>
/// <item>4, Small: the rectangle (400, 300) to (600, 500).</item>
/// </list>
/// Colour glyphs, mapped from 'A' up (glyph id = 5 + the letter's place):
/// <list type="bullet">
/// <item>A: the box, solid red.</item>
/// <item>B: the box, a linear gradient from red at x 100 to blue at x 900.</item>
/// <item>C: the box, a radial gradient from green at the centre (500, 400) to transparent green at radius 400.</item>
/// <item>D: the box, a sweep gradient around (500, 400), counter-clockwise from the +x axis: red at 0°, blue at
/// 90°, green at 180°, yellow at 270°, red again at 360°.</item>
/// <item>E: two layers: the box blue, then its left half in the text colour.</item>
/// <item>F: a composite: the left half blue, multiplied onto the box in yellow (black where they meet).</item>
/// <item>G: the box in green, scaled by a half about (500, 400) by a transform.</item>
/// <item>H: COLR version 0: the box blue, then the top half in the text colour.</item>
/// <item>I: the top half, solid red, under a rectangle clip of the left half (so only the top-left quarter).</item>
/// <item>J: the box, a linear gradient from red to blue over (100..300) that repeats.</item>
/// </list>
/// </summary>
internal static class TestColorFont
{
    public const int Red = 0, Blue = 1, Green = 2, Yellow = 3, Foreground = 0xFFFF;
    const int FirstColor = 5;
    static readonly (byte R, byte G, byte B, byte A)[] Palette = [(255, 0, 0, 255), (0, 0, 255, 255), (0, 255, 0, 255), (255, 255, 0, 255)];
    static readonly (short X0, short Y0, short X1, short Y1)[] Outlines = [(100, 0, 900, 800), (100, 0, 500, 800), (100, 400, 900, 800), (400, 300, 600, 500)];
    const int Box = 1, Left = 2, Top = 3;

    abstract record Paint;
    sealed record Solid(int Palette, float Alpha = 1) : Paint;
    sealed record Glyph(int Id, Paint Child) : Paint;
    sealed record Layers(int Count, int First) : Paint;
    sealed record Linear(Line Line, short X0, short Y0, short X1, short Y1, short X2, short Y2) : Paint;
    sealed record Radial(Line Line, short X0, short Y0, ushort R0, short X1, short Y1, ushort R1) : Paint;
    sealed record Sweep(Line Line, short X, short Y, float StartDegrees, float EndDegrees) : Paint;
    sealed record Composite(Paint Source, int Mode, Paint Backdrop) : Paint;
    sealed record Transform(Paint Child, float Xx, float Yx, float Xy, float Yy, float Dx, float Dy) : Paint;
    sealed record ClipBox(Paint Child, short X0, short Y0, short X1, short Y1) : Paint;   // no such paint: a clip list entry
    sealed record Line(int Extend, params (float Offset, int Palette, float Alpha)[] Stops);

    public const int Multiply = 23;

    static (int Glyph, Paint Paint)[] Glyphs() =>
    [
        (FirstColor + 0, new Glyph(Box, new Solid(Red))),
        (FirstColor + 1, new Glyph(Box, new Linear(new Line(0, (0, Red, 1), (1, Blue, 1)), 100, 0, 900, 0, 100, 800))),
        (FirstColor + 2, new Glyph(Box, new Radial(new Line(0, (0, Green, 1), (1, Green, 0)), 500, 400, 0, 500, 400, 400))),
        (FirstColor + 3, new Glyph(Box, new Sweep(new Line(0, (0, Red, 1), (0.25f, Blue, 1), (0.5f, Green, 1), (0.75f, Yellow, 1), (1, Red, 1)), 500, 400, 0, 360))),
        (FirstColor + 4, new Layers(2, 0)),
        (FirstColor + 5, new Composite(new Glyph(Left, new Solid(Blue)), Multiply, new Glyph(Box, new Solid(Yellow)))),
        (FirstColor + 6, new Transform(new Glyph(Box, new Solid(Green)), 0.5f, 0, 0, 0.5f, 250, 200)),
        (FirstColor + 8, new ClipBox(new Glyph(Top, new Solid(Red)), 100, 0, 500, 800)),
        (FirstColor + 9, new Glyph(Box, new Linear(new Line(1, (0, Red, 1), (1, Blue, 1)), 100, 0, 300, 0, 100, 800))),
    ];

    static Paint[] LayerList() => [new Glyph(Box, new Solid(Blue)), new Glyph(Left, new Solid(Foreground))];

    const int V0Glyph = FirstColor + 7;
    const int GlyphCount = FirstColor + 10;

    /// <summary>The font's bytes.</summary>
    public static byte[] Bytes()
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["COLR"] = Colr(),
            ["CPAL"] = Cpal(),
            ["OS/2"] = Os2(),
            ["cmap"] = Cmap(),
            ["head"] = Head(),
            ["hhea"] = Hhea(),
            ["hmtx"] = Hmtx(),
            ["maxp"] = Maxp(),
            ["name"] = Name(),
            ["post"] = Post(),
        };
        var (glyf, loca) = GlyfLoca();
        tables["glyf"] = glyf;
        tables["loca"] = loca;
        return Assemble(tables);
    }

    /// <summary>The font written to a file in the temporary folder (once a process), for loading by path.</summary>
    public static string Path => s_path.Value;
    static readonly Lazy<string> s_path = new(() =>
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"iodine-test-colr-{Environment.ProcessId}.ttf");
        File.WriteAllBytes(path, Bytes());
        return path;
    });

    // ---------------------------------------------------------------- tables

    static byte[] Colr()
    {
        var w = new Writer();
        // Header, version 1: v0 records first, then the v1 lists.
        w.U16(1);
        w.U16(1);                      // one v0 base glyph
        int baseRecords = w.Offset32();
        int layerRecords = w.Offset32();
        w.U16(2);                      // two v0 layers
        int baseList = w.Offset32();
        int layerList = w.Offset32();
        int clipList = w.Offset32();
        w.U32(0);                      // no variation index map
        w.U32(0);                      // no item variation store

        w.Patch32(baseRecords, w.Length);
        w.U16(V0Glyph); w.U16(0); w.U16(2);
        w.Patch32(layerRecords, w.Length);
        w.U16(Box); w.U16(Blue);
        w.U16(Top); w.U16(Foreground);

        var glyphs = Glyphs();
        int baseStart = w.Length;
        w.Patch32(baseList, baseStart);
        w.U32((uint)glyphs.Length);
        var paintOffsets = new int[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            w.U16((ushort)glyphs[i].Glyph);
            paintOffsets[i] = w.Offset32();
        }
        for (int i = 0; i < glyphs.Length; i++)
        {
            var paint = glyphs[i].Paint is ClipBox c ? c.Child : glyphs[i].Paint;
            w.Patch32(paintOffsets[i], Write(w, paint) - baseStart);
        }

        var layers = LayerList();
        int layerStart = w.Length;
        w.Patch32(layerList, layerStart);
        w.U32((uint)layers.Length);
        var layerOffsets = new int[layers.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            layerOffsets[i] = w.Offset32();
        }

        for (int i = 0; i < layers.Length; i++)
        {
            w.Patch32(layerOffsets[i], Write(w, layers[i]) - layerStart);
        }

        // Clip list: format 1, one clip per clipped glyph, each a format 1 box.
        var clipped = glyphs.Where(g => g.Paint is ClipBox).ToArray();
        int clipStart = w.Length;
        w.Patch32(clipList, clipStart);
        w.U8(1);
        w.U32((uint)clipped.Length);
        var boxOffsets = new int[clipped.Length];
        for (int i = 0; i < clipped.Length; i++)
        {
            w.U16((ushort)clipped[i].Glyph);
            w.U16((ushort)clipped[i].Glyph);
            boxOffsets[i] = w.Offset24();
        }
        for (int i = 0; i < clipped.Length; i++)
        {
            var c = (ClipBox)clipped[i].Paint;
            w.Patch24(boxOffsets[i], w.Length - clipStart);
            w.U8(1);
            w.I16(c.X0); w.I16(c.Y0); w.I16(c.X1); w.I16(c.Y1);
        }
        return w.ToArray();
    }

    /// <summary>Write a paint and what it points to (after it); returns where it starts.</summary>
    static int Write(Writer w, Paint paint)
    {
        int at = w.Length;
        switch (paint)
        {
            case Solid s:
                w.U8(2); w.U16((ushort)s.Palette); w.F2Dot14(s.Alpha);
                break;
            case Glyph g:
                {
                    w.U8(10);
                    int child = w.Offset24();
                    w.U16((ushort)g.Id);
                    w.Patch24(child, Write(w, g.Child) - at);
                    break;
                }
            case Layers l:
                w.U8(1); w.U8((byte)l.Count); w.U32((uint)l.First);
                break;
            case Linear l:
                {
                    w.U8(4);
                    int line = w.Offset24();
                    w.I16(l.X0); w.I16(l.Y0); w.I16(l.X1); w.I16(l.Y1); w.I16(l.X2); w.I16(l.Y2);
                    w.Patch24(line, WriteLine(w, l.Line) - at);
                    break;
                }
            case Radial r:
                {
                    w.U8(6);
                    int line = w.Offset24();
                    w.I16(r.X0); w.I16(r.Y0); w.U16(r.R0); w.I16(r.X1); w.I16(r.Y1); w.U16(r.R1);
                    w.Patch24(line, WriteLine(w, r.Line) - at);
                    break;
                }
            case Sweep s:
                {
                    w.U8(8);
                    int line = w.Offset24();
                    // Stored in 180° per 1.0, less 1.0, so that 0° to 360° fits F2Dot14's -2 to 2.
                    w.I16(s.X); w.I16(s.Y); w.F2Dot14(s.StartDegrees / 180 - 1); w.F2Dot14(s.EndDegrees / 180 - 1);
                    w.Patch24(line, WriteLine(w, s.Line) - at);
                    break;
                }
            case Composite c:
                {
                    w.U8(32);
                    int source = w.Offset24();
                    w.U8((byte)c.Mode);
                    int backdrop = w.Offset24();
                    w.Patch24(source, Write(w, c.Source) - at);
                    w.Patch24(backdrop, Write(w, c.Backdrop) - at);
                    break;
                }
            case Transform t:
                {
                    w.U8(12);
                    int child = w.Offset24();
                    int affine = w.Offset24();
                    w.Patch24(child, Write(w, t.Child) - at);
                    w.Patch24(affine, w.Length - at);
                    w.Fixed(t.Xx); w.Fixed(t.Yx); w.Fixed(t.Xy); w.Fixed(t.Yy); w.Fixed(t.Dx); w.Fixed(t.Dy);
                    break;
                }
            default: throw new NotSupportedException(paint.ToString());
        }
        return at;
    }

    static int WriteLine(Writer w, Line line)
    {
        int at = w.Length;
        w.U8((byte)line.Extend);
        w.U16((ushort)line.Stops.Length);
        foreach (var (offset, palette, alpha) in line.Stops)
        {
            w.F2Dot14(offset);
            w.U16((ushort)palette);
            w.F2Dot14(alpha);
        }
        return at;
    }

    static byte[] Cpal()
    {
        var w = new Writer();
        w.U16(0);
        w.U16((ushort)Palette.Length);   // entries in a palette
        w.U16(1);                        // palettes
        w.U16((ushort)Palette.Length);   // colour records
        w.U32(14);                       // records start after this header and its one index
        w.U16(0);
        foreach (var (r, g, b, a) in Palette) { w.U8(b); w.U8(g); w.U8(r); w.U8(a); }
        return w.ToArray();
    }

    static (byte[] Glyf, byte[] Loca) GlyfLoca()
    {
        var glyf = new Writer();
        var loca = new Writer();
        for (int id = 0; id < GlyphCount; id++)
        {
            loca.U32((uint)glyf.Length);
            if (id < 1 || id > Outlines.Length)
            {
                continue;   // .notdef and colour glyphs: no outline
            }

            var (x0, y0, x1, y1) = Outlines[id - 1];
            glyf.I16(1);
            glyf.I16(x0); glyf.I16(y0); glyf.I16(x1); glyf.I16(y1);
            glyf.U16(3);                 // the one contour ends at point 3
            glyf.U16(0);                 // no instructions
            for (int i = 0; i < 4; i++)
            {
                glyf.U8(1);   // on the curve; coordinates are 16-bit deltas
            }

            glyf.I16(x0); glyf.I16(0); glyf.I16((short)(x1 - x0)); glyf.I16(0);                    // x: x0, x0, x1, x1
            glyf.I16(y0); glyf.I16((short)(y1 - y0)); glyf.I16(0); glyf.I16((short)(y0 - y1));     // y: y0, y1, y1, y0
            while (glyf.Length % 4 != 0)
            {
                glyf.U8(0);
            }
        }
        loca.U32((uint)glyf.Length);
        return (glyf.ToArray(), loca.ToArray());
    }

    static byte[] Head()
    {
        var w = new Writer();
        w.U32(0x00010000); w.U32(0x00010000);
        w.U32(0);                        // checksum adjustment, filled in last
        w.U32(0x5F0F3CF5);
        w.U16(0x000B);                   // baseline at y 0, left sidebearing at x 0, integer scaling
        w.U16(1000);
        w.U32(0); w.U32(0); w.U32(0); w.U32(0);   // created, modified
        w.I16(100); w.I16(0); w.I16(900); w.I16(800);
        w.U16(0); w.U16(8); w.I16(2);
        w.I16(1);                        // long loca offsets
        w.I16(0);
        return w.ToArray();
    }

    static byte[] Hhea()
    {
        var w = new Writer();
        w.U32(0x00010000);
        w.I16(800); w.I16(-200); w.I16(0);
        w.U16(1000); w.I16(0); w.I16(100); w.I16(900);
        w.I16(1); w.I16(0); w.I16(0);
        for (int i = 0; i < 4; i++)
        {
            w.I16(0);
        }

        w.I16(0);
        w.U16(GlyphCount);
        return w.ToArray();
    }

    static byte[] Hmtx()
    {
        var w = new Writer();
        for (int id = 0; id < GlyphCount; id++)
        {
            w.U16(1000);
            w.I16(id >= 1 && id <= Outlines.Length ? Outlines[id - 1].X0 : (short)0);
        }
        return w.ToArray();
    }

    static byte[] Maxp()
    {
        var w = new Writer();
        w.U32(0x00010000);
        w.U16(GlyphCount); w.U16(4); w.U16(1); w.U16(0); w.U16(0);
        w.U16(2);
        for (int i = 0; i < 8; i++)
        {
            w.U16(0);
        }

        return w.ToArray();
    }

    static byte[] Os2()
    {
        var w = new Writer();
        w.U16(4); w.I16(1000); w.U16(400); w.U16(5); w.U16(0);
        for (int i = 0; i < 10; i++)
        {
            w.I16(0);   // sub- and superscript, strikeout
        }

        w.I16(0);                                // family class
        for (int i = 0; i < 10; i++)
        {
            w.U8(0);    // PANOSE
        }

        for (int i = 0; i < 4; i++)
        {
            w.U32(0);    // Unicode ranges
        }

        w.U8((byte)'N'); w.U8((byte)'O'); w.U8((byte)'N'); w.U8((byte)'E');
        w.U16(0x40);                             // regular
        w.U16('A'); w.U16('A' + GlyphCount - FirstColor - 1);
        w.I16(800); w.I16(-200); w.I16(0); w.U16(800); w.U16(200);
        w.U32(1); w.U32(0);                      // Latin 1 code page
        w.I16(500); w.I16(800); w.U16(0); w.U16(32); w.U16(1);
        return w.ToArray();
    }

    static byte[] Cmap()
    {
        var w = new Writer();
        w.U16(0); w.U16(1);
        w.U16(3); w.U16(1); w.U32(12);
        // Format 4: one segment for the letters, then the closing one.
        ushort first = 'A', last = (ushort)('A' + GlyphCount - FirstColor - 1);
        w.U16(4); w.U16(32); w.U16(0);
        w.U16(4); w.U16(4); w.U16(1); w.U16(0);
        w.U16(last); w.U16(0xFFFF);
        w.U16(0);
        w.U16(first); w.U16(0xFFFF);
        w.U16((ushort)(FirstColor - first)); w.U16(1);
        w.U16(0); w.U16(0);
        return w.ToArray();
    }

    static byte[] Name()
    {
        string[] names = ["Iodine Test Color", "Regular", "Iodine Test Color Regular", "IodineTestColor-Regular"];
        ushort[] ids = [1, 2, 4, 6];
        var w = new Writer();
        w.U16(0); w.U16((ushort)names.Length); w.U16((ushort)(6 + 12 * names.Length));
        var strings = new Writer();
        for (int i = 0; i < names.Length; i++)
        {
            var bytes = Encoding.BigEndianUnicode.GetBytes(names[i]);
            w.U16(3); w.U16(1); w.U16(0x409); w.U16(ids[i]); w.U16((ushort)bytes.Length); w.U16((ushort)strings.Length);
            foreach (var b in bytes)
            {
                strings.U8(b);
            }
        }
        foreach (var b in strings.ToArray())
        {
            w.U8(b);
        }

        return w.ToArray();
    }

    static byte[] Post()
    {
        var w = new Writer();
        w.U32(0x00030000); w.U32(0); w.I16(-100); w.I16(50);
        for (int i = 0; i < 5; i++)
        {
            w.U32(0);
        }

        return w.ToArray();
    }

    static byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        int n = tables.Count;
        int pow = 1, log = 0;
        while (pow * 2 <= n) { pow *= 2; log++; }
        var w = new Writer();
        w.U32(0x00010000); w.U16((ushort)n); w.U16((ushort)(pow * 16)); w.U16((ushort)log); w.U16((ushort)(n * 16 - pow * 16));
        int offset = 12 + 16 * n;
        int headAt = 0;
        foreach (var (tag, data) in tables)
        {
            foreach (char c in tag)
            {
                w.U8((byte)c);
            }

            w.U32(Checksum(data));
            if (tag == "head")
            {
                headAt = offset;
            }

            w.U32((uint)offset);
            w.U32((uint)data.Length);
            offset += (data.Length + 3) & ~3;
        }
        foreach (var data in tables.Values)
        {
            foreach (var b in data)
            {
                w.U8(b);
            }

            while (w.Length % 4 != 0)
            {
                w.U8(0);
            }
        }
        var font = w.ToArray();
        uint adjust = 0xB1B0AFBA - Checksum(font);
        font[headAt + 8] = (byte)(adjust >> 24);
        font[headAt + 9] = (byte)(adjust >> 16);
        font[headAt + 10] = (byte)(adjust >> 8);
        font[headAt + 11] = (byte)adjust;
        return font;
    }

    static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            uint v = 0;
            for (int k = 0; k < 4; k++)
            {
                v = v << 8 | (i + k < data.Length ? data[i + k] : 0u);
            }

            sum += v;
        }
        return sum;
    }

    /// <summary>Big-endian bytes, with placeholders for offsets that are filled in once their target is written.</summary>
    sealed class Writer
    {
        readonly List<byte> _b = [];
        public int Length => _b.Count;
        public void U8(byte v) => _b.Add(v);
        public void U16(int v) { _b.Add((byte)(v >> 8)); _b.Add((byte)v); }
        public void I16(short v) => U16(v);
        public void U32(uint v) { U16((int)(v >> 16)); U16((int)(v & 0xFFFF)); }
        public void F2Dot14(float v) => U16((short)MathF.Round(v * 16384));
        public void Fixed(float v) => U32((uint)(int)MathF.Round(v * 65536));
        public int Offset32() { int at = Length; U32(0); return at; }
        public int Offset24() { int at = Length; U8(0); U16(0); return at; }
        public void Patch32(int at, int v) { _b[at] = (byte)(v >> 24); _b[at + 1] = (byte)(v >> 16); _b[at + 2] = (byte)(v >> 8); _b[at + 3] = (byte)v; }
        public void Patch24(int at, int v) { _b[at] = (byte)(v >> 16); _b[at + 1] = (byte)(v >> 8); _b[at + 2] = (byte)v; }
        public byte[] ToArray() => [.. _b];
    }
}
