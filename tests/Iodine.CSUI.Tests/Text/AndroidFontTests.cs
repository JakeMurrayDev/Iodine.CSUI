using System.Buffers.Binary;

using Iodine.CSUI;
using Iodine.CSUI.Typography;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Android's fonts, found in the lists its versions have in <c>/system/etc</c>: short ones here, shaped as each version's,
/// over fonts <see cref="TestColorFont"/> writes, each of ten characters.
/// </summary>
public sealed class AndroidFontTests : IDisposable
{
    const string Hebrew = "א", Devanagari = "क", Khmer = "ក", Thai = "ก", Han = "你", Kana = "あ", Hangul = "가";

    /// <summary>Android 8 to 11: a file for each weight and style.</summary>
    const string Files = """
        <?xml version="1.0" encoding="utf-8"?>
        <!-- a comment with a <family name="sans-serif"> in it -->
        <familyset version="22">
            <family name="sans-serif">
                <font weight="100" style="normal">Roboto-Thin.ttf</font>
                <font weight="300" style="normal">Roboto-Light.ttf</font>
                <font weight="400" style="normal">Roboto-Regular.ttf</font>
                <font weight="400" style="italic">Roboto-Italic.ttf</font>
                <font weight="500" style="normal">Roboto-Medium.ttf</font>
                <font weight="900" style="normal">Roboto-Black.ttf</font>
                <font weight="700" style="normal">Roboto-Bold.ttf</font>
                <font weight="700" style="italic">Roboto-BoldItalic.ttf</font>
            </family>
            <alias name="sans-serif-light" to="sans-serif" weight="300" />
            <alias name="sans-serif-medium" to="sans-serif" weight="500" />
            <alias name="arial" to="sans-serif" />
            <alias name="lost" to="nothing" />
            <family name="serif">
                <font weight="400" style="normal">NotoSerif-Regular.ttf</font>
                <font weight="700" style="normal">NotoSerif-Bold.ttf</font>
            </family>
            <alias name="times new roman" to="serif" />
            <family name="monospace">
                <font weight="400" style="normal">DroidSansMono.ttf</font>
            </family>
            <family lang="und-Thai" variant="elegant">
                <font weight="400" style="normal">NotoSansThai-Regular.ttf</font>
            </family>
            <family lang="und-Thai" variant="compact">
                <font weight="400" style="normal">NotoSansThaiUI-Regular.ttf</font>
                <font weight="700" style="normal">NotoSansThaiUI-Bold.ttf</font>
            </family>
            <family lang="und-Khmr" variant="elegant">
                <font weight="400" style="normal">NotoSansKhmer-VF.ttf
                    <axis tag="wdth" stylevalue="100.0" />
                    <axis tag="wght" stylevalue="90.0" />
                </font>
                <font weight="700" style="normal">NotoSansKhmer-VF.ttf
                    <axis tag="wdth" stylevalue="100.0" />
                    <axis tag="wght" stylevalue="151.0" />
                </font>
            </family>
            <family lang="zh-Hans">
                <font weight="400" style="normal" index="2">NotoSansCJK-Regular.ttc</font>
            </family>
            <family lang="zh-Hant">
                <font weight="400" style="normal" index="3">NotoSansCJK-Regular.ttc</font>
            </family>
            <family lang="ja">
                <font weight="400" style="normal" index="0">NotoSansCJK-Regular.ttc</font>
            </family>
            <family lang="ko">
                <font weight="400" style="normal" index="1">NotoSansCJK-Regular.ttc</font>
            </family>
            <family lang="und-Zsye">
                <font weight="400" style="normal">NotoColorEmoji.ttf</font>
            </family>
        </familyset>
        """;

