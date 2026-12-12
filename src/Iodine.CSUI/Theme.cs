namespace Iodine.CSUI;

/// <summary>Which of the two themes an app shows: the one the OS is in, or one chosen.</summary>
public enum ThemeMode : byte { System, Light, Dark }

/// <summary>
/// Design tokens: the colours and radii an app's UI is built from, named for what they are for rather than what
/// they look like, so one tree reads well in light and dark. <see cref="Light"/> and <see cref="Dark"/> are the
/// built-in pair; derive others with <c>with</c>: <c>Theme.Dark with { Accent = Rgba.Hex(0x8E4EC6) }</c>.
/// Bind to them with <c>.Bg(t => t.Surface)</c>, in a state style too (<c>.Hover(s => s.Bg(t => t.SurfaceRaised))</c>),
/// or read <see cref="Themes.Current"/> inside a binding.
/// </summary>
public sealed record Theme
{
    public required string Name { get; init; }
    public bool IsDark { get; init; }

    /// <summary>The window behind everything.</summary>
    public Rgba Background { get; init; }
    /// <summary>Panels and cards on the background.</summary>
    public Rgba Surface { get; init; }
    /// <summary>What sits above a surface: menus, popovers, a hovered row.</summary>
    public Rgba SurfaceRaised { get; init; }
    /// <summary>A scrim behind a dialog.</summary>
    public Rgba Overlay { get; init; }

    public Rgba Text { get; init; }
    public Rgba TextMuted { get; init; }
    /// <summary>Text on an accent background.</summary>
    public Rgba TextOnAccent { get; init; }

    public Rgba Border { get; init; }
    public Rgba BorderStrong { get; init; }

    public Rgba Accent { get; init; }
    public Rgba AccentHover { get; init; }
    public Rgba AccentPressed { get; init; }
    /// <summary>Focus rings.</summary>
    public Rgba Focus { get; init; }
    /// <summary>Selected text and selected rows.</summary>
    public Rgba Selection { get; init; }

    public Rgba Danger { get; init; }
    public Rgba Warning { get; init; }
    public Rgba Success { get; init; }

    public float RadiusSm { get; init; } = 4;
    public float RadiusMd { get; init; } = 6;
    public float RadiusLg { get; init; } = 10;

    public static Theme Light { get; } = new()
    {
        Name = "Light",
        Background = Rgba.Hex(0xFFFFFF),
        Surface = Rgba.Hex(0xF6F7F9),
        SurfaceRaised = Rgba.Hex(0xFFFFFF),
        Overlay = Rgba.Hex(0x000000, 0.35f),
        Text = Rgba.Hex(0x1A1C20),
        TextMuted = Rgba.Hex(0x646B76),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0xE3E5E8),
        BorderStrong = Rgba.Hex(0xCDD1D6),
        Accent = Rgba.Hex(0x3B6FF5),
        AccentHover = Rgba.Hex(0x2F61E3),
        AccentPressed = Rgba.Hex(0x2752C4),
        Focus = Rgba.Hex(0x3B6FF5),
        Selection = Rgba.Hex(0x3B6FF5, 0.22f),
        Danger = Rgba.Hex(0xDC3E42),
        Warning = Rgba.Hex(0xE5930B),
        Success = Rgba.Hex(0x2B9A66),
    };

    public static Theme Dark { get; } = new()
    {
        Name = "Dark",
        IsDark = true,
        Background = Rgba.Hex(0x111214),
        Surface = Rgba.Hex(0x18191C),
        SurfaceRaised = Rgba.Hex(0x222327),
        Overlay = Rgba.Hex(0x000000, 0.55f),
        Text = Rgba.Hex(0xECEDEF),
        TextMuted = Rgba.Hex(0x9BA1A9),
        TextOnAccent = Rgba.Hex(0xFFFFFF),
        Border = Rgba.Hex(0x2C2E33),
        BorderStrong = Rgba.Hex(0x3B3E44),
        Accent = Rgba.Hex(0x4C8DFF),
        AccentHover = Rgba.Hex(0x6A9FFF),
        AccentPressed = Rgba.Hex(0x3A78E8),
        Focus = Rgba.Hex(0x4C8DFF),
        Selection = Rgba.Hex(0x4C8DFF, 0.3f),
        Danger = Rgba.Hex(0xE5484D),
        Warning = Rgba.Hex(0xFFB224),
        Success = Rgba.Hex(0x3DD68C),
    };
}

/// <summary>
/// The app's theme on this thread: a light and a dark one, and whether to follow the OS between them. Reading
/// <see cref="Current"/> in a binding subscribes it, so a switch, chosen or from the OS, rebinds what reads tokens
/// and nothing else.
/// </summary>
public static class Themes
{
    sealed class State
    {
        public readonly Signal<ThemeMode> Mode = new(ThemeMode.System);
        public readonly Signal<SystemTheme> System = new(SystemTheme.Unknown);
        public readonly Signal<Theme> Light = new(Theme.Light);
        public readonly Signal<Theme> Dark = new(Theme.Dark);
        public bool Following;
        /// <summary>While state styles are worked out: the scope they write to, which knows its node's theme.</summary>
        public StyleScope? Styling;
        Memo<Theme>? _app;

        bool Dark_ => Mode.Value == ThemeMode.Dark || (Mode.Value == ThemeMode.System && System.Value == SystemTheme.Dark);

        /// <summary>
        /// The app's theme as one memo, owned by nothing for the thread's life: a token binding depends on it
        /// alone, not on the mode, the OS and both themes, and runs again only when the theme it shows changes.
        /// </summary>
        public Memo<Theme> App => _app ??= Reactive.Root(_ => Reactive.Memo<Theme>(() => Dark_ ? Dark.Value : Light.Value, global::System.Collections.Generic.ReferenceEqualityComparer.Instance));
    }


