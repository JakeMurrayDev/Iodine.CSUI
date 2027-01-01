using System.Diagnostics.CodeAnalysis;

namespace Iodine.CSUI;

/// <summary>Specifies which of the two themes an app shows: the one the OS is in, or one chosen.</summary>
public enum ThemeMode : byte
{
    /// <summary>Specifies the theme the OS is in.</summary>
    System,

    /// <summary>Specifies the light theme, whatever the OS is in.</summary>
    Light,

    /// <summary>Specifies the dark theme, whatever the OS is in.</summary>
    Dark,
}

/// <summary>
/// Represents design tokens: the colours and radii an app's UI is built from, named for what they are for rather than
/// what they look like, so that one tree reads well in light and dark.
/// </summary>
/// <remarks>
/// <see cref="Light"/> and <see cref="Dark"/> are the built-in pair; derive others with <c>with</c>:
/// <c>Theme.Dark with { Accent = Rgba.Hex(0x8E4EC6) }</c>. Bind to them with <c>.Bg(t => t.Surface)</c>, in a state
/// style too (<c>.Hover(s => s.Bg(t => t.SurfaceRaised))</c>), or read <see cref="Themes.Current"/> inside a binding.
/// </remarks>
public sealed partial record Theme
{
    /// <summary>Initializes a new instance of the <see cref="Theme"/> record.</summary>
    /// <remarks>
    /// Only <see cref="Name"/> is required; colour tokens left unset are transparent. <see cref="Light"/> and
    /// <see cref="Dark"/> are the built-in pair, and <c>with</c> derives others from them.
    /// </remarks>
    public Theme()
    {
    }

    /// <summary>Gets or initializes the theme's name.</summary>
    /// <value>The name, such as <c>"Light"</c>.</value>
    public required string Name { get; init; }

    /// <summary>Gets or initializes a value indicating whether the theme is a dark one.</summary>
    /// <value><see langword="true"/> if the theme puts light text on dark surfaces; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsDark { get; init; }

    /// <summary>Gets or initializes the colour of the window behind everything.</summary>
    /// <value>The background colour.</value>
    public Rgba Background { get; init; }

    /// <summary>Gets or initializes the colour of panels and cards on the background.</summary>
    /// <value>The surface colour.</value>
    public Rgba Surface { get; init; }

    /// <summary>Gets or initializes the colour of what sits above a surface: menus, popovers, a hovered row.</summary>
    /// <value>The raised surface colour.</value>
    public Rgba SurfaceRaised { get; init; }

    /// <summary>Gets or initializes the colour of a scrim behind a dialog.</summary>
    /// <value>The overlay colour, translucent.</value>
    public Rgba Overlay { get; init; }

    /// <summary>Gets or initializes the colour of text.</summary>
    /// <value>The text colour.</value>
    public Rgba Text { get; init; }

    /// <summary>Gets or initializes the colour of secondary text: hints and captions.</summary>
    /// <value>The muted text colour.</value>
    public Rgba TextMuted { get; init; }

    /// <summary>Gets or initializes the colour of text on what can't be used now, such as a disabled button.</summary>
    /// <value>The disabled text colour; <see cref="TextMuted"/> unless the theme says otherwise.</value>
    /// <remarks>It is a token of its own for contrast themes, which draw hints as plainly as other text and have a colour
    /// that means disabled.</remarks>
    public Rgba TextDisabled { get => field.A > 0 ? field : TextMuted; init; }

    /// <summary>Gets or initializes the colour of text on an accent background.</summary>
    /// <value>The text colour on the accent.</value>
    /// <remarks>It is white in the light theme and near-black in the dark one, whose accent is lighter. Give it a value
    /// with a new <see cref="Accent"/>, so text on it stays readable.</remarks>
    public Rgba TextOnAccent { get; init; }

    /// <summary>Gets or initializes the colour of borders and dividers.</summary>
    /// <value>The border colour.</value>
    public Rgba Border { get; init; }

    /// <summary>Gets or initializes the colour of borders that must stand out more, such as a field's.</summary>
    /// <value>The strong border colour.</value>
    public Rgba BorderStrong { get; init; }

    /// <summary>Gets or initializes the accent colour: primary buttons, checked controls, links.</summary>
    /// <value>The accent colour.</value>
    public Rgba Accent { get; init; }

