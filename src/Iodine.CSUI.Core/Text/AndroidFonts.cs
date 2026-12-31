using System.Globalization;

namespace Iodine.CSUI.Typography;

/// <summary>
/// Android: the families, weights and fallback order the system lists for itself (<see cref="AndroidFontList"/>), chosen
/// among as its text engine, Minikin, chooses. Where the list is missing or broken, the font files themselves.
/// </summary>
internal sealed class AndroidFonts : SystemFonts
{
    const string Folder = "/system/fonts", MakersFolder = "/product/fonts";
    const int LanguagesCompared = 8;

    static readonly Lazy<AndroidFontList?> s_system = new(static () => AndroidFontList.Read(
        ["/system/etc/font_fallback.xml", "/system/etc/fonts.xml"], Folder, "/product/etc/fonts_customization.xml", MakersFolder));

    static readonly uint s_unknown = HB.Tag("Zzzz");

    readonly AndroidFontList? _list;
    readonly ListedFonts _listed;
    readonly AndroidLanguage[] _languages;
    readonly Dictionary<(uint Script, bool Emoji, string? Family), AndroidFamily[]> _orders = new();

    public AndroidFonts() : this(s_system.Value, new ListedFonts(), Languages) { }

    /// <summary>Fonts from a list, or from <paramref name="listed"/> when there is none, for a person who reads <paramref name="languages"/>.</summary>
    public AndroidFonts(AndroidFontList? list, ListedFonts listed, string languages)
    {
        _list = list;
        _listed = listed;
        _languages = AndroidLanguage.Parse(languages);
        if (_languages.Length > LanguagesCompared)
        {
            _languages = _languages[..LanguagesCompared];
        }
    }

    /// <summary>
    /// The languages the person reads, the most preferred first, as Android's <c>LocaleList.toLanguageTags</c> gives them
    /// (<c>en-US,ja-JP</c>). They choose among the Chinese, Japanese and Korean forms of one character. The app sets them
    /// before its first text; the UI culture stands in until then, and names no language in an app built without cultures.
    /// </summary>
    public static string Languages
    {
        get => field ?? CultureInfo.CurrentUICulture.Name;
        set;
    }

    /// <summary>The files to look for when the system's list can't be read. Every other font is searched for a character they lack.</summary>
    public static FontListing Files() => Files(Folder, MakersFolder);

    public static FontListing Files(params string[] directories) => new()
    {
        Directories = directories,
        Interface =
        [
            new("Roboto-Regular.ttf", "Roboto-Bold.ttf", "Roboto-Italic.ttf", "Roboto-BoldItalic.ttf"),
            new("RobotoStatic-Regular.ttf"),
            new("DroidSans.ttf", "DroidSans-Bold.ttf"),
        ],
        Monospace = [new("DroidSansMono.ttf"), new("CutiveMono.ttf")],
        Serif = [new("NotoSerif-Regular.ttf", "NotoSerif-Bold.ttf", "NotoSerif-Italic.ttf", "NotoSerif-BoldItalic.ttf")],
        Emoji = ["NotoColorEmoji.ttf"],
        Fallback =
        [
            new("NotoSansSymbols-Regular-Subsetted.ttf"), new("NotoSansCJK-Regular.ttc"), new("NotoColorEmojiFlags.ttf"),
            new("NotoSansSymbols-Regular-Subsetted2.ttf"), new("NotoNaskhArabicUI-Regular.ttf", "NotoNaskhArabicUI-Bold.ttf"),
            new("NotoSansHebrew-Regular.ttf", "NotoSansHebrew-Bold.ttf"), new("NotoSansThaiUI-Regular.ttf", "NotoSansThaiUI-Bold.ttf"),
            new("NotoSansDevanagariUI-VF.ttf"), new("NotoSansDevanagariUI-Regular.ttf", "NotoSansDevanagariUI-Bold.ttf"),
        ],
    };

