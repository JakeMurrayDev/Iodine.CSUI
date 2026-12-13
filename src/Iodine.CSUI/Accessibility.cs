using System.Text;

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
/// <see cref="SignalWindow.DoAccessAction"/> carries the action out, and <see cref="NodeExtensions.OnAccessAction"/>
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

/// <summary>What an app said about a node for assistive technology; everything else is worked out from the node.</summary>
internal sealed class AccessInfo
{
    public Role Role;
    public string? Label, Description, Value;
    public sbyte Checked = -1;
    public sbyte Expanded = -1;
    public sbyte Selected = -1;
    public int Level;
    public AccessRange? Range;
    public LiveRegion Live;
    public bool Hidden;
    public bool Inert;
    public bool Unheard => Hidden || Inert;
    public bool Modal;
    public sbyte Orientation = -1;
    public AccessPopup Popup;
    public bool Current;
    public bool Multiselectable;
    public List<(AccessAction Action, Action<string?> Run)>? Handlers;
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, AccessInfo> _access = new();

    /// <summary>A text node's characters, without making a string.</summary>
    internal ReadOnlySpan<char> TextChars(int id)
    {
        ref readonly var run = ref Runs[Tree.Payload(id)];
        return Arena.Chars.AsSpan(run.Offset, run.Length);
    }

    /// <summary>
    /// A text field's text, as <see cref="GetText"/> gives it, without making a string: an input method's text in
    /// progress is left out, copied around through <paramref name="scratch"/>.
    /// </summary>
    internal ReadOnlySpan<char> FieldChars(int id, ref char[] scratch)
    {
        ref var ed = ref EditorRef(id);
        if (ed.Secret is { Revealed: true } secret)
        {
            int count = SecretText.Graphemes(secret.Text);
            if (scratch.Length < count)
            {
                scratch = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)count)];
            }

            scratch.AsSpan(0, count).Fill(secret.Mask);
            return scratch.AsSpan(0, count);
        }

        var chars = TextChars(ed.Line);
        if (!ed.Composing)
        {
            return chars;
        }
        var held = ed.Held.AsSpan(0, ed.HeldLength);
        int n = chars.Length - ed.ComposeLength + held.Length;
        if (scratch.Length < n)
        {
            scratch = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n)];
        }

        chars[..ed.ComposeStart].CopyTo(scratch);
        held.CopyTo(scratch.AsSpan(ed.ComposeStart));
        chars[(ed.ComposeStart + ed.ComposeLength)..].CopyTo(scratch.AsSpan(ed.ComposeStart + held.Length));
        return scratch.AsSpan(0, n);
    }

    /// <summary>How far a node's children are scrolled, if it is a scroll container: what <see cref="WindowOrigin"/> takes off below it.</summary>
    internal Point ScrollShift(int id) =>
        (Ui[id].Flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(Tree.StyleOf(id)) ? _scroll[id] : default;

    /// <summary>Counts changes to what apps said about nodes.</summary>
    internal int AccessVersion;

    internal AccessInfo AccessRef(Node n)
    {
        int id = Check(n);
        AccessVersion++;
        Tree.MarkChanged(id);
        if ((Ui[id].Flags & UiFlags.Access) != 0)
        {
            return _access[id];
        }

        Ui[id].Flags |= UiFlags.Access;
        return _access[id] = new AccessInfo();
    }

    internal AccessInfo? AccessOf(int id) => (Ui[id].Flags & UiFlags.Access) != 0 ? _access[id] : null;

    /// <summary>Whether any node has been named by another's text: changes in a label then rename what it labels.</summary>
    internal bool AnyLabels;

    Dictionary<int, Node>? _labelledBy, _labelFor;

    /// <summary>The node whose text names <paramref name="id"/>, or default.</summary>
    internal Node LabelledByOf(int id) => _labelledBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The node <paramref name="id"/> is the label of, or default.</summary>
    internal Node LabelForOf(int id) => _labelFor is { } d && d.TryGetValue(id, out var of) ? of : default;

    internal void Link(Node node, Node label)
    {
        AccessRef(node);
        AccessRef(label);
        (_labelledBy ??= new())[node.Id] = label;
        (_labelFor ??= new())[label.Id] = node;
        _describedBy ??= new();
        _describedFor ??= new();
        AnyLabels = true;
    }

    internal void LinkDescription(Node node, Node description)
    {
        AccessRef(node);
        AccessRef(description);
        (_describedBy ??= new())[node.Id] = description;
        (_describedFor ??= new())[description.Id] = node;
        _labelledBy ??= new();
        _labelFor ??= new();
        AnyLabels = true;
    }

    Dictionary<int, Node>? _describedBy, _describedFor;

    /// <summary>The node whose text describes <paramref name="id"/>, or default.</summary>
    internal Node DescribedByOf(int id) => _describedBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The node <paramref name="id"/> describes, or default.</summary>
    internal Node DescriptionForOf(int id) => _describedFor is { } d && d.TryGetValue(id, out var of) ? of : default;

    Dictionary<int, Node>? _activeDescendant;

    internal void Announce(int id, string message, LiveRegion priority)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.Announce(message, priority);
        }
    }

    /// <summary>The descendant <paramref name="id"/> has highlighted while it keeps focus, or default.</summary>
    internal Node ActiveDescendantOf(int id) =>
        _activeDescendant is { } d && d.TryGetValue(id, out var to) && to.IsAlive ? to : default;

    internal void SetActiveDescendant(Node node, Node descendant)
    {
        var was = ActiveDescendantOf(node.Id);
        if (was == descendant)
        {
            return;
        }

        AccessRef(node);
        if (descendant.IsAlive)
        {
            (_activeDescendant ??= new())[node.Id] = descendant;
        }
        else
        {
            _activeDescendant?.Remove(node.Id);
        }
    }

    void FreeAccess(int id)
    {
        _access.Remove(id);
        _activeDescendant?.Remove(id);
        if (!AnyLabels)
        {
            return;
        }

        _labelledBy!.Remove(id);
        _labelFor!.Remove(id);
        _describedBy!.Remove(id);
        _describedFor!.Remove(id);
    }

    /// <summary>Let windows drop the accessibility trees they keep, where nothing is reading them (idle trim).</summary>
    void TrimAccess()
    {
        foreach (var window in _windows.Values)
        {
            window.TrimAccess();
        }
    }

    /// <summary>Replace all of an editor's text, as one undo step that its bindings hear of.</summary>
    internal void ReplaceAll(int box, ReadOnlySpan<char> text)
    {
        EndComposition(box);
        ref var ed = ref EditorRef(box);
        Replace(box, 0, LineChars(ed.Line).Length, text, EditKind.Other, EditSource.Assistive);
    }
}

/// <summary>
/// Provides the extension methods that tell a <see cref="Node"/> what it is and what it does: its accessibility, its
/// handlers, its actions, drag and drop, and its focus ring.
/// </summary>
public static partial class NodeExtensions
{
    /// <summary>
    /// Sets what the node is to assistive technology.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="role">The node's role.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// Without this, a role comes from the node: a text field or area, a label for text, a button for a node with a click
    /// handler, a scroll view for a scrolling box, a group for anything focusable or labeled, and nothing for a plain box,
    /// whose children are taken into its parent.
    /// </remarks>
    public static Node Role(this Node node, Role role)
    {
        node.Store.AccessRef(node).Role = role;
        return node;
    }

    /// <summary>
    /// Sets the node's name, which a screen reader reads.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The name.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// Buttons, links, tabs, headings, list items and cells are otherwise named by their text. A label replaces that name,
    /// and their text still shows as no node of its own.
    /// </remarks>
    public static Node Label(this Node node, string label)
    {
        node.Store.AccessRef(node).Label = label;
        return node;
    }

    /// <summary>
    /// Sets the node's name from a function read as a signal, so the name follows what the function reads.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The function that gives the name.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Label(this Node node, Func<string> label) =>
        node.Bind(label, static (n, v) => n.Store.AccessRef(n).Label = v);

    /// <summary>
    /// Sets a description of the node from a function read as a signal, which a screen reader says after its name.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="description">The function that gives the description; an empty string for none.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Description(this Node node, Func<string> description) =>
        node.Bind(description, static (n, v) => n.Store.AccessRef(n).Description = v.Length == 0 ? null : v);

    /// <summary>
    /// Sets a description of the node, which a screen reader says after its name.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="description">The description.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Description(this Node node, string description)
    {
        node.Store.AccessRef(node).Description = description;
        return node;
    }

    /// <summary>
    /// Makes the node a heading at a level.
    /// </summary>
    /// <param name="node">The node to make a heading.</param>
    /// <param name="level">The heading's level, 1 the highest.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Heading(this Node node, int level = 1)
    {
        var info = node.Store.AccessRef(node);
        info.Role = CSUI.Role.Heading;
        info.Level = level;
        return node;
    }

    /// <summary>
    /// Names the node by the text in another node, as a screen reader should hear it: a check box by the words beside it, a
    /// field by its caption.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The node whose text names <paramref name="node"/>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The name follows the label's text as it changes, and wins over <see cref="Label(Node, string)"/>. A label with no text
    /// names the node by its own name. Pressing the label is the control's business: the headless check box, radio button and
    /// switch make their labels press them.
    /// </remarks>
    public static Node LabelledBy(this Node node, Node label)
    {
        node.Store.Link(node, label);
        return node;
    }

    /// <summary>
    /// Describes the node by the text in another node, read after its name: a dialog by its explanatory paragraph, a field by
    /// its hint.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="description">The node whose text describes <paramref name="node"/>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The description follows that text as it changes, and wins over <see cref="Description(Node, string)"/>.
    /// </remarks>
    public static Node DescribedBy(this Node node, Node description)
    {
        node.Store.LinkDescription(node, description);
        return node;
    }

