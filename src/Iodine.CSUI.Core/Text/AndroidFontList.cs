using System.Globalization;

namespace Iodine.CSUI.Typography;

/// <summary>
/// A font Android lists: a file, the face in it, and where on the face's axes it is drawn. Whether the file is there and
/// what it covers are found out when first asked, and kept.
/// </summary>
internal sealed class AndroidFont
{
    public required string Path { get; init; }
    public int Index { get; init; }
    public int Weight { get; init; } = 400;
    public bool Italic { get; init; }

    /// <summary>The named family whose fallback this font is for, or null when it is for all that have none of their own.</summary>
    public string? FallbackFor { get; init; }

    /// <summary>Whether it is listed once for every weight (<c>supportedAxes</c>, from Android 15).</summary>
    public bool EveryWeight { get; init; }

    /// <summary>Whether it is listed once for upright and italic, which its <c>ital</c> axis draws.</summary>
    public bool EverySlant { get; init; }

    /// <summary>Whether its <c>wght</c> axis is the text's weight. It isn't always: Khmer's ran from 26 to 190 in Android 8.</summary>
    public bool FollowsWeight { get; init; }

    /// <summary>The axes it is drawn at whatever the text's weight, as <see cref="SystemFontRef.Axes"/> has them.</summary>
    public string? Axes { get; init; }

    byte _exists;
    (uint First, uint Last)[]? _covers;

    public bool Exists
    {
        get
        {
            if (_exists == 0)
            {
                _exists = File.Exists(Path) ? (byte)2 : (byte)1;
            }

            return _exists == 2;
        }
    }

    public bool Covers(int cp)
    {
        if (_covers == null)
        {
            using var face = FontFace.Open(Path, Index);
            _covers = face is { Drawable: true } ? face.Ranges() : [];
        }

        return ListedFonts.Holds(_covers, (uint)cp);
    }

    /// <summary>Whether it covers all of a cluster but what needs no glyph.</summary>
    public bool Covers(ReadOnlySpan<char> cluster)
    {
        for (int i = 0; i < cluster.Length;)
        {
            int cp = UnicodeData.CodePointAt(cluster, i, out int length);
            if (!TextShaper.IsIgnorable(cp) && !Covers(cp))
            {
                return false;
            }

            i += length;
        }

        return true;
    }

    /// <summary>The font as the font collection opens it, drawn at <paramref name="weight"/> whatever the text's own, when one is given.</summary>
    public SystemFontRef Ref(bool italic = false, int? weight = null)
    {
        var axes = Axes;
        if (EverySlant && italic)
        {
            axes = With(axes, "ital=1");
        }

        if (FollowsWeight && weight is { } w)
        {
            axes = With(axes, string.Create(CultureInfo.InvariantCulture, $"wght={w}"));
        }

        return new SystemFontRef(Path, Index, null, axes);
    }

    public static string With(string? axes, string axis) => axes == null ? axis : axes + "," + axis;
}

/// <summary>A language a font is for or a person reads, and the script it is written in: 0 when the tag doesn't say.</summary>
internal readonly record struct AndroidLanguage(string Language, uint Script)
{
    /// <summary>The languages of a list of BCP 47 tags, as <c>zh-Hant,zh-Bopo</c>.</summary>
    public static AndroidLanguage[] Parse(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return [];
        }

        var parts = tags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var found = new AndroidLanguage[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            found[i] = One(parts[i]);
        }

        return found;
    }

    static AndroidLanguage One(string tag)
    {
        var subtags = tag.Split('-', '_');
        string language = subtags[0].ToLowerInvariant();
        bool traditional = language == "yue";
        for (int i = 1; i < subtags.Length; i++)
        {
            var s = subtags[i];
            if (s.Length == 1)
            {
                break;
            }

            if (s.Length == 4 && char.IsAsciiLetter(s[0]))
            {
                return new(language, HB.Tag(char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant()));
            }

            traditional |= language == "zh" && s.ToUpperInvariant() is "TW" or "HK" or "MO";
        }

        return new(language, language switch
        {
            "ja" => HB.Tag("Jpan"),
            "ko" => HB.Tag("Kore"),
            "zh" or "yue" => HB.Tag(traditional ? "Hant" : "Hans"),
            _ => 0,
        });
    }

    /// <summary>Whether a font for this language draws a script's letters, as Unicode gives a letter's script.</summary>
    public bool Writes(uint script) => Script != 0 && (Script == script
        || script == HB.Tag("Hani") && IsHan
        || (script == HB.Tag("Hira") || script == HB.Tag("Kana")) && (Script == HB.Tag("Jpan") || Script == HB.Tag("Hrkt"))
        || script == HB.Tag("Hang") && Script == HB.Tag("Kore")
        || script == HB.Tag("Bopo") && Script == HB.Tag("Hanb"));

    public bool IsHan => Script == HB.Tag("Hans") || Script == HB.Tag("Hant") || Script == HB.Tag("Hanb")
        || Script == HB.Tag("Jpan") || Script == HB.Tag("Kore");

    public bool IsEmoji => Script == HB.Tag("Zsye");

    public bool IsSymbols => Script == HB.Tag("Zsym");
}