    /// <summary>Gets or initializes the accent colour under the pointer.</summary>
    /// <value>The hovered accent colour.</value>
    public Rgba AccentHover { get; init; }

    /// <summary>Gets or initializes the accent colour while pressed.</summary>
    /// <value>The pressed accent colour.</value>
    public Rgba AccentPressed { get; init; }

    /// <summary>Gets or initializes the colour of focus rings.</summary>
    /// <value>The focus colour.</value>
    public Rgba Focus { get; init; }

    /// <summary>Gets or initializes the colour of selected text and selected rows.</summary>
    /// <value>The selection colour, translucent.</value>
    public Rgba Selection { get; init; }

    /// <summary>Gets or initializes the colour of destructive actions and errors.</summary>
    /// <value>The danger colour.</value>
    /// <remarks>It reads as text on every surface and over a tint of itself, up to 15%. On a fill of it, write in
    /// <see cref="Background"/>.</remarks>
    public Rgba Danger { get; init; }

    /// <summary>Gets or initializes the colour of warnings.</summary>
    /// <value>The warning colour.</value>
    /// <remarks>It reads as text on every surface and over a tint of itself, up to 15%. On a fill of it, write in
    /// <see cref="Background"/>.</remarks>
    public Rgba Warning { get; init; }

    /// <summary>Gets or initializes the colour of success.</summary>
    /// <value>The success colour.</value>
    /// <remarks>It reads as text on every surface and over a tint of itself, up to 15%. On a fill of it, write in
    /// <see cref="Background"/>.</remarks>
    public Rgba Success { get; init; }

    /// <summary>Gets or initializes the small corner radius.</summary>
    /// <value>The radius, in logical pixels; 4 by default.</value>
    public float RadiusSm { get; init; } = 4;

    /// <summary>Gets or initializes the medium corner radius.</summary>
    /// <value>The radius, in logical pixels; 6 by default.</value>
    public float RadiusMd { get; init; } = 6;

    /// <summary>Gets or initializes the large corner radius.</summary>
    /// <value>The radius, in logical pixels; 10 by default.</value>
    public float RadiusLg { get; init; } = 10;

    /// <summary>Gets or initializes how rounded corners turn, wherever nothing sets another curve.</summary>
    /// <value>The curve; <see cref="CornerCurve.Circular"/> by default.</value>
    /// <remarks>
    /// It starts at the window's root and where <see cref="UI.ProvideTheme"/> provides the theme, as
    /// <see cref="StyledExtensions.CornerCurve{T}"/> there would, and changes with the theme.
    /// </remarks>
    public CornerCurve CornerCurve { get; init; }

    /// <summary>Gets or initializes how wide a focus ring is drawn, in points.</summary>
    /// <value><see cref="FocusRing.Width"/> unless the theme says otherwise.</value>
    public float FocusRingWidth { get; init; } = FocusRing.Width;

    /// <summary>Gets or initializes how far outside a node's box its focus ring is drawn, in points.</summary>
    /// <value><see cref="FocusRing.Offset"/> unless the theme says otherwise; 0 draws the ring against the box.</value>
    public float FocusRingOffset { get; init; } = FocusRing.Offset;

    /// <summary>What <see cref="With{T}"/> added, the latest first.</summary>
    ThemeTokens? Added { get; init; }

