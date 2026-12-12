using System.Text;

namespace Iodine.CSUI;

/// <summary>What a node is to assistive technology: a screen reader names it by its role, then its name.</summary>
public enum Role : byte
{
    /// <summary>Not set: the role comes from what the node is (see <see cref="NodeExtensions.Role"/>).</summary>
    Unknown,
    /// <summary>A box with nothing to say: left out, its children taken into its parent.</summary>
    Generic,
    Window, Group, Region, Dialog, Alert, Status, Toolbar, Separator, Tooltip,
    /// <summary>A dialog that asks the user to confirm or answer something before going on: delete, discard, sign out.</summary>
    AlertDialog,
    Button, Link, CheckBox, Switch, RadioButton, MenuItem, Tab,
    Label, Heading, Image,
    TextField, TextArea, Slider, ProgressBar,
    List, ListItem, Menu, TabList, TabPanel, ScrollView, Table, Row, Cell, ColumnHeader,
    /// <summary>A value within a known range that is a measurement, not progress: a battery, a disk, a score.</summary>
    Meter,
    /// <summary>Radio buttons of which one is chosen.</summary>
    RadioGroup,
    /// <summary>A number typed or stepped up and down.</summary>
    SpinButton,
    /// <summary>A bar of menus, each opened from its own item: an app's File, Edit and View.</summary>
    MenuBar,
    /// <summary>A menu item that is checked or not.</summary>
    MenuItemCheckBox,
    /// <summary>A menu item that is one of several of which one is chosen.</summary>
    MenuItemRadio,
    /// <summary>Links that move around the app or site: a landmark a screen reader can jump to.</summary>
    Navigation,
    /// <summary>A control showing a value chosen from a list it opens: a select's trigger.</summary>
    ComboBox,
    /// <summary>A list of options to choose from, one or several.</summary>
    ListBox,
    /// <summary>An option of a list box: chosen or not (<see cref="NodeExtensions.Selected"/>).</summary>
    Option,
    /// <summary>A text field for a search, such as a menu's filter field.</summary>
    SearchBox,
    /// <summary>A tree of items that expand and collapse.</summary>
    Tree,
    /// <summary>An item of a tree.</summary>
    TreeItem,
    /// <summary>A grid of cells the arrow keys move through, such as a data table.</summary>
    Grid,
    /// <summary>A cell that heads its row.</summary>
    RowHeader,
    /// <summary>A form.</summary>
    Form,
}

/// <summary>What a node opens, for assistive technology to say so before it is pressed.</summary>
public enum AccessPopup : byte
{
    /// <summary>Nothing.</summary>
    None,
    /// <summary>A menu.</summary>
    Menu,
    /// <summary>A list to choose from.</summary>
    ListBox,
    /// <summary>A tree.</summary>
    Tree,
    /// <summary>A grid.</summary>
    Grid,
    /// <summary>A dialog.</summary>
    Dialog,
}

/// <summary>States an assistive technology reports with a node.</summary>
[Flags]
public enum AccessStates : ushort
{
    None = 0,
    Focusable = 1,
    Focused = 2,
    Disabled = 4,
    Checked = 8,
    Mixed = 16,
    Expanded = 32,
    Collapsed = 64,
    Selected = 128,
    Multiline = 256,
    ReadOnly = 512,
    Required = 1024,
    Invalid = 2048,
    Busy = 4096,
    /// <summary>Laid out across: a separator, slider, tab list or toolbar that says so.</summary>
    Horizontal = 8192,
    /// <summary>Laid out down: a separator, slider, tab list or toolbar that says so.</summary>
    Vertical = 16384,
    /// <summary>A dialog that holds its window: nothing outside it can be reached while it shows.</summary>
    Modal = 32768,
}

/// <summary>What an assistive technology (or a test) can ask a node to do.</summary>
public enum AccessAction : byte { Click, Focus, ScrollIntoView, SetValue, Increment, Decrement, Expand, Collapse }

