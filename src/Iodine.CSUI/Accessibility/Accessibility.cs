namespace Iodine.CSUI;

/// <summary>
/// Specifies what a node is to assistive technology.
/// </summary>
/// <remarks>
/// A screen reader names a node by its role, then by its name. Set one with <see cref="NodeExtensions.Role"/>; without
/// it, a node's role comes from what the node is.
/// </remarks>
public enum Role : byte
{
    /// <summary>Specifies no role set: the role comes from what the node is (see <see cref="NodeExtensions.Role"/>).</summary>
    Unknown,

    /// <summary>Specifies a box with nothing to say: it is left out, and its children are taken into its parent.</summary>
    Generic,

    /// <summary>Specifies a window, the root of an accessibility tree.</summary>
    Window,

    /// <summary>Specifies a group of related nodes, such as a box that is focusable or labeled.</summary>
    Group,

    /// <summary>Specifies a region of the window that a screen reader can jump to, a landmark.</summary>
    Region,

    /// <summary>Specifies a dialog: a window over the window.</summary>
    Dialog,

    /// <summary>Specifies an important message that a screen reader reads out at once.</summary>
    Alert,

    /// <summary>Specifies a status message, such as a count or a note about progress.</summary>
    Status,

    /// <summary>Specifies a toolbar: controls under one Tab stop.</summary>
    Toolbar,

    /// <summary>Specifies a separator between groups of items.</summary>
    Separator,

    /// <summary>Specifies a tooltip: a short description shown beside its trigger.</summary>
    Tooltip,

    /// <summary>
    /// Specifies a dialog that asks the user to confirm or answer something before going on: delete, discard, sign out.
    /// </summary>
    AlertDialog,

    /// <summary>Specifies a button.</summary>
    Button,

    /// <summary>Specifies a link that leads somewhere else.</summary>
    Link,

    /// <summary>Specifies a check box: checked, unchecked or mixed.</summary>
    CheckBox,

    /// <summary>Specifies a switch: on or off.</summary>
    Switch,

    /// <summary>Specifies a radio button: one of a group of which one is chosen.</summary>
    RadioButton,

    /// <summary>Specifies an item of a menu.</summary>
    MenuItem,

    /// <summary>Specifies a tab of a tab list.</summary>
    Tab,

    /// <summary>Specifies text that labels or shows something.</summary>
    Label,

    /// <summary>Specifies a heading, with a level.</summary>
    Heading,

    /// <summary>Specifies an image.</summary>
    Image,

    /// <summary>Specifies a text field of one line.</summary>
    TextField,

    /// <summary>Specifies a text field of several lines.</summary>
    TextArea,

    /// <summary>Specifies a slider: a value within a range, set by dragging or with the arrow keys.</summary>
    Slider,

    /// <summary>Specifies a progress bar.</summary>
    ProgressBar,

    /// <summary>Specifies a list of items.</summary>
    List,

    /// <summary>Specifies an item of a list.</summary>
    ListItem,

    /// <summary>Specifies a menu: a list of actions.</summary>
    Menu,

    /// <summary>Specifies a tab list: the tabs that choose which panel shows.</summary>
    TabList,

    /// <summary>Specifies the panel a tab shows.</summary>
    TabPanel,

    /// <summary>Specifies a box that scrolls what it holds.</summary>
    ScrollView,

    /// <summary>Specifies a table of rows and cells.</summary>
    Table,

    /// <summary>Specifies a row of a table or grid.</summary>
    Row,

    /// <summary>Specifies a cell of a table or grid.</summary>
    Cell,

    /// <summary>Specifies a cell that heads its column.</summary>
    ColumnHeader,

    /// <summary>Specifies a value within a known range that is a measurement, not progress: a battery, a disk, a score.</summary>
    Meter,

    /// <summary>Specifies a group of radio buttons of which one is chosen.</summary>
    RadioGroup,

    /// <summary>Specifies a number typed or stepped up and down.</summary>
    SpinButton,

    /// <summary>Specifies a bar of menus, each opened from its own item: an app's File, Edit and View.</summary>
    MenuBar,

    /// <summary>Specifies a menu item that is checked or not.</summary>
    MenuItemCheckBox,

    /// <summary>Specifies a menu item that is one of several of which one is chosen.</summary>
    MenuItemRadio,

    /// <summary>Specifies links that move around the app or site: a landmark a screen reader can jump to.</summary>
    Navigation,

    /// <summary>Specifies a control showing a value chosen from a list it opens, such as a select's trigger.</summary>
    ComboBox,

    /// <summary>Specifies a list of options to choose from, one or several.</summary>
    ListBox,

    /// <summary>Specifies an option of a list box, chosen or not (see <see cref="NodeExtensions.Selected"/>).</summary>
    Option,

    /// <summary>Specifies a text field for a search, such as a menu's filter field.</summary>
    SearchBox,

    /// <summary>Specifies a tree of items that expand and collapse.</summary>
    Tree,

    /// <summary>Specifies an item of a tree.</summary>
    TreeItem,

    /// <summary>Specifies a grid of cells the arrow keys move through, such as a data table.</summary>
    Grid,

