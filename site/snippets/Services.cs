using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Services;

#region context-model
public sealed record User(string Name, bool IsAdmin);
#endregion

static class Contexts
{
    static Node Sidebar() => Div();

    #region context
    static readonly Context<Signal<User>> CurrentUser =
        new(new Signal<User>(new User("Guest", false)));

    static Node App(Signal<User> signedIn) =>
        Provide(CurrentUser, signedIn, () =>          // everything built inside can read signedIn
            Div().SizeFull().Flex().Children(Sidebar(), Header()));

    static Node Header() =>
        Div().Flex().Gap(8).Children(
            Text(() => CurrentUser.Value.Value.Name),   // the nearest provided, or the default
            Text("Admin").Hidden(() => !CurrentUser.Value.Value.IsAdmin));
    #endregion

    public static Node Use(Signal<User> u) => App(u);

    #region context-func
    static readonly Context<Func<float>> Density = new(() => 1f);

    static Node Row(string label) =>
        Div().H(() => 28 * Density.Value())
            .Child(Text(label));
    #endregion

    public static Node UseRow() => Row("x");

    static void Checks()
    {
        #region context-provided
        if (!CurrentUser.IsProvided)
        {
            Console.WriteLine("no provider above: reading the default");
        }
        #endregion
    }
}

static class Boundaries
{
    static Node Chart(IReadOnlyList<float> data) => Text(t => t.Append(data.Count));

    static Node Button(string label, Action click) =>
        Div().Px(12).Py(6).Rounded(6).Border().OnClick(_ => click()).Child(Text(label));

    static Node Panel(IReadOnlyList<float> data)
    {
        #region error-boundary
        return Div().ErrorBoundary(
            () => Chart(data),
            (error, retry) => Div().Gap(6).P(8).Rounded(6).Bg(t => t.Danger.WithAlpha(0.15f)).Children(
                Text("The chart could not be drawn").SemiBold().TextColor(t => t.Danger),
                Text(error.Message).TextXs(),
                Button("Retry", retry)));
        #endregion
    }

    static Node Later(Signal<bool> broken)
    {
        #region error-later
        return Div().ErrorBoundary(
            () => Text(() => broken.Value
                ? throw new InvalidOperationException("The data went missing.")
                : "Throughput: 42 a week"),
            (error, retry) => Button("Retry", () => { broken.Value = false; retry(); }));
        #endregion
    }
}

static class Theming
{
    static Node Tokens()
    {
        #region tokens
        return Div().P(16).Rounded(10).Border()
            .Bg(t => t.Surface).BorderColor(t => t.Border).TextColor(t => t.Text)
            .Child(Text("Muted note").TextColor(t => t.TextMuted));
        #endregion
    }

    static void Modes()
    {
        #region modes
        Themes.Mode = ThemeMode.System;     // follow the OS (the default)
        Themes.Mode = ThemeMode.Dark;       // or choose
        bool dark = Themes.IsDark;          // tracked: a binding that reads it follows a switch
        #endregion
        Console.WriteLine(dark);
    }

    static void Custom()
    {
        #region custom-theme
        Themes.DarkTheme = Theme.Dark with
        {
            Accent = Rgba.Hex(0xA78BFA),
            AccentHover = Rgba.Hex(0xB9A3FB),
            AccentPressed = Rgba.Hex(0x9775F5),
        };
        Themes.LightTheme = Theme.Light with { RadiusMd = 8 };
        #endregion
    }

    static Node Sidebar() => Div().W(240).Bg(t => t.Surface);

    static Node Provided()
    {
        #region provide-theme
        return Div().SizeFull().Flex().Bg(t => t.Background).Children(
            ProvideTheme(() => Theme.Dark, () => Sidebar()),     // a dark sidebar, whatever the app shows
            Div().Flex1());
        #endregion
    }

    static Node InBinding(Signal<bool> danger)
    {
        #region theme-current
        return Div().Bg(() => danger.Value ? Themes.Current.Danger : Themes.Current.Surface);
        #endregion
    }

    #region own-tokens
    sealed record Brand(Rgba Canvas, float Gap);

    static void UseBrand()
    {
        Themes.LightTheme = Theme.Light.With(new Brand(Canvas: Rgba.Hex(0xFFF8F1), Gap: 12));
        Themes.DarkTheme = Theme.Dark.With(new Brand(Canvas: Rgba.Hex(0x1D1712), Gap: 12));
    }

    static Node Page() => Div().Bg(t => t.Get<Brand>().Canvas).Gap(() => Themes.Current.Get<Brand>().Gap);
    #endregion

    static Node Reading(string body)
    {
        #region preferences
        return Div().P(20).Border()
            .TextSize(() => 14 * Preferences.TextScale)          // the text inside inherits it
            .BorderColor(t => Preferences.IncreaseContrast ? t.BorderStrong : t.Border)
            .Bg(t => Preferences.ReduceTransparency ? t.Surface : t.Surface.WithAlpha(0.85f))
            .Child(Text(body));
        #endregion
    }

    static Node StateStyle()
    {
        #region theme-state
        return Div().Bg(t => t.Surface).Hover(s => s.Bg(t => t.SurfaceRaised));
        #endregion
    }
}