    /// <summary>
    /// Tells assistive technology which of the options the node controls is highlighted while focus stays on the node.
    /// </summary>
    /// <param name="node">The node that keeps focus, such as a combo box's text field.</param>
    /// <param name="highlighted">
    /// A function read as a signal that gives the highlighted option, or <see langword="default"/> for none.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A combo box's text field keeps focus while the arrow keys move through its list, and a screen reader reads the
    /// highlighted option as if it had focus. The binding follows the highlight as it moves. <see cref="VirtualFocus"/> sets
    /// this on the node it is given.
    /// </remarks>
    public static Node ActiveDescendant(this Node node, Func<Node> highlighted) =>
        node.Bind(highlighted, static (n, to) => n.Store.SetActiveDescendant(n, to));

    /// <summary>
    /// Tells assistive technology which way the node is laid out: a separator, a slider, a tab list, a toolbar.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="orientation">The way the node is laid out.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The arrow keys a screen reader user expects to move through the node follow the orientation.
    /// </remarks>
    public static Node AccessOrientation(this Node node, Orientation orientation)
    {
        node.Store.AccessRef(node).Orientation = (sbyte)(orientation == Orientation.Horizontal ? 0 : 1);
        return node;
    }

    /// <summary>
    /// Returns the text inside the node, as a screen reader would name a button by it.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <returns>
    /// The node's text and the label of anything labeled in place of text, joined by spaces, with hidden parts left out.
    /// </returns>
    /// <remarks>
    /// Makes a string each time it is called. <see cref="TextContentEquals"/> compares without making one.
    /// </remarks>
    public static string TextContent(this Node node) => GatherText(node).ToString().Trim();

    /// <summary>
    /// Returns whether <see cref="TextContent"/> would give a text, worked out without making a string.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <param name="text">The text to compare with.</param>
    /// <returns>
    /// <see langword="true"/> if the node's text content is <paramref name="text"/>; otherwise, <see langword="false"/>.
    /// </returns>
    /// <remarks>
    /// Use it for a label kept from before, to tell whether it is still the node's.
    /// </remarks>
    public static bool TextContentEquals(this Node node, ReadOnlySpan<char> text)
    {
        var sb = GatherText(node);
        int start = 0, end = sb.Length;
        while (start < end && char.IsWhiteSpace(sb[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(sb[end - 1]))
        {
            end--;
        }

        if (end - start != text.Length)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (sb[start + i] != text[i])
            {
                return false;
            }
        }

        return true;
    }

    [ThreadStatic] static StringBuilder? _gathered;

    static StringBuilder GatherText(Node node)
    {
        var store = node.Store;
        var sb = _gathered ??= new StringBuilder();
        sb.Clear();
        Gather(store, store.Check(node), sb);
        return sb;

        static void Gather(UiStore store, int n, StringBuilder sb)
        {
            var tree = store.Tree;
            for (int c = tree.FirstChild(n); c != 0; c = tree.NextSibling(c))
            {
                if (tree.StyleOf(c).Hidden)
                {
                    continue;
                }

                var info = store.AccessOf(c);
                if (info is { Unheard: true })
                {
                    continue;
                }

                if (info is { Label: { } label }) { Space(sb); sb.Append(label); }
                else if ((store.Ui[c].Flags & UiFlags.Text) != 0) { Space(sb); sb.Append(store.TextChars(c)); }
                else if ((store.Ui[c].Flags & UiFlags.Editor) == 0)
                {
                    Gather(store, c, sb);
                }
            }
        }

        static void Space(StringBuilder sb)
        {
            if (sb.Length > 0 && sb[^1] != ' ')
            {
                sb.Append(' ');
            }
        }
    }

    /// <summary>
    /// Tells assistive technology what pressing the node opens: a menu, a list, a dialog.
    /// </summary>
    /// <param name="node">The node that opens something.</param>
    /// <param name="popup">What the node opens.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node HasPopup(this Node node, AccessPopup popup)
    {
        node.Store.AccessRef(node).Popup = popup;
        return node;
    }

    /// <summary>
    /// Sets whether the node is the current one of its set, such as the link to the page shown now in a navigation.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="isCurrent">A function read as a signal that gives whether the node is current.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// Assistive technology says so as it reads the node.
    /// </remarks>
    public static Node Current(this Node node, Func<bool> isCurrent) =>
        node.Bind(isCurrent, static (n, v) => n.Store.AccessRef(n).Current = v);

    /// <summary>
    /// Says whether several of a list box's options can be chosen at once, not one.
    /// </summary>
    /// <param name="node">The list box.</param>
    /// <param name="on"><see langword="true"/> if several options can be chosen; otherwise, <see langword="false"/>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Multiselectable(this Node node, bool on = true)
    {
        if (on || node.Store.AccessOf(node.Id) != null)
        {
            node.Store.AccessRef(node).Multiselectable = on;
        }

        return node;
    }

    /// <summary>
    /// Sets whether the node is checked, unchecked or mixed, for check boxes, switches, radio buttons, toggles and checkable
    /// menu items.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="isChecked">
    /// A function read as a signal that gives <see langword="true"/> for checked, <see langword="false"/> for unchecked, or
    /// <see langword="null"/> for mixed.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The node's <see cref="NodeStates.Checked"/> and <see cref="NodeStates.Indeterminate"/> states follow, for its styles.
    /// </remarks>
    public static Node Checked(this Node node, Func<bool?> isChecked) =>
        node.Bind(isChecked, static (n, v) =>
        {
            var store = n.Store;
            store.AccessRef(n).Checked = (sbyte)(v == null ? 2 : v.Value ? 1 : 0);
            store.SetComponentStates(n, NodeStates.Checked | NodeStates.Indeterminate,
                v == null ? NodeStates.Indeterminate : v.Value ? NodeStates.Checked : NodeStates.None);
        });

    /// <summary>
    /// Sets whether what the node opens (a menu, a tree branch, a disclosure) is open.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="isExpanded">A function read as a signal that gives whether what the node opens is open.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The node's <see cref="NodeStates.Open"/> state follows, for its styles.
    /// </remarks>
    public static Node Expanded(this Node node, Func<bool> isExpanded) =>
        node.Bind(isExpanded, static (n, v) =>
        {
            n.Store.AccessRef(n).Expanded = (sbyte)(v ? 1 : 0);
            n.Store.SetComponentStates(n, NodeStates.Open, v ? NodeStates.Open : NodeStates.None);
        });

    /// <summary>
    /// Sets whether the node is expanded, or that it can't be, such as a tree item with no children.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="isExpanded">
    /// A function read as a signal that gives whether the node is expanded, or <see langword="null"/> when it can't be.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The node's <see cref="NodeStates.Open"/> state follows, for its styles.
    /// </remarks>
    public static Node Expandable(this Node node, Func<bool?> isExpanded) =>
        node.Bind(isExpanded, static (n, v) => SetExpanded(n, v));

    /// <summary>
    /// Sets whether the node is selected in its list, table, tab list or group.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="isSelected">A function read as a signal that gives whether the node is selected.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The node's <see cref="NodeStates.Selected"/> state follows, for its styles.
    /// </remarks>
    public static Node Selected(this Node node, Func<bool> isSelected) =>
        node.Bind(isSelected, static (n, v) => SetSelected(n, v));

    /// <summary>
    /// Gives the node a value in a range, for sliders, progress bars and meters.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="value">
    /// A function read as a signal that gives the value; <see cref="double.NaN"/> says there is none now, as an indeterminate
    /// progress bar has none.
    /// </param>
    /// <param name="min">The least value of the range.</param>
    /// <param name="max">The greatest value of the range.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Range(this Node node, Func<double> value, double min, double max) =>
        node.Bind(value, (n, v) => n.Store.AccessRef(n).Range = new AccessRange(v, min, max));

    /// <summary>
    /// Gives the node a level, such as a tree item's depth.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="level">A function read as a signal that gives the level, from 1 at the top.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node AccessLevel(this Node node, Func<int> level) =>
        node.Bind(level, static (n, v) => n.Store.AccessRef(n).Level = v);

    internal static void SetExpanded(Node n, bool? v)
    {
        n.Store.AccessRef(n).Expanded = (sbyte)(v is null ? -1 : v.Value ? 1 : 0);
        n.Store.SetComponentStates(n, NodeStates.Open, v == true ? NodeStates.Open : NodeStates.None);
    }

    internal static void SetSelected(Node n, bool v)
    {
        n.Store.AccessRef(n).Selected = (sbyte)(v ? 1 : 0);
        n.Store.SetComponentStates(n, NodeStates.Selected, v ? NodeStates.Selected : NodeStates.None);
    }

    /// <summary>
    /// Sets the value a screen reader reads, for a node whose value is not its text.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="value">A function read as a signal that gives the value.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A text field's value is its text and needs none.
    /// </remarks>
    public static Node AccessValue(this Node node, Func<string> value) =>
        node.Bind(value, static (n, v) => n.Store.AccessRef(n).Value = v);

    /// <summary>
    /// Has changes to the node's text announced as they happen.
    /// </summary>
    /// <param name="node">The node whose changes are announced.</param>
    /// <param name="live">When changes are announced: once the reader is idle, or at once.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The window raises <see cref="SignalWindow.Announced"/> with the node's new name when its accessibility tree, brought up
    /// to date, finds that it changed.
    /// </remarks>
    public static Node Live(this Node node, LiveRegion live = LiveRegion.Polite)
    {
        node.Store.AccessRef(node).Live = live;
        return node;
    }

    /// <summary>
    /// Sets whether the node, a dialog, holds its window, so assistive technology tells its user that nothing outside it can
    /// be reached.
    /// </summary>
    /// <param name="node">The dialog.</param>
    /// <param name="isModal">A function read as a signal that gives whether the dialog holds its window.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// This only tells assistive technology. What the window does about it is the dialog's
    /// <see cref="ModalLayers.Modal"/> layer.
    /// </remarks>
    public static Node AccessibilityModal(this Node node, Func<bool> isModal) =>
        node.Bind(isModal, static (n, v) => n.Store.AccessRef(n).Modal = v);

    /// <summary>
    /// Leaves the node and everything in it out of the accessibility tree, as for decoration or a duplicate.
    /// </summary>
    /// <param name="node">The node to leave out.</param>
    /// <param name="hidden"><see langword="true"/> to leave the node out; <see langword="false"/> to put it back.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node AccessibilityHidden(this Node node, bool hidden = true)
    {
        node.Store.AccessRef(node).Hidden = hidden;
        return node;
    }

    /// <summary>
    /// Leaves the node and everything in it out of the accessibility tree while a function read as a signal says so.
    /// </summary>
    /// <param name="node">The node to leave out.</param>
    /// <param name="hidden">A function read as a signal that gives whether the node is left out.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A toast's close button is left out this way while the stack is folded, and heard again once the stack opens or the
    /// button takes focus.
    /// </remarks>
    public static Node AccessibilityHidden(this Node node, Func<bool> hidden) =>
        node.Bind(hidden, static (n, v) => { if ((n.Store.AccessOf(n.Id)?.Hidden ?? false) != v) { n.Store.AccessRef(n).Hidden = v; } });

    /// <summary>
    /// Has a screen reader read a message through the node's window, as <see cref="SignalWindow.Announce"/> does.
    /// </summary>
    /// <param name="node">A node in the window to announce through.</param>
    /// <param name="message">The message to read out.</param>
    /// <param name="priority">When to read it: once the reader is idle, or at once.</param>
    /// <remarks>
    /// It serves a part that has no window at hand, such as a toast as it shows. Nothing happens for a node in no window.
    /// </remarks>
    public static void Announce(this Node node, string message, LiveRegion priority = LiveRegion.Polite) =>
        node.Store.Announce(node.Store.Check(node), message, priority);

    /// <summary>
    /// Carries out an action when an assistive technology asks for it: <see cref="AccessAction.Increment"/> on a slider,
    /// <see cref="AccessAction.Expand"/> on a disclosure.
    /// </summary>
    /// <param name="node">The node that handles the action.</param>
    /// <param name="action">The action to handle.</param>
    /// <param name="handler">
    /// The function that carries the action out. It gets the value with <see cref="AccessAction.SetValue"/>, and
    /// <see langword="null"/> otherwise.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A handler for <see cref="AccessAction.Click"/> or <see cref="AccessAction.Focus"/> replaces what the node would do.
    /// </remarks>
    public static Node OnAccessAction(this Node node, AccessAction action, Action<string?> handler)
    {
        (node.Store.AccessRef(node).Handlers ??= new(1)).Add((action, handler));
        return node;
    }
}

/// <summary>
/// Represents one node of an accessibility tree: a snapshot of what assistive technology is told about it.
/// </summary>
/// <remarks>
/// <see cref="SignalWindow.Accessibility"/> makes these from the records a window keeps. A node's rarer fields (a
/// description, a placeholder, a level, a range, an active descendant) sit in an object made only for a node that has
/// one.
/// </remarks>
public sealed class AccessNode
{
    List<AccessNode>? _children;
    More? _more;