    /// <summary>Android 12 to 14: a variable font listed for each weight it is used at, beside a static regular one, and fonts for the serif family's fallback alone.</summary>
    const string Instances = """
        <?xml version="1.0" encoding="utf-8"?>
        <familyset version="23">
            <family name="sans-serif">
                <font weight="300" style="normal">Roboto-Regular.ttf
                  <axis tag="ital" stylevalue="0" />
                  <axis tag="wdth" stylevalue="100" />
                  <axis tag="wght" stylevalue="300" />
                </font>
                <font weight="400" style="normal">RobotoStatic-Regular.ttf</font>
                <font weight="500" style="normal">Roboto-Regular.ttf
                  <axis tag="ital" stylevalue="0" />
                  <axis tag="wdth" stylevalue="100" />
                  <axis tag="wght" stylevalue="500" />
                </font>
                <font weight="700" style="normal">Roboto-Regular.ttf
                  <axis tag="ital" stylevalue="0" />
                  <axis tag="wdth" stylevalue="100" />
                  <axis tag="wght" stylevalue="700" />
                </font>
                <font weight="400" style="italic">Roboto-Regular.ttf
                  <axis tag="ital" stylevalue="1" />
                  <axis tag="wdth" stylevalue="100" />
                  <axis tag="wght" stylevalue="400" />
                </font>
           </family>
            <alias name="sans-serif-medium" to="sans-serif" weight="500" />
            <family name="serif">
                <font weight="400" style="normal" postScriptName="NotoSerif">NotoSerif-Regular.ttf</font>
            </family>
            <family name="monospace">
                <font weight="400" style="normal">DroidSansMono.ttf</font>
            </family>
            <family lang="und-Hebr">
                <font weight="400" style="normal" postScriptName="NotoSansHebrew">
                    NotoSansHebrew-Regular.ttf
                </font>
                <font weight="700" style="normal">NotoSansHebrew-Bold.ttf</font>
                <font weight="400" style="normal" fallbackFor="serif">NotoSerifHebrew-Regular.ttf</font>
                <font weight="700" style="normal" fallbackFor="serif">NotoSerifHebrew-Bold.ttf</font>
            </family>
            <family>
                <font weight="400" style="normal">NotoSansSymbols-Regular-Subsetted.ttf</font>
            </family>
            <family lang="zh-Hans">
                <font weight="400" style="normal" index="2" postScriptName="NotoSansCJKjp-Regular">
                    NotoSansCJK-Regular.ttc
                </font>
                <font weight="400" style="normal" index="2" fallbackFor="serif"
                      postScriptName="NotoSerifCJKjp-Regular">NotoSerifCJK-Regular.ttc
                </font>
            </family>
            <family lang="zh-Hant,zh-Bopo">
                <font weight="400" style="normal" index="3" postScriptName="NotoSansCJKjp-Regular">
                    NotoSansCJK-Regular.ttc
                </font>
            </family>
            <family lang="ja">
                <font weight="400" style="normal" index="0" postScriptName="NotoSansCJKjp-Regular">
                    NotoSansCJK-Regular.ttc
                </font>
            </family>
            <family lang="ko">
                <font weight="400" style="normal" index="1" postScriptName="NotoSansCJKjp-Regular">
                    NotoSansCJK-Regular.ttc
                </font>
            </family>
            <family lang="und-Zsye" ignore="true">
                <font weight="400" style="normal">NotoColorEmojiLegacy.ttf</font>
            </family>
            <family lang="und-Zsye">
                <font weight="400" style="normal">NotoColorEmoji.ttf</font>
            </family>
            <family lang="und-Zsye">
                <font weight="400" style="normal">NotoColorEmojiFlags.ttf</font>
            </family>
            <family lang="und-Zsym">
                <font weight="400" style="normal">NotoSansSymbols-Regular-Subsetted2.ttf</font>
            </family>
        </familyset>
        """;

    /// <summary>Android 15 on: a variable font listed once, with the axes the text sets.</summary>
    const string Axes = """
        <?xml version="1.0" encoding="utf-8"?>
        <familyset>
            <family name="sans-serif">
                <font supportedAxes="wght,ital">Roboto-Regular.ttf
                  <axis tag="wdth" stylevalue="100" />
                </font>
           </family>
            <alias name="sans-serif-medium" to="sans-serif" weight="500" />
            <family name="sans-serif-condensed">
              <font supportedAxes="wght,ital">Roboto-Regular.ttf
                <axis tag="wdth" stylevalue="75" />
              </font>
            </family>
            <family name="serif">
                <font weight="400" style="normal" postScriptName="NotoSerif">NotoSerif-Regular.ttf</font>
            </family>
            <family name="monospace">
                <font weight="400" style="normal">DroidSansMono.ttf</font>
            </family>
            <family name="roboto-flex">
                <font weight="400" style="normal">RobotoFlex-Regular.ttf
                  <axis tag="slnt" stylevalue="0" />
                  <axis tag="wght" stylevalue="400" />
                </font>
                <font weight="400" style="italic">RobotoFlex-Regular.ttf
                  <axis tag="slnt" stylevalue="-10" />
                  <axis tag="wght" stylevalue="400" />
                </font>
            </family>
            <family lang="und-Deva" variant="compact">
                <font postScriptName="NotoSansDevanagariUI-Regular" supportedAxes="wght">
                    NotoSansDevanagariUI-VF.ttf
                </font>
            </family>
            <family lang="und-Soyo" supportedAxes="wght">
                <font postScriptName="NotoSansSoyombo-Regular">
                    NotoSansSoyombo-VF.ttf
                </font>
            </family>
        </familyset>
        """;

