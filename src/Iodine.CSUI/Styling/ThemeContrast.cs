namespace Iodine.CSUI;

public sealed partial record Theme
{
    /// <summary>How strong a tint of itself a colour is written over, in a panel that says something is wrong.</summary>
    const float Tint = 0.15f;

    /// <summary>Returns this theme with more contrast, for someone who asks for it in the OS's settings.</summary>
    /// <remarks>
    /// <para>The surfaces stay. Text goes to black or white; muted text, the accent and the status colours move that way,
    /// keeping their hue, until each reads on every surface at 7:1; a field's border shows at 4.5:1 and the others at 3:1.
    /// A selection fades until muted text and the accent read on it.
    /// A colour that does already stays, so doing it twice changes nothing more.</para>
    /// <para>An app needs to call it only in a <see cref="Themes.MoreContrast"/> of its own. Tokens added using
    /// <see cref="With{T}"/> stay as they are.</para>
    /// </remarks>
    /// <returns>The theme with more contrast.</returns>
    public Theme WithMoreContrast()
    {
        var far = IsDark ? Rgba.White : Rgba.Black;
        Rgba[] surfaces = OpaqueSurfaces();
        var (accent, hover, pressed) = Away(Accent, AccentHover, AccentPressed, far, surfaces);
        var muted = Away(TextMuted, far, surfaces, Contrast.ReadsWell);
        return this with
        {
            Text = far,
            TextMuted = muted,
            TextDisabled = Away(TextDisabled, far, surfaces, Contrast.Reads),
            TextOnAccent = ReadsOn(TextOnAccent, [accent, hover, pressed]),
            Border = Away(Border, far, surfaces, Contrast.Shows),
            BorderStrong = Away(BorderStrong, far, surfaces, Contrast.Reads),
            Accent = accent,
            AccentHover = hover,
            AccentPressed = pressed,
            Focus = Away(Focus, far, surfaces, Contrast.Reads),
            Selection = Faded(Selection, [muted, accent], surfaces),
            Danger = Status(Danger, far, surfaces),
            Warning = Status(Warning, far, surfaces),
            Success = Status(Success, far, surfaces),
        };
    }

    /// <summary>Returns this theme in the colours of a contrast theme the person picked.</summary>
    /// <remarks>
    /// <para>Windows, text, borders, the accent and focus rings take the person's colours; where two of them don't read on
    /// each other at 4.5:1, another of theirs does the job. The status colours keep their hue, moved until they read. The
    /// radii, the focus ring's width and tokens added using <see cref="With{T}"/> stay.</para>
    /// <para>An app needs to call it only in a <see cref="Themes.MoreContrast"/> of its own.</para>
    /// </remarks>
    /// <param name="colors">The contrast theme's colours, as <see cref="Preferences.ContrastColors"/> gives them.</param>
    /// <returns>The theme in those colours.</returns>
    public Theme WithContrastColors(ContrastColors colors)
    {
        ArgumentNullException.ThrowIfNull(colors);
        bool dark = IsDarkOn(colors);
        var usual = dark == IsDark ? this : dark ? Dark : Light;
        var far = dark ? Rgba.White : Rgba.Black;
        var raised = Contrast.Mix(colors.Background, colors.Text, 0.12f);
        Rgba[] surfaces = [colors.Background, raised];
        var accent = Contrast.Pick([colors.Highlight, colors.Link, colors.Text], surfaces);
        var onAccent = Contrast.Pick([colors.HighlightText, colors.Background, colors.Text], [accent]);
        var hover = Shade(0.2f);
        var pressed = Shade(0.4f);
        float selection = 0.4f;
        while (selection > 0.15f && !(On(selection, colors.Text) >= 5 && On(selection, accent) >= Contrast.Reads))
        {
            selection -= 0.05f;
        }

        return this with
        {
            IsDark = dark,
            Background = colors.Background,
            Surface = colors.Background,
            SurfaceRaised = raised,
            Overlay = usual.Overlay,
            Text = colors.Text,
            TextMuted = colors.Text,
            TextDisabled = Contrast.Pick([colors.Disabled, colors.Text], [colors.Background]),
            TextOnAccent = onAccent,
            Border = colors.Text,
            BorderStrong = colors.Text,
            Accent = accent,
            AccentHover = hover,
            AccentPressed = pressed,
            Focus = accent,
            Selection = accent.WithAlpha(selection),
            Danger = Status(usual.Danger, far, surfaces),
            Warning = Status(usual.Warning, far, surfaces),
            Success = Status(usual.Success, far, surfaces),
        };

        double On(float tint, Rgba text) =>
            Contrast.Least(text, [Contrast.Over(accent.WithAlpha(tint), colors.Background), Contrast.Over(accent.WithAlpha(tint), raised)]);

        Rgba Shade(float part)
        {
            var shade = Contrast.Mix(accent, colors.Text, part);
            return Contrast.Between(shade, onAccent) >= Contrast.Reads && Contrast.Least(shade, surfaces) >= Contrast.Reads ? shade : accent;
        }
    }

