using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>Files of the working copy on their way to another app.</summary>
sealed record DraggedFiles(string[] Paths, string Said);

/// <summary>What the views share: the colors no token of the theme is, and small parts.</summary>
static class Look
{
    public const float CodeSize = 12, CodeRow = 18;

    /// <summary>The lanes' colors, in turn.</summary>
    static readonly Rgba[] s_lanes = [Rgba.Hex(0x3B82F6), Rgba.Hex(0xE5484D), Rgba.Hex(0x30A46C), Rgba.Hex(0xF5A524), Rgba.Hex(0x8E4EC6), Rgba.Hex(0x00A2C7), Rgba.Hex(0xE93D82), Rgba.Hex(0x7C8B52)];

    public static Rgba Lane(int lane) => s_lanes[lane % s_lanes.Length];

    public static Rgba Added(Theme t) => t.IsDark ? Rgba.Hex(0x30D158).WithAlpha(0.16f) : Rgba.Hex(0x34C759).WithAlpha(0.16f);

    public static Rgba Removed(Theme t) => t.IsDark ? Rgba.Hex(0xFF453A).WithAlpha(0.18f) : Rgba.Hex(0xFF3B30).WithAlpha(0.13f);

    public static Rgba Hunk(Theme t) => t.Accent.WithAlpha(t.IsDark ? 0.16f : 0.09f);

    public static Rgba LineOf(Theme t, DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => Added(t),
        DiffLineKind.Removed => Removed(t),
        DiffLineKind.Hunk => Hunk(t),
        _ => t.Background,
    };

    public static Rgba Code(Theme t, CodeKind kind) => kind switch
    {
        CodeKind.Keyword => t.IsDark ? Rgba.Hex(0xFF7AB2) : Rgba.Hex(0xAD3DA4),
        CodeKind.Type => t.IsDark ? Rgba.Hex(0x7FD6E8) : Rgba.Hex(0x3E6D8E),
        CodeKind.String => t.IsDark ? Rgba.Hex(0xFF8170) : Rgba.Hex(0xC4311F),
        CodeKind.Number => t.IsDark ? Rgba.Hex(0xD9C97C) : Rgba.Hex(0x272AD8),
        CodeKind.Comment => t.IsDark ? Rgba.Hex(0x8A97A4) : Rgba.Hex(0x5D6C79),
        CodeKind.Mark => t.IsDark ? Rgba.Hex(0xC8CDD3) : Rgba.Hex(0x3C434B),
        _ => t.Text,
    };

    public static Rgba Kind(Theme t, ChangeKind kind) => kind switch
    {
        ChangeKind.Added or ChangeKind.Untracked or ChangeKind.Copied => t.IsDark ? Rgba.Hex(0x30D158) : Rgba.Hex(0x248A3D),
        ChangeKind.Deleted or ChangeKind.Conflicted => t.Danger,
        ChangeKind.Renamed => t.IsDark ? Rgba.Hex(0xBF5AF2) : Rgba.Hex(0x8944AB),
        _ => t.IsDark ? Rgba.Hex(0xFF9F0A) : Rgba.Hex(0xB25000),
    };

    public static string Letter(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "A",
        ChangeKind.Deleted => "D",
        ChangeKind.Renamed => "R",
        ChangeKind.Copied => "C",
        ChangeKind.TypeChanged => "T",
        ChangeKind.Conflicted => "!",
        ChangeKind.Untracked => "?",
        _ => "M",
    };

    public static string Words(ChangeKind kind) => kind switch
    {
        ChangeKind.Added => "added",
        ChangeKind.Deleted => "deleted",
        ChangeKind.Renamed => "renamed",
        ChangeKind.Copied => "copied",
        ChangeKind.TypeChanged => "type changed",
        ChangeKind.Conflicted => "conflicted",
        ChangeKind.Untracked => "new",
        _ => "modified",
    };

    /// <summary>A line of text that ends in dots where it doesn't fit.</summary>
    public static Node Line(Func<string> text) => Text(text).Truncate();

    /// <summary>The strip over a pane, with its title and what acts on it.</summary>
    public static Node Strip(params ReadOnlySpan<Node> parts) => Div().H(32).FlexNone().Px(10).Gap(8).FlexRow().ItemsCenter()
        .BorderB(1).BorderColor(static t => t.Border).Children(parts);

    /// <summary>A file in a list: how it changed, its name, and its folder after it.</summary>
    public static Node File(VirtualRow<FileChange> row) => Div().Flex1().MinW(0).FlexRow().ItemsCenter().Gap(8).Children(
        Text(() => Letter(row.Item.Kind)).FontMono().TextSize(11).SemiBold().W(12).FlexNone().TextCenter()
            .TextColor(t => Kind(t, row.Item.Kind)).Label(() => Words(row.Item.Kind)),
        Line(() => row.Item.Name).FlexShrink(0).MaxW(Length.Fraction(0.75f)),
        Line(() => row.Item.Folder).Flex1().TextSize(11).Opacity(0.6f));
}
