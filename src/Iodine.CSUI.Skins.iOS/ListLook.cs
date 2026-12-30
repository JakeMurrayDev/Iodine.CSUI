using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Where UIKit puts what is in a list of each style, in points at the usual text size. A length given in ems grows with the body text.</summary>
internal sealed record ListLook(IosListStyle Style)
{
    /// <summary>The margin beside a section.</summary>
    public float Side { get; init; }

    /// <summary>From a row's edge to what is in it.</summary>
    public float Pad { get; init; } = 16;

    /// <summary>How much of the body text's size the place of a row's image is wide, and the gap after it.</summary>
    public float ImageEms { get; init; } = 1.41f;

    /// <inheritdoc cref="ImageEms"/>
    public float ImageGap { get; init; } = 16;

    /// <summary>What is above and below the lines of text of a row.</summary>
    public float RowPad { get; init; } = 15;

    /// <summary>What is above and below a header's text.</summary>
    public float HeaderPad { get; init; } = 10;

    /// <summary>Where a section begins without a header, twice as far in the first of a list, and ends without a footer.</summary>
    public float Open { get; init; }

    /// <inheritdoc cref="Open"/>
    public float Close { get; init; }

    /// <summary>What is above every section, with a header or without.</summary>
    public float Above { get; init; }

    public bool Lines => Style != IosListStyle.Sidebar;

    public IosTextStyle Subtitle => Style == IosListStyle.Sidebar ? IosTextStyle.Footnote : IosTextStyle.Subheadline;

    static readonly ListLook Inset = new(IosListStyle.InsetGrouped) { Side = 16, Pad = 20, Open = 17.5f, Close = 17.5f };
    static readonly ListLook Edges = new(IosListStyle.Grouped) { Open = 17.5f, Close = 17.5f };
    static readonly ListLook Plain = new(IosListStyle.Plain) { Above = 22 };
    static readonly ListLook Sidebar = new(IosListStyle.Sidebar) { Side = 16, ImageEms = 1.647f, ImageGap = 10, RowPad = 11, HeaderPad = 12, Close = 10 };

    public static ListLook Of(IosListStyle style) => style switch
    {
        IosListStyle.InsetGrouped => Inset,
        IosListStyle.Grouped => Edges,
        IosListStyle.Sidebar => Sidebar,
        _ => Plain,
    };

    /// <summary>The style of the list being built.</summary>
    public static readonly Context<IosListStyle> Current = new(IosListStyle.InsetGrouped);

    /// <summary>The list being built, which its first section asks whether it is the first.</summary>
    public static readonly Context<ListBegun?> Begun = new(null);

    /// <summary>What a wide page adds to the margin at each side of the list being built, read as a signal: UIKit's are 20 points there and 16 elsewhere.</summary>
    public static readonly Context<Func<float>?> More = new(null);

    /// <summary>What a row being built says of itself, for a list that is edited or uses its rows again; <see langword="null"/> in any other.</summary>
    public static readonly Context<RowParts?> Parts = new(null);

    /// <summary>What a page of such a list is filled with.</summary>
    public Rgba Page(Theme theme) => Style == IosListStyle.Plain ? IosColors.SystemBackground(theme) : IosColors.SystemGroupedBackground(theme);

    /// <summary>What a group's rows lie on.</summary>
    public Rgba Group(Theme theme) => Style switch
    {
        IosListStyle.Plain => IosColors.SystemBackground(theme),
        IosListStyle.Sidebar => Rgba.Transparent,
        _ => IosColors.SecondarySystemGroupedBackground(theme),
    };

    /// <summary>From a row's edge to its text, past an image if it has one.</summary>
    public float TextStart(bool image, float scale) => image ? Pad + ImageWidth(scale) + ImageGap : Pad;

    /// <summary>How wide the place of an image is. At the largest text sizes UIKit has images at their usual size, to leave the text its room.</summary>
    public float ImageWidth(float scale) => ImageEms * TextSizes.Of(IosTextStyle.Body, scale >= Ios.LargestText ? 1 : scale);

    /// <summary>How large an icon is there: as much larger than the text as a symbol of UIKit's is.</summary>
    public static float IconSize(float scale) => 1.355f * TextSizes.Of(IosTextStyle.Body, scale >= Ios.LargestText ? 1 : scale);

    /// <summary>The least height of a row: a line of its text, with the space above and below it.</summary>
    public float RowHeight(float scale) => TextSizes.Leading(IosTextStyle.Body, scale) + 2 * RowPad;
}

/// <summary>Whether a list being built has a section already.</summary>
internal sealed class ListBegun
{
    public bool HasSection { get; set; }
}

/// <summary>What a list that is edited, or uses its rows again, asks of a row that was just built.</summary>
internal sealed class RowParts
{
    /// <summary>The swipe actions it was given.</summary>
    public RowSwipe? Swipe { get; set; }

    /// <summary>Whether something stands at its end, which UIKit parts from the lines it is dragged by.</summary>
    public bool HasEnd { get; set; }
}