/// <summary>A family Android lists: the fonts of its weights and styles, the languages it is for, and whether it is the tall one of a pair.</summary>
internal sealed class AndroidFamily(AndroidFont[] fonts, string? languages, bool elegant)
{
    public AndroidFont[] Fonts => fonts;
    public readonly AndroidLanguage[] Languages = AndroidLanguage.Parse(languages);

    /// <summary>Whether its lines are as tall as its script asks for, where another family of the script has them fit a control.</summary>
    public bool IsElegant => elegant;

    public bool IsEmoji => Array.Exists(Languages, static l => l.IsEmoji);

    /// <summary>Whether it draws what no one script owns: symbols, and the punctuation of East Asia.</summary>
    public bool IsGeneral => Languages.Length == 0 || Array.Exists(Languages, static l => l.IsSymbols || l.IsHan);

    public bool Writes(uint script) => Array.Exists(Languages, l => l.Writes(script));

    /// <summary>
    /// The font nearest a weight and style whose file is there, the first of those as near, by Android's own measure: a
    /// hundred of weight is one step and the wrong slant is two. <paramref name="family"/> is the family it is a fallback
    /// for: some fonts are for the serif one alone.
    /// </summary>
    public AndroidFont? Best(string? family, int weight, bool italic)
    {
        bool own = family != null && Array.Exists(fonts, f => Same(f.FallbackFor, family) && f.Exists);
        AndroidFont? best = null;
        int least = int.MaxValue;
        foreach (var font in fonts)
        {
            if (own ? !Same(font.FallbackFor, family) : font.FallbackFor != null)
            {
                continue;
            }

            int away = (font.EveryWeight ? 0 : Math.Abs(font.Weight / 100 - weight / 100)) + (font.EverySlant || font.Italic == italic ? 0 : 2);
            if (away < least && font.Exists)
            {
                (best, least) = (font, away);
            }
        }

        return best;
    }

    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The fonts an Android system lists for itself, in <c>/system/etc/font_fallback.xml</c> from Android 15 and
/// <c>/system/etc/fonts.xml</c> before, with what a phone's maker adds in <c>/product/etc/fonts_customization.xml</c>.
/// Read as the platform's own FontListParser, FontCustomizationParser and SystemFonts read them.
/// </summary>
internal sealed class AndroidFontList
{
    const string DefaultFamily = "sans-serif";

    readonly Dictionary<string, AndroidFamily[]> _named = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, (string To, int Weight)> _aliases = new(StringComparer.OrdinalIgnoreCase);
    readonly List<AndroidFamily> _fallback = [];

    AndroidFontList()
    {
    }

    /// <summary>The families tried for a character the text's own font lacks, in Android's order: the default family, then the unnamed ones.</summary>
    public IReadOnlyList<AndroidFamily> Fallback => _fallback;

    /// <summary>
    /// Reads the first of <paramref name="lists"/> that is there and whole, with its fonts in <paramref name="folder"/>, then
    /// the maker's list. Null if none is, or if the default family has no font: the caller finds fonts by their files then.
    /// </summary>
    public static AndroidFontList? Read(ReadOnlySpan<string> lists, string folder, string makersList, string makersFolder)
    {
        foreach (var path in lists)
        {
            if (TextOf(path) is not { } xml || Elements(xml, "familyset", folder) is not { } elements)
            {
                continue;
            }

            var list = new AndroidFontList();
            list.Add(elements);
            if (TextOf(makersList) is { } made && Elements(made, "fonts-modification", makersFolder) is { } changes)
            {
                list.Customize(changes);
            }

            if (list.Find(DefaultFamily, 400, false) != null)
            {
                return list;
            }
        }

        return null;
    }

