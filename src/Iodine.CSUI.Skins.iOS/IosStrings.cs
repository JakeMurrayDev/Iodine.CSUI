namespace Iodine.CSUI.Skins.iOS;

/// <summary>Holds the few words the skin says by itself, in English. An app in another language sets them as it starts.</summary>
/// <remarks>Most of them are heard and not seen: VoiceOver says them of what UIKit draws as a picture.</remarks>
public static class IosStrings
{
    /// <summary>Gets or sets what the button says that takes a row away.</summary>
    /// <value>"Delete" at first.</value>
    public static string Delete { get; set; } = "Delete";

    /// <summary>Gets or sets what VoiceOver calls the button at a row's end that tells more about it.</summary>
    /// <value>"More Info" at first.</value>
    public static string MoreInfo { get; set; } = "More Info";

    /// <summary>Gets or sets what VoiceOver calls the lines a row is dragged by.</summary>
    /// <value>"Reorder" at first.</value>
    public static string Reorder { get; set; } = "Reorder";

    /// <summary>Gets or sets the action that moves a row one place up, for those who don't drag it.</summary>
    /// <value>"Move Up" at first.</value>
    public static string MoveUp { get; set; } = "Move Up";

    /// <summary>Gets or sets the action that moves a row one place down.</summary>
    /// <value>"Move Down" at first.</value>
    public static string MoveDown { get; set; } = "Move Down";

    /// <summary>Gets or sets what VoiceOver calls the button that goes back where the screen beneath has no title.</summary>
    /// <value>"Back" at first.</value>
    public static string Back { get; set; } = "Back";

    /// <summary>Gets or sets what a field for searching says while it is empty.</summary>
    /// <value>"Search" at first.</value>
    public static string Search { get; set; } = "Search";

    /// <summary>Gets or sets what VoiceOver calls the button that empties a field or ends a search.</summary>
    /// <value>"Cancel" at first.</value>
    public static string Cancel { get; set; } = "Cancel";

    /// <summary>Gets or sets the action that loads a page again, for those who don't pull it down, and what is heard while it loads.</summary>
    /// <value>"Refresh" at first.</value>
    public static string Refresh { get; set; } = "Refresh";

    /// <summary>Gets or sets what VoiceOver calls the bar at a sheet's top that it is dragged by.</summary>
    /// <value>"Sheet Grabber" at first.</value>
    public static string Grabber { get; set; } = "Sheet Grabber";

    /// <summary>Gets or sets what VoiceOver calls the button that shows and hides an iPad's sidebar.</summary>
    /// <value>"Sidebar" at first.</value>
    public static string Sidebar { get; set; } = "Sidebar";
}