    /// <summary>Returns this theme with an app's or a design system's own tokens added to it.</summary>
    /// <typeparam name="T">The type of the tokens, usually a record. A theme holds one value of each type.</typeparam>
    /// <param name="tokens">The tokens. They replace any of the same type added before.</param>
    /// <returns>The theme, with the tokens.</returns>
    /// <remarks>
    /// The tokens go wherever the theme goes: a binding, a state style and code under <see cref="UI.ProvideTheme"/> all
    /// read them with <see cref="Get{T}"/>, and follow them when the theme changes:
    /// <c>.Bg(t => t.Get&lt;BrandTokens&gt;().Canvas)</c>.
    /// </remarks>
    public Theme With<T>(T tokens) where T : class
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return this with { Added = new ThemeTokens(typeof(T), tokens, ThemeTokens.Without(Added, typeof(T))) };
    }

    /// <summary>Gets the tokens of type <typeparamref name="T"/> added to this theme.</summary>
    /// <typeparam name="T">The type of the tokens, as they were added.</typeparam>
    /// <returns>The tokens.</returns>
    /// <exception cref="InvalidOperationException">The theme has none: it wasn't made using <see cref="With{T}"/>, so
    /// nothing gave the tokens to the theme in use here.</exception>
    public T Get<T>() where T : class => TryGet<T>(out var tokens)
        ? tokens
        : throw new InvalidOperationException($"Iodine: the theme \"{Name}\" has no {typeof(T)}. Add them using theme.With(tokens), to Themes.LightTheme and Themes.DarkTheme for the whole app or in ProvideTheme for a part of it.");

    /// <summary>Gets the tokens of type <typeparamref name="T"/> added to this theme, if it has any.</summary>
    /// <typeparam name="T">The type of the tokens, as they were added.</typeparam>
    /// <param name="tokens">The tokens, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if the theme has them; otherwise, <see langword="false"/>.</returns>
    public bool TryGet<T>([NotNullWhen(true)] out T? tokens) where T : class
    {
        for (var t = Added; t != null; t = t.Next)
        {
            if (t.Type == typeof(T))
            {
                tokens = (T)t.Value;
                return true;
            }
        }

        tokens = null;
        return false;
    }

    /// <summary>The built-in theme of the same kind, for a colour this one leaves unset.</summary>
    Theme BuiltIn => IsDark ? Dark : Light;

    /// <summary>The colour text has where nothing sets one.</summary>
    internal Rgba DefaultText => Text.A > 0 ? Text : BuiltIn.Text;

    /// <summary>The colour an opaque window has where nothing is drawn.</summary>
    internal Rgba WindowBackground
    {
        get
        {
            var under = BuiltIn.Background;
            float a = Background.A;
            return a >= 1 ? Background : new Rgba(
                Background.R * a + under.R * (1 - a), Background.G * a + under.G * (1 - a), Background.B * a + under.B * (1 - a), 1);
        }
    }

    /// <summary>Gets the built-in light theme.</summary>
    /// <value>The light theme.</value>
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
        Accent = Rgba.Hex(0x2F66F4),
        AccentHover = Rgba.Hex(0x2659DE),
        AccentPressed = Rgba.Hex(0x1F4CC0),
        Focus = Rgba.Hex(0x2F66F4),
        Selection = Rgba.Hex(0x2F66F4, 0.22f),
        Danger = Rgba.Hex(0xBE1A29),
        Warning = Rgba.Hex(0x8C5805),
        Success = Rgba.Hex(0x037247),
    };

    /// <summary>Gets the built-in dark theme.</summary>
    /// <value>The dark theme.</value>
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
        TextOnAccent = Rgba.Hex(0x0B1220),
        Border = Rgba.Hex(0x2C2E33),
        BorderStrong = Rgba.Hex(0x3B3E44),
        Accent = Rgba.Hex(0x4C8DFF),
        AccentHover = Rgba.Hex(0x6A9FFF),
        AccentPressed = Rgba.Hex(0x4080F0),
        Focus = Rgba.Hex(0x4C8DFF),
        Selection = Rgba.Hex(0x4C8DFF, 0.3f),
        Danger = Rgba.Hex(0xFE6C6B),
        Warning = Rgba.Hex(0xFFB224),
        Success = Rgba.Hex(0x3DD68C),
    };
}

/// <summary>One set of tokens added to a <see cref="Theme"/>, and those added before it. Themes with equal tokens are equal.</summary>
internal sealed record ThemeTokens(Type Type, object Value, ThemeTokens? Next)
{
    /// <summary><paramref name="tokens"/> without those of <paramref name="type"/>.</summary>
    internal static ThemeTokens? Without(ThemeTokens? tokens, Type type) =>
        tokens is null ? null : tokens.Type == type ? tokens.Next : tokens with { Next = Without(tokens.Next, type) };
}

/// <summary>
/// Provides the app's theme on this thread: a light and a dark one, and whether to follow the OS between them.
/// </summary>
/// <remarks>
/// Reading <see cref="Current"/> in a binding subscribes it, so a switch, chosen or from the OS, rebinds what reads
/// tokens and nothing else.
/// </remarks>
public static class Themes
{
    sealed class State : ITrimmable
    {
        public readonly Signal<ThemeMode> Mode = new(ThemeMode.System);
        public readonly Signal<SystemTheme> System = new(SystemTheme.Unknown);
        public readonly Signal<Theme> Light = new(Theme.Light);
        public readonly Signal<Theme> Dark = new(Theme.Dark);
        public bool Following;