    static string? TextOf(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The first family listed is a fallback for the others too, named as it is.</summary>
    void Add(List<Element> elements)
    {
        bool first = true;
        foreach (var e in elements)
        {
            if (e.To != null)
            {
                _aliases.TryAdd(e.Name!, (e.To, e.Weight));
                continue;
            }

            if (e.Name != null)
            {
                _named.TryAdd(e.Name, e.Families);
            }

            if (e.Name == null || first)
            {
                _fallback.AddRange(e.Families);
            }

            first = false;
        }
    }

    /// <summary>
    /// A maker's named family replaces the system's of that name, and one for a language goes before, after or in place of
    /// the first family that writes its script.
    /// </summary>
    void Customize(List<Element> changes)
    {
        foreach (var e in changes)
        {
            if (e.To == null && e.Name != null)
            {
                _named[e.Name] = e.Families;
            }
        }

        foreach (var e in changes)
        {
            if (e.To != null && _named.ContainsKey(e.To))
            {
                _aliases[e.Name!] = (e.To, e.Weight);
            }
        }

        var waiting = changes.FindAll(static e => e.To == null && e.Name == null && e.Families[0].Languages is [{ Script: not 0 }, ..]);
        var before = _fallback.ToArray();
        _fallback.Clear();
        foreach (var family in before)
        {
            var here = waiting.FindAll(e => family.Writes(e.Families[0].Languages[0].Script));
            waiting.RemoveAll(here.Contains);
            AddThose(here, "prepend");
            if (!AddThose(here, "replace"))
            {
                _fallback.Add(family);
            }

            AddThose(here, "append");
        }
    }

    bool AddThose(List<Element> changes, string operation)
    {
        int count = _fallback.Count;
        foreach (var e in changes)
        {
            if (e.Operation == operation)
            {
                _fallback.Add(e.Families[0]);
            }
        }

        return _fallback.Count > count;
    }

    /// <summary>
    /// The font of a named family nearest a weight and style. An alias can stand for a weight: text at 400 in
    /// <c>sans-serif-medium</c> is drawn at 500, and bolder text as much bolder than that.
    /// </summary>
    public SystemFontRef? Find(string name, int weight, bool italic)
    {
        int? drawn = null;
        if (!_named.TryGetValue(name, out var families) && _aliases.TryGetValue(name, out var alias))
        {
            _named.TryGetValue(alias.To, out families);
            if (alias.Weight != 400)
            {
                drawn = weight = Math.Clamp(weight + alias.Weight - 400, 1, 1000);
            }
        }

        families ??= Same(name, DefaultFamily) && _fallback.Count > 0 ? [_fallback[0]] : ByFile(name);
        return families?[0].Best(null, weight, italic)?.Ref(italic, drawn);
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The family whose files are called what a font is: <c>Noto Sans Khmer</c> is <c>NotoSansKhmer-VF.ttf</c>. Android gives
    /// its default family for such a name.
    /// </summary>
    AndroidFamily[]? ByFile(string name)
    {
        var wanted = name.Replace(" ", "").AsSpan();
        foreach (var families in _named.Values)
        {
            if (IsCalled(families[0], wanted))
            {
                return families;
            }
        }

        foreach (var family in _fallback)
        {
            if (IsCalled(family, wanted))
            {
                return [family];
            }
        }

        return null;
    }

    static bool IsCalled(AndroidFamily family, ReadOnlySpan<char> name)
    {
        var file = Path.GetFileNameWithoutExtension(family.Fonts[0].Path.AsSpan());
        int dash = file.IndexOf('-');
        return (dash < 0 ? file : file[..dash]).Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The name of the first named family a file is of, which some fallback fonts are for.</summary>
    public string? NameOf(string path)
    {
        foreach (var (name, families) in _named)
        {
            foreach (var family in families)
            {
                if (Array.Exists(family.Fonts, f => f.Path == path))
                {
                    return name;
                }
            }
        }

        return null;
    }

    /// <summary>The families a named one lists after its first, which are tried before any other for what the first lacks.</summary>
    public ReadOnlySpan<AndroidFamily> Next(string? name) =>
        name != null && _named.TryGetValue(name, out var families) ? families.AsSpan(1) : default;

    /// <summary>A named family or one for languages, or an alias when <paramref name="To"/> is given.</summary>
    readonly record struct Element(string? Name, AndroidFamily[] Families, string? Operation, string? To = null, int Weight = 400);

    /// <summary>What a list has under its root, or null if it is cut short or isn't such a list.</summary>
    static List<Element>? Elements(string xml, string root, string folder)
    {
        var reader = new SvgXmlReader(xml);
        try
        {
            while (reader.Read())
            {
                if (reader.NodeType == SvgXmlReader.Kind.Element)
                {
                    return reader.LocalName == root && !reader.IsEmptyElement ? Elements(reader, folder) : null;
                }
            }
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            return null;
        }

        return null;
    }

    static List<Element>? Elements(SvgXmlReader reader, string folder)
    {
        var found = new List<Element>();
        while (Child(reader, 1) is { } tag)
        {
            var name = reader.GetAttribute("name");
            if (tag == "alias")
            {
                if (name != null && reader.GetAttribute("to") is { } to)
                {
                    found.Add(new Element(name, [], null, to, Number(reader.GetAttribute("weight"), 400)));
                }
            }
            else if (tag == "family")
            {
                var operation = reader.GetAttribute("operation");
                if (Family(reader, folder) is { } family)
                {
                    found.Add(new Element(name, [family], operation));
                }
            }
            else if (tag == "family-list" && name != null)
            {
                var families = new List<AndroidFamily>();
                while (Child(reader, 2) is { } inner)
                {
                    if (inner == "family" && Family(reader, folder) is { } family)
                    {
                        families.Add(family);
                    }
                }

                if (families.Count > 0)
                {
                    found.Add(new Element(name, families.ToArray(), null));
                }
            }
        }

        return reader.NodeType == SvgXmlReader.Kind.EndElement ? found : null;
    }

    /// <summary>
    /// Moves to the next element <paramref name="depth"/> deep, past what is inside the ones before it, and gives its name:
    /// null at the end of the element that holds it, or of the text.
    /// </summary>
    static string? Child(SvgXmlReader reader, int depth)
    {
        if (reader.NodeType == SvgXmlReader.Kind.Element && reader.IsEmptyElement && reader.Depth < depth)
        {
            return null;
        }

        while (reader.Read())
        {
            if (reader.NodeType == SvgXmlReader.Kind.Element && reader.Depth == depth)
            {
                return reader.LocalName;
            }

            if (reader.NodeType == SvgXmlReader.Kind.EndElement && reader.Depth < depth)
            {
                return null;
            }
        }

        return null;
    }

    static AndroidFamily? Family(SvgXmlReader reader, string folder)
    {
        int depth = reader.Depth + 1;
        var languages = reader.GetAttribute("lang");
        bool elegant = reader.GetAttribute("variant") == "elegant";
        bool ignored = reader.GetAttribute("ignore") is "true" or "1";
        var fonts = new List<AndroidFont>();
        while (Child(reader, depth) is { } tag)
        {
            if (tag == "font" && Font(reader, folder) is { } font)
            {
                fonts.Add(font);
            }
        }

        return ignored || fonts.Count == 0 ? null : new AndroidFamily(fonts.ToArray(), languages, elegant);
    }

    /// <summary>
    /// A font, whose file's name is the element's text. The PostScript name some have is not kept: all the faces of the
    /// East Asian collection are listed under the Japanese one's, and the index tells them apart.
    /// </summary>
    static AndroidFont? Font(SvgXmlReader reader, string folder)
    {
        int depth = reader.Depth;
        int index = Number(reader.GetAttribute("index"), 0), weight = Number(reader.GetAttribute("weight"), 400);
        bool italic = reader.GetAttribute("style") == "italic";
        var fallbackFor = reader.GetAttribute("fallbackFor");
        var supported = (reader.GetAttribute("supportedAxes") ?? "").Split(',', StringSplitOptions.TrimEntries);
        bool everyWeight = supported.Contains("wght"), everySlant = supported.Contains("ital"), followsWeight = everyWeight;
        string? axes = null;
        string file = "";
        if (reader.IsEmptyElement)
        {
            return null;
        }

        reader.WantText = true;
        while (reader.Read() && !(reader.NodeType == SvgXmlReader.Kind.EndElement && reader.Depth <= depth))
        {
            if (reader.NodeType == SvgXmlReader.Kind.Text && reader.Depth == depth + 1)
            {
                file += reader.Value;
            }
            else if (reader.NodeType == SvgXmlReader.Kind.Element && reader.LocalName == "axis"
                && reader.GetAttribute("tag") is { Length: 4 } tag
                && float.TryParse(reader.GetAttribute("stylevalue"), NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                if (tag == "wght" && (everyWeight || value == weight))
                {
                    followsWeight = true;
                }
                else if (tag != "ital" || !everySlant)
                {
                    axes = AndroidFont.With(axes, string.Create(CultureInfo.InvariantCulture, $"{tag}={value}"));
                }
            }
        }

        reader.WantText = false;
        file = file.Trim();
        return file.Length == 0 ? null : new AndroidFont
        {
            Path = System.IO.Path.Join(folder, file),
            Index = index,
            Weight = weight,
            Italic = italic,
            FallbackFor = fallbackFor,
            EveryWeight = everyWeight,
            EverySlant = everySlant,
            FollowsWeight = followsWeight,
            Axes = axes,
        };
    }

    static int Number(string? text, int otherwise) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : otherwise;
}
