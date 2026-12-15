using System.Runtime.CompilerServices;
using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor;

public static class Palette
{
    public static readonly Rgba Ink = Rgba.Hex(0x14213A), Fog = Rgba.Hex(0xEEF1F4), Paper = Rgba.Hex(0xFFFFFF), Slate = Rgba.Hex(0x55627A);
    public static readonly Rgba Line = Rgba.Hex(0xC9D0DA), Teal = Rgba.Hex(0x0B7A75), TealDeep = Rgba.Hex(0x075E5A), TealMist = Rgba.Hex(0xD7EEEC);
    public static readonly Rgba Coral = Rgba.Hex(0xE4572E), CoralDeep = Rgba.Hex(0xB83F1B), CoralMist = Rgba.Hex(0xFFE7DE), Sand = Rgba.Hex(0xFFF8F1);
    public static readonly Rgba Night = Rgba.Hex(0x0E1626), NightPanel = Rgba.Hex(0x18233A), NightLine = Rgba.Hex(0x2F3D5C), Snow = Rgba.Hex(0xF2F5FA), Mist = Rgba.Hex(0x9FB0CC);
    public static readonly Rgba Rust = Rgba.Hex(0xB3261E), RustLight = Rgba.Hex(0xFF8A80);
}

public sealed record ButtonTokens(float Height, float PadX, float Radius, FontWeight Weight);

public sealed record Tokens
{
    public required string Name { get; init; }
    public required Rgba Canvas { get; init; }
    public required Rgba Panel { get; init; }
    public required Rgba Ink { get; init; }
    public required Rgba InkSoft { get; init; }
    public required Rgba Line { get; init; }
    public required Rgba Brand { get; init; }
    public required Rgba BrandDeep { get; init; }
    public required Rgba BrandMist { get; init; }
    public required Rgba OnBrand { get; init; }
    public required Rgba Bad { get; init; }
    public required float Unit { get; init; }
    public required float RowHeight { get; init; }
    public required float Radius { get; init; }
    public required float Body { get; init; }
    public required float Small { get; init; }
    public required float Title { get; init; }
    public required float Leading { get; init; }
    public required float SplitAt { get; init; }
    public required TimeSpan Quick { get; init; }
    public BoxShadow? Raised { get; init; }
    public bool Dark { get; init; }
    public required ButtonTokens Button { get; init; }

    public static Tokens Desk { get; } = new()
    {
        Name = "Desk", Canvas = Palette.Fog, Panel = Palette.Paper, Ink = Palette.Ink, InkSoft = Palette.Slate, Line = Palette.Line,
        Brand = Palette.Teal, BrandDeep = Palette.TealDeep, BrandMist = Palette.TealMist, OnBrand = Palette.Paper, Bad = Palette.Rust,
        Unit = 4, RowHeight = 28, Radius = 3, Body = 12, Small = 11, Title = 13, Leading = 1.3f, SplitAt = 420, Quick = TimeSpan.FromMilliseconds(80),
        Button = new ButtonTokens(26, 10, 3, FontWeight.Medium),
    };

    public static Tokens DeskNight { get; } = Desk with
    {
        Name = "Desk night", Canvas = Palette.Night, Panel = Palette.NightPanel, Ink = Palette.Snow, InkSoft = Palette.Mist, Line = Palette.NightLine,
        Brand = Rgba.Hex(0x3CC4BC), BrandDeep = Rgba.Hex(0x6BD8D1), BrandMist = Rgba.Hex(0x1B4A4C), OnBrand = Palette.Night, Bad = Palette.RustLight, Dark = true,
    };

    public static Tokens Deck { get; } = new()
    {
        Name = "Deck", Canvas = Palette.Sand, Panel = Palette.Paper, Ink = Palette.Ink, InkSoft = Palette.Slate, Line = Rgba.Hex(0xF0DCD0),
        Brand = Palette.Coral, BrandDeep = Palette.CoralDeep, BrandMist = Palette.CoralMist, OnBrand = Palette.Paper, Bad = Palette.Rust,
        Unit = 7, RowHeight = 64, Radius = 18, Body = 16, Small = 14, Title = 21, Leading = 1.4f, SplitAt = 620, Quick = TimeSpan.FromMilliseconds(180),
        Raised = new BoxShadow(Rgba.Hex(0xB83F1B, 0.16f), new Point(0, 6), 18, 0),
        Button = new ButtonTokens(48, 24, 24, FontWeight.SemiBold),
    };

    static readonly ConditionalWeakTable<Theme, Tokens> s_byTheme = new();

    Theme? _theme;

    public Tokens() { }

    public Tokens(Tokens other)
    {
        (Name, Canvas, Panel, Ink, InkSoft, Line) = (other.Name, other.Canvas, other.Panel, other.Ink, other.InkSoft, other.Line);
        (Brand, BrandDeep, BrandMist, OnBrand, Bad) = (other.Brand, other.BrandDeep, other.BrandMist, other.OnBrand, other.Bad);
        (Unit, RowHeight, Radius, Body, Small, Title) = (other.Unit, other.RowHeight, other.Radius, other.Body, other.Small, other.Title);
        (Leading, SplitAt, Quick, Raised, Dark, Button) = (other.Leading, other.SplitAt, other.Quick, other.Raised, other.Dark, other.Button);
    }

    public Theme Theme => _theme ??= MakeTheme();

    Theme MakeTheme()
    {
        var theme = new Theme
        {
            Name = Name, IsDark = Dark, Background = Canvas, Surface = Panel, SurfaceRaised = Panel, Overlay = Ink.WithAlpha(0.4f),
            Text = Ink, TextMuted = InkSoft, TextOnAccent = OnBrand, Border = Line, BorderStrong = InkSoft,
            Accent = Brand, AccentHover = BrandDeep, AccentPressed = BrandDeep, Focus = BrandDeep, Selection = BrandMist,
            Danger = Bad, Warning = Brand, Success = Brand, RadiusSm = Radius, RadiusMd = Radius, RadiusLg = Radius, FocusRingWidth = 2, FocusRingOffset = 2,
        };
        s_byTheme.Add(theme, this);
        return theme;
    }

    public static Tokens Of(Theme theme) => s_byTheme.TryGetValue(theme, out var t) ? t : Desk;

    public static Tokens Current => Of(Themes.Current);

    public static readonly Context<Signal<Tokens>?> Plain = new(null);
}

public static class HarborUI
{
    public static Node Provide(Func<Tokens> tokens, Func<Node> content) => ProvideTheme(() => tokens().Theme, content);

    public static Node Set<T>(this Node node, Func<Tokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Tokens.Current), apply);

    public static Tokens Harbor(this StyleScope scope) => Tokens.Of(scope.Theme);
}