        /// <summary>While state styles are worked out: the scope they write to, which knows its node's theme.</summary>
        public StyleScope? Styling;
        Memo<Theme>? _app;
        Owner _appRoot;
        bool _kept;

        public readonly Signal<Func<Theme, Theme>> MoreContrast = new(Theme.Stronger);

        /// <summary>
        /// What is chosen, by the person's contrast theme or else by the app, or <see cref="SystemTheme.Unknown"/> to go by
        /// the OS. The app's theme and what the OS draws of its windows both follow it.
        /// </summary>
        public SystemTheme Chosen =>
            Preferences.IncreaseContrast && Preferences.ContrastColors is { } colors ? Theme.IsDarkOn(colors) ? SystemTheme.Dark : SystemTheme.Light
            : Mode.Value switch { ThemeMode.Dark => SystemTheme.Dark, ThemeMode.Light => SystemTheme.Light, _ => SystemTheme.Unknown };

        bool Dark_ => (Chosen is var chosen and not SystemTheme.Unknown ? chosen : System.Value) == SystemTheme.Dark;

        /// <summary>
        /// The app's theme as one memo, owned by nothing: a token binding depends on it alone, not on the mode, the
        /// OS and both themes, and runs again only when the theme it shows changes. It lasts until a trim finds
        /// nothing reading it, and is made again by the next read.
        /// </summary>
        public Memo<Theme> App => _app ??= MakeApp();

        public long ReservedBytes => 0;

        Memo<Theme> MakeApp()
        {
            if (!_kept)
            {
                _kept = true;
                Graph.Current.Keep(this);
            }

            return Reactive.Root(root =>
            {
                _appRoot = root;
                return Reactive.Memo<Theme>(() => Shown(Dark_ ? Dark.Value : Light.Value), global::System.Collections.Generic.ReferenceEqualityComparer.Instance);
            });
        }

        /// <summary>
        /// Lets the memo go when nothing reads it. It is made the first time a token is read, which may be after a
        /// large window's nodes, and a node that stays live keeps the graph's arrays from shrinking below it.
        /// </summary>
        public void TrimExcess()
        {
            if (_app is not { } app)
            {
                return;
            }

            var g = Graph.Current;
            if (g.IsLive(app.Id, app.Gen) && g.Nodes[app.Id].SubsHead != 0)
            {
                return;
            }

            _app = null;
            _appRoot.Dispose();
        }
    }


    [ThreadStatic] static State? t_state;
    static State S => t_state ?? Begin();

    static State Begin()
    {
        CornerCurves.OfApp = static () => AppNow.CornerCurve;
        PlatformWindow.AppearanceOfApp = static () => Reactive.Untrack(static () => WindowAppearance);
        return t_state = new State();
    }

    /// <summary>A theme as it shows to this person: with more contrast if they ask for it.</summary>
    internal static Theme Shown(Theme theme) => Preferences.IncreaseContrast ? S.MoreContrast.Value(theme) : theme;

