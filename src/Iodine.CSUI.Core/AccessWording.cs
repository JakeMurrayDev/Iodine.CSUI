namespace Iodine.CSUI;

/// <summary>How a node's facts are put to Android, so that TalkBack says them as it says those of Android's own views.</summary>
internal static class AccessWording
{
    const byte Cell = AccessKit.RoleCell, GridCell = AccessKit.RoleGridCell;

    /// <summary>Whether a role holds items that are counted.</summary>
    public static bool IsCollection(byte role) => role is AccessKit.RoleList or AccessKit.RoleListBox or AccessKit.RoleTable or AccessKit.RoleGrid
        or AccessKit.RoleTree or AccessKit.RoleMenu or AccessKit.RoleTabList or AccessKit.RoleRadioGroup;

    /// <summary>Whether a role's items are there for one of them to be selected.</summary>
    public static bool IsSelection(byte role) => role is AccessKit.RoleListBox or AccessKit.RoleGrid or AccessKit.RoleTree or AccessKit.RoleTabList or AccessKit.RoleRadioGroup;

    /// <summary>Whether a role's items are the cells of rows.</summary>
    public static bool IsTable(byte role) => role is AccessKit.RoleTable or AccessKit.RoleGrid;

    /// <summary>Whether a role is an item of a list, a menu or a set of tabs.</summary>
    public static bool IsItem(byte role) => role is AccessKit.RoleListItem or AccessKit.RoleListBoxOption or AccessKit.RoleTreeItem or AccessKit.RoleMenuItem
        or AccessKit.RoleMenuItemCheckBox or AccessKit.RoleMenuItemRadio or AccessKit.RoleTab or AccessKit.RoleRadioButton;

    public static bool IsHeader(byte role) => role is AccessKit.RoleColumnHeader or AccessKit.RoleRowHeader;

    public static bool IsCell(byte role) => role is Cell or GridCell || IsHeader(role);

    /// <summary>
    /// Whether a role is there for what is in it. TalkBack stops on what takes focus or has words of its own, so such a node
    /// takes none, and its name is said as the person comes into it.
    /// </summary>
    public static bool IsContainer(byte role) => IsCollection(role) || role is AccessKit.RoleScrollView or AccessKit.RoleGroup or AccessKit.RoleRegion
        or AccessKit.RoleTabPanel or AccessKit.RoleToolbar or AccessKit.RoleNavigation or AccessKit.RoleForm or AccessKit.RoleMenuBar
        or AccessKit.RoleDialog or AccessKit.RoleAlertDialog or AccessKit.RoleRow;

    /// <summary>Whether what opened is over the rest and can be dismissed.</summary>
    public static bool IsPane(byte role) => role is AccessKit.RoleDialog or AccessKit.RoleAlertDialog or AccessKit.RoleMenu;

    static bool IsText(byte role) => role is AccessKit.RoleLabel or AccessKit.RoleHeading;

    static bool SaysItself(AccessFacts f) => !IsContainer(f.Role) || f.Kids.Length == 0 || (f.Role == AccessKit.RoleGroup && f.Can(AccessKit.ActionClick));

    /// <summary>What the node shows, for those that are text. An editor's text is AccessKit's to give.</summary>
    public static string? Text(AccessFacts f) => IsText(f.Role) ? Some(f.Name) : null;

    /// <summary>
    /// What the node is called, for those that aren't text and aren't there for what is in them. An editor has its name in
    /// <see cref="Hint"/> or <see cref="More"/>: as a person moves through its text, TalkBack would read the letters of this.
    /// </summary>
    public static string? Label(AccessFacts f) =>
        f.Id == WindowAccessibility.RootId || f.Is(AccessTraits.Editor) || IsText(f.Role) || !SaysItself(f) ? null : Some(f.Name);

    /// <summary>What TalkBack may read of the node by letters and words. An editor's text is AccessKit's to read.</summary>
    public static string? Read(AccessFacts f) => f.Is(AccessTraits.Editor) ? null : Text(f) ?? Label(f);

