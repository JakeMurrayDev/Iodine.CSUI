namespace Iodine.CSUI.Skins.iOS;

/// <summary>Specifies how a list's sections and rows are drawn, as <c>UICollectionLayoutListConfiguration</c> names them.</summary>
public enum IosListStyle
{
    /// <summary>Specifies sections as rounded groups with a margin on each side: Settings.</summary>
    InsetGrouped,

    /// <summary>Specifies sections as groups from edge to edge, on a gray page.</summary>
    Grouped,

    /// <summary>Specifies rows on the page's own background: Mail's messages, a list of any length.</summary>
    Plain,

    /// <summary>Specifies rows without lines between them, the chosen one a gray capsule: the first column of an iPad app.</summary>
    Sidebar,
}

/// <summary>Specifies what stands at a row's end, which says what a press on it does.</summary>
public enum IosAccessory
{
    /// <summary>Specifies nothing.</summary>
    None,

    /// <summary>Specifies a chevron: a press opens another screen.</summary>
    Chevron,

    /// <summary>Specifies a check mark while the row is selected: a press chooses it.</summary>
    Checkmark,
}