    /// <summary>Gets or sets how a theme is given more contrast, for someone who asks for it in the OS's settings.</summary>
    /// <value>
    /// A function from the theme the app picked to the one shown. By default it takes the colours of the person's contrast
    /// theme where the OS has one (<see cref="Theme.WithContrastColors"/>), and else moves the theme's own until they
    /// stand out (<see cref="Theme.WithMoreContrast"/>).
    /// </value>
    /// <remarks>
    /// <para>It is given every theme the app shows while <see cref="Preferences.IncreaseContrast"/> is on, those of
    /// <see cref="UI.ProvideTheme"/> too. It may read signals, <see cref="Preferences.ContrastColors"/> among them.</para>
    /// <para>Set it to give tokens of your own more contrast as well:
    /// <c>Themes.MoreContrast = t => t.WithMoreContrast().With(Brand.Strong)</c>.</para>
    /// </remarks>
    public static Func<Theme, Theme> MoreContrast
    {
        get => S.MoreContrast.Value;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            S.MoreContrast.Value = value;
            Changed();
        }
    }

    /// <summary>Gets or sets whether the app follows the OS or shows one theme.</summary>
    /// <value>The mode; <see cref="ThemeMode.System"/> by default.</value>
    /// <remarks>Changing it restyles every window on this thread, on macOS and Windows with its title bar and what else the
    /// OS draws of it. While the person has a contrast theme on, that is what decides between light and dark.</remarks>
    public static ThemeMode Mode
    {
        get => S.Mode.Value;
        set { S.Mode.Value = value; Changed(); }
    }

    /// <summary>Gets or sets the OS's mode, as last heard.</summary>
    /// <value>The OS's mode. Windows on a platform keep it current; tests and tools may set it.</value>
    public static SystemTheme System
    {
        get => S.System.Value;
        set { S.System.Value = value; Changed(); }
    }

    /// <summary>Gets or sets the theme for light mode.</summary>
    /// <value>The light theme; <see cref="Theme.Light"/> by default.</value>
    public static Theme LightTheme
    {
        get => S.Light.Value;
        set { S.Light.Value = value; Changed(); }
    }

    /// <summary>Gets or sets the theme for dark mode.</summary>
    /// <value>The dark theme; <see cref="Theme.Dark"/> by default.</value>
    public static Theme DarkTheme
    {
        get => S.Dark.Value;
        set { S.Dark.Value = value; Changed(); }
    }

    /// <summary>Gets a value indicating whether the app shows its dark theme.</summary>
    /// <value><see langword="true"/> if the app's theme is dark; otherwise, <see langword="false"/>.</value>
    /// <remarks>Reading it in a computation subscribes the computation.</remarks>
    public static bool IsDark => App.IsDark;

    /// <summary>Gets the app's theme now, ignoring any theme provided for part of the tree.</summary>
    /// <value>The app's theme.</value>
    /// <remarks>Reading it in a computation subscribes the computation.</remarks>
    public static Theme App => S.App.Value;

    /// <summary>Whether what the OS draws of the app's windows is light or dark, or <see cref="SystemTheme.Unknown"/> to go by the OS.</summary>
    internal static SystemTheme WindowAppearance => S.Chosen;

    /// <summary>The app's theme now, without subscribing.</summary>
    internal static Theme AppNow => S.App.Peek();

    /// <summary>Gets the theme for the running code: one provided above it, else <see cref="App"/>.</summary>
    /// <value>The theme. Inside a state style, the theme of the node being styled.</value>
    /// <remarks>
    /// Reading it in a computation subscribes the computation. An event handler runs outside the tree and gets
    /// <see cref="App"/>: read a provided theme while building or in a binding, and keep it for the handler.
    /// </remarks>
    public static Theme Current
    {
        get
        {
            var s = S;
            if (s.Styling is { } scope)
            {
                return scope.Theme;
            }

            return Here;
        }
    }

    /// <summary>The theme provided where the running code is in the tree, else the app's.</summary>
    internal static Theme Here => Provided.Value is { IsDisposed: false } provided ? provided.Value : S.App.Value;

    /// <summary>The theme provided for the code running now, as one memo per provider; null for the app's.</summary>
    internal static readonly Context<Memo<Theme>?> Provided = new(null);

    internal static StyleScope? Styling
    {
        get => S.Styling;
        set => S.Styling = value;
    }

    /// <summary>
    /// Keeps <see cref="System"/> in step with the OS: reads it now, and again whenever the OS switches.
    /// </summary>
    /// <remarks>
    /// A window on a platform does this when mounted. It starts the platform, so a headless host never calls it.
    /// </remarks>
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

    /// <summary>Focus rings are coloured as they are drawn, not by a binding: draw those that show again.</summary>
    static void Changed() => UiStore.Current.RestyleRings();
}

public static partial class UI
{
    /// <summary>
    /// Builds <paramref name="content"/> with its own theme: <c>ProvideTheme(() => Theme.Dark, () => Sidebar())</c>
    /// gives a dark sidebar in a light app.
    /// </summary>
    /// <param name="theme">Gives the theme. It may read signals: when what it gives changes, the content
    /// follows.</param>
    /// <param name="content">Builds the content.</param>
    /// <returns>The content's node.</returns>
    /// <remarks>
    /// Bindings, state styles and text fields inside follow the provided theme. Text inside starts in its
    /// <see cref="Theme.Text"/>, unless <paramref name="content"/> gives the node it returns a text colour. The theme
    /// paints nothing itself: give the content a background, such as <c>.Bg(t => t.Surface)</c>. Someone who asks for more
    /// contrast sees the theme as <see cref="Themes.MoreContrast"/> gives it.
    /// </remarks>
    public static Node ProvideTheme(Func<Theme> theme, Func<Node> content)
    {
        return Themed(Reactive.Memo<Theme>(() => Themes.Shown(theme()), ReferenceEqualityComparer.Instance), content);
    }