    /// <summary>Returns the theme for what lies on a fill of this one's accent: on <see cref="Accent"/>, everything is in <see cref="TextOnAccent"/>.</summary>
    /// <remarks>
    /// Text, muted or not, the status colours and the borders take <see cref="TextOnAccent"/>, and so does the accent itself,
    /// with text on it in the accent. The surfaces are the accent, so a button there has an edge and a title that read. Disabled
    /// text is fainter. Tokens added using <see cref="With{T}"/> stay. <see cref="UI.OnAccent"/> gives it to part of a window.
    /// </remarks>
    /// <returns>The theme on the accent.</returns>
    public Theme OnAccent()
    {
        var on = TextOnAccent;
        return this with
        {
            IsDark = Contrast.Luminance(on) > Contrast.Luminance(Accent),
            Background = Accent,
            Surface = Accent,
            SurfaceRaised = Accent,
            Text = on,
            TextMuted = on,
            TextDisabled = Contrast.Mix(Accent, on, 0.6f),
            TextOnAccent = Accent,
            Border = on,
            BorderStrong = on,
            Accent = on,
            AccentHover = on,
            AccentPressed = on,
            Focus = on,
            Selection = on.WithAlpha(0.3f),
            Danger = on,
            Warning = on,
            Success = on,
        };
    }

    internal static bool IsDarkOn(ContrastColors colors) => Contrast.Luminance(colors.Background) < Contrast.Luminance(colors.Text);

    /// <summary>
    /// This theme as someone who asks for more contrast should see it: in their contrast theme's colours if the OS has
    /// them, else with more contrast. A theme of the other kind, dark where theirs is light, that carries tokens of an
    /// app's own stays of its kind, since those tokens were picked to go with it.
    /// </summary>
    internal static Theme Stronger(Theme theme) =>
        Preferences.ContrastColors is { } colors && (theme.Added is null || theme.IsDark == IsDarkOn(colors))
            ? theme.WithContrastColors(colors)
            : theme.WithMoreContrast();

    Rgba[] OpaqueSurfaces()
    {
        var window = WindowBackground;
        return [window, Contrast.Over(Surface, window), Contrast.Over(SurfaceRaised, window)];
    }

    /// <summary>A colour moved towards <paramref name="far"/> until it stands out from every surface by <paramref name="ratio"/>, opaque if it had to move.</summary>
    static Rgba Away(Rgba color, Rgba far, Rgba[] surfaces, double ratio)
    {
        var shown = Contrast.Over(color, surfaces[0]);
        float part = Contrast.Reach(t => Contrast.Least(Contrast.Mix(shown, far, t), surfaces) >= ratio);
        return part == 0 ? shown : Contrast.Mix(shown, far, part);
    }

    /// <summary>A colour that lies under text, faded until each of <paramref name="texts"/> reads on it, whichever surface is beneath.</summary>
    static Rgba Faded(Rgba color, Rgba[] texts, Rgba[] surfaces)
    {
        return color.WithAlpha(color.A * (1 - Contrast.Reach(Reads)));

        bool Reads(float part)
        {
            foreach (var s in surfaces)
            {
                if (Contrast.Least(Contrast.Over(color.WithAlpha(color.A * (1 - part)), s), texts) < Contrast.Reads)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>The accent's three shades moved as far as the one that needs it most, so they still differ.</summary>
    static (Rgba Accent, Rgba Hover, Rgba Pressed) Away(Rgba accent, Rgba hover, Rgba pressed, Rgba far, Rgba[] surfaces)
    {
        var (a, h, p) = (Contrast.Over(accent, surfaces[0]), Contrast.Over(hover, surfaces[0]), Contrast.Over(pressed, surfaces[0]));
        float part = Contrast.Reach(t => Reads(a, t) && Reads(h, t) && Reads(p, t));
        return (Contrast.Mix(a, far, part), Contrast.Mix(h, far, part), Contrast.Mix(p, far, part));

        bool Reads(Rgba c, float t) => Contrast.Least(Contrast.Mix(c, far, t), surfaces) >= Contrast.ReadsWell;
    }

    /// <summary>A status colour moved until it reads well on every surface, and reads over a tint of itself there.</summary>
    static Rgba Status(Rgba color, Rgba far, Rgba[] surfaces)
    {
        var shown = Contrast.Over(color, surfaces[0]);
        return Contrast.Mix(shown, far, Contrast.Reach(t =>
        {
            var moved = Contrast.Mix(shown, far, t);
            foreach (var s in surfaces)
            {
                if (Contrast.Between(moved, s) < Contrast.ReadsWell || Contrast.Between(moved, Contrast.Mix(s, moved, Tint)) < Contrast.Reads)
                {
                    return false;
                }
            }

            return true;
        }));
    }

    static Rgba ReadsOn(Rgba text, ReadOnlySpan<Rgba> shades) =>
        Contrast.Least(text with { A = 1 }, shades) >= Contrast.ReadsWell ? text
            : Contrast.Least(Rgba.White, shades) >= Contrast.Least(Rgba.Black, shades) ? Rgba.White : Rgba.Black;
}