/// <summary>How a changing node is announced: not at all, when the reader is idle, or at once.</summary>
public enum LiveRegion : byte { Off, Polite, Assertive }

/// <summary>A slider's or progress bar's value within its range.</summary>
public readonly record struct AccessRange(double Value, double Min, double Max);

/// <summary>What an app said about a node for assistive technology; everything else is worked out from the node.</summary>
internal sealed class AccessInfo
{
    public Role Role;
    public string? Label, Description, Value;
    public sbyte Checked = -1;      // -1 not checkable, 0 off, 1 on, 2 mixed
    public sbyte Expanded = -1;     // -1 not expandable
    public sbyte Selected = -1;     // -1 not selectable
    public int Level;
    public AccessRange? Range;
    public LiveRegion Live;
    public bool Hidden;
    public bool Inert;              // made inert: unheard while it is, whatever Hidden says
    public bool Unheard => Hidden || Inert;
    public bool Modal;
    public sbyte Orientation = -1;  // -1 not said, 0 horizontal, 1 vertical
    public AccessPopup Popup;
    public bool Current;            // the page or item now shown, of those a navigation links to
    public bool Multiselectable;    // a list box several of whose options can be chosen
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
        var chars = TextChars(ed.Line);
        if (!ed.Composing)
        {
            return chars;
        }
        // The selection it began over, when a filter kept that, is still the field's text.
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
        Tree.MarkChanged(id);   // its role, name or states, for the accessibility trees windows keep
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

    // Which node's text names which, both ways. Few nodes have labels, so the links are kept here rather than in
    // every node's access record; the tables are made with the first label.
    Dictionary<int, Node>? _labelledBy, _labelFor;

    /// <summary>The node whose text names <paramref name="id"/>, or default.</summary>
    internal Node LabelledByOf(int id) => _labelledBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The node <paramref name="id"/> is the label of, or default.</summary>
    internal Node LabelForOf(int id) => _labelFor is { } d && d.TryGetValue(id, out var of) ? of : default;