    /// <summary>
    /// Builds <paramref name="content"/> that lies on a fill of the theme's accent while <paramref name="filled"/> says so, as a
    /// selected row's does: <c>OnAccent(() => row.IsSelected, () => Title())</c>. Its theme is then
    /// <see cref="Theme.OnAccent"/>, and else the one around it.
    /// </summary>
    /// <param name="filled">Whether the content lies on the accent. It may read signals.</param>
    /// <param name="content">Builds the content.</param>
    /// <returns>The content's node.</returns>
    /// <remarks>
    /// Muted text, a status colour or a link that the app wrote for the usual background reads on the fill too, and the app says
    /// nothing. What draws the fill reads the theme outside, so give it its background before, or around, this.
    /// </remarks>
    public static Node OnAccent(Func<bool> filled, Func<Node> content)
    {
        Theme? of = null, made = null;
        return Themed(Reactive.Memo<Theme>(() =>
        {
            var around = Themes.Current;
            if (!filled())
            {
                return around;
            }

            if (made is null || !ReferenceEquals(of, around))
            {
                (of, made) = (around, around.OnAccent());
            }

            return made;
        }, ReferenceEqualityComparer.Instance), content);
    }

    static Node Themed(Memo<Theme> provided, Func<Node> content)
    {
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
                UiStore.Current.RestyleRings();
            }
        });
        return Provide(Themes.Provided, (Memo<Theme>?)provided, () =>
        {
            var node = content();
            node.Store.StartTheme(node, provided);
            return node;
        });
    }
}

public static partial class NodeExtensions
{
    /// <summary>Binds the node's background to a theme token: <c>.Bg(t => t.Surface)</c>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// It replaces the background declared before it, and a binding that set one never runs again.
    /// </remarks>
    public static T Bg<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Declare(Declared.Background, () => token(Themes.Current), static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>Binds the node's text colour to a theme token: <c>.TextColor(t => t.TextMuted)</c>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T TextColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Declare(Declared.TextColor, () => token(Themes.Current), static (n, c) => n.SetTextColor(c));
        return node;
    }

    /// <summary>Binds the node's border colour to a theme token: <c>.BorderColor(t => t.Border)</c>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode
    {
        node.Node.Declare(Declared.BorderColors, () => token(Themes.Current), static (n, c) => n.SetBorderColor(c));
        return node;
    }

    /// <summary>
    /// Sets, in a state style, a background from the theme of the node being styled:
    /// <c>.Hover(s => s.Bg(t => t.SurfaceRaised))</c>.
    /// </summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope Bg(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.Background = token(scope.Theme);
        return scope;
    }

    /// <summary>
    /// Sets, in a state style, a text colour from the node's theme:
    /// <c>.Disabled(off, s => s.TextColor(t => t.TextDisabled))</c>.
    /// </summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope TextColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.TextColor = token(scope.Theme);
        return scope;
    }

    /// <summary>
    /// Sets, in a state style, a border colour from the node's theme:
    /// <c>.FocusVisible(s => s.BorderColor(t => t.Focus))</c>.
    /// </summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        return StyledExtensions.BorderColor(scope, token(scope.Theme));
    }

    /// <summary>Sets, in a state style, an outline in a colour from the node's theme.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="width">The outline's width, in logical pixels.</param>
    /// <param name="offset">How far outside the node's box the outline is drawn, in logical pixels.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>
    /// <c>.FocusVisible(s => s.Outline(3, 1, t => t.Focus))</c> draws a focus ring of the node's own in place of the
    /// default one. A theme switch, the app's or a provided one, works it out again.
    /// </remarks>
    public static StyleScope Outline(this StyleScope scope, float width, float offset, Func<Theme, Rgba> token)
    {
        scope.Value.Outline = new Outline(width, offset, token(scope.Theme));
        return scope;
    }
}