    sealed class More
    {
        public string? Description, Placeholder;
        public int Level;
        public bool Current, Multiselectable;
        public AccessRange? Range;
        public AccessNode? ActiveDescendant;

        /// <summary>Whether two nodes' rarer fields say the same; nodes with none of them have none, and agree.</summary>
        public static bool Same(More? a, More? b)
        {
            if (a == b)
            {
                return true;
            }

            a ??= Empty;
            b ??= Empty;
            return a.Description == b.Description && a.Placeholder == b.Placeholder && a.Level == b.Level && a.Current == b.Current
                && a.Multiselectable == b.Multiselectable && a.Range == b.Range && a.ActiveDescendant?.Node == b.ActiveDescendant?.Node;
        }

        static readonly More Empty = new();
    }

    /// <summary>The rarer fields at once, as a record gives them: the side object is made only if one of them is set.</summary>
    internal void SetRare(string? description, string? placeholder, int level, bool current, bool multiselectable, AccessRange? range)
    {
        if (description is null && placeholder is null && level == 0 && !current && !multiselectable && range is null)
        {
            return;
        }

        _more = new More
        {
            Description = description,
            Placeholder = placeholder,
            Level = level,
            Current = current,
            Multiselectable = multiselectable,
            Range = range,
        };
    }

    internal AccessNode(Node node, Role role, AccessNode? parent, int children = 0)
    {
        Node = node;
        Role = role;
        Parent = parent;
        if (children > 0)
        {
            _children = new(children);
        }
    }

    /// <summary>
    /// Gets the framework node this node describes.
    /// </summary>
    /// <value>The node it describes.</value>
    public Node Node { get; }

    /// <summary>
    /// Gets what the node is to assistive technology.
    /// </summary>
    /// <value>The node's role.</value>
    public Role Role { get; }

    /// <summary>
    /// Gets what a screen reader calls the node.
    /// </summary>
    /// <value>The node's name; empty when it has none.</value>
    public string Name { get; internal set; } = "";

    /// <summary>
    /// Gets what a screen reader says about the node after its name.
    /// </summary>
    /// <value>The description, or <see langword="null"/> for none.</value>
    public string? Description { get => _more?.Description; internal set { if (value is not null || _more is not null) { (_more ??= new()).Description = value; } } }

    /// <summary>
    /// Gets the node's value: a text field's text, or a value the app set.
    /// </summary>
    /// <value>The value, or <see langword="null"/> for none.</value>
    public string? Value { get; internal set; }

    /// <summary>
    /// Gets a text field's placeholder.
    /// </summary>
    /// <value>The placeholder, or <see langword="null"/> for none.</value>
    public string? Placeholder { get => _more?.Placeholder; internal set { if (value is not null || _more is not null) { (_more ??= new()).Placeholder = value; } } }

    /// <summary>
    /// Gets the states assistive technology reports with the node.
    /// </summary>
    /// <value>The node's states.</value>
    public AccessStates States { get; internal set; }

    /// <summary>
    /// Gets the node's level: a heading's, or a tree item's depth.
    /// </summary>
    /// <value>The level, from 1 at the top; 0 for none.</value>
    public int Level { get => _more?.Level ?? 0; internal set { if (value != 0 || _more is not null) { (_more ??= new()).Level = value; } } }

    /// <summary>
    /// Gets what pressing the node opens, if it says.
    /// </summary>
    /// <value>What the node opens; <see cref="AccessPopup.None"/> if it says nothing.</value>
    public AccessPopup Popup { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the node is the current one of its set, such as the link to the page shown.
    /// </summary>
    /// <value><see langword="true"/> if the node is current; otherwise, <see langword="false"/>.</value>
    public bool Current { get => _more?.Current ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Current = value; } } }