    static readonly (string Tag, short Least, short Usual, short Most)[] s_roboto = [("wght", 100, 400, 900), ("wdth", 75, 100, 100), ("ital", 0, 0, 1)];

    readonly string _root = Directory.CreateTempSubdirectory("iodine-android-").FullName;
    readonly List<FontFace> _faces = [];

    public AndroidFontTests()
    {
        foreach (var folder in new[] { "fonts", "product", "etc" })
        {
            Directory.CreateDirectory(Path.Combine(_root, folder));
        }

        foreach (var file in new[] { "Thin", "Light", "Italic", "Medium", "Black", "Bold", "BoldItalic" })
        {
            Font($"Roboto-{file}.ttf");
        }

        Font("Roboto-Regular.ttf", axes: s_roboto);
        foreach (var file in new[] { "RobotoStatic-Regular", "NotoSerif-Regular", "NotoSerif-Bold", "DroidSansMono" })
        {
            Font(file + ".ttf");
        }
    }

    public void Dispose()
    {
        foreach (var face in _faces)
        {
            face.Dispose();
        }

        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Puts a font in the system's folder, with ten characters from <paramref name="first"/> on.</summary>
    string Font(string file, string first = "A", bool color = false, string folder = "fonts", params ReadOnlySpan<(string, short, short, short)> axes)
    {
        var path = Path.Combine(_root, folder, file);
        File.WriteAllBytes(path, TestColorFont.Bytes(Path.GetFileNameWithoutExtension(file), first[0], color: color, axes: axes));
        return path;
    }

    void List(string xml, string file = "fonts.xml") => File.WriteAllText(Path.Combine(_root, "etc", file), xml);

    AndroidFontList? ReadList() => AndroidFontList.Read(
        [Path.Combine(_root, "etc", "font_fallback.xml"), Path.Combine(_root, "etc", "fonts.xml")], Path.Combine(_root, "fonts"),
        Path.Combine(_root, "etc", "fonts_customization.xml"), Path.Combine(_root, "product"));

    AndroidFonts Fonts(string languages = "en-US") =>
        new(ReadList(), new ListedFonts(AndroidFonts.Files(Path.Combine(_root, "fonts"), Path.Combine(_root, "product"))), languages);

    AndroidFonts Fonts(string xml, string languages)
    {
        List(xml);
        return Fonts(languages);
    }

    FontFace Primary(string file = "RobotoStatic-Regular.ttf")
    {
        var face = FontFace.Open(Path.Combine(_root, "fonts", file))!;
        _faces.Add(face);
        return face;
    }

    /// <summary>A font as its file's name, its face where it isn't the first, and its axes.</summary>
    static string? Told(SystemFontRef? font) => font is not { } f ? null
        : Path.GetFileName(f.Path) + (f.Index > 0 ? "#" + f.Index : "") + (f.Axes != null ? " " + f.Axes : "");

    [Theory]
    [InlineData(400, false, "Roboto-Regular.ttf")]
    [InlineData(400, true, "Roboto-Italic.ttf")]
    [InlineData(700, false, "Roboto-Bold.ttf")]
    [InlineData(700, true, "Roboto-BoldItalic.ttf")]
    [InlineData(600, false, "Roboto-Medium.ttf")]
    [InlineData(800, false, "Roboto-Black.ttf")]
    [InlineData(200, false, "Roboto-Thin.ttf")]
    public void The_interface_font_is_the_file_nearest_the_weight_and_the_first_of_two_as_near(int weight, bool italic, string expected)
    {
        using var fonts = Fonts(Files, "en-US");
        Told(fonts.Find("system-ui", weight, italic)).Should().Be(expected);
        Told(fonts.Find("sans-serif", weight, italic)).Should().Be(expected);
        Told(fonts.Find("Arial", weight, italic)).Should().Be(expected);
    }

    [Theory]
    [InlineData(400, false, "RobotoStatic-Regular.ttf")]
    [InlineData(700, false, "Roboto-Regular.ttf ital=0,wdth=100")]
    [InlineData(400, true, "Roboto-Regular.ttf ital=1,wdth=100")]
    public void A_variable_font_listed_for_each_weight_keeps_its_other_axes_and_takes_the_texts_weight(int weight, bool italic, string expected)
    {
        using var fonts = Fonts(Instances, "en-US");
        Told(fonts.Find("system-ui", weight, italic)).Should().Be(expected);
    }

    [Theory]
    [InlineData("system-ui", 400, false, "Roboto-Regular.ttf wdth=100")]
    [InlineData("system-ui", 700, false, "Roboto-Regular.ttf wdth=100")]
    [InlineData("system-ui", 700, true, "Roboto-Regular.ttf wdth=100,ital=1")]
    [InlineData("sans-serif-condensed", 400, false, "Roboto-Regular.ttf wdth=75")]
    [InlineData("roboto-flex", 400, true, "RobotoFlex-Regular.ttf slnt=-10")]
    public void A_variable_font_listed_once_is_given_for_every_weight_and_style(string family, int weight, bool italic, string expected)
    {
        Font("RobotoFlex-Regular.ttf");
        using var fonts = Fonts(Axes, "en-US");
        Told(fonts.Find(family, weight, italic)).Should().Be(expected);
    }

    [Fact]
    public void Monospace_serif_and_the_names_other_systems_use_are_androids()
    {
        using var fonts = Fonts(Files, "en-US");
        Told(fonts.Find("monospace", 400, false)).Should().Be("DroidSansMono.ttf");
        Told(fonts.Find("monospace", 700, true)).Should().Be("DroidSansMono.ttf");
        Told(fonts.Find("serif", 700, false)).Should().Be("NotoSerif-Bold.ttf");
        Told(fonts.Find("Times New Roman", 400, false)).Should().Be("NotoSerif-Regular.ttf");
        fonts.Find("lost", 400, false).Should().BeNull("its alias names a family that isn't listed");
        fonts.Find("Helvetica Neue", 400, false).Should().BeNull();
    }

    [Fact]
    public void An_alias_that_stands_for_a_weight_draws_plain_text_at_it_and_bold_text_bolder()
    {
        using (var files = Fonts(Files, "en-US"))
        {
            Told(files.Find("sans-serif-medium", 400, false)).Should().Be("Roboto-Medium.ttf");
            Told(files.Find("sans-serif-medium", 700, false)).Should().Be("Roboto-Black.ttf");
            Told(files.Find("sans-serif-light", 400, false)).Should().Be("Roboto-Light.ttf");
        }

        using (var instances = Fonts(Instances, "en-US"))
        {
            Told(instances.Find("sans-serif-medium", 400, false)).Should().Be("Roboto-Regular.ttf ital=0,wdth=100,wght=500");
        }

        using var axes = Fonts(Axes, "en-US");
        Told(axes.Find("sans-serif-medium", 400, false)).Should().Be("Roboto-Regular.ttf wdth=100,wght=500");
        Told(axes.Find("sans-serif-medium", 700, true)).Should().Be("Roboto-Regular.ttf wdth=100,ital=1,wght=800");
    }

    [Fact]
    public void A_font_is_found_by_the_name_of_its_file_too_but_never_by_a_path()
    {
        Font("NotoSansKhmer-VF.ttf", Khmer);
        Font("Unlisted-Regular.ttf");
        Font("outside.ttf", folder: "etc");
        using var fonts = Fonts(Files, "en-US");
        Told(fonts.Find("Roboto", 700, true)).Should().Be("Roboto-BoldItalic.ttf");
        Told(fonts.Find("Noto Sans Khmer", 400, false)).Should().Be("NotoSansKhmer-VF.ttf wdth=100,wght=90");
        Told(fonts.Find("Unlisted", 400, false)).Should().Be("Unlisted-Regular.ttf");
        fonts.Find("../etc/outside", 400, false).Should().BeNull();
        fonts.Find(Path.Combine(_root, "etc", "outside"), 400, false).Should().BeNull();
    }

    [Fact]
    public void A_font_whose_weight_axis_has_another_scale_is_drawn_where_the_list_says()
    {
        Font("NotoSansKhmer-VF.ttf", Khmer, axes: [("wght", 26, 90, 190), ("wdth", 70, 100, 100)]);
        using var collection = new FontCollection(Fonts(Files, "en-US"));
        var primary = collection.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false);
        foreach (var (weight, expected) in new[] { (400, 90f), (700, 151f) })
        {
            var face = collection.Fallback(primary, Khmer, Khmer[0], false, weight, false)!;
            Axis(collection, face, weight, false, "wght").Should().Be(expected, "at 400 Khmer would be as black as it gets");
        }
    }