    internal void Link(Node node, Node label)
    {
        AccessRef(node);    // both have access records, so freeing either drops its link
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

    // Which node's text describes which, both ways, as for labels (made with the first label or description).
    Dictionary<int, Node>? _describedBy, _describedFor;

    /// <summary>The node whose text describes <paramref name="id"/>, or default.</summary>
    internal Node DescribedByOf(int id) => _describedBy is { } d && d.TryGetValue(id, out var by) ? by : default;

    /// <summary>The node <paramref name="id"/> describes, or default.</summary>
    internal Node DescriptionForOf(int id) => _describedFor is { } d && d.TryGetValue(id, out var of) ? of : default;

    // Which option each combo box or list has highlighted while focus stays on it: few nodes do, and it changes with
    // every arrow key, so it is kept here, made with the first.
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

        AccessRef(node);    // marks it changed for the trees windows keep; freeing it drops the entry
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
        ref var ed = ref EditorRef(box);
        Replace(box, 0, LineChars(ed.Line).Length, text, EditKind.Other, EditSource.Assistive);
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Say what the node is. Without this, a role comes from the node: a text field or area, a label for text, a
    /// button for a node with a click handler, a scroll view for a scrolling box, a group for anything focusable
    /// or labelled, and nothing for a plain box, whose children are taken into its parent.
    /// </summary>
    public static Node Role(this Node node, Role role)
    {
        node.Store.AccessRef(node).Role = role;
        return node;
    }

    /// <summary>
    /// The node's name, read by a screen reader. Buttons, links, tabs, headings, list items and cells are otherwise
    /// named by their text; a label replaces that name, and their text still shows as no node of its own.
    /// </summary>
    public static Node Label(this Node node, string label)
    {
        node.Store.AccessRef(node).Label = label;
        return node;
    }

    /// <summary>A name that follows signals.</summary>
    public static Node Label(this Node node, Func<string> label) =>
        node.Bind(label, static (n, v) => n.Store.AccessRef(n).Label = v);

    /// <summary>Describes the node, read as a signal, as a screen reader says after its name.</summary>
    /// <param name="node">The node.</param>
    /// <param name="description">The description; empty for none.</param>
    /// <returns>The node.</returns>
    public static Node Description(this Node node, Func<string> description) =>
        node.Bind(description, static (n, v) => n.Store.AccessRef(n).Description = v.Length == 0 ? null : v);

    /// <summary>More about the node, read after its name.</summary>
    public static Node Description(this Node node, string description)
    {
        node.Store.AccessRef(node).Description = description;
        return node;
    }

    /// <summary>A heading at <paramref name="level"/> (1 the highest).</summary>
    public static Node Heading(this Node node, int level = 1)
    {
        var info = node.Store.AccessRef(node);
        info.Role = CSUI.Role.Heading;
        info.Level = level;
        return node;
    }

    /// <summary>
    /// Name the node by the text in <paramref name="label"/>, as a screen reader should hear it: a check box by the
    /// words beside it, a field by its caption. The name follows the label's text as it changes, and wins over
    /// <see cref="Label(Node, string)"/>. Pressing the label is the control's business (the headless check box, radio
    /// button and switch make their labels press them).
    /// </summary>
    public static Node LabelledBy(this Node node, Node label)
    {
        node.Store.Link(node, label);
        return node;
    }

    /// <summary>
    /// Describe the node by the text in <paramref name="description"/>, read after its name: a dialog by its explanatory
    /// paragraph, a field by its hint. The description follows that text as it changes, and wins over
    /// <see cref="Description(Node, string)"/>.
    /// </summary>
    public static Node DescribedBy(this Node node, Node description)
    {
        node.Store.LinkDescription(node, description);
        return node;
    }

    /// <summary>
    /// Tell assistive technology which of the options <paramref name="node"/> controls is highlighted while focus stays
    /// on it: a combo box's text field keeps focus while the arrow keys move through its list, and a screen reader reads
    /// the option <paramref name="highlighted"/> gives as if it had focus. Default for none. Bound: it follows as the
    /// highlight moves. <see cref="VirtualFocus"/> sets it on the node it is given.
    /// </summary>
    public static Node ActiveDescendant(this Node node, Func<Node> highlighted) =>
        node.Bind(highlighted, static (n, to) => n.Store.SetActiveDescendant(n, to));

    /// <summary>
    /// Tell assistive technology which way the node is laid out: a separator, a slider, a tab list, a toolbar. Its
    /// arrow keys follow it.
    /// </summary>
    public static Node AccessOrientation(this Node node, Orientation orientation)
    {
        node.Store.AccessRef(node).Orientation = (sbyte)(orientation == Orientation.Horizontal ? 0 : 1);
        return node;
    }

    /// <summary>
    /// The text inside the node, as a screen reader would name a button by it: its text, and the label of anything
    /// labelled in place of text, joined by spaces, hidden parts left out. Makes a string each time it is asked.
    /// </summary>
    public static string TextContent(this Node node) => GatherText(node).ToString().Trim();

    /// <summary>
    /// Whether <see cref="TextContent"/> would be <paramref name="text"/>, worked out without making a string: for a
    /// label kept from before, to tell whether it is still the node's.
    /// </summary>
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

    // The node's text gathered into the thread's builder, kept for the next call.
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

    /// <summary>Tell assistive technology what pressing the node opens: a menu, a list, a dialog.</summary>
    public static Node HasPopup(this Node node, AccessPopup popup)
    {
        node.Store.AccessRef(node).Popup = popup;
        return node;
    }

    /// <summary>
    /// Whether the node is the current one of its set: the link to the page shown now, in a navigation. Assistive
    /// technology says so as it reads the link.
    /// </summary>
    public static Node Current(this Node node, Func<bool> isCurrent) =>
        node.Bind(isCurrent, static (n, v) => n.Store.AccessRef(n).Current = v);

    /// <summary>Say that several of a list box's options can be chosen at once, not one.</summary>
    public static Node Multiselectable(this Node node, bool on = true)
    {
        if (on || node.Store.AccessOf(node.Id) != null)
        {
            node.Store.AccessRef(node).Multiselectable = on;
        }

        return node;
    }

    /// <summary>
    /// Checked, unchecked, or mixed (null); for check boxes, switches, radio buttons, toggles and checkable menu items.
    /// The node's <see cref="NodeStates.Checked"/> and <see cref="NodeStates.Indeterminate"/> states follow, for its styles.
    /// </summary>
    public static Node Checked(this Node node, Func<bool?> isChecked) =>
        node.Bind(isChecked, static (n, v) =>
        {
            var store = n.Store;
            store.AccessRef(n).Checked = (sbyte)(v == null ? 2 : v.Value ? 1 : 0);
            store.SetComponentStates(n, NodeStates.Checked | NodeStates.Indeterminate,
                v == null ? NodeStates.Indeterminate : v.Value ? NodeStates.Checked : NodeStates.None);
        });

    /// <summary>
    /// Whether what the node opens (a menu, a tree branch, a disclosure) is open. The node's
    /// <see cref="NodeStates.Open"/> state follows, for its styles.
    /// </summary>
    public static Node Expanded(this Node node, Func<bool> isExpanded) =>
        node.Bind(isExpanded, static (n, v) =>
        {
            n.Store.AccessRef(n).Expanded = (sbyte)(v ? 1 : 0);
            n.Store.SetComponentStates(n, NodeStates.Open, v ? NodeStates.Open : NodeStates.None);
        });

    /// <summary>
    /// Says whether the node is expanded, read as a signal, or that it can't be: a tree item with no children.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="isExpanded">Whether it is expanded, or <see langword="null"/> when it can't be.</param>
    /// <returns>The node.</returns>
    public static Node Expandable(this Node node, Func<bool?> isExpanded) =>
        node.Bind(isExpanded, static (n, v) =>
        {
            n.Store.AccessRef(n).Expanded = (sbyte)(v is null ? -1 : v.Value ? 1 : 0);
            n.Store.SetComponentStates(n, NodeStates.Open, v == true ? NodeStates.Open : NodeStates.None);
        });

    /// <summary>
    /// Whether the node is selected in its list, table, tab list or group. The node's
    /// <see cref="NodeStates.Selected"/> state follows, for its styles.
    /// </summary>
    public static Node Selected(this Node node, Func<bool> isSelected) =>
        node.Bind(isSelected, static (n, v) =>
        {
            n.Store.AccessRef(n).Selected = (sbyte)(v ? 1 : 0);
            n.Store.SetComponentStates(n, NodeStates.Selected, v ? NodeStates.Selected : NodeStates.None);
        });

    /// <summary>A value in a range, for sliders and progress bars.</summary>
    /// <remarks>A value of <see cref="double.NaN"/> says there is none now, as an indeterminate progress bar has none.</remarks>
    public static Node Range(this Node node, Func<double> value, double min, double max) =>
        node.Bind(value, (n, v) => n.Store.AccessRef(n).Range = new AccessRange(v, min, max));

    /// <summary>Gives the node a level, read as a signal: a tree item's depth, from 1 at the top.</summary>
    /// <param name="node">The node.</param>
    /// <param name="level">The level.</param>
    /// <returns>The node.</returns>
    public static Node AccessLevel(this Node node, Func<int> level) =>
        node.Bind(level, static (n, v) => n.Store.AccessRef(n).Level = v);

    /// <summary>The value a screen reader reads, when it is not the node's text (a text field's value is its text).</summary>
    public static Node AccessValue(this Node node, Func<string> value) =>
        node.Bind(value, static (n, v) => n.Store.AccessRef(n).Value = v);

    /// <summary>Announce changes to the node's text as they happen: when the reader is idle, or at once.</summary>
    public static Node Live(this Node node, LiveRegion live = LiveRegion.Polite)
    {
        node.Store.AccessRef(node).Live = live;
        return node;
    }

    /// <summary>
    /// Whether the node, a dialog, holds its window while <paramref name="isModal"/> says so (a signal read): assistive
    /// technology tells its user that nothing outside it can be reached. What the window does about it is the
    /// dialog's <see cref="ModalLayers.Modal"/> layer.
    /// </summary>
    public static Node AccessibilityModal(this Node node, Func<bool> isModal) =>
        node.Bind(isModal, static (n, v) => n.Store.AccessRef(n).Modal = v);

    /// <summary>Leave the node and everything in it out of the accessibility tree (decoration, a duplicate).</summary>
    public static Node AccessibilityHidden(this Node node, bool hidden = true)
    {
        node.Store.AccessRef(node).Hidden = hidden;
        return node;
    }

    /// <summary>
    /// Leave the node and everything in it out of the accessibility tree while <paramref name="hidden"/> says so, read as
    /// a signal: a toast's close button while the stack is folded, said again once the stack opens or it takes focus.
    /// </summary>
    public static Node AccessibilityHidden(this Node node, Func<bool> hidden) =>
        node.Bind(hidden, static (n, v) => { if ((n.Store.AccessOf(n.Id)?.Hidden ?? false) != v) { n.Store.AccessRef(n).Hidden = v; } });

    /// <summary>
    /// Have a screen reader read <paramref name="message"/> through the node's window, as <see cref="SignalWindow.Announce"/>
    /// does: for a part that has no window at hand, a toast as it shows. Nothing happens for a node in no window.
    /// </summary>
    public static void Announce(this Node node, string message, LiveRegion priority = LiveRegion.Polite) =>
        node.Store.Announce(node.Store.Check(node), message, priority);

    /// <summary>
    /// Carry out <paramref name="action"/> when an assistive technology asks: <see cref="AccessAction.Increment"/>
    /// on a slider, <see cref="AccessAction.Expand"/> on a disclosure. The handler gets the value with
    /// <see cref="AccessAction.SetValue"/>. A handler for Click or Focus replaces what the node would do.
    /// </summary>
    public static Node OnAccessAction(this Node node, AccessAction action, Action<string?> handler)
    {
        (node.Store.AccessRef(node).Handlers ??= new(1)).Add((action, handler));
        return node;
    }
}

/// <summary>One node of an accessibility tree: a snapshot of what assistive technology is told about it.</summary>
public sealed class AccessNode
{
    List<AccessNode>? _children;   // made with the first child: most nodes are leaves
    More? _more;                   // what few nodes have, made with the first of it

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