    /// <summary>The first of the interface's font files that is there.</summary>
    public static string LastFile(FontListing listing)
    {
        foreach (var family in listing.Interface)
        {
            foreach (var directory in listing.Directories)
            {
                var path = Path.Combine(directory, family.Regular);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return Path.Combine(listing.Directories[0], listing.Interface[0].Regular);
    }

    /// <summary>The generic families are Android's own names but for the interface's, which is <c>sans-serif</c>.</summary>
    public override SystemFontRef? Find(string family, int weight, bool italic) =>
        _list?.Find(family.Equals("system-ui", StringComparison.OrdinalIgnoreCase) ? "sans-serif" : family, weight, italic)
        ?? _listed.Find(family, weight, italic);

    /// <summary>The first emoji font. Android keeps the flags in another, which fallback finds.</summary>
    public override SystemFontRef? EmojiFont()
    {
        foreach (var family in _list?.Fallback ?? [])
        {
            if (family.IsEmoji && family.Best(null, 400, false) is { } font)
            {
                return font.Ref();
            }
        }

        return _listed.EmojiFont();
    }

    public override SystemFontRef? Fallback(FontFace primary, ReadOnlySpan<char> text, int weight)
    {
        if (_list == null)
        {
            return _listed.Fallback(primary, text, weight);
        }

        int first = UnicodeData.CodePointAt(text, 0, out _), cp = TextShaper.FirstMissing(primary, text, first);
        if (ListedFonts.IsPrivateUse(cp))
        {
            return null;
        }

        var name = _list.NameOf(primary.Path);
        AndroidFamily? partly = null;
        foreach (var family in Order(UnicodeData.ScriptTag(TextShaper.ClusterScript(text)), TextShaper.WantsEmoji(text, first), name))
        {
            if (family.Best(name, 400, false) is not { } regular || !regular.Covers(cp))
            {
                continue;
            }

            if (regular.Covers(text))
            {
                return family.Best(name, weight, false)?.Ref();
            }

            partly ??= family;
        }

        return partly?.Best(name, weight, false)?.Ref();
    }

    /// <summary>
    /// The families to try for a script, best first, so the first that covers a cluster is the one Minikin's scores pick and
    /// the files after it stay closed. Minikin looks at every family that has the character, as it knows what each covers
    /// from the system's start; here a file is opened to find out. So the families that name the script come first, then
    /// those for what no script owns, and only then the rest, some 130 of them.
    /// </summary>
    AndroidFamily[] Order(uint script, bool emoji, string? name)
    {
        if (!_orders.TryGetValue((script, emoji, name), out var order))
        {
            _orders[(script, emoji, name)] = order =
            [
                .. _list!.Next(name),
                .. _list.Fallback.Where(f => Turn(f, script, emoji) != Never)
                    .OrderBy(f => Turn(f, script, emoji)).ThenByDescending(Liking).ThenBy(static f => f.IsElegant),
            ];
        }

        return order;
    }

    const int Never = int.MaxValue;

    /// <summary>
    /// An emoji goes to the emoji fonts first, and a sign that is text by default to them only after the fonts of symbols.
    /// An emoji none of them has, or a character newer than these tables, isn't looked for among the fonts of scripts.
    /// </summary>
    int Turn(AndroidFamily family, uint script, bool emoji) =>
        family.IsEmoji ? emoji ? 0 : 4
        : ReferenceEquals(family, _list!.Fallback[0]) ? 1
        : family.Writes(script) ? 2
        : family.IsGeneral ? 3
        : emoji || script == s_unknown ? Never : 5;

    /// <summary>Minikin's score for the person's languages: 3 for one the family is for, 1 for its script alone, an earlier one outweighing all later.</summary>
    int Liking(AndroidFamily family)
    {
        int score = 0;
        foreach (var wanted in _languages)
        {
            int best = 0;
            foreach (var language in family.Languages)
            {
                if (wanted.Script != 0 && language.Script == wanted.Script)
                {
                    best = Math.Max(best, language.Language == wanted.Language ? 3 : 1);
                }
            }

            score = score * 5 + best;
        }

        return score;
    }

    public override void Dispose() => _listed.Dispose();
}