    static float Axis(FontCollection fonts, FontFace face, int weight, bool italic, string axis) =>
        HB.StyleGetValue(fonts.Slots[fonts.SlotFor(face, weight, 16, italic)].Font, HB.Tag(axis));

    [Fact]
    public void Text_is_drawn_on_the_axes_of_its_weight_style_and_family()
    {
        using var fonts = new FontCollection(Fonts(Axes, "en-US"));
        (float Weight, float Width, float Italic, bool Leans) At(string family, int weight, bool italic)
        {
            var slot = fonts.Slots[fonts.Resolve(FontFamily.Named(family), (FontWeight)weight, italic, 16)];
            return (HB.StyleGetValue(slot.Font, HB.Tag("wght")), HB.StyleGetValue(slot.Font, HB.Tag("wdth")), HB.StyleGetValue(slot.Font, HB.Tag("ital")), slot.IsItalic);
        }

        At("system-ui", 400, false).Should().Be((400, 100, 0, false));
        At("system-ui", 650, false).Should().Be((650, 100, 0, false));
        At("system-ui", 700, true).Should().Be((700, 100, 1, true));
        At("sans-serif-condensed", 400, false).Should().Be((400, 75, 0, false));
        At("sans-serif-medium", 400, false).Should().Be((500, 100, 0, false));
        At("sans-serif-medium", 700, false).Should().Be((800, 100, 0, false));

        fonts.FaceFor(FontFamily.SystemUI, FontWeight.Bold, true).IsItalic.Should().BeTrue("its own italic is drawn, not a leaned upright");
        fonts.FaceFor(FontFamily.SystemUI, FontWeight.Bold, false).Should().BeSameAs(fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false));
    }

    [Fact]
    public void A_font_the_list_leans_on_its_slant_axis_is_not_leaned_again()
    {
        Font("RobotoFlex-Regular.ttf", axes: [("wght", 100, 400, 900), ("slnt", -10, 0, 0)]);
        using var fonts = new FontCollection(Fonts(Axes, "en-US"));
        fonts.FaceFor(FontFamily.Named("roboto-flex"), FontWeight.Normal, true).IsItalic.Should().BeTrue();
        fonts.FaceFor(FontFamily.Named("roboto-flex"), FontWeight.Normal, false).IsItalic.Should().BeFalse();
    }

    [Fact]
    public void A_character_the_font_lacks_comes_from_the_family_of_its_script_in_the_texts_weight()
    {
        Font("NotoSansThai-Regular.ttf", Thai);
        Font("NotoSansThaiUI-Regular.ttf", Thai);
        Font("NotoSansThaiUI-Bold.ttf", Thai);
        using var fonts = Fonts(Files, "en-US");
        Told(fonts.Fallback(Primary(), Thai, 400)).Should().Be("NotoSansThaiUI-Regular.ttf", "a control has the family whose lines fit it");
        Told(fonts.Fallback(Primary(), "A" + Thai, 700)).Should().Be("NotoSansThaiUI-Bold.ttf");
        fonts.Fallback(Primary(), Hebrew, 400).Should().BeNull();
        fonts.Fallback(Primary(), "\uE200", 400).Should().BeNull("a private character means something else in each font");

        File.Delete(Path.Combine(_root, "fonts", "NotoSansThaiUI-Regular.ttf"));
        File.Delete(Path.Combine(_root, "fonts", "NotoSansThaiUI-Bold.ttf"));
        using var without = Fonts(Files, "en-US");
        Told(without.Fallback(Primary(), Thai, 400)).Should().Be("NotoSansThai-Regular.ttf", "what is listed isn't always there");
    }

    [Fact]
    public void The_family_that_names_a_script_goes_before_one_listed_earlier_that_only_has_the_letter()
    {
        Font("NotoSansThai-Regular.ttf", Khmer);
        Font("NotoSansKhmer-VF.ttf", Khmer);
        using (var fonts = Fonts(Files, "en-US"))
        {
            Told(fonts.Fallback(Primary(), Khmer, 400)).Should().Be("NotoSansKhmer-VF.ttf wdth=100,wght=90");
        }

        File.Delete(Path.Combine(_root, "fonts", "NotoSansKhmer-VF.ttf"));
        using var without = Fonts(Files, "en-US");
        Told(without.Fallback(Primary(), Khmer, 400)).Should().Be("NotoSansThai-Regular.ttf");
    }

    [Fact]
    public void A_serif_text_falls_back_to_the_fonts_listed_for_serif()
    {
        foreach (var file in new[] { "NotoSansHebrew-Regular", "NotoSansHebrew-Bold", "NotoSerifHebrew-Regular", "NotoSerifHebrew-Bold" })
        {
            Font(file + ".ttf", Hebrew);
        }

        using var fonts = Fonts(Instances, "en-US");
        Told(fonts.Fallback(Primary(), Hebrew, 700)).Should().Be("NotoSansHebrew-Bold.ttf");
        Told(fonts.Fallback(Primary("NotoSerif-Regular.ttf"), Hebrew, 700)).Should().Be("NotoSerifHebrew-Bold.ttf");
        Told(fonts.Fallback(Primary("DroidSansMono.ttf"), Hebrew, 400)).Should().Be("NotoSansHebrew-Regular.ttf");
    }

    [Fact]
    public void A_letter_a_named_family_lacks_comes_from_the_default_family_first()
    {
        Font("DroidSansMono.ttf", Hebrew);
        Font("NotoSansSymbols-Regular-Subsetted.ttf");
        using var fonts = Fonts(Instances, "en-US");
        Told(fonts.Fallback(Primary("DroidSansMono.ttf"), "A", 400)).Should().Be("RobotoStatic-Regular.ttf");
    }

    [Theory]
    [InlineData("", Han, 2)]
    [InlineData("en-US", Han, 2)]
    [InlineData("zh-CN", Han, 2)]
    [InlineData("zh-TW", Han, 3)]
    [InlineData("zh-Hant-HK", Han, 3)]
    [InlineData("yue-HK", Han, 3)]
    [InlineData("ja", Han, 0)]
    [InlineData("ja-JP-u-nu-latn", Han, 0)]
    [InlineData("ko-KR", Han, 1)]
    [InlineData("en-US,ja-JP", Han, 0)]
    [InlineData("fr-FR,ko-KR,ja-JP", Han, 1)]
    [InlineData("en-US", Kana, 0)]
    [InlineData("en-US", Hangul, 1)]
    public void A_han_character_has_the_form_of_the_languages_the_person_reads(string languages, string character, int face)
    {
        Collection("NotoSansCJK-Regular.ttc", character, 4);
        foreach (var xml in new[] { Files, Instances })
        {
            using var fonts = new FontCollection(Fonts(xml, languages));
            var found = fonts.Fallback(fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false), character, character[0], false, 400, false);
            found!.Index.Should().Be(face, "every face is listed under the Japanese one's PostScript name");
        }
    }

    /// <summary>Puts a font collection in the system's folder, of fonts that differ in nothing but their place.</summary>
    void Collection(string file, string first, int count)
    {
        var font = TestColorFont.Bytes("NotoSansCJK", first[0], color: false);
        int head = 12 + 4 * count, tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var all = new byte[head + font.Length * count];
        "ttcf"u8.CopyTo(all);
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(8), count);
        for (int i = 0; i < count; i++)
        {
            int start = head + i * font.Length;
            BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(12 + 4 * i), start);
            font.CopyTo(all, start);
            for (int t = 0; t < tables; t++)
            {
                var offset = all.AsSpan(start + 12 + 16 * t + 8);
                BinaryPrimitives.WriteInt32BigEndian(offset, BinaryPrimitives.ReadInt32BigEndian(offset) + start);
            }
        }

        File.WriteAllBytes(Path.Combine(_root, "fonts", file), all);
    }

    [Fact]
    public void The_emoji_font_is_the_first_the_system_uses_and_what_it_lacks_comes_from_the_next()
    {
        Font("NotoColorEmojiLegacy.ttf", "☀", color: true);
        Font("NotoColorEmoji.ttf", "☀", color: true);
        Font("NotoColorEmojiFlags.ttf", "⏩", color: true);
        using var fonts = Fonts(Instances, "en-US");
        Told(fonts.EmojiFont()).Should().Be("NotoColorEmoji.ttf");
        Told(fonts.Fallback(Primary(), "⏩", 400)).Should().Be("NotoColorEmojiFlags.ttf");
    }

    [Fact]
    public void A_sign_that_is_text_by_default_comes_from_a_font_of_symbols_before_an_emoji_font()
    {
        Font("NotoColorEmoji.ttf", "☀", color: true);
        using (var alone = Fonts(Instances, "en-US"))
        {
            Told(alone.Fallback(Primary(), "☂", 400)).Should().Be("NotoColorEmoji.ttf");
        }

        Font("NotoSansSymbols-Regular-Subsetted2.ttf", "☀");
        using var fonts = Fonts(Instances, "en-US");
        Told(fonts.Fallback(Primary(), "☂", 400)).Should().Be("NotoSansSymbols-Regular-Subsetted2.ttf");
        Told(fonts.Fallback(Primary(), "☂️", 400)).Should().Be("NotoColorEmoji.ttf");
    }

    [Fact]
    public void An_emoji_or_an_unknown_character_no_font_is_for_is_not_looked_for_in_the_fonts_of_scripts()
    {
        Font("NotoSansHebrew-Regular.ttf", "\u231A");
        using (var fonts = Fonts(Instances, "en-US"))
        {
            fonts.Fallback(Primary(), "\u231A", 400).Should().BeNull("a watch is an emoji");
            Told(fonts.Fallback(Primary(), "\u231C", 400)).Should().Be("NotoSansHebrew-Regular.ttf", "a corner is a sign, which can be in any font");
        }

        Font("NotoSansHebrew-Regular.ttf", "\u2072");
        using var unknown = Fonts(Instances, "en-US");
        unknown.Fallback(Primary(), "\u2072", 400).Should().BeNull("Unicode has no such character yet");
    }

    [Fact]
    public void A_makers_list_replaces_named_families_and_adds_its_own()
    {
        Font("Maker-Regular.ttf", folder: "product");
        Font("Maker-Bold.ttf", folder: "product");
        Font("MakerThai.ttf", Thai, folder: "product");
        Font("MakerHebrew.ttf", Hebrew, folder: "product");
        List("""
            <fonts-modification version="1">
                <family customizationType="new-named-family" name="sans-serif">
                    <font weight="400" style="normal">Maker-Regular.ttf</font>
                    <font weight="700" style="normal">Maker-Bold.ttf</font>
                </family>
                <family-list customizationType="new-named-family" name="maker-sans">
                    <family><font weight="400" style="normal">Maker-Regular.ttf</font></family>
                    <family><font weight="400" style="normal">MakerHebrew.ttf</font></family>
                </family-list>
                <alias name="maker-bold" to="sans-serif" weight="700" />
                <alias name="arial" to="nothing" />
            </fonts-modification>
            """, "fonts_customization.xml");
        using var fonts = Fonts(Files, "en-US");
        Told(fonts.Find("system-ui", 700, false)).Should().Be("Maker-Bold.ttf");
        Told(fonts.Find("maker-bold", 400, false)).Should().Be("Maker-Bold.ttf");
        Told(fonts.Find("arial", 400, false)).Should().Be("Maker-Regular.ttf");
        Told(fonts.Find("serif", 400, false)).Should().Be("NotoSerif-Regular.ttf");
        Told(fonts.Find("maker-sans", 400, false)).Should().Be("Maker-Regular.ttf");
    }

    [Theory]
    [InlineData("prepend", "MakerThai.ttf")]
    [InlineData("replace", "MakerThai.ttf")]
    [InlineData("append", "NotoSansThai-Regular.ttf")]
    public void A_makers_family_for_a_language_goes_where_its_operation_says(string operation, string expected)
    {
        Font("MakerThai.ttf", Thai, folder: "product");
        Font("NotoSansThai-Regular.ttf", Thai);
        List($"""
            <fonts-modification version="1">
                <family customizationType="new-locale-family" operation="{operation}" lang="und-Thai">
                    <font weight="400" style="normal">MakerThai.ttf</font>
                </family>
            </fonts-modification>
            """, "fonts_customization.xml");
        List(Files.Replace("variant=\"elegant\"", "").Replace("NotoSansThaiUI", "Gone"));
        var list = ReadList()!;
        using var fonts = new AndroidFonts(list, new ListedFonts(AndroidFonts.Files(_root)), "en-US");
        Told(fonts.Fallback(Primary(), Thai, 400)).Should().Be(expected);
        list.Fallback.Count(f => f.Writes(HB.Tag("Thai"))).Should().Be(operation == "replace" ? 2 : 3);
    }

    [Fact]
    public void The_newer_list_is_read_first_and_the_older_when_it_is_broken()
    {
        List(Files);
        List(Axes, "font_fallback.xml");
        Told(Fonts().Find("system-ui", 400, false)).Should().Be("Roboto-Regular.ttf wdth=100");
        List(Axes[..900], "font_fallback.xml");
        Told(Fonts().Find("system-ui", 400, false)).Should().Be("Roboto-Regular.ttf");
        List("<fonts-modification", "fonts_customization.xml");
        Told(Fonts().Find("system-ui", 400, false)).Should().Be("Roboto-Regular.ttf");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a list")]
    [InlineData("<familyset>")]
    [InlineData("<familyset/>")]
    [InlineData("<familyset></familyset>")]
    [InlineData("<fonts><family name=\"sans-serif\"><font>Roboto-Regular.ttf</font></family></fonts>")]
    [InlineData("<familyset><family name=\"sans-serif\"><font weight=\"400\">Roboto-Regular.ttf</font></family>")]
    [InlineData("<familyset><family name=\"sans-serif\"><font weight=400>Roboto-Regular.ttf</font></family></familyset>")]
    [InlineData("<familyset><family name=\"sans-serif\"><font>&#xD800;</font></family></familyset>")]
    [InlineData("<familyset><family name=\"sans-serif\"><font weight=\"400\">Missing.ttf</font></family></familyset>")]
    [InlineData("<familyset><family name=\"sans-serif\"><font/></family><family/><family-list name=\"a\"/><alias/></familyset>")]
    public void Without_a_list_that_can_be_read_fonts_are_found_by_their_files(string? xml)
    {
        Font("NotoSansCJK-Regular.ttc", Han);
        Font("Some Hebrew.ttf", Hebrew);
        Font("NotoColorEmoji.ttf", "☀", color: true);
        if (xml != null)
        {
            List(xml);
        }

        ReadList().Should().BeNull();
        using var fonts = Fonts();
        Told(fonts.Find("system-ui", 400, false)).Should().Be("Roboto-Regular.ttf");
        Told(fonts.Find("system-ui", 700, true)).Should().Be("Roboto-BoldItalic.ttf");
        Told(fonts.Find("monospace", 400, false)).Should().Be("DroidSansMono.ttf");
        Told(fonts.Find("serif", 700, false)).Should().Be("NotoSerif-Bold.ttf");
        Told(fonts.EmojiFont()).Should().Be("NotoColorEmoji.ttf");
        Told(fonts.Fallback(Primary(), Han, 400)).Should().Be("NotoSansCJK-Regular.ttc");
        Told(fonts.Fallback(Primary(), Hebrew, 400)).Should().Be("Some Hebrew.ttf");
    }

    [Fact]
    public void The_last_resort_is_a_file_that_is_there()
    {
        var files = AndroidFonts.Files(Path.Combine(_root, "fonts"));
        AndroidFonts.LastFile(files).Should().Be(Path.Combine(_root, "fonts", "Roboto-Regular.ttf"));
        File.Delete(Path.Combine(_root, "fonts", "Roboto-Regular.ttf"));
        AndroidFonts.LastFile(files).Should().Be(Path.Combine(_root, "fonts", "RobotoStatic-Regular.ttf"));
        AndroidFonts.LastFile(AndroidFonts.Files(Path.Combine(_root, "etc"))).Should().EndWith("Roboto-Regular.ttf");
    }

    [Fact]
    public void A_fallback_font_listed_once_for_every_weight_takes_the_texts_weight()
    {
        Font("NotoSansDevanagariUI-VF.ttf", Devanagari, axes: [("wght", 100, 100, 900)]);
        using var fonts = new FontCollection(Fonts(Axes, "en-US"));
        var primary = fonts.FaceFor(FontFamily.SystemUI, FontWeight.Normal, false);
        foreach (int weight in new[] { 400, 700 })
        {
            var face = fonts.Fallback(primary, Devanagari, Devanagari[0], false, weight, false)!;
            Axis(fonts, face, weight, false, "wght").Should().Be(weight, "the file's own default is thin");
        }
    }
}
