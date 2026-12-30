using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Represents what a page has in the bars around it, as a <c>UINavigationItem</c> says for a view controller.</summary>
/// <remarks>
/// Give it to <see cref="Ios.Page"/>. The buttons are functions, as they are built where the bar is: under
/// <see cref="Ios.NavigationStack"/> that is outside the pages, so that they stay in place and change into each other while the pages move.
/// </remarks>
public sealed record IosBar
{
    /// <summary>Initializes a new instance of the <see cref="IosBar"/> record.</summary>
    public IosBar()
    {
    }

    /// <summary>Gets or initializes what the page is called, read as a signal.</summary>
    /// <value>A function that gives the title; <see langword="null"/>, the default, for the title of the <see cref="Screen"/> the page is in.</value>
    public Func<string>? Title { get; init; }

    /// <summary>Gets or initializes a second line under the title, the large one and the one in the bar, read as a signal.</summary>
    /// <value>A function that gives the line; <see langword="null"/>, the default, for none.</value>
    public Func<string>? Subtitle { get; init; }

    /// <summary>Gets or initializes a value indicating whether the title begins large, at the top of the page.</summary>
    /// <value><see langword="true"/> for a large title, which goes with the page and leaves a small one in the bar; the default is <see langword="false"/>.</value>
    public bool Large { get; init; }

    /// <summary>Gets or initializes what stands at the bar's start, after the button that goes back.</summary>
    /// <value>A function that builds <see cref="Ios.BarButton(string, Action, SvgDocument, Func{bool})"/>s and <see cref="Ios.BarGroup"/>s, each on glass of its own; <see langword="null"/> for none.</value>
    public Func<IReadOnlyList<Node>>? Leading { get; init; }

    /// <summary>Gets or initializes what stands at the bar's end.</summary>
    /// <value>A function that builds <see cref="Ios.BarButton(string, Action, SvgDocument, Func{bool})"/>s and <see cref="Ios.BarGroup"/>s, each on glass of its own; <see langword="null"/> for none.</value>
    public Func<IReadOnlyList<Node>>? Trailing { get; init; }

    /// <summary>Gets or initializes what floats over the bottom of the page.</summary>
    /// <value>
    /// A function that builds <see cref="Ios.BarButton(string, Action, SvgDocument, Func{bool})"/>s and <see cref="Ios.BarGroup"/>s, with
    /// <see cref="Ios.BarSpacer"/>s where they stand apart; <see langword="null"/> for no toolbar.
    /// </value>
    public Func<IReadOnlyList<Node>>? Toolbar { get; init; }

    /// <summary>Gets or initializes the field that searches the page.</summary>
    /// <value>The search; <see langword="null"/>, the default, for none.</value>
    public IosSearch? Search { get; init; }

    /// <summary>Gets or initializes the work that loads the page again when it is pulled down from its top.</summary>
    /// <value>
    /// A function that starts the work, on the UI thread; <see langword="null"/>, the default, for a page that isn't refreshed. A spinner turns under
    /// the bar until its task is done. VoiceOver has it as an action of the page's title, and a keyboard as Command-R.
    /// </value>
    public Func<Task>? Refresh { get; init; }
}

/// <summary>Represents the field that searches a page.</summary>
/// <param name="Text">What is searched for. The page reads it and shows what it finds.</param>
public sealed record IosSearch(Signal<string> Text)
{
    /// <summary>Gets or initializes what the field shows while it is empty.</summary>
    /// <value>The words; <see langword="null"/>, the default, for <see cref="IosStrings.Search"/>.</value>
    public string? Placeholder { get; init; }

    /// <summary>Gets or initializes a value indicating whether the field is under the title and goes with the page.</summary>
    /// <value><see langword="true"/> for a field under the title; <see langword="false"/>, the default, for one that floats at the bottom, where a thumb reaches it and iOS 26 puts it.</value>
    public bool Stacked { get; init; }
}