    /// <summary>The node it describes.</summary>
    public Node Node { get; }
    public Role Role { get; }
    /// <summary>What a screen reader calls it; empty when it has no name.</summary>
    public string Name { get; internal set; } = "";
    public string? Description { get => _more?.Description; internal set { if (value is not null || _more is not null) { (_more ??= new()).Description = value; } } }
    /// <summary>A text field's text, or a value the app set.</summary>
    public string? Value { get; internal set; }
    /// <summary>A text field's placeholder.</summary>
    public string? Placeholder { get => _more?.Placeholder; internal set { if (value is not null || _more is not null) { (_more ??= new()).Placeholder = value; } } }
    public AccessStates States { get; internal set; }
    /// <summary>A heading's level, else 0.</summary>
    public int Level { get => _more?.Level ?? 0; internal set { if (value != 0 || _more is not null) { (_more ??= new()).Level = value; } } }
    /// <summary>What pressing it opens, if it says.</summary>
    public AccessPopup Popup { get; internal set; }
    /// <summary>Whether it is the current one of its set (the link to the page shown).</summary>
    public bool Current { get => _more?.Current ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Current = value; } } }
    /// <summary>Whether several of a list box's options can be chosen at once.</summary>
    public bool Multiselectable { get => _more?.Multiselectable ?? false; internal set { if (value || _more is not null) { (_more ??= new()).Multiselectable = value; } } }
    /// <summary>The option it has highlighted while it keeps focus (a combo box's), if it says and that option is in the tree.</summary>
    public AccessNode? ActiveDescendant { get => _more?.ActiveDescendant; internal set { if (value is not null || _more is not null) { (_more ??= new()).ActiveDescendant = value; } } }
    public AccessRange? Range { get => _more?.Range; internal set { if (value is not null || _more is not null) { (_more ??= new()).Range = value; } } }
    public LiveRegion Live { get; internal set; }
    /// <summary>Where it is in the window, in logical px.</summary>
    public Bounds Bounds { get; internal set; }
    public AccessNode? Parent { get; }
    public IReadOnlyList<AccessNode> Children => (IReadOnlyList<AccessNode>?)_children ?? [];

    internal void Add(AccessNode child) => (_children ??= new()).Add(child);

    /// <summary>Nodes below this one with <paramref name="role"/>, and <paramref name="name"/> if given.</summary>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => AccessTree.Filter(Descendants(), role, name, exact);
    /// <summary>The one node below this one with <paramref name="role"/> and <paramref name="name"/>, or null; several throws.</summary>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: true, this);
    /// <summary>The one node below this one with <paramref name="role"/> and <paramref name="name"/>; none or several throws.</summary>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => AccessTree.Single(QueryAll(role, name, exact), role, name, allowNone: false, this)!;

    public bool Has(AccessStates states) => (States & states) == states;

    /// <summary>Everything below it, depth first.</summary>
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

    /// <summary>One line: role, name, value and states, as in a tree dump.</summary>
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
/// A window's accessibility tree as of its last frame: roles, names, values, states and bounds, made from its nodes
/// and what the app said about them. Plain boxes are left out and their children taken into their parent, so the
/// tree is what a screen reader walks. Made on request: it costs nothing while nothing asks.
/// </summary>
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
        // Depth first, once: queries and diffs walk this list rather than nested iterators.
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

    public AccessNode Root { get; }
    /// <summary>The focused node, if it is in the tree.</summary>
    public AccessNode? Focus { get; }
    /// <summary>Every node, depth first from the root.</summary>
    public IReadOnlyList<AccessNode> All => _all;
    public int Count => _byNode.Count;

    /// <summary>The tree's node for <paramref name="node"/>, if it is in the tree.</summary>
    public AccessNode? Find(Node node) => _byNode.GetValueOrDefault(node);

    /// <summary>Nodes with <paramref name="role"/>, and with <paramref name="name"/> if given (exactly, or within the name when not <paramref name="exact"/>).</summary>
    public IReadOnlyList<AccessNode> QueryAll(Role role, string? name = null, bool exact = true) => Filter(All, role, name, exact);

    /// <summary>The one node with <paramref name="role"/> and <paramref name="name"/>, or null; more than one throws.</summary>
    public AccessNode? Query(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: true, Root);

    /// <summary>The one node with <paramref name="role"/> and <paramref name="name"/>; none or more than one throws, with the tree.</summary>
    public AccessNode Get(Role role, string? name = null, bool exact = true) => Single(QueryAll(role, name, exact), role, name, allowNone: false, Root)!;

    /// <summary>The one node whose name is <paramref name="text"/>, whatever its role.</summary>
    public AccessNode GetByText(string text, bool exact = true) =>
        Single(All.Where(n => Matches(n.Name, text, exact)).ToList(), Role.Unknown, text, allowNone: false, Root)!;

    internal static IReadOnlyList<AccessNode> Filter(IEnumerable<AccessNode> nodes, Role role, string? name, bool exact) =>
        nodes.Where(n => n.Role == role && Matches(n.Name, name, exact)).ToList();

    /// <summary>The nodes that are new or say something different since <paramref name="previous"/>: what an adapter sends.</summary>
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

    /// <summary>The tree as indented lines, one node each.</summary>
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
    /// <summary>A message for a screen reader to read out: from <see cref="Announce"/>, or a live node's text changing.</summary>
    public event Action<string, LiveRegion>? Announced;

    /// <summary>Have a screen reader read <paramref name="message"/> (a toast, a finished upload).</summary>
    public void Announce(string message, LiveRegion priority = LiveRegion.Polite)
    {
        _accessBridge?.Announce(message, priority);
        Announced?.Invoke(message, priority);
    }

    /// <summary>Counts changes to what apps said about nodes for assistive technology.</summary>
    public int AccessVersion => _store.AccessVersion;

    /// <summary>Records of the kept tree whose positions were summed again after a move, all told. For tests.</summary>
    internal int AccessPositionsSummed => _access?.PositionsSummed ?? 0;

    AccessRecords? _access;      // the tree as last brought up to date, once something asked for it

    /// <summary>
    /// The accessibility tree as of the last frame, as objects for a tool or test to walk. The window keeps the tree
    /// between requests as plain records, brought up to date now where anything changed, and makes these objects
    /// from them. A live node whose name changed since the tree was last brought up to date is announced.
    /// </summary>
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
            _store.Tree.TrackMoves();   // before the first walk, so every move after it is marked
            _access = new AccessRecords(_store, _root);
        }
        var access = _access;
        // A modal layer that hides the rest came on or went off: the tree is walked afresh, as only it shows now.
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
            // Taken out first: a handler may ask for the tree again.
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
        // A node too many, a record kept for a node that left, or a record redone: the root stands for them.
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
        or CSUI.Role.ComboBox or CSUI.Role.Option or CSUI.Role.SearchBox;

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
    /// Do what an assistive technology (or a test) asks of <paramref name="node"/>: click it, focus it, scroll it
    /// into view, or set a text field's text. A handler from <see cref="NodeExtensions.OnAccessAction"/> goes first.
    /// Returns whether anything was done; a disabled node does nothing.
    /// </summary>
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
        public int Seen;            // the last full update that found it; 0 for a free record
        public int Changed;         // the update that last changed what it says (focus aside) or its children
        public int Parent;          // the record whose children it is in
        public int Kept;            // the update that last gathered it into a children list
        public int Refill, Regroup; // the update that queued it to be worked out again, or its children
        public Role Role;
        public LiveRegion Live;
        public bool Listening;      // in the list of live nodes
        public int HeardAt;         // the update that last read its live text
        public AccessStates States;
        public int Level;
        public AccessPopup Popup;
        public bool Current, Multiselectable;
        public int Kids, KidCount;  // its children, a span of Kids; a free record's Kids is the next free one
        public string Name;
        public string? Value, Placeholder, Description;
        public string? LiveText;    // what a live node said at the last update
        public AccessRange? Range;
        public Bounds Bounds;
    }

    internal Record[] Records = [];
    /// <summary>Children lists, one span per record. An update that regathers a list writes it anew at the end.</summary>
    internal Node[] Kids = [];
    Node[] _oldKids = [];        // a full update's previous lists, to compare with
    bool _full;                  // in a full update: old lists are in _oldKids, not Kids
    int _kidCount, _count, _free = -1;
    int[] _of = [];              // by node slot: its record + 1, or 0
    int[] _live = [];            // records of live nodes
    int _liveCount;
    int[] _path = new int[32];   // records above the node being looked at
    int[] _chain = new int[16];  // plain boxes between a record and a child, for Move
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

    // The option each record's node has highlighted while it keeps focus, by record: few have one, so a table made
    // with the first keeps every record the size it was.
    Dictionary<int, Node>? _actives;

    /// <summary>The option record <paramref name="rec"/>'s node has highlighted while it keeps focus, or default.</summary>
    internal Node ActiveOf(int rec) => _actives is { } a && a.TryGetValue(rec, out var n) ? n : default;

    /// <summary>Whether <paramref name="n"/> is in the tree now, as the node it is (not a later one in its slot).</summary>
    internal bool Holds(Node n) => n.IsAlive && n.Id < _of.Length && _of[n.Id] > 0 && Records[_of[n.Id] - 1].Node == n;

    // ---------------------------------------------------------------- a full update

    /// <summary>The modal layer that hides the rest of the window (its id and generation), or 0: the tree shows only it.</summary>
    internal int Hide, HideGen;
    int[] _hidePath = new int[16];   // the layer and the nodes that hold it, up to the window's root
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

    // ---------------------------------------------------------------- an update where things changed

    /// <summary>
    /// Look again where the store's change marks lead, and at every position if <paramref name="moved"/> (a frame
    /// repainted: layout or scrolling may have moved anything).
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
            // Summed in the order Gather sums them, so a position kept and one walked afresh are the same floats.
            // A fixed box is placed in the window, whatever holds it.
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
        // Not in the tree itself (a plain box): its children may be. Nothing in a hidden one is.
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
            // Its own record (role, name, states, children), its parent's children (it may have joined, left or
            // become a plain box), and the names of nodes named by the text in them.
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

    // A change in a label or description, or in what it holds, renames or redescribes the node it is for.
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
        // Children it had that no list took this update have left the tree.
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
            // The list fits where the old one was: write it there, and leave nothing behind for Compact.
            Kids.AsSpan(start, r.KidCount).CopyTo(Kids.AsSpan(wasAt));
            _kidCount = start;
            r.Kids = wasAt;
        }
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int kid = KidRecord(k);
            if (Records[kid].Seen == Pass)
            {
                Build(kid);   // new to the tree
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
            // The plain boxes between this node and the child, then their offsets added from the top down: the
            // sums Gather makes, in its order, so a position kept and one walked afresh are the same floats.
            int c = Kids[k].Id, depth = 0;
            float cx = x, cy = y;
            for (int n = c; n != id; n = tree.Parent(n))
            {
                if (n == 0)
                {
                    // Not below it after all: a change mark was missed. Place it where paint would.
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

    // ---------------------------------------------------------------- both

    /// <summary>
    /// The accessible nodes below <paramref name="id"/>, plain boxes passed through, at <paramref name="at"/> in the
    /// window, added to the children being listed for <paramref name="rec"/>. With <paramref name="fill"/> each is
    /// worked out; else only those new to the tree, or whose role changed.
    /// </summary>
    void Gather(int rec, int id, Point at, bool fill)
    {
        var tree = store.Tree;
        var shift = store.ScrollShift(id);
        // Inside a node named by its content (a list item, a cell), plain text is already its name, so no node of its own.
        bool textIsName = SignalWindow.NamedByContent(Records[rec].Role);
        // Above a modal layer that hides the rest, only the way down to it is kept.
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
            // A fixed box is placed in the window, whatever holds it.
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

    // Whether the node is the hiding layer or holds it: a few nodes, so a scan.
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
            // The slot's last node is gone. Outside a full update (whose sweep finds them) its record's children go with it.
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
                // A label's text wins over a name the node gives itself, as aria-labelledby does over aria-label.
                int by = label.Id;
                var named = Name(r.Name, (store.Ui[by].Flags & UiFlags.Text) != 0 ? store.TextChars(by) : TextWithin(by, everything: true));
                // A label with no text names by its own name: a trigger with only a label names its panel by it.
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
                // A description's text wins over one the node gives itself, as aria-describedby does over aria-description.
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

    // Text that is only text: a label, not a heading or a live region the app made of it.
    bool IsPlainText(int id, Role role, AccessInfo? info) =>
        role == Role.Label && (store.Ui[id].Flags & UiFlags.Text) != 0 && info is null or { Live: LiveRegion.Off };

    Role Derive(int id, AccessInfo? info)
    {
        var flags = store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            return store.EditorRef(id).Multiline ? Role.TextArea : Role.TextField;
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
                continue;   // freed (a record reused adds itself again), or listed twice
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
            // Only a tree with an active descendant maps nodes to what was made of them, after making them all.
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
