using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>Colors of Flotilla's own, beside a theme's.</summary>
/// <param name="Rail">Behind the flags.</param>
/// <param name="Bunting">Behind a picture that isn't here yet, and a message that isn't.</param>
/// <param name="Named">Behind a name spoken to.</param>
/// <param name="Ink">Of what the UI thread did, in the engine's graph.</param>
/// <param name="Slack">Of what it waited for there.</param>
sealed record Colors(Rgba Rail, Rgba Bunting, Rgba Named, Rgba Ink, Rgba Slack);

/// <summary>What the views share: the themes and small parts.</summary>
static class Look
{
    // the four colors flags at sea are made in, besides white and black
    public static readonly Rgba Blue = Rgba.Hex(0x1F5FA8), Red = Rgba.Hex(0xCE2B37), Yellow = Rgba.Hex(0xF4BF27), Black = Rgba.Hex(0x15242D);

    public static readonly Theme Day = (Themes.LightTheme with
    {
        Name = "Flotilla day",
        Background = Rgba.Hex(0xFBFCFC),
        Surface = Rgba.Hex(0xEEF2F4),
        SurfaceRaised = Rgba.White,
        Text = Rgba.Hex(0x15242D),
        TextMuted = Rgba.Hex(0x566973),
        TextOnAccent = Rgba.White,
        Border = Rgba.Hex(0xD6DFE4),
        BorderStrong = Rgba.Hex(0xB4C2CA),
        Accent = Blue,
        AccentHover = Rgba.Hex(0x1A5394),
        AccentPressed = Rgba.Hex(0x15467D),
        Focus = Blue,
        Selection = Rgba.Hex(0xD5E3F2),
        Danger = Red,
    }).With(new Colors(Rgba.Hex(0xDFE7EB), Rgba.Hex(0xE3EAED), Rgba.Hex(0xFCEFC4), Blue, Rgba.Hex(0xB4C2CA)));

    public static readonly Theme Night = (Themes.DarkTheme with
    {
        Name = "Flotilla night",
        Background = Rgba.Hex(0x121C22),
        Surface = Rgba.Hex(0x18242C),
        SurfaceRaised = Rgba.Hex(0x20303A),
        Text = Rgba.Hex(0xE4ECF0),
        TextMuted = Rgba.Hex(0x93A6B0),
        TextOnAccent = Rgba.Hex(0x0A161E),
        Border = Rgba.Hex(0x273842),
        BorderStrong = Rgba.Hex(0x3C515D),
        Accent = Rgba.Hex(0x6AAAF0),
        AccentHover = Rgba.Hex(0x82B8F3),
        AccentPressed = Rgba.Hex(0x5595DA),
        Focus = Rgba.Hex(0x6AAAF0),
        Selection = Rgba.Hex(0x23405C),
        Danger = Rgba.Hex(0xF0656F),
    }).With(new Colors(Rgba.Hex(0x0C1419), Rgba.Hex(0x22313A), Rgba.Hex(0x4A3F17), Rgba.Hex(0x6AAAF0), Rgba.Hex(0x3C515D)));

    public static void UseThemes()
    {
        (Themes.LightTheme, Themes.DarkTheme) = (Day, Night);
        Themes.MoreContrast = Stronger;
    }

    /// <summary>A theme for a person who asks for more contrast. A contrast theme knows nothing of Flotilla's own colors, so its own take their place.</summary>
    static Theme Stronger(Theme theme)
    {
        if (Preferences.ContrastColors is not { } colors)
        {
            return theme.WithMoreContrast();
        }

        var strong = theme.WithContrastColors(colors);
        return strong.With(new Colors(strong.Background, strong.Background, strong.Background, strong.Text, strong.BorderStrong));
    }

    /// <summary>A line of text that ends in dots where it doesn't fit.</summary>
    public static Node Line(Func<string> text) => Text(text).NoWrap().Truncate().MinW(0);

    /// <summary>A button that is only a word or a mark.</summary>
    public static Node Quiet(string label, Action does, params ReadOnlySpan<Node> content) => new Button().Root(Div()).MinH(30).MinW(30).Px(8).Gap(6).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Rounded(6)
        .Cursor(CursorStyle.Pointer).Label(label).TextColor(static t => t.TextMuted)
        .Hover(static s => s.Bg(static t => t.Surface).TextColor(static t => t.Text))
        .Active(static s => s.Bg(static t => t.SurfaceRaised))
        .OnClick(_ => does()).Children(content);

    /// <summary>A person's picture.</summary>
    public static Node Face(Fleet fleet, Func<int> person, float side) => Div().Size(side).FlexNone().Rounded(side * 0.28f).Bg(static t => t.Get<Colors>().Bunting).AccessibilityHidden()
        .Child(Image(() => person() is >= 0 and var who && who != Harbor.Me ? fleet.Pictures.Of(new Media(MediaKind.Avatar, who)) : null, ImageFit.Cover).Size(side).Rounded(side * 0.28f));

