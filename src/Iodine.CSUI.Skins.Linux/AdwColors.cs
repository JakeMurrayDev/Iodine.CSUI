using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Linux;

/// <summary>
/// libadwaita's shades that no token of the theme is. Most are a share of the text's own color, as its stylesheet has them,
/// so they follow it in light and dark. For someone who asks for more contrast controls get an edge, as libadwaita gives
/// them, and in their contrast theme the surfaces give way to its own.
/// </summary>
internal static class AdwColors
{
    /// <summary>The near black that libadwaita's text and shades are made of.</summary>
    public static readonly Rgba Ink = Rgba.Hex(0x000006);

    static bool Strong => Preferences.IncreaseContrast;

    static bool Theirs => Strong && Preferences.ContrastColors is not null;

    static Rgba Surface(Theme theme, Rgba light, Rgba dark) => Theirs ? theme.Background : theme.IsDark ? dark : light;

    /// <summary>A share of the text's color, in per cent.</summary>
    static Rgba Share(Theme theme, float percent) => theme.Text.WithAlpha(theme.Text.A * percent / 100);

    public static Rgba Share3(Theme theme) => Share(theme, 3);

    public static Rgba Share4(Theme theme) => Share(theme, 4);

    public static Rgba Share7(Theme theme) => Share(theme, 7);

    public static Rgba Share8(Theme theme) => Share(theme, 8);

    public static Rgba Share10(Theme theme) => Share(theme, 10);

    public static Rgba Share13(Theme theme) => Share(theme, 13);

    public static Rgba Share15(Theme theme) => Share(theme, 15);

    public static Rgba Share16(Theme theme) => Share(theme, 16);

    public static Rgba Share19(Theme theme) => Share(theme, 19);

    public static Rgba Share30(Theme theme) => Share(theme, 30);

    public static Rgba Share35(Theme theme) => Share(theme, 35);

    public static Rgba Share40(Theme theme) => Share(theme, 40);

    /// <summary>A fill of what can't be used: half as strong.</summary>
    public static Rgba Faded(Rgba fill) => fill.WithAlpha(fill.A / 2);

    /// <summary>
    /// What lies on a fill that is <see cref="Faded"/>, such as a button's title. libadwaita fades a control as one picture,
    /// so the fill never shows through its title. An opacity here fades each part by itself, so this is the color such a
    /// title has over the page, solid.
    /// </summary>
    public static Rgba OnFaded(Theme theme, Rgba color) => Accents.Mix(theme.Background, color, 0.5f);

    public static Rgba Trough(Theme theme) => Strong ? theme.Border : Share(theme, 15);

    public static Rgba TroughHover(Theme theme) => Strong ? theme.Border : Share(theme, 20);

    public static Rgba TroughActive(Theme theme) => Strong ? theme.BorderStrong : Share(theme, 25);

    /// <summary>What GNOME draws at a third of the text's strength: a submenu's arrow, the ring of a menu's radio item.</summary>
    public static Rgba Dimmer(Theme theme) => Strong ? theme.TextMuted : Share(theme, 30);

    public static Rgba PopoverEdge(Theme theme) => Strong ? theme.Border : Rgba.Black.WithAlpha(0.05f);

    /// <summary>The edge a control has only for someone who asks for more contrast.</summary>
    public static Rgba Edge(Theme theme) => Strong ? theme.BorderStrong : Rgba.Transparent;

    public static Rgba Line(Theme theme) => Strong ? theme.Border : theme.IsDark ? Ink.WithAlpha(0.36f) : Ink.WithAlpha(0.07f);

    public static Rgba Written(Theme theme) => Strong ? theme.Accent : Accents.Written(theme.Accent, theme.IsDark);

    public static Rgba WrittenHover(Theme theme) => Strong ? theme.AccentHover : Accents.Mix(Written(theme), Rgba.White, 0.15f);

    public static Rgba Red(Theme theme, float part) => theme.Danger.WithAlpha(part);

    public static Rgba Card(Theme theme) => Surface(theme, Rgba.White, Rgba.White.WithAlpha(0.08f));

    public static Rgba CardInside(Theme theme) => Theirs ? theme.Background : Ink.WithAlpha(theme.IsDark ? 0.18f : 0.035f);

    public static Rgba CardEdge(Theme theme) => Strong ? theme.Border : Ink.WithAlpha(0.03f);

    public static Rgba ColumnTitle(Theme theme) => Strong ? theme.TextMuted : Share(theme, 40);

    public static Rgba ColumnTitleHover(Theme theme) => Strong ? theme.Text : Share(theme, 70);

    public static Rgba Sidebar(Theme theme) => Surface(theme, Rgba.Hex(0xEBEBED), Rgba.Hex(0x2E2E32));

    public static Rgba Popover(Theme theme) => Surface(theme, Rgba.White, Rgba.Hex(0x36363A));

    public static Rgba Tooltip(Theme theme) => Theirs ? Rgba.Black : Ink.WithAlpha(0.8f);

    public static Rgba Dialog(Theme theme) => Surface(theme, Rgba.Hex(0xFAFAFB), Rgba.Hex(0x36363A));

    public static Rgba Banner(Theme theme) =>
        Theirs ? theme.Background : Accents.Mix(theme.Background, Rgba.Hex(0x7D7D83), Strong ? 0 : 0.3f);

    public static Rgba Knob(Theme theme) => Strong ? theme.Background : theme.IsDark ? Rgba.Hex(0xD2D2D2) : Rgba.White;

    public static Rgba KnobHover(Theme theme) => Strong ? theme.Background : Rgba.White;

    public static Rgba KnobOn(Theme theme) => Strong ? theme.TextOnAccent : Rgba.White;

    public static Rgba ActiveToggle(Theme theme) => Theirs ? theme.Accent : theme.IsDark ? Rgba.White.WithAlpha(0.2f) : Rgba.White;

    public static Rgba ActiveToggleText(Theme theme) => Theirs ? theme.TextOnAccent : theme.Text;

    public static Rgba Highlight(Theme theme) => Theirs ? theme.Accent : Share(theme, 10);

    public static Rgba HighlightHover(Theme theme) => Theirs ? theme.AccentHover : Share(theme, 13);

    public static Rgba HighlightActive(Theme theme) => Theirs ? theme.AccentPressed : Share(theme, 19);

    public static Rgba Chosen(Theme theme) => Theirs ? theme.Accent : theme.Accent.WithAlpha(0.25f);

    public static Rgba ChosenHover(Theme theme) => Theirs ? theme.AccentHover : theme.Accent.WithAlpha(0.32f);

    public static Rgba ChosenActive(Theme theme) => Theirs ? theme.AccentPressed : theme.Accent.WithAlpha(0.39f);

    public static Rgba OnChosen(Theme theme) => Theirs ? theme.TextOnAccent : theme.Text;
}
