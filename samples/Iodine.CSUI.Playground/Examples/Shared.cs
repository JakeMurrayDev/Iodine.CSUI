namespace Iodine.CSUI.Examples;

/// <summary>Visual constants for the sample apps and their benchmarks.</summary>
public static class AppTheme
{
    public static readonly Rgba Background = Rgba.Hex(0x16181D);
    public static readonly Rgba Surface = Rgba.Hex(0x1E2128);
    public static readonly Rgba Border = Rgba.Hex(0x2A2E37);
    public static readonly Rgba RowBorder = Rgba.Hex(0x22252C);
    public static readonly Rgba Text = Rgba.Hex(0xE6E6E6);
    public static readonly Rgba Muted = Rgba.Hex(0x8A90A0);
    public static readonly Rgba Accent = Rgba.Hex(0x4C8DFF);
    public static readonly Rgba Selected = Rgba.Hex(0x23395C);
    public static readonly Rgba RowHover = Rgba.Hex(0x232731);
    public static readonly Rgba Button = Rgba.Hex(0x2A2E37);
    public static readonly Rgba ButtonHover = Rgba.Hex(0x363B47);
    public static readonly Rgba Danger = Rgba.Hex(0xE5484D);
    public static readonly Rgba DangerHover = Rgba.Hex(0x5A2326);

    public const float HeaderHeight = 52;
    public const float ToolbarHeight = 55;   // 12 + 30 + 12 + 1px border
    public const float RowHeight = 28;

    /// <summary>Logical y of the vertical center of row <paramref name="index"/> (unscrolled).</summary>
    public static float RowCenterY(int index) => HeaderHeight + ToolbarHeight + index * RowHeight + RowHeight / 2;

    public static Rgba CellColor(float hue) => Rgba.Hsl(hue, 0.55f, 0.45f);
}

/// <summary>Deterministic row labels (same recipe as js-framework-benchmark).</summary>
public sealed class DataGen
{
    static readonly string[] Adjectives = ["pretty", "large", "big", "small", "tall", "short", "long", "handsome", "plain", "quaint", "clean", "elegant", "easy", "angry", "crazy", "helpful", "mushy", "odd", "unsightly", "adorable", "important", "inexpensive", "cheap", "expensive", "fancy"];
    static readonly string[] Colours = ["red", "yellow", "blue", "green", "pink", "brown", "purple", "brown", "white", "black", "orange"];
    static readonly string[] Nouns = ["table", "chair", "house", "bbq", "desk", "car", "pony", "cookie", "sandwich", "burger", "pizza", "mouse", "keyboard"];

    readonly Random _rng;
    int _nextId = 1;

    public DataGen(int seed = 42) => _rng = new Random(seed);

    public (int Id, string Label) Next() =>
        (_nextId++, $"{Adjectives[_rng.Next(Adjectives.Length)]} {Colours[_rng.Next(Colours.Length)]} {Nouns[_rng.Next(Nouns.Length)]}");
}
