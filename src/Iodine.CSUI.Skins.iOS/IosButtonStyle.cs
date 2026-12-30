namespace Iodine.CSUI.Skins.iOS;

/// <summary>Specifies how a button is drawn, as <c>UIButtonConfiguration</c>'s own configurations are.</summary>
public enum IosButtonStyle
{
    /// <summary>Specifies a title in the tint with nothing behind it.</summary>
    Plain,

    /// <summary>Specifies a gray fill.</summary>
    Gray,

    /// <summary>Specifies a fill of a little of the tint, with the title in the tint.</summary>
    Tinted,

    /// <summary>Specifies a fill of the tint with a white title.</summary>
    Filled,

    /// <summary>Specifies glass, for a button that floats over what scrolls.</summary>
    Glass,

    /// <summary>Specifies glass in the tint, for the one main button of a screen.</summary>
    ProminentGlass,

    /// <summary>Specifies glass that shows what is under it nearly as it is, for a button over a picture.</summary>
    ClearGlass,
}

/// <summary>Specifies what a button does, as <c>UIButton.Role</c> does.</summary>
public enum IosButtonRole
{
    /// <summary>Specifies a button that only acts when pressed.</summary>
    Normal,

    /// <summary>Specifies the button a person most likely wants, which Return presses on a hardware keyboard.</summary>
    Primary,

    /// <summary>Specifies the button that leaves everything as it was, which Escape presses.</summary>
    Cancel,

    /// <summary>Specifies a button that destroys something, whose tint is red.</summary>
    Destructive,
}