    /// <summary>Specifies a cell that heads its row.</summary>
    RowHeader,

    /// <summary>Specifies a form.</summary>
    Form,

    /// <summary>Specifies a text field for a password, whose value is its mask, never its text.</summary>
    PasswordField,
}

/// <summary>
/// Specifies what a node opens, so assistive technology can say so before it is pressed.
/// </summary>
public enum AccessPopup : byte
{
    /// <summary>Specifies that the node opens nothing.</summary>
    None,

    /// <summary>Specifies that the node opens a menu.</summary>
    Menu,

    /// <summary>Specifies that the node opens a list to choose from.</summary>
    ListBox,

    /// <summary>Specifies that the node opens a tree.</summary>
    Tree,

    /// <summary>Specifies that the node opens a grid.</summary>
    Grid,

    /// <summary>Specifies that the node opens a dialog.</summary>
    Dialog,
}

/// <summary>
/// Specifies the states an assistive technology reports with a node.
/// </summary>
[Flags]
public enum AccessStates : ushort
{
    /// <summary>Specifies no states.</summary>
    None = 0,

    /// <summary>Specifies that the node can take focus.</summary>
    Focusable = 1,

    /// <summary>Specifies that the node has focus.</summary>
    Focused = 2,

    /// <summary>Specifies that the node is disabled.</summary>
    Disabled = 4,

    /// <summary>Specifies that the node is checked.</summary>
    Checked = 8,

    /// <summary>Specifies that the node is partly checked: a check box whose items are some checked and some not.</summary>
    Mixed = 16,

    /// <summary>Specifies that what the node opens is open.</summary>
    Expanded = 32,

    /// <summary>Specifies that what the node opens is closed.</summary>
    Collapsed = 64,

    /// <summary>Specifies that the node is selected in its list, table, tab list or group.</summary>
    Selected = 128,

    /// <summary>Specifies that a text field holds several lines.</summary>
    Multiline = 256,

    /// <summary>Specifies that the node's value can be read but not changed.</summary>
    ReadOnly = 512,

    /// <summary>Specifies that the node needs a value.</summary>
    Required = 1024,

    /// <summary>Specifies that the node's value is not valid.</summary>
    Invalid = 2048,

    /// <summary>Specifies that the node is being updated.</summary>
    Busy = 4096,

    /// <summary>Specifies that the node is laid out across: a separator, slider, tab list or toolbar that says so.</summary>
    Horizontal = 8192,

    /// <summary>Specifies that the node is laid out down: a separator, slider, tab list or toolbar that says so.</summary>
    Vertical = 16384,

    /// <summary>Specifies a dialog that holds its window: nothing outside it can be reached while it shows.</summary>
    Modal = 32768,
}

/// <summary>
/// Specifies what an assistive technology, or a test, can ask a node to do.
/// </summary>
/// <remarks>
/// <see cref="SignalWindow.DoAccessAction(Node, AccessAction, string)"/> carries the action out, and <see cref="NodeExtensions.OnAccessAction(Node, AccessAction, Action{string})"/>
/// handles one on a node.
/// </remarks>
public enum AccessAction : byte
{
    /// <summary>Specifies a press: the node's click handler runs, or a focusable node takes focus.</summary>
    Click,

    /// <summary>Specifies that the node takes focus.</summary>
    Focus,

    /// <summary>Specifies that the node is scrolled into view.</summary>
    ScrollIntoView,

    /// <summary>Specifies that a text field's text is replaced with a value.</summary>
    SetValue,

    /// <summary>Specifies that a value, such as a slider's, steps up.</summary>
    Increment,

    /// <summary>Specifies that a value, such as a slider's, steps down.</summary>
    Decrement,

    /// <summary>Specifies that what the node opens is opened.</summary>
    Expand,

    /// <summary>Specifies that what the node opens is closed.</summary>
    Collapse,

    /// <summary>Specifies that the node, or what is around it, scrolls by a page to show what is above.</summary>
    ScrollUp,

    /// <summary>Specifies that the node, or what is around it, scrolls by a page to show what is below.</summary>
    ScrollDown,

    /// <summary>Specifies that the node, or what is around it, scrolls by a page to show what is to the left.</summary>
    ScrollLeft,

    /// <summary>Specifies that the node, or what is around it, scrolls by a page to show what is to the right.</summary>
    ScrollRight,
}

/// <summary>
/// Specifies how a changing node is announced: not at all, when the reader is idle, or at once.
/// </summary>
public enum LiveRegion : byte
{
    /// <summary>Specifies that changes are not announced.</summary>
    Off,

    /// <summary>Specifies that changes are announced once the reader is idle.</summary>
    Polite,

    /// <summary>Specifies that changes are announced at once, interrupting what the reader is saying.</summary>
    Assertive,
}

/// <summary>
/// Represents a slider's or progress bar's value within its range.
/// </summary>
/// <param name="Value">The value, or <see cref="double.NaN"/> when there is none now, as for an indeterminate progress bar.</param>
/// <param name="Min">The least value of the range.</param>
/// <param name="Max">The greatest value of the range.</param>
public readonly record struct AccessRange(double Value, double Min, double Max);