    [ThreadStatic] static State? t_state;
    static State S => t_state ??= new State();

    /// <summary>Follow the OS, or show one theme. Changing it restyles every window on this thread.</summary>
    public static ThemeMode Mode
    {
        get => S.Mode.Value;
        set { S.Mode.Value = value; Changed(); }
    }

    /// <summary>The OS's mode, as last heard. Windows on a platform keep it current; tests and tools may set it.</summary>
    public static SystemTheme System
    {
        get => S.System.Value;
        set { S.System.Value = value; Changed(); }
    }

    /// <summary>The theme for light mode.</summary>
    public static Theme LightTheme
    {
        get => S.Light.Value;
        set { S.Light.Value = value; Changed(); }
    }

    /// <summary>The theme for dark mode.</summary>
    public static Theme DarkTheme
    {
        get => S.Dark.Value;
        set { S.Dark.Value = value; Changed(); }
    }

    /// <summary>Whether the app shows its dark theme (tracked).</summary>
    public static bool IsDark => App.IsDark;

    /// <summary>The app's theme now (tracked), ignoring any provided for part of the tree.</summary>
    public static Theme App => S.App.Value;

    /// <summary>The app's theme now, without subscribing.</summary>
    internal static Theme AppNow => S.App.Peek();

    /// <summary>
    /// The theme for the running code (tracked): one provided above it, else <see cref="App"/>. Inside a state
    /// style, the theme of the node being styled.
    /// </summary>
    public static Theme Current
    {
        get
        {
            var s = S;
            if (s.Styling is { } scope)
            {
                return scope.Theme;
            }

            return Provided.Value is { } provided ? provided.Value : s.App.Value;
        }
    }

    /// <summary>The theme provided for the code running now, as one memo per provider; null for the app's.</summary>
    internal static readonly Context<Memo<Theme>?> Provided = new(null);

    internal static StyleScope? Styling
    {
        get => S.Styling;
        set => S.Styling = value;
    }

    /// <summary>
    /// Keep <see cref="System"/> in step with the OS: read it now, and again whenever the OS switches. A window on
    /// a platform does this when mounted; it starts the platform, so a headless host never calls it.
    /// </summary>
    public static void FollowSystem()
    {
        var s = S;
        if (s.Following)
        {
            return;
        }

        s.Following = true;
        System = Platform.Theme;
        Platform.ThemeChanged += () => System = Platform.Theme;
    }

    /// <summary>State styles read tokens when they are worked out, not in a binding: work them out again.</summary>
    static void Changed() => UiStore.Current.RequeueStates();
}

public static partial class UI
{
    /// <summary>
    /// Build <paramref name="content"/> with its own theme: <c>ProvideTheme(() => Theme.Dark, () => Sidebar())</c>
    /// gives a dark sidebar in a light app. Bindings, state styles and text fields inside follow it.
    /// <paramref name="theme"/> may follow signals: when what it gives changes, they follow that too.
    /// </summary>
    public static Node ProvideTheme(Func<Theme> theme, Func<Node> content)
    {
        // One memo for the subtree: a binding inside depends on it alone, not on whatever theme() reads.
        var provided = Reactive.Memo<Theme>(theme, ReferenceEqualityComparer.Instance);
        // State styles are not bindings: when the theme changes, work them out again, as an app theme switch does.
        bool first = true;
        Reactive.Effect(() =>
        {
            _ = provided.Value;
            if (first)
            {
                first = false;
            }
            else
            {
                UiStore.Current.RequeueStates();
            }
        });
        return Provide(Themes.Provided, (Memo<Theme>?)provided, content);
    }
}

public static partial class NodeExtensions
{
    /// <summary>A background from the theme: <c>.Bg(t => t.Surface)</c>, rebound when the theme changes.</summary>
    public static T Bg<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Bind(() => token(Themes.Current), static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>A text colour from the theme: <c>.TextColor(t => t.TextMuted)</c>.</summary>
    public static T TextColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Bind(() => token(Themes.Current), static (n, c) => n.SetTextColor(c));
        return node;
    }

    /// <summary>A border colour from the theme: <c>.BorderColor(t => t.Border)</c>.</summary>
    public static T BorderColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Bind(() => token(Themes.Current), static (n, c) => n.SetBorderColor(c));
        return node;
    }

    /// <summary>
    /// In a state style, a background from the theme of the node being styled: <c>.Hover(s => s.Bg(t => t.SurfaceRaised))</c>.
    /// A theme switch, the app's or a provided one, works it out again.
    /// </summary>
    public static StyleScope Bg(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.Background = token(scope.Theme);
        return scope;
    }

    /// <summary>In a state style, a text colour from the node's theme: <c>.Disabled(off, s => s.TextColor(t => t.TextMuted))</c>.</summary>
    public static StyleScope TextColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.TextColor = token(scope.Theme);
        return scope;
    }

    /// <summary>In a state style, a border colour from the node's theme: <c>.FocusVisible(s => s.BorderColor(t => t.Focus))</c>.</summary>
    public static StyleScope BorderColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.BorderColor = token(scope.Theme);
        return scope;
    }

    /// <summary>
    /// In a state style, an outline in a colour from the node's theme: <c>.FocusVisible(s => s.Outline(3, 1, t => t.Focus))</c>
    /// draws a focus ring of the node's own in place of the default one.
    /// </summary>
    public static StyleScope Outline(this StyleScope scope, float width, float offset, Func<Theme, Rgba> token)
    {
        scope.Value.Outline = new Outline(width, offset, token(scope.Theme));
        return scope;
    }
}