    /// <summary>
    /// Gets a value indicating whether several of a list box's options can be chosen at once.
    /// </summary>
    /// <value><see langword="true"/> if several options can be chosen; otherwise, <see langword="false"/>.</value>
    public bool Multiselectable { get => _more?.Multiselectable ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Multiselectable = value; } } }

    /// <summary>
    /// Gets the option the node has highlighted while it keeps focus, as a combo box's text field does.
    /// </summary>
    /// <value>The highlighted option, or <see langword="null"/> if the node says none or that option is not in the tree.</value>
    public AccessNode? ActiveDescendant { get => _more?.ActiveDescendant; internal set { if (value is not null || _more is not null) { (_more ??= new()).ActiveDescendant = value; } } }

    /// <summary>
    /// Gets the node's value within its range, for a slider, progress bar or meter.
    /// </summary>
    /// <value>The value and its range, or <see langword="null"/> for none.</value>
    public AccessRange? Range { get => _more?.Range; internal set { if (value is not null || _more is not null) { (_more ??= new()).Range = value; } } }

    /// <summary>
    /// Gets how changes to the node are announced.
    /// </summary>
    /// <value>How changes are announced; <see cref="LiveRegion.Off"/> for not at all.</value>
    public LiveRegion Live { get; internal set; }

    /// <summary>
    /// Gets where the node is in the window.
    /// </summary>
    /// <value>The node's bounds, in logical px.</value>
    public Bounds Bounds { get; internal set; }

    /// <summary>
    /// Gets the node this one is a child of.
    /// </summary>
    /// <value>The parent, or <see langword="null"/> for the root.</value>
    public AccessNode? Parent { get; }

    /// <summary>
    /// Gets the node's children, in order.
    /// </summary>
    /// <value>The children; empty for a leaf.</value>
    public IReadOnlyList<AccessNode> Children => (IReadOnlyList<AccessNode>?)_children ?? [];

    internal void Add(AccessNode child) => (_children ??= new()).Add(child);

    /// <summary>
    /// Finds the nodes below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching nodes, depth first; empty if none match.</returns>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => AccessTree.Filter(Descendants(), role, name, exact);
    /// <summary>
    /// Finds the one node below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node, or <see langword="null"/> if none matches.</returns>
    /// <exception cref="InvalidOperationException">More than one node matches. The message lists the tree below this node.</exception>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: true, this);
    /// <summary>
    /// Gets the one node below this one with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree below this node.</exception>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: false, this)!;

    /// <summary>
    /// Returns whether the node has all of the given states.
    /// </summary>
    /// <param name="states">The states to look for.</param>
    /// <returns><see langword="true"/> if the node has every one of <paramref name="states"/>; otherwise, <see langword="false"/>.</returns>
    public bool Has(AccessStates states) => (States & states) == states;

    /// <summary>
    /// Returns everything below this node, depth first.
    /// </summary>
    /// <returns>The nodes below this one, each before its children.</returns>
    public IEnumerable<AccessNode> Descendants()
    {
        if (_children == null)
        {
            yield break;
        }

        foreach (var c in _children)
        {
            yield return c;
            foreach (var d in c.Descendants())
            {
                yield return d;
            }
        }
    }

    /// <summary>Whether this and <paramref name="other"/> say the same about the same node, children by id included.</summary>
    internal bool Same(AccessNode other)
    {
        if (Node != other.Node || Role != other.Role || Name != other.Name || Value != other.Value || States != other.States
            || Popup != other.Popup || Live != other.Live || Bounds != other.Bounds || Children.Count != other.Children.Count
            || !More.Same(_more, other._more))
        {
            return false;
        }

        for (int i = 0; i < Children.Count; i++)
        {
            if (Children[i].Node != other.Children[i].Node)
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Gives one line: the node's role, name, value and states, as in <see cref="AccessTree.Dump()"/>.
    /// </remarks>
    public override string ToString()
    {
        var sb = new StringBuilder();
        Describe(sb);
        return sb.ToString();
    }

    internal void Describe(StringBuilder sb)
    {
        sb.Append(RoleName(Role));
        if (Name.Length > 0)
        {
            sb.Append(" \"").Append(Name).Append('"');
        }

        if (Level > 0)
        {
            sb.Append(" level ").Append(Level);
        }

        if (Popup != AccessPopup.None)
        {
            sb.Append(" haspopup=").Append(Popup.ToString().ToLowerInvariant());
        }

        if (Current)
        {
            sb.Append(" current");
        }

        if (Multiselectable)
        {
            sb.Append(" multiselectable");
        }

        if (ActiveDescendant is { } active)
        {
            sb.Append(" activedescendant=\"").Append(active.Name).Append('"');
        }

        if (Value != null)
        {
            sb.Append(" value=\"").Append(Value).Append('"');
        }

        if (Placeholder != null)
        {
            sb.Append(" placeholder=\"").Append(Placeholder).Append('"');
        }

        if (Range is { } r)
        {
            sb.Append(" range=").Append(r.Value).Append(" (").Append(r.Min).Append("..").Append(r.Max).Append(')');
        }

        if (Description != null)
        {
            sb.Append(" description=\"").Append(Description).Append('"');
        }

        for (var s = AccessStates.Focusable; s <= AccessStates.Busy; s = (AccessStates)((int)s << 1))
        {
            if ((States & s) != 0)
            {
                sb.Append(' ').Append(StateName(s));
            }
        }

        if ((States & AccessStates.Modal) != 0)
        {
            sb.Append(" modal");
        }

        if (Live != LiveRegion.Off)
        {
            sb.Append(" live=").Append(Live == LiveRegion.Polite ? "polite" : "assertive");
        }
    }

    static string RoleName(Role r) => r switch
    {
        Role.CheckBox => "checkbox",
        Role.RadioButton => "radio",
        Role.MenuItem => "menuitem",
        Role.MenuItemCheckBox => "menuitemcheckbox",
        Role.MenuItemRadio => "menuitemradio",
        Role.TextField => "textbox",
        Role.TextArea => "textbox multiline",
        Role.PasswordField => "password",
        Role.ListItem => "listitem",
        Role.TabList => "tablist",
        Role.TabPanel => "tabpanel",
        Role.ScrollView => "scrollview",
        Role.ColumnHeader => "columnheader",
        Role.ProgressBar => "progressbar",
        _ => r.ToString().ToLowerInvariant(),
    };

    static string StateName(AccessStates s) => s switch
    {
        AccessStates.Multiline => "",
        _ => s.ToString().ToLowerInvariant(),
    };
}

/// <summary>
/// Represents a window's accessibility tree as of its last frame: roles, names, values, states and bounds, made from its
/// nodes and what the app said about them.
/// </summary>
/// <remarks>
/// Plain boxes are left out and their children are taken into their parent, so the tree is what a screen reader walks. It
/// is made on request, from <see cref="SignalWindow.Accessibility"/>: it costs nothing while nothing asks.
/// </remarks>
public sealed class AccessTree
{
    readonly Dictionary<Node, AccessNode> _byNode = new();
    readonly List<AccessNode> _all = new();

    internal AccessTree(AccessNode root, AccessNode? focus, int capacity)
    {
        _byNode.EnsureCapacity(capacity);
        _all.EnsureCapacity(capacity);
        Root = root;
        Focus = focus;
        var stack = new Stack<AccessNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            _all.Add(n);
            _byNode[n.Node] = n;
            for (int i = n.Children.Count - 1; i >= 0; i--)
            {
                stack.Push(n.Children[i]);
            }
        }
    }

    /// <summary>
    /// Gets the tree's root, the window.
    /// </summary>
    /// <value>The root node.</value>
    public AccessNode Root { get; }

    /// <summary>
    /// Gets the focused node, if it is in the tree.
    /// </summary>
    /// <value>The focused node, or <see langword="null"/> if focus is nowhere in the tree.</value>
    public AccessNode? Focus { get; }

    /// <summary>
    /// Gets every node of the tree, depth first from the root.
    /// </summary>
    /// <value>The nodes, each before its children.</value>
    public IReadOnlyList<AccessNode> All => _all;

    /// <summary>
    /// Gets the number of nodes in the tree.
    /// </summary>
    /// <value>The node count, the root included.</value>
    public int Count => _byNode.Count;

    /// <summary>
    /// Finds the tree's node for a framework node.
    /// </summary>
    /// <param name="node">The framework node to look up.</param>
    /// <returns>The tree's node for <paramref name="node"/>, or <see langword="null"/> if it is not in the tree.</returns>
    public AccessNode? Find(Node node) => _byNode.GetValueOrDefault(node);

    /// <summary>
    /// Finds the nodes with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching nodes, depth first; empty if none match.</returns>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => Filter(All, role, name, exact);

    /// <summary>
    /// Finds the one node with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node, or <see langword="null"/> if none matches.</returns>
    /// <exception cref="InvalidOperationException">More than one node matches. The message lists the tree.</exception>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: true, Root);

    /// <summary>
    /// Gets the one node with a role, and with a name if one is given.
    /// </summary>
    /// <param name="role">The role to find.</param>
    /// <param name="name">The name to find, or <see langword="null"/> for any name.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find it within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree.</exception>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: false, Root)!;

    /// <summary>
    /// Gets the one node whose name is a text, whatever its role.
    /// </summary>
    /// <param name="text">The name to find.</param>
    /// <param name="exact">
    /// <see langword="true"/> to match the whole name; <see langword="false"/> to find the text within the name, ignoring case.
    /// </param>
    /// <returns>The matching node.</returns>
    /// <exception cref="InvalidOperationException">No node or more than one node matches. The message lists the tree.</exception>
    public AccessNode GetByText(string text, bool exact = true) =>
        Single(All.Where(n => Matches(n.Name, text, exact)).ToList(), Role.Unknown, text, allowNone: false, Root)!;

    internal static IReadOnlyList<AccessNode> Filter(IEnumerable<AccessNode> nodes, Role role, string? name, bool exact) =>
        nodes.Where(n => n.Role == role && Matches(n.Name, name, exact)).ToList();

    /// <summary>
    /// Lists the nodes that are new or say something different since an earlier tree: what an adapter sends.
    /// </summary>
    /// <param name="previous">The earlier tree, or <see langword="null"/> to list every node.</param>
    /// <returns>The nodes whose role, name, value, states, bounds or children differ from <paramref name="previous"/>, depth first.</returns>
    public IReadOnlyList<AccessNode> ChangedSince(AccessTree? previous)
    {
        var changed = new List<AccessNode>();
        foreach (var n in _all)
        {
            if (previous?.Find(n.Node) is not { } old || !n.Same(old))
            {
                changed.Add(n);
            }
        }

        return changed;
    }

    /// <summary>
    /// Writes the tree as indented lines, one node each.
    /// </summary>
    /// <returns>The tree as text: each node's role, name, value and states, indented by its depth.</returns>
    public string Dump() => Dump(Root);

    internal static string Dump(AccessNode from)
    {
        var sb = new StringBuilder();
        Write(from, 0);
        return sb.ToString();

        void Write(AccessNode n, int depth)
        {
            sb.Append(' ', depth * 2);
            n.Describe(sb);
            sb.Append('\n');
            foreach (var c in n.Children)
            {
                Write(c, depth + 1);
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Gives the tree as <see cref="Dump()"/> writes it.
    /// </remarks>
    public override string ToString() => Dump();

    static bool Matches(string name, string? want, bool exact) =>
        want == null || (exact ? name == want : name.Contains(want, StringComparison.OrdinalIgnoreCase));

    internal static AccessNode? Single(IReadOnlyList<AccessNode> found, Role role, string? name, bool allowNone, AccessNode within)
    {
        if (found.Count == 1)
        {
            return found[0];
        }

        if (found.Count == 0 && allowNone)
        {
            return null;
        }

        string what = role == Role.Unknown ? $"text \"{name}\"" : name == null ? role.ToString() : $"{role} \"{name}\"";
        throw new InvalidOperationException(
            $"Iodine: {(found.Count == 0 ? "No" : found.Count.ToString())} nodes match {what}{(found.Count == 0 ? "" : "; expected one")} within:\n{Dump(within)}");
    }
}

public sealed partial class SignalWindow
{
    /// <summary>
    /// Occurs when a message is to be read out by a screen reader: from <see cref="Announce"/>, or a live node's text
    /// changing.
    /// </summary>
    /// <remarks>
    /// The handler gets the message and how urgently to read it. A live node's change is found when the accessibility tree is
    /// brought up to date, so it is raised from <see cref="Accessibility"/> or as a frame is sent to a screen reader.
    /// </remarks>
    public event Action<string, LiveRegion>? Announced;

    /// <summary>
    /// Has a screen reader read a message out, such as a toast or a finished upload.
    /// </summary>
    /// <param name="message">The message to read out.</param>
    /// <param name="priority">When to read it: once the reader is idle, or at once.</param>
    /// <remarks>
    /// A screen reader connected to the window hears the message through a live label under the window, and
    /// <see cref="Announced"/> is raised.
    /// </remarks>
    public void Announce(string message, LiveRegion priority = LiveRegion.Polite)
    {
        _accessBridge?.Announce(message, priority);
        Announced?.Invoke(message, priority);
    }

    /// <summary>
    /// Gets a count of the changes to what apps said about nodes for assistive technology.
    /// </summary>
    /// <value>A number that grows with each such change in the window's store.</value>
    public int AccessVersion => _store.AccessVersion;

    /// <summary>Records of the kept tree whose positions were summed again after a move, all told. For tests.</summary>
    internal int AccessPositionsSummed => _access?.PositionsSummed ?? 0;

    AccessRecords? _access;

    /// <summary>
    /// Returns the accessibility tree as of the last frame, as objects for a tool or test to walk.
    /// </summary>
    /// <returns>The window's accessibility tree.</returns>
    /// <remarks>
    /// The window keeps the tree between requests as plain records, brings them up to date now where anything changed, and
    /// makes these objects from them. A live node whose name changed since the tree was last brought up to date is announced
    /// through <see cref="Announced"/>.
    /// </remarks>
    public AccessTree Accessibility() => UpdateAccess(full: false).Snapshot();

    /// <summary>
    /// Bring the kept tree up to date where the layout tree's change and move marks lead. With nothing marked it costs
    /// two flag tests. <paramref name="full"/> walks
    /// every node instead, as the first update does.
    /// </summary>
    internal AccessRecords UpdateAccess(bool full)
    {
        if (_access == null)
        {
            _store.Tree.TrackMoves();
            _access = new AccessRecords(_store, _root);
        }
        var access = _access;
        int hide = _store.HasModals ? _store.ModalLayer(_root.Id, ModalMode.HideOthers, out _) : 0;
        int hideGen = hide == 0 ? 0 : _store.Tree.Generation(hide);
        if (full || access.Pass == 0 || hide != access.Hide || hideGen != access.HideGen)
        {
            access.Update(Focused, hide, hideGen);
        }
        else if (_store.Tree.HasChanges(_root.Id) || _store.Tree.HasMoves(_root.Id))
        {
            access.Refresh(Focused);
        }
        else
        {
            return access;
        }

        if (access.Heard is { Count: > 0 } heard)
        {
            access.Heard = null;
            foreach (var (text, live) in heard)
            {
                Announced?.Invoke(text, live);
            }

            heard.Clear();
            access.Heard ??= heard;
        }
        return access;
    }

    /// <summary>
    /// What walking every node now finds that the kept tree, brought up to date where marked, missed: none if the
    /// change marks led everywhere they should. For tests.
    /// </summary>
    internal IReadOnlyList<AccessNode> AccessMissed()
    {
        var kept = UpdateAccess(full: false).Snapshot();
        int last = _access!.LastChange, records = _access.Count;
        var walked = UpdateAccess(full: true).Snapshot();
        var missed = walked.ChangedSince(kept);
        if (missed.Count == 0 && (kept.Count != walked.Count || records != kept.Count || _access.LastChange != last))
        {
            return new[] { walked.Root };
        }

        return missed;
    }

    /// <summary>Drop the kept tree if nothing is reading it (idle trim); the next request makes it again.</summary>
    internal void TrimAccess()
    {
        if (_accessBridge == null)
        {
            _access = null;
        }
    }

    /// <summary>Roles whose children are part of them, not nodes of their own (a button's label, a field's text).</summary>
    internal static bool Leaf(Role role) => role is CSUI.Role.Button or CSUI.Role.CheckBox or CSUI.Role.Switch or CSUI.Role.RadioButton
        or CSUI.Role.Tab or CSUI.Role.MenuItem or CSUI.Role.MenuItemCheckBox or CSUI.Role.MenuItemRadio or CSUI.Role.Image
        or CSUI.Role.ProgressBar or CSUI.Role.Meter or CSUI.Role.Slider
        or CSUI.Role.SpinButton or CSUI.Role.Separator or CSUI.Role.TextField or CSUI.Role.TextArea or CSUI.Role.Label or CSUI.Role.Link
        or CSUI.Role.ComboBox or CSUI.Role.Option or CSUI.Role.SearchBox or CSUI.Role.PasswordField;

    /// <summary>
    /// Roles named by the text inside them when the app gave no label. Their plain text is their name, so it is
    /// never a node of its own: a leaf takes all its text, and the others (a list item, a cell, a heading, a tooltip)
    /// keep as children what has a role of its own, such as a button or a field.
    /// </summary>
    internal static bool NamedByContent(Role role) => role is CSUI.Role.Button or CSUI.Role.Link or CSUI.Role.CheckBox or CSUI.Role.Switch
        or CSUI.Role.RadioButton or CSUI.Role.Tab or CSUI.Role.MenuItem or CSUI.Role.MenuItemCheckBox or CSUI.Role.MenuItemRadio
        or CSUI.Role.Heading or CSUI.Role.Cell
        or CSUI.Role.ColumnHeader or CSUI.Role.RowHeader or CSUI.Role.Tooltip or CSUI.Role.ListItem or CSUI.Role.Option or CSUI.Role.TreeItem;

    /// <summary>
    /// Does what an assistive technology, or a test, asks of a node: clicks it, focuses it, scrolls it into view, or sets a
    /// text field's text.
    /// </summary>
    /// <param name="node">The node to act on.</param>
    /// <param name="action">The action to do.</param>
    /// <param name="value">The new text, for <see cref="AccessAction.SetValue"/>; otherwise ignored.</param>
    /// <returns>
    /// <see langword="true"/> if anything was done; otherwise, <see langword="false"/>, as for a disabled or freed node.
    /// </returns>
    /// <remarks>
    /// <para>A handler from <see cref="NodeExtensions.OnAccessAction"/> goes first. Otherwise a click runs the node's click
    /// handler, or focuses it if it is focusable; focus focuses a focusable node; and a new value replaces a text field's
    /// text as one undo step.</para>
    /// <para>An exception from a handler goes to the error boundary around the node.</para>
    /// </remarks>
    public bool DoAccessAction(Node node, AccessAction action, string? value = null)
    {
        if (!node.IsAlive || _store.IsDisabled(node.Id))
        {
            return false;
        }

        int id = node.Id;
        _handlerNode = node;
        try
        {
            if (_store.AccessOf(id)?.Handlers is { } handlers)
            {
                foreach (var (a, run) in handlers)
                {
                    if (a == action)
                    {
                        run(value);
                        return true;
                    }
                }
            }

            var flags = _store.Ui[id].Flags;
            switch (action)
            {
                case AccessAction.Click:
                    if (_store.Clicks[id] != null)
                    {
                        Press(node);
                        return true;
                    }
                    if ((flags & UiFlags.Focusable) != 0)
                    {
                        SetFocus(node);
                        return true;
                    }
                    return false;
                case AccessAction.Focus:
                    if ((flags & UiFlags.Focusable) == 0)
                    {
                        return false;
                    }

                    SetFocus(node);
                    return true;
                case AccessAction.ScrollIntoView:
                    node.ScrollIntoView();
                    return true;
                case AccessAction.SetValue:
                    if ((flags & UiFlags.Editor) == 0 || value == null)
                    {
                        return false;
                    }

                    _store.ReplaceAll(id, value);
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception error) when (_store.RouteHandlerError(node, error)) { return true; }
        finally { _handlerNode = default; }
    }
}

/// <summary>
/// A window's accessibility tree, kept between frames as one record per accessible node in plain arrays, and brought
/// up to date in place. The first update walks the store as a fresh tree would. After that, an update looks only
/// where the store's change marks lead (text, children, styles, what apps said, disabling, focus), redoes those
/// nodes and the children lists around them, and checks positions only after a frame that repainted. Each record
/// is stamped with the update that last changed it, so an adapter sends just the records stamped since it last
/// sent. A string is made only for text that changed: an update that finds nothing new allocates nothing.
/// </summary>
internal sealed class AccessRecords(UiStore store, Node root)
{
    /// <summary>Records whose positions were summed again after a move, all told. For tests.</summary>
    internal int PositionsSummed;

    internal struct Record
    {
        public Node Node;
        public int Seen;
        public int Changed;
        public int Parent;
        public int Kept;
        public int Refill, Regroup;
        public Role Role;
        public LiveRegion Live;
        public bool Listening;
        public int HeardAt;
        public AccessStates States;
        public int Level;
        public AccessPopup Popup;
        public bool Current, Multiselectable;
        public int Kids, KidCount;
        public string Name;
        public string? Value, Placeholder, Description;
        public string? LiveText;
        public AccessRange? Range;
        public Bounds Bounds;
    }

    internal Record[] Records = [];
    /// <summary>Children lists, one span per record. An update that regathers a list writes it anew at the end.</summary>
    internal Node[] Kids = [];
    Node[] _oldKids = [];
    bool _full;
    int _kidCount, _count, _free = -1;
    int[] _of = [];
    int[] _live = [];
    int _liveCount;
    int[] _path = new int[32];
    int[] _chain = new int[16];
    int _depth;
    readonly List<int> _refill = new(), _regroup = new();
    char[] _name = new char[256], _collapsed = new char[256], _field = new char[64];

    /// <summary>How many updates there have been; a record's stamps are these.</summary>
    internal int Pass;
    /// <summary>The last update that changed any record.</summary>
    internal int LastChange;
    /// <summary>Records in the tree.</summary>
    internal int Count;
    internal int RootRecord, FocusRecord = -1;
    /// <summary>Live nodes whose text changed in the last update: what to announce.</summary>
    internal List<(string Text, LiveRegion Live)>? Heard;

    /// <summary>The record of the child at <paramref name="k"/> in <see cref="Kids"/>.</summary>
    internal int KidRecord(int k) => _of[Kids[k].Id] - 1;

    Dictionary<int, Node>? _actives;

    /// <summary>The option record <paramref name="rec"/>'s node has highlighted while it keeps focus, or default.</summary>
    internal Node ActiveOf(int rec) => _actives is { } a && a.TryGetValue(rec, out var n) ? n : default;

    Dictionary<int, AccessRuns>? _fields;

    /// <summary>The text runs kept for an editor's record, made the first time they are asked for.</summary>
    internal AccessRuns FieldRuns(int rec)
    {
        var field = Records[rec].Node;
        if ((_fields ??= new()).TryGetValue(rec, out var runs) && runs.Field == field)
        {
            return runs;
        }

        runs = new AccessRuns { Field = field };
        _fields[rec] = runs;
        return runs;
    }

    /// <summary>The record of a node in the tree now, or -1.</summary>
    internal int RecordOf(Node n) => Holds(n) ? _of[n.Id] - 1 : -1;

    /// <summary>Whether <paramref name="n"/> is in the tree now, as the node it is (not a later one in its slot).</summary>
    internal bool Holds(Node n) => n.IsAlive && n.Id < _of.Length && _of[n.Id] > 0 && Records[_of[n.Id] - 1].Node == n;

    /// <summary>The modal layer that hides the rest of the window (its id and generation), or 0: the tree shows only it.</summary>
    internal int Hide, HideGen;
    int[] _hidePath = new int[16];
    int _hideDepth;

    /// <summary>
    /// Walk every node, as a fresh tree would, comparing each with its record. With <paramref name="hide"/> a modal
    /// layer, a node that holds it shows only the child on the way to it.
    /// </summary>
    internal void Update(Node focused, int hide = 0, int hideGen = 0)
    {
        var tree = store.Tree;
        Hide = hide;
        HideGen = hideGen;
        _hideDepth = 0;
        for (int n = hide; n != 0; n = tree.Parent(n))
        {
            if (_hideDepth == _hidePath.Length)
            {
                Array.Resize(ref _hidePath, _hideDepth * 2);
            }

            _hidePath[_hideDepth++] = n;
        }
        Pass++;
        _full = true;
        (Kids, _oldKids) = (_oldKids, Kids);
        _kidCount = 0;
        if (_of.Length < tree.Capacity)
        {
            Array.Resize(ref _of, tree.Capacity);
        }

        int r = Take(root, -1);
        RootRecord = r;
        ref readonly var box = ref tree.Box(root.Id);
        Fill(r, root.Id, Role.Window, store.AccessOf(root.Id), new Point(box.X, box.Y));
        Build(r);
        Sweep();
        _full = false;
        Unmark(root.Id);
        tree.ClearMoves(root.Id);
        Finish(focused);
    }

    /// <summary>The children of a record new to the tree (or in a full update, any): gathered, compared with last time, then each built.</summary>
    void Build(int rec)
    {
        int start = _kidCount;
        if (!SignalWindow.Leaf(Records[rec].Role))
        {
            ref readonly var at = ref Records[rec].Bounds;
            Gather(rec, Records[rec].Node.Id, new Point(at.X, at.Y), fill: true);
        }
        Relist(rec, start);
        ref readonly var r = ref Records[rec];
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            Build(KidRecord(k));
        }
    }

    /// <summary>Make the span from <paramref name="start"/> the record's children, stamping it if they differ from its last.</summary>
    void Relist(int rec, int start)
    {
        int count = _kidCount - start;
        ref var r = ref Records[rec];
        if (r.Changed != Pass && !(_full ? _oldKids : Kids).AsSpan(r.Kids, r.KidCount).SequenceEqual(Kids.AsSpan(start, count)))
        {
            Change(ref r);
        }

        r.Kids = start;
        r.KidCount = count;
    }

    /// <summary>Clear the change marks a full update has made moot.</summary>
    void Unmark(int id)
    {
        var tree = store.Tree;
        if ((tree.TakeChanges(id) & ChangeMarks.Below) == 0)
        {
            return;
        }

        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            Unmark(c);
        }
    }

    /// <summary>Free the records of nodes a full update did not find: they left the tree, or were freed.</summary>
    void Sweep()
    {
        for (int i = 0; i < _count; i++)
        {
            ref var r = ref Records[i];
            if (r.Seen == Pass || r.Seen == 0)
            {
                continue;
            }

            Release(i);
        }
    }

    /// <summary>
    /// Look again where the store's change marks lead, and at the positions its move marks lead to.
    /// </summary>
    internal void Refresh(Node focused)
    {
        var tree = store.Tree;
        Pass++;
        if (_of.Length < tree.Capacity)
        {
            Array.Resize(ref _of, tree.Capacity);
        }

        if (_kidCount > 2 * Count + 256)
        {
            Compact();
        }

        _refill.Clear();
        _regroup.Clear();
        _depth = 0;
        if (tree.HasChanges(root.Id))
        {
            Look(root.Id, all: false);
        }

        for (int i = 0; i < _refill.Count; i++)
        {
            Redo(_refill[i]);
        }

        for (int i = 0; i < _regroup.Count; i++)
        {
            Regroup(_regroup[i]);
        }

        if (tree.HasMoves(root.Id))
        {
            ref readonly var box = ref tree.Box(root.Id);
            if ((tree.Moves(root.Id) & (MoveMarks.Moved | MoveMarks.Scrolled)) != 0)
            {
                Move(RootRecord, box.X, box.Y);
                tree.ClearMoves(root.Id);
            }
            else
            {
                tree.TakeMoves(root.Id);
                FollowMoves(root.Id, box.X, box.Y);
            }
        }
        Finish(focused);
    }

    /// <summary>
    /// Follow the move marks down from <paramref name="id"/>, at (<paramref name="x"/>, <paramref name="y"/>) in the
    /// window, taking them: a node that moved has the positions in it summed again; one not marked is skipped.
    /// </summary>
    void FollowMoves(int id, float x, float y)
    {
        var tree = store.Tree;
        var shift = store.ScrollShift(id);
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            var marks = tree.Moves(c);
            if (marks == MoveMarks.None)
            {
                continue;
            }

            ref readonly var b = ref tree.Box(c);
            bool fixd = tree.StyleOf(c).Position == Position.Fixed;
            float cx = fixd ? b.X : x + b.X - shift.X, cy = fixd ? b.Y : y + b.Y - shift.Y;
            if ((marks & (MoveMarks.Moved | MoveMarks.Scrolled)) != 0)
            {
                Moved(c, cx, cy);
                tree.ClearMoves(c);
            }
            else
            {
                tree.TakeMoves(c);
                FollowMoves(c, cx, cy);
            }
        }
    }

    /// <summary>Everything in <paramref name="id"/>, at (<paramref name="x"/>, <paramref name="y"/>), may have moved: bring its records' positions up to date.</summary>
    void Moved(int id, float x, float y)
    {
        int rec = RecordIn(id);
        if (rec >= 0)
        {
            Move(rec, x, y);
            return;
        }
        var tree = store.Tree;
        if (tree.StyleOf(id).Hidden)
        {
            return;
        }

        var shift = store.ScrollShift(id);
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            ref readonly var b = ref tree.Box(c);
            if (tree.StyleOf(c).Position == Position.Fixed)
            {
                Moved(c, b.X, b.Y);
            }
            else
            {
                Moved(c, x + b.X - shift.X, y + b.Y - shift.Y);
            }
        }
    }

    /// <summary>Follow the change marks down from <paramref name="id"/>, queueing the records they touch.</summary>
    void Look(int id, bool all)
    {
        var tree = store.Tree;
        var marks = tree.TakeChanges(id);
        if ((marks & ChangeMarks.Below) == 0 && !all)
        {
            return;
        }

        all |= (marks & ChangeMarks.StatesWithin) != 0;
        int rec = RecordIn(id);
        if ((marks & ChangeMarks.Changed) != 0)
        {
            if (rec >= 0) { Queue(_refill, ref Records[rec].Refill, rec); Queue(_regroup, ref Records[rec].Regroup, rec); }
            if (_depth > 0)
            {
                int above = _path[_depth - 1];
                Queue(_refill, ref Records[above].Refill, above);
                Queue(_regroup, ref Records[above].Regroup, above);
                for (int i = 0; i < _depth - 1; i++)
                {
                    if (SignalWindow.NamedByContent(Records[_path[i]].Role))
                    {
                        Queue(_refill, ref Records[_path[i]].Refill, _path[i]);
                    }
                }
            }
            if (store.AnyLabels)
            {
                QueueLabelled(id);
            }
        }
        else if (rec >= 0 && (all || (marks & ChangeMarks.States) != 0))
        {
            Queue(_refill, ref Records[rec].Refill, rec);
        }

        if (rec >= 0)
        {
            if (_depth == _path.Length)
            {
                Array.Resize(ref _path, _depth * 2);
            }

            _path[_depth++] = rec;
        }
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            Look(c, all);
        }

        if (rec >= 0)
        {
            _depth--;
        }
    }

    void QueueLabelled(int id)
    {
        var tree = store.Tree;
        for (int a = id; a != 0; a = tree.Parent(a))
        {
            if (store.LabelForOf(a) is { IsAlive: true } labelled)
            {
                int rec = RecordIn(labelled.Id);
                if (rec >= 0)
                {
                    Queue(_refill, ref Records[rec].Refill, rec);
                }
            }
            if (store.DescriptionForOf(a) is { IsAlive: true } described)
            {
                int rec = RecordIn(described.Id);
                if (rec >= 0)
                {
                    Queue(_refill, ref Records[rec].Refill, rec);
                }
            }
        }
    }

    void Queue(List<int> list, ref int stamp, int rec)
    {
        if (stamp == Pass)
        {
            return;
        }

        stamp = Pass;
        list.Add(rec);
    }

    /// <summary>The record of a node in the tree, or -1.</summary>
    int RecordIn(int id)
    {
        int i = _of[id] - 1;
        return i >= 0 && Records[i].Node.Gen == store.Tree.Generation(id) ? i : -1;
    }

    /// <summary>Work a queued record out again. One that is now a plain box, or hidden, its parent's regroup drops.</summary>
    void Redo(int rec)
    {
        ref readonly var r = ref Records[rec];
        if (r.Seen == 0 || !r.Node.IsAlive)
        {
            return;
        }

        int id = r.Node.Id;
        var info = store.AccessOf(id);
        Role role;
        if (rec == RootRecord)
        {
            role = Role.Window;
        }
        else
        {
            if (store.Tree.StyleOf(id).Hidden || info is { Unheard: true })
            {
                return;
            }

            role = RoleOf(id, info);
            if (role == Role.Generic)
            {
                return;
            }
        }
        bool leaf = SignalWindow.Leaf(r.Role), named = SignalWindow.NamedByContent(r.Role);
        Fill(rec, id, role, info, new Point(r.Bounds.X, r.Bounds.Y));
        if (SignalWindow.Leaf(role) != leaf || SignalWindow.NamedByContent(role) != named)
        {
            Queue(_regroup, ref Records[rec].Regroup, rec);
        }
    }

    /// <summary>Gather a queued record's children again: new ones are built, ones that left are freed.</summary>
    void Regroup(int rec)
    {
        if (Records[rec].Seen == 0)
        {
            return;
        }

        int start = _kidCount;
        if (!SignalWindow.Leaf(Records[rec].Role))
        {
            ref readonly var at = ref Records[rec].Bounds;
            Gather(rec, Records[rec].Node.Id, new Point(at.X, at.Y), fill: false);
        }
        int wasAt = Records[rec].Kids, wasCount = Records[rec].KidCount;
        for (int k = wasAt, end = wasAt + wasCount; k < end; k++)
        {
            int kid = _of[Kids[k].Id] - 1;
            if (kid >= 0 && Records[kid].Node == Kids[k] && Records[kid].Parent == rec && Records[kid].Kept != Pass)
            {
                Release(kid);
            }
        }
        Relist(rec, start);
        ref var r = ref Records[rec];
        if (r.KidCount <= wasCount)
        {
            Kids.AsSpan(start, r.KidCount).CopyTo(Kids.AsSpan(wasAt));
            _kidCount = start;
            r.Kids = wasAt;
        }
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int kid = KidRecord(k);
            if (Records[kid].Seen == Pass)
            {
                Build(kid);
            }
        }
    }

    /// <summary>Bring the record's and its descendants' positions up to date, the record at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    void Move(int rec, float x, float y)
    {
        PositionsSummed++;
        var tree = store.Tree;
        ref var r = ref Records[rec];
        int id = r.Node.Id;
        ref readonly var box = ref tree.Box(id);
        var bounds = new Bounds(x, y, box.Width, box.Height);
        if (r.Bounds != bounds)
        {
            r.Bounds = bounds;
            Change(ref r);
        }
        if (r.KidCount == 0)
        {
            return;
        }

        var shift = store.ScrollShift(id);
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int c = Kids[k].Id, depth = 0;
            float cx = x, cy = y;
            for (int n = c; n != id; n = tree.Parent(n))
            {
                if (n == 0)
                {
                    var o = store.WindowOrigin(c);
                    (cx, cy, depth) = (o.X, o.Y, 0);
                    break;
                }
                if (depth == _chain.Length)
                {
                    Array.Resize(ref _chain, depth * 2);
                }

                _chain[depth++] = n;
            }
            for (int i = depth - 1; i >= 0; i--)
            {
                int n = _chain[i], p = tree.Parent(n);
                var s = p == id ? shift : store.ScrollShift(p);
                ref readonly var b = ref tree.Box(n);
                if (tree.StyleOf(n).Position == Position.Fixed) { cx = b.X; cy = b.Y; continue; }
                cx = cx + b.X - s.X;
                cy = cy + b.Y - s.Y;
            }
            Move(KidRecord(k), cx, cy);
        }
    }

    /// <summary>Write the children lists out again without the space regrouped lists left behind.</summary>
    void Compact()
    {
        (Kids, _oldKids) = (_oldKids, Kids);
        if (Kids.Length < _oldKids.Length)
        {
            Kids = new Node[_oldKids.Length];
        }

        _kidCount = 0;
        Copy(RootRecord);

        void Copy(int rec)
        {
            ref var r = ref Records[rec];
            int start = _kidCount;
            _oldKids.AsSpan(r.Kids, r.KidCount).CopyTo(Kids.AsSpan(start));
            _kidCount += r.KidCount;
            r.Kids = start;
            for (int k = start, end = start + r.KidCount; k < end; k++)
            {
                Copy(KidRecord(k));
            }
        }
    }

    /// <summary>
    /// The accessible nodes below <paramref name="id"/>, plain boxes passed through, at <paramref name="at"/> in the
    /// window, added to the children being listed for <paramref name="rec"/>. With <paramref name="fill"/> each is
    /// worked out; else only those new to the tree, or whose role changed.
    /// </summary>
    void Gather(int rec, int id, Point at, bool fill)
    {
        var tree = store.Tree;
        var shift = store.ScrollShift(id);
        bool textIsName = SignalWindow.NamedByContent(Records[rec].Role);
        bool narrow = Hide != 0 && id != Hide && OnHidePath(id);
        for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
        {
            if (narrow && !OnHidePath(c))
            {
                continue;
            }

            if (tree.StyleOf(c).Hidden)
            {
                continue;
            }

            var info = store.AccessOf(c);
            if (info is { Unheard: true })
            {
                continue;
            }

            ref readonly var box = ref tree.Box(c);
            var origin = tree.StyleOf(c).Position == Position.Fixed ? new Point(box.X, box.Y)
                : new Point(at.X + box.X - shift.X, at.Y + box.Y - shift.Y);
            var role = RoleOf(c, info);
            if (role == Role.Generic)
            {
                Gather(rec, c, origin, fill);
                continue;
            }
            if (textIsName && IsPlainText(c, role, info))
            {
                continue;
            }

            var node = store.NodeOf(c);
            int kid = Take(node, rec);
            if (fill || Records[kid].Seen == Pass)
            {
                Fill(kid, c, role, info, origin);
            }
            else if (Records[kid].Role != role)
            {
                Fill(kid, c, role, info, origin);
                Queue(_regroup, ref Records[kid].Regroup, kid);
            }
            if (_kidCount == Kids.Length)
            {
                Array.Resize(ref Kids, Math.Max(64, Kids.Length * 2));
            }

            Kids[_kidCount++] = node;
        }
    }

    bool OnHidePath(int id)
    {
        for (int i = 0; i < _hideDepth; i++)
        {
            if (_hidePath[i] == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The node's record, gathered into <paramref name="parent"/>'s children: the one it had, or a new one, stamped as changed.</summary>
    int Take(Node node, int parent)
    {
        int i = _of[node.Id] - 1;
        if (i >= 0 && Records[i].Node == node)
        {
            Records[i].Parent = parent;
            Records[i].Kept = Pass;
            return i;
        }
        if (i >= 0)
        {
            if (!_full)
            {
                Release(i);
            }
            else
            {
                Reset(i);
            }
        }
        if (i < 0 || !_full)
        {
            if (_free >= 0)
            {
                i = _free;
                _free = Records[i].Kids;
            }
            else
            {
                if (_count == Records.Length)
                {
                    Array.Resize(ref Records, Math.Max(64, Records.Length * 2));
                }

                i = _count++;
            }
            _of[node.Id] = i + 1;
            Count++;
        }
        ref var r = ref Records[i];
        r = default;
        _actives?.Remove(i);
        r.Node = node;
        r.Name = "";
        r.Parent = parent;
        r.Kept = Pass;
        r.Seen = Pass;
        Change(ref r);
        return i;
    }

    void Reset(int i)
    {
        ref var r = ref Records[i];
        r = default;
        _actives?.Remove(i);
    }

    /// <summary>Free a record, and (outside a full update) the records of its children still listed under it.</summary>
    void Release(int rec)
    {
        ref var r = ref Records[rec];
        if (r.Seen == 0)
        {
            return;
        }

        if (!_full)
        {
            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                int kid = _of[Kids[k].Id] - 1;
                if (kid >= 0 && Records[kid].Node == Kids[k] && Records[kid].Parent == rec)
                {
                    Release(kid);
                }
            }
        }

        if (_of[r.Node.Id] == rec + 1)
        {
            _of[r.Node.Id] = 0;
        }

        r = default;
        _actives?.Remove(rec);
        _fields?.Remove(rec);
        r.Kids = _free;
        _free = rec;
        Count--;
    }

    void Change(ref Record r)
    {
        r.Changed = Pass;
        LastChange = Pass;
    }

    /// <summary>Work out what the node says now, and stamp its record if that differs from what it said.</summary>
    void Fill(int rec, int id, Role role, AccessInfo? info, Point at)
    {
        var flags = store.Ui[id].Flags;
        var states = AccessStates.None;
        if ((flags & UiFlags.Focusable) != 0)
        {
            states |= AccessStates.Focusable;
        }

        if ((flags & UiFlags.Focused) != 0)
        {
            states |= AccessStates.Focused;
        }

        if (store.IsDisabled(id))
        {
            states |= AccessStates.Disabled;
        }

        var held = store.StatesNow(id) & UiStore.AccessibleStates;
        if (held != 0)
        {
            if ((held & NodeStates.ReadOnly) != 0)
            {
                states |= AccessStates.ReadOnly;
            }

            if ((held & NodeStates.Required) != 0)
            {
                states |= AccessStates.Required;
            }

            if ((held & NodeStates.Invalid) != 0)
            {
                states |= AccessStates.Invalid;
            }
        }
        ref var r = ref Records[rec];
        if (_full)
        {
            r.Seen = Pass;
        }

        string? value = null, placeholder = null, description = null;
        if ((flags & UiFlags.Editor) != 0)
        {
            ref var ed = ref store.EditorRef(id);
            if (ed.Multiline)
            {
                states |= AccessStates.Multiline;
            }

            if (info?.Value == null)
            {
                value = Keep(r.Value, store.FieldChars(id, ref _field));
            }

            if (ed.Placeholder != 0)
            {
                placeholder = Keep(r.Placeholder, store.TextChars(ed.Placeholder));
            }
        }
        string name = "";
        int level = 0;
        var popup = AccessPopup.None;
        bool current = false, multi = false;
        var active = store.ActiveDescendantOf(id);
        AccessRange? range = null;
        var live = LiveRegion.Off;
        if (info != null)
        {
            if (info.Checked >= 0)
            {
                states |= info.Checked == 1 ? AccessStates.Checked : info.Checked == 2 ? AccessStates.Mixed : 0;
            }

            if (info.Expanded >= 0)
            {
                states |= info.Expanded == 1 ? AccessStates.Expanded : AccessStates.Collapsed;
            }

            if (info.Selected == 1)
            {
                states |= AccessStates.Selected;
            }

            name = info.Label ?? "";
            if (store.AnyLabels && store.LabelledByOf(id) is { IsAlive: true } label)
            {
                int by = label.Id;
                var named = Name(r.Name, (store.Ui[by].Flags & UiFlags.Text) != 0 ? store.TextChars(by) : TextWithin(by, everything: true));
                if (named.Length == 0 && store.AccessOf(by)?.Label is { Length: > 0 } own)
                {
                    named = own;
                }

                if (named.Length > 0)
                {
                    name = named;
                }
            }
            if (info.Orientation >= 0)
            {
                states |= info.Orientation == 0 ? AccessStates.Horizontal : AccessStates.Vertical;
            }

            if (info.Modal)
            {
                states |= AccessStates.Modal;
            }

            description = info.Description;
            if (store.AnyLabels && store.DescribedByOf(id) is { IsAlive: true } describer)
            {
                int by = describer.Id;
                var text = Name(r.Description, (store.Ui[by].Flags & UiFlags.Text) != 0 ? store.TextChars(by) : TextWithin(by, everything: true));
                if (text.Length > 0)
                {
                    description = text;
                }
            }
            level = info.Level;
            popup = info.Popup;
            current = info.Current;
            multi = info.Multiselectable;
            range = info.Range;
            live = info.Live;
            if (info.Value != null)
            {
                value = info.Value;
            }
        }
        if (name.Length == 0)
        {
            if ((flags & UiFlags.Text) != 0)
            {
                name = Name(r.Name, store.TextChars(id));
            }
            else if (SignalWindow.NamedByContent(role))
            {
                name = Name(r.Name, TextWithin(id, everything: SignalWindow.Leaf(role)));
            }
        }
        ref readonly var box = ref store.Tree.Box(id);
        var bounds = new Bounds(at.X, at.Y, box.Width, box.Height);
        if (r.Changed != Pass && (r.Role != role || !string.Equals(r.Name, name) || !string.Equals(r.Value, value)
            || !string.Equals(r.Placeholder, placeholder) || !string.Equals(r.Description, description)
            || ((r.States ^ states) & ~AccessStates.Focused) != 0 || r.Level != level || r.Range != range || r.Live != live
            || r.Popup != popup || r.Current != current || r.Multiselectable != multi || r.Bounds != bounds
            || (_actives != null || active.IsAlive) && ActiveOf(rec) != active))
        {
            Change(ref r);
        }

        r.Role = role;
        r.Name = name;
        r.Value = value;
        r.Placeholder = placeholder;
        r.Description = description;
        r.States = states;
        r.Level = level;
        r.Popup = popup;
        r.Current = current;
        r.Multiselectable = multi;
        if (active.IsAlive)
        {
            (_actives ??= new())[rec] = active;
        }
        else
        {
            _actives?.Remove(rec);
        }

        r.Range = range;
        r.Live = live;
        r.Bounds = bounds;
        if (live == LiveRegion.Off)
        {
            r.LiveText = null;
        }
        else if (!r.Listening)
        {
            r.Listening = true;
            if (_liveCount == _live.Length)
            {
                Array.Resize(ref _live, Math.Max(4, _live.Length * 2));
            }

            _live[_liveCount++] = rec;
        }
    }

    Role RoleOf(int id, AccessInfo? info) => info is { Role: not Role.Unknown } ? info.Role : Derive(id, info);

    bool IsPlainText(int id, Role role, AccessInfo? info) =>
        role == Role.Label && (store.Ui[id].Flags & UiFlags.Text) != 0 && info is null or { Live: LiveRegion.Off };

    Role Derive(int id, AccessInfo? info)
    {
        var flags = store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            ref var editor = ref store.EditorRef(id);
            return editor.Multiline ? Role.TextArea : editor.Secret != null ? Role.PasswordField : Role.TextField;
        }

        if ((flags & UiFlags.Text) != 0)
        {
            return store.TextChars(id).IsWhiteSpace() ? Role.Generic : Role.Label;
        }

        if ((flags & UiFlags.Content) != 0)
        {
            return info?.Label != null ? Role.Image : Role.Generic;
        }

        if (store.Clicks[id] != null)
        {
            return Role.Button;
        }

        if ((flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(store.Tree.StyleOf(id)))
        {
            return Role.ScrollView;
        }

        if ((flags & UiFlags.Focusable) != 0 || info is { Label: not null } or { Description: not null } or { Checked: >= 0 }
            or { Expanded: >= 0 } or { Selected: >= 0 } or { Live: not LiveRegion.Off })
        {
            return Role.Group;
        }

        return Role.Generic;
    }

    /// <summary>
    /// The text inside a node, labels standing for what they label, in one buffer. A leaf's name is all of it
    /// (<paramref name="everything"/>). A list item's, a cell's or a heading's leaves out what names itself, such as
    /// a button, a link, a field or an image, which a reader hears as a node of its own; it reads through plain
    /// boxes and groups, so a heading whose text sits in a focusable group is still named by it.
    /// </summary>
    ReadOnlySpan<char> TextWithin(int id, bool everything)
    {
        int length = 0;
        Gather(id);
        return _name.AsSpan(0, length);

        void Gather(int n)
        {
            var tree = store.Tree;
            for (int c = tree.FirstChild(n); c != 0; c = tree.NextSibling(c))
            {
                if (tree.StyleOf(c).Hidden)
                {
                    continue;
                }

                var info = store.AccessOf(c);
                if (info is { Unheard: true })
                {
                    continue;
                }

                var f = store.Ui[c].Flags;
                if (!everything)
                {
                    var role = RoleOf(c, info);
                    if (role == Role.Generic) { Gather(c); continue; }
                    if (SignalWindow.NamedByContent(role) || SignalWindow.Leaf(role) && !IsPlainText(c, role, info))
                    {
                        continue;
                    }
                }
                if (info is { Label: { } label })
                {
                    Append(label);
                }
                else if ((f & UiFlags.Text) != 0)
                {
                    Append(store.TextChars(c));
                }
                else if ((f & UiFlags.Editor) == 0)
                {
                    Gather(c);
                }
            }
        }

        void Append(ReadOnlySpan<char> part)
        {
            if (length + 1 + part.Length > _name.Length)
            {
                Array.Resize(ref _name, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + part.Length)));
            }

            _name[length++] = ' ';
            part.CopyTo(_name.AsSpan(length));
            length += part.Length;
        }
    }

    /// <summary><paramref name="raw"/> as a name, whitespace collapsed and trimmed: <paramref name="was"/> if it is the same.</summary>
    string Name(string? was, ReadOnlySpan<char> raw)
    {
        var text = raw.Trim();
        if (text.IsEmpty)
        {
            return "";
        }

        if (_collapsed.Length < text.Length)
        {
            _collapsed = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)text.Length)];
        }

        int n = 0;
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space)
            {
                _collapsed[n++] = ' ';
            }

            space = false;
            _collapsed[n++] = c;
        }
        return Keep(was, _collapsed.AsSpan(0, n));
    }

    static string Keep(string? was, ReadOnlySpan<char> now) => was != null && now.SequenceEqual(was) ? was : new string(now);

    /// <summary>The focus, and what live nodes say now.</summary>
    void Finish(Node focused)
    {
        FocusRecord = -1;
        if (focused.IsAlive && focused.Id < _of.Length && _of[focused.Id] - 1 is var f and >= 0 && Records[f].Node == focused)
        {
            FocusRecord = f;
        }

        int kept = 0;
        for (int i = 0; i < _liveCount; i++)
        {
            int rec = _live[i];
            ref var r = ref Records[rec];
            if (r.Seen == 0 || !r.Listening || r.HeardAt == Pass)
            {
                continue;
            }

            if (r.Live == LiveRegion.Off)
            {
                r.Listening = false;
                continue;
            }
            r.HeardAt = Pass;
            _live[kept++] = rec;
            Hear(rec);
        }
        _liveCount = kept;
    }

    /// <summary>A live node's text: its name, or the names inside it. A change since the last update is to be announced.</summary>
    void Hear(int rec)
    {
        int length = 0;
        ref var r = ref Records[rec];
        ReadOnlySpan<char> text = r.Name;
        if (text.IsEmpty)
        {
            Within(rec);
            text = _name.AsSpan(0, length);
        }
        if (r.LiveText != null && text.SequenceEqual(r.LiveText))
        {
            return;
        }

        bool said = r.LiveText != null;
        r.LiveText = text.ToString();
        if (said)
        {
            (Heard ??= new()).Add((r.LiveText, r.Live));
        }

        void Within(int at)
        {
            ref readonly var p = ref Records[at];
            for (int k = p.Kids; k < p.Kids + p.KidCount; k++)
            {
                int kid = KidRecord(k);
                var name = Records[kid].Name;
                if (name.Length > 0)
                {
                    if (length + 1 + name.Length > _name.Length)
                    {
                        Array.Resize(ref _name, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + name.Length)));
                    }

                    if (length > 0)
                    {
                        _name[length++] = ' ';
                    }

                    name.CopyTo(_name.AsSpan(length));
                    length += name.Length;
                }
                Within(kid);
            }
        }
    }

    /// <summary>The tree as objects, for tools and tests: made now, from the records.</summary>
    internal AccessTree Snapshot()
    {
        AccessNode? focus = null;
        List<(AccessNode From, Node To)>? actives = null;
        Dictionary<Node, AccessNode>? made = null;
        var top = Make(RootRecord, null);
        if (actives != null)
        {
            made = new();
            Index(top);
            foreach (var (from, to) in actives)
            {
                if (made.TryGetValue(to, out var a))
                {
                    from.ActiveDescendant = a;
                }
            }
        }
        return new AccessTree(top, focus, Count);

        void Index(AccessNode n)
        {
            made![n.Node] = n;
            foreach (var c in n.Children)
            {
                Index(c);
            }
        }

        AccessNode Make(int rec, AccessNode? parent)
        {
            ref readonly var r = ref Records[rec];
            var n = new AccessNode(r.Node, r.Role, parent, r.KidCount)
            {
                Name = r.Name,
                Value = r.Value,
                States = r.States,
                Popup = r.Popup,
                Live = r.Live,
                Bounds = r.Bounds,
            };
            n.SetRare(r.Description, r.Placeholder, r.Level, r.Current, r.Multiselectable, r.Range);
            if (rec == FocusRecord)
            {
                focus = n;
            }

            if (_actives != null && ActiveOf(rec) is { IsAlive: true } to)
            {
                (actives ??= new()).Add((n, to));
            }

            for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
            {
                n.Add(Make(KidRecord(k), n));
            }

            return n;
        }
    }
}
