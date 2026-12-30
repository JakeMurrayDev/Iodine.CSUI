using System.Numerics;

using Iodine.CSUI;
using Iodine.CSUI.Typography;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The system's fonts: which file each weight and style of a family comes from, that italic text leans in every family,
/// and where the characters a font lacks come from.
/// </summary>
public sealed class SystemFontTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("iodine-fonts-").FullName;

    /// <summary>Puts a font in the folder under a file name, with ten characters from <paramref name="first"/> on.</summary>
    string Font(string file, char first = 'A', bool color = false)
    {
        var path = Path.Combine(_folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestColorFont.Bytes(Path.GetFileNameWithoutExtension(file), first, color: color));
        return path;
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// A font file is mapped, not read: what is written to it after it was opened shows in what was opened. Read whole,
    /// macOS's emoji font took 190 MB of memory and 20 ms of the frame that showed an app's first emoji.
    /// </summary>
    [Fact]
    public unsafe void A_font_file_is_mapped_into_memory_not_read()
    {
        string path = Font("large.ttf");
        long font = new FileInfo(path).Length, last = font + 100_000;
        using (var file = File.OpenWrite(path))
        {
            file.SetLength(last + 1);
        }

        var blob = FontFile.Map(path);
        try
        {
            byte* data = HB.BlobGetData(blob, out uint length);
            length.Should().Be((uint)last + 1);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                file.Position = last;
                file.WriteByte(42);
            }

            data[last].Should().Be(42);
        }
        finally
        {
            HB.BlobDestroy(blob);
        }

        using var face = FontFace.Open(path)!;
        face.Covers('A').Should().BeTrue();
        FontFace.CountFaces(path, default).Should().Be(1);
    }

    [Fact]
    public void A_font_file_that_is_empty_missing_or_a_folder_does_not_open()
    {
        File.WriteAllBytes(Path.Combine(_folder, "empty.ttf"), []);
        foreach (string name in new[] { "empty.ttf", "missing.ttf", "" })
        {
            FontFace.Open(Path.Combine(_folder, name)).Should().BeNull();
            FontFace.CountFaces(Path.Combine(_folder, name), default).Should().Be(0);
        }
    }

    /// <summary>
    /// Off Windows, a font just written stays locked for a moment after it is closed when a process was started meanwhile,
    /// which has a copy of the open file until its own program begins. It was then taken for no font at all.
    /// </summary>
    [Fact]
    public void A_font_file_that_is_locked_for_a_moment_is_tried_again()
    {
        string path = Font("fresh.ttf");
        var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        int waits = 0;
        var blob = FontFile.Map(path, () =>
        {
            if (++waits == 3)
            {
                held.Dispose();
            }
        });
        blob.Should().NotBe(IntPtr.Zero);
        waits.Should().Be(3);
        HB.BlobDestroy(blob);

        using var kept = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        waits = 0;
        FontFile.Map(path, () => waits++).Should().Be(IntPtr.Zero, "a file that stays locked is given up");
        waits.Should().BeInRange(1, 200);

        waits = 0;
        FontFile.Map(Path.Combine(_folder, "missing.ttf"), () => waits++).Should().Be(IntPtr.Zero);
        waits.Should().Be(0, "a missing file won't come by waiting");
    }

    static string? FileOf(SystemFontRef? font) => font is { } f ? Path.GetFileName(f.Path) : null;

    [Fact]
    public void Each_weight_and_style_of_a_listed_family_comes_from_its_own_file()
    {
        foreach (var file in new[] { "ui.ttf", "uib.ttf", "uii.ttf", "uiz.ttf", "plain.ttf" })
        {
            Font(file);
        }

        using var fonts = new ListedFonts(new FontListing
        {
            Directories = [_folder],
            Interface = [new("missing.ttf", "uib.ttf", "uii.ttf", "uiz.ttf"), new("ui.ttf", "uib.ttf", "uii.ttf", "uiz.ttf")],
            Monospace = [new("plain.ttf", "gone.ttf", "gone.ttf", "gone.ttf")],
        });
        FileOf(fonts.Find("system-ui", 400, false)).Should().Be("ui.ttf");
        FileOf(fonts.Find("System-UI", 600, false)).Should().Be("uib.ttf");
        FileOf(fonts.Find("system-ui", 400, true)).Should().Be("uii.ttf");
        FileOf(fonts.Find("system-ui", 700, true)).Should().Be("uiz.ttf");
        FileOf(fonts.Find("monospace", 700, true)).Should().Be("plain.ttf");
        fonts.Find("serif", 400, false).Should().BeNull();
    }

    [Theory]
    [InlineData("Sea Chart-Regular.ttf", "Sea Chart-Bold.ttf", "Sea Chart-Italic.ttf", "Sea Chart-BoldItalic.ttf")]
    [InlineData("SeaChart.ttf", "SeaChart-Bold.ttf", "SeaChart-Oblique.ttf", "SeaChart-BoldOblique.ttf")]
    [InlineData("seachart.ttf", "seachartb.ttf", "seacharti.ttf", "seachartz.ttf")]
    [InlineData("seachart.ttf", "seachartbd.ttf", "seacharti.ttf", "seachartbi.ttf")]
    public void A_named_family_is_found_by_its_files_names_with_its_bold_and_italic(string regular, string bold, string italic, string both)
    {
        foreach (var file in new[] { regular, bold, italic, both })
        {
            Font(Path.Combine("deeper", file));
        }

        using var fonts = new ListedFonts(new FontListing { Directories = [_folder] });
        FileOf(fonts.Find("Sea Chart", 400, false)).Should().Be(regular);
        FileOf(fonts.Find("Sea Chart", 700, false)).Should().Be(bold);
        FileOf(fonts.Find("Sea Chart", 400, true)).Should().Be(italic);
        FileOf(fonts.Find("Sea Chart", 700, true)).Should().Be(both);
        fonts.Find("Land Chart", 400, false).Should().BeNull();
    }

    [Fact]
    public void A_family_named_by_a_path_is_not_opened()
    {
        Font("outside.ttf");
        var inside = Directory.CreateDirectory(Path.Combine(_folder, "fonts")).FullName;
        Font(Path.Combine("fonts", "inside.ttf"));
        foreach (var name in new[] { "../outside", Path.Combine(_folder, "outside"), "./inside", @"..\outside", @"\\server\share\outside", "C:outside" })
        {
            using var fonts = new ListedFonts(new FontListing { Directories = [inside] });
            fonts.Find(name, 400, false).Should().BeNull(name);
            FileOf(fonts.Find("inside", 400, false)).Should().Be("inside.ttf");
        }
    }

    [Fact]
    public void A_character_no_listed_font_has_comes_from_any_installed_font_that_does()
    {
        var primary = Font("primary.ttf");
        Font("listed.ttf", 'א');
        Font("An Unlisted Name.ttf", 'क');
        Font("colour.ttf", 'ก', color: true);
        Font("icons.ttf", '');
        File.WriteAllText(Path.Combine(_folder, "broken.ttf"), "not a font");
        using var face = FontFace.Open(primary)!;
        using var fonts = new ListedFonts(new FontListing { Directories = [_folder], Fallback = [new("gone.ttf"), new("listed.ttf")] });
        FileOf(fonts.Fallback(face, "א", 400)).Should().Be("listed.ttf");
        FileOf(fonts.Fallback(face, "क", 400)).Should().Be("An Unlisted Name.ttf");
        FileOf(fonts.Fallback(face, "Aक", 400)).Should().Be("An Unlisted Name.ttf", "the letter A is the primary font's");
        fonts.Fallback(face, "ก", 400).Should().BeNull("a colour font is for emoji");
        fonts.Fallback(face, "", 400).Should().BeNull("a private character means something else in each font");
        fonts.Fallback(face, "𐎠", 400).Should().BeNull();
    }

    [Theory]
    [InlineData("Arabic", "مرحبا")]
    [InlineData("Hebrew", "שלום")]
    [InlineData("Devanagari", "नमस्ते")]
    [InlineData("Bengali", "নমস্কার")]
    [InlineData("Tamil", "வணக்கம்")]
    [InlineData("Thai", "สวัสดี")]
    [InlineData("Armenian", "Բարեւ")]
    [InlineData("Georgian", "გამარჯობა")]
    [InlineData("Greek", "Γειά")]
    [InlineData("Cyrillic", "Привет")]
    [InlineData("Chinese", "你好")]
    [InlineData("Japanese", "こんにちは")]
    [InlineData("Korean", "안녕하세요")]
    public void The_system_has_a_font_for_every_letter_of(string script, string word)
    {
        if (OperatingSystem.IsLinux())
        {
            throw Xunit.Sdk.SkipException.ForSkip("a Linux install may have few fonts");
        }

        using var text = TextSystem.CreateDefault();
        foreach (var weight in new[] { FontWeight.Normal, FontWeight.Bold })
        {
            text.Shaper.Shape(word, TextFont.Default with { Weight = weight }, 16);
            foreach (var glyph in text.Shaper.Glyphs.AsSpan(0, text.Shaper.GlyphCount))
            {
                glyph.Id.Should().NotBe(0, $"{script} at {weight} draws as boxes, from {text.Fonts.Slots[glyph.Font].Face.Path}");
            }
        }
    }

    [Theory]
    [InlineData("system-ui")]
    [InlineData("monospace")]
    [InlineData("serif")]
    [InlineData("a family with no italic")]
    public void Italic_text_leans_and_upright_text_does_not(string name)
    {
        using var text = TextSystem.CreateDefault();
        var family = FontFamily.Named(name);
        if (name == "a family with no italic")
        {
            var serif = text.Fonts.FaceFor(FontFamily.Serif, FontWeight.Normal, false);
            text.Fonts.AddFile(serif.Path, name);
        }

        foreach (var weight in new[] { FontWeight.Normal, FontWeight.Bold })
        {
            Lean(text, new TextFont(family) { Weight = weight }).Should().BeApproximately(0, 0.02f);
            Lean(text, new TextFont(family) { Weight = weight, Italic = true }).Should().BeInRange(0.08f, 0.35f, $"{name} at {weight} italic");
        }
    }

    [Fact]
    public void A_fallback_fonts_letters_lean_in_italic_text_and_an_emoji_stays_upright()
    {
        using var text = TextSystem.CreateDefault();
        foreach (var letter in new[] { "א", "ض", "क", "あ", "你" })
        {
            text.Shaper.Shape(letter, TextFont.Default with { Italic = true }, 16);
            var font = text.Fonts.Slots[text.Shaper.Glyphs[0].Font];
            if (text.Shaper.Glyphs[0].Id != 0 && font.Face.HasOutlines)
            {
                font.IsItalic.Should().BeTrue($"{letter} comes from {font.Face.Path}");
            }
        }

        text.Shaper.Shape("😀", TextFont.Default with { Italic = true }, 16);
        if (text.Shaper.Glyphs[0].Id != 0)
        {
            text.Fonts.Slots[text.Shaper.Glyphs[0].Font].IsItalic.Should().BeFalse();
        }
    }

    /// <summary>How far an H's top is to the right of its foot, for its height: 0 upright, 0.2 at about 11°.</summary>
    static float Lean(TextSystem text, TextFont font)
    {
        text.Shaper.Shape("H", font, 16);
        var glyph = text.Shaper.Glyphs[0];
        var path = new PathBuilder();
        GlyphOutline.Append(text.Fonts.Slots[glyph.Font].Font, glyph.Id, Matrix3x2.Identity, path);
        var points = path.ToPath().Points;
        float top = float.MinValue, foot = float.MaxValue;
        for (int i = 1; i < points.Length; i += 2)
        {
            top = MathF.Max(top, points[i]);
            foot = MathF.Min(foot, points[i]);
        }

        var (above, below) = (Edge(points, top), Edge(points, foot));
        return (above - below) / (top - foot);
    }

    static float Edge(ReadOnlySpan<float> points, float y)
    {
        float least = float.MaxValue, most = float.MinValue;
        for (int i = 1; i < points.Length; i += 2)
        {
            if (MathF.Abs(points[i] - y) < 1)
            {
                least = MathF.Min(least, points[i - 1]);
                most = MathF.Max(most, points[i - 1]);
            }
        }

        return (least + most) / 2;
    }
}