    /// <summary>A number in a pill, hidden at none.</summary>
    public static Node Count(Func<int> count) => Div().MinH(17).MinW(17).Px(5).FlexNone().RoundedFull().FlexRow().ItemsCenter().JustifyCenter().Bg(Red).Hidden(() => count() == 0)
        .Child(Text(t => _ = count() is var n && n > 99 ? t.Append("99+") : t.Append(n)).TextSize(11).SemiBold().TextColor(Rgba.White).NoWrap());

    /// <summary>
    /// A community's flag. Each letter's flag at sea is one of a few patterns in the same few colors, so that they can be
    /// told apart from far away, which is what a mark in a long narrow list has to do too.
    /// </summary>
    public static Node Flag(Func<int> community, float width, float height) => Canvas(community, static (canvas, number) =>
    {
        var (w, h) = (canvas.Size.Width, canvas.Size.Height);
        int pattern = number % 13, colors = ((number / 13) + (number * 5)) % 7;
        var (one, two) = colors switch
        {
            0 => (Blue, Rgba.White),
            1 => (Red, Rgba.White),
            2 => (Yellow, Blue),
            3 => (Rgba.White, Black),
            4 => (Yellow, Red),
            5 => (Blue, Yellow),
            _ => (Red, Yellow),
        };
        canvas.FillRect(new Bounds(0, 0, w, h), one);
        switch (pattern)
        {
            case 0:
                canvas.FillRect(new Bounds(w / 2, 0, w / 2, h), two);
                break;
            case 1:
                canvas.FillRect(new Bounds(0, h / 2, w, h / 2), two);
                break;
            case 2:
                canvas.FillRect(new Bounds((w / 2) - (h * 0.13f), 0, h * 0.26f, h), two);
                canvas.FillRect(new Bounds(0, h * 0.37f, w, h * 0.26f), two);
                break;
            case 3:
                Slant(canvas, 0, 0, w, h, h * 0.24f, two);
                Slant(canvas, 0, h, w, 0, h * 0.24f, two);
                break;
            case 4:
                canvas.FillRect(new Bounds(w * 0.29f, h * 0.27f, w * 0.42f, h * 0.46f), two);
                break;
            case 5:
                canvas.FillRect(new Bounds(w / 2, 0, w / 2, h / 2), two);
                canvas.FillRect(new Bounds(0, h / 2, w / 2, h / 2), two);
                break;
            case 6:
                canvas.FillRect(new Bounds(w / 3, 0, w / 3, h), two);
                break;
            case 7:
                canvas.FillRect(new Bounds(0, h / 3, w, h / 3), two);
                break;
            case 8:
                canvas.FillRect(new Bounds((w / 2) - (h * 0.27f), h * 0.23f, h * 0.54f, h * 0.54f), two, Corners.All(h * 0.27f));
                break;
            case 9:
                canvas.FillArea([new Point(0, 0), new Point(w, h)], h, two);
                break;
            case 10:
                for (int i = 1; i < 6; i += 2)
                {
                    canvas.FillRect(new Bounds(w * i / 6, 0, w / 6, h), two);
                }

                break;
            case 11:
                canvas.FillRect(new Bounds(w * 0.16f, h * 0.2f, w * 0.68f, h * 0.6f), two);
                canvas.FillRect(new Bounds(w * 0.34f, h * 0.38f, w * 0.32f, h * 0.24f), one);
                break;
            default:
                for (int i = 0; i < 12; i++)
                {
                    if ((i + (i / 4)) % 2 == 0)
                    {
                        canvas.FillRect(new Bounds(w * (i % 4) / 4, h * (i / 4) / 3, w / 4, h / 3), two);
                    }
                }

                break;
        }

        // a hem, so that a white flag has an edge
        canvas.FillRect(new Bounds(0, 0, w, h), Rgba.Transparent, default, 1, Black.WithAlpha(0.22f));
    }).W(width).H(height).FlexNone().AccessibilityHidden();

    static void Slant(Canvas canvas, float x, float y, float toX, float toY, float width, Rgba color)
    {
        Span<Point> line = [new Point(x, y), new Point(toX, toY)];
        canvas.StrokeLine(line, width, color);
    }

    public static Rgba Of(Theme t, Attendance presence) => presence switch
    {
        Attendance.Online => t.IsDark ? Rgba.Hex(0x45C486) : Rgba.Hex(0x22935A),
        Attendance.Away => Yellow,
        Attendance.Busy => Red,
        _ => t.BorderStrong,
    };
}
