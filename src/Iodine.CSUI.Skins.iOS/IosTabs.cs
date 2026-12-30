using System.Collections.Immutable;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>A part of an app that a tab of <see cref="Ios.Tabs"/> shows.</summary>
/// <param name="Title">The tab's word, read as a signal.</param>
/// <param name="Icon">The tab's picture, drawn in the text's color. An iPad's bar shows the word alone, its sidebar both.</param>
/// <param name="Content">Builds what the tab shows, the first time it is chosen: a <see cref="Ios.NavigationStack"/> with a path of its own, or a <see cref="Ios.Page"/>. It is kept while others are shown.</param>
public sealed record IosTab(Func<string> Title, SvgDocument Icon, Func<Node> Content)
{
    /// <summary>Gets or initializes the picture of the tab while it is chosen, which is usually the same one filled.</summary>
    /// <value>The picture; <see langword="null"/>, the default, for <see cref="Icon"/>.</value>
    public SvgDocument? ChosenIcon { get; init; }

    /// <summary>Gets or initializes the function that says what the tab's badge says, read as a signal.</summary>
    /// <value>The function, which gives an empty text for no badge; <see langword="null"/>, the default, for never one.</value>
    public Func<string>? Badge { get; init; }
}

/// <summary>The tab that searches the whole app, apart from the others. While it is chosen its field takes the other tabs' place.</summary>
/// <param name="Text">What the person searches for.</param>
/// <param name="Content">Builds what the tab shows, the first time it is chosen: what is found, or what to look for.</param>
public sealed record IosTabSearch(Signal<string> Text, Func<Node> Content)
{
    /// <summary>Gets or initializes what the empty field says, and what VoiceOver calls the tab.</summary>
    /// <value>The words; <see langword="null"/>, the default, for <see cref="IosStrings.Search"/>.</value>
    public string? Placeholder { get; init; }
}

/// <summary>What <see cref="Ios.Tabs"/> shows.</summary>
/// <param name="Chosen">The place of the tab that is chosen, from 0. <see cref="Search"/> has the place after the last.</param>
/// <param name="Tabs">The tabs in order: up to five fit on an iPhone.</param>
public sealed record IosTabs(Signal<int> Chosen, ImmutableArray<IosTab> Tabs)
{
    /// <summary>Gets or initializes the tab that searches the app.</summary>
    /// <value>The tab; <see langword="null"/>, the default, for none.</value>
    public IosTabSearch? Search { get; init; }

    /// <summary>Gets or initializes a value indicating whether an iPhone's bar shrinks to the chosen tab as the person scrolls down.</summary>
    /// <value><see langword="true"/> for a bar that shrinks, and comes back as the person scrolls up or taps it; <see langword="false"/>, the default, for one that stays.</value>
    public bool Minimizes { get; init; }

    /// <summary>Gets or initializes a value indicating whether a wide window can show the tabs in a sidebar.</summary>
    /// <value><see langword="true"/> for a button in an iPad's bar that opens the sidebar; <see langword="false"/>, the default, for none.</value>
    public bool Sidebar { get; init; }

    /// <summary>Gets or initializes the signal that says whether the sidebar is open.</summary>
    /// <value>The signal; one of the bar's own, closed at first, unless the app gives its.</value>
    public Signal<bool> SidebarOpen { get; init; } = UI.Signal(false);
}