    /// <summary>What a node that is there for what is in it is called.</summary>
    public static string? Title(AccessFacts f) => f.Id == WindowAccessibility.RootId || SaysItself(f) ? null : Some(f.Name);

    /// <summary>What TalkBack says as the node opens, or <see langword="null"/> if it doesn't open over the rest.</summary>
    public static string? Pane(AccessFacts f) => IsPane(f.Role) ? Some(f.Name) : null;

    /// <summary>What TalkBack says of an editor while it is empty: what it is called, and its placeholder.</summary>
    public static string? Hint(AccessFacts f) =>
        !f.Is(AccessTraits.Editor) ? null : f.Name == f.Placeholder ? Some(f.Name) : Join(Some(f.Name), Some(f.Placeholder));

    /// <summary>
    /// Whether the hint stands where the text would, as it does in Android's own fields. Not in a password's: TalkBack would
    /// count its letters as the password's.
    /// </summary>
    public static bool ShowsHint(AccessFacts f) => !f.Is(AccessTraits.HasText) && f.Role != AccessKit.RolePasswordInput && Hint(f) is not null;

    /// <summary>The node's value in words, such as a slider's or a select's. An editor's is its text.</summary>
    public static string? State(AccessFacts f) => f.Is(AccessTraits.Editor) || IsText(f.Role) ? null : Some(f.Value);

    /// <summary>What is wrong with what a field holds.</summary>
    public static string? Error(AccessFacts f) => f.Is(AccessTraits.Invalid) ? Some(f.Description) : null;

    /// <summary>
    /// What else there is to say. TalkBack says it after the rest, and of an editor with text it says the text without the
    /// editor's name, so the name is here then.
    /// </summary>
    public static string? More(AccessFacts f)
    {
        var name = f.Is(AccessTraits.Editor) && f.Is(AccessTraits.HasText) ? Some(f.Name) : null;
        var description = f.Is(AccessTraits.Invalid) ? null : Some(f.Description);
        return Join(name, description);
    }

    static string? Join(string? first, string? second) => first is null ? second : second is null ? first : $"{first}, {second}";

    /// <summary>The Android class TalkBack takes the node for, which it says what the node is by.</summary>
    public static string Class(AccessFacts f) => f.Role switch
    {
        AccessKit.RoleEditableComboBox => "android.widget.AutoCompleteTextView",
        _ when f.Is(AccessTraits.Editor) => "android.widget.EditText",
        AccessKit.RoleComboBox => "android.widget.Spinner",
        AccessKit.RoleButton => "android.widget.Button",
        AccessKit.RoleCheckBox => "android.widget.CheckBox",
        AccessKit.RoleRadioButton => "android.widget.RadioButton",
        AccessKit.RoleSwitch => "android.widget.Switch",
        AccessKit.RoleTab => "android.app.ActionBar$Tab",
        AccessKit.RoleSlider or AccessKit.RoleSpinButton => "android.widget.SeekBar",
        AccessKit.RoleProgressIndicator or AccessKit.RoleMeter => "android.widget.ProgressBar",
        AccessKit.RoleImage => "android.widget.ImageView",
        AccessKit.RoleLabel or AccessKit.RoleHeading => "android.widget.TextView",
        AccessKit.RoleTable or AccessKit.RoleGrid => "android.widget.GridView",
        AccessKit.RoleList or AccessKit.RoleListBox or AccessKit.RoleTree or AccessKit.RoleMenu => "android.widget.ListView",
        AccessKit.RoleTabList => "android.widget.TabWidget",
        AccessKit.RoleRadioGroup => "android.widget.RadioGroup",
        AccessKit.RoleDialog => "android.app.Dialog",
        AccessKit.RoleAlertDialog => "android.app.AlertDialog",
        _ when f.Scroll is { MaxX: > 0, MaxY: <= 0 } => "android.widget.HorizontalScrollView",
        AccessKit.RoleScrollView => "android.widget.ScrollView",
        _ when f.Scroll is { MaxY: > 0 } => "android.widget.ScrollView",
        _ => "android.view.View",
    };

    static string? Some(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
