using System.Text;

namespace Iodine.Signals;

/// <summary>What a node is to assistive technology: a screen reader names it by its role, then its name.</summary>
public enum Role : byte
{
    /// <summary>Not set: the role comes from what the node is (see <see cref="NodeExtensions.Role"/>).</summary>
    Unknown,
    /// <summary>A box with nothing to say: left out, its children taken into its parent.</summary>
    Generic,
    Window, Group, Region, Dialog, Alert, Status, Toolbar, Separator, Tooltip,
    Button, Link, CheckBox, Switch, RadioButton, MenuItem, Tab,
    Label, Heading, Image,
    TextField, TextArea, Slider, ProgressBar,
    List, ListItem, Menu, TabList, TabPanel, ScrollView, Table, Row, Cell, ColumnHeader,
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
    public List<(AccessAction Action, Action<string?> Run)>? Handlers;
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, AccessInfo> _access = new();

    // Accessible names, kept per node so a tree made again (an adapter makes one each frame) reuses every name
    // whose text did not change instead of making it again.
    string?[] _accessNames = [];
    int[] _accessNameGens = [];
    char[] _nameScratch = new char[256], _collapseScratch = new char[256];

    /// <summary>A text node's characters, without making a string.</summary>
    internal ReadOnlySpan<char> TextChars(int id)
    {
        ref readonly var run = ref Runs[Tree.Payload(id)];
        return Arena.Chars.AsSpan(run.Offset, run.Length);
    }

    /// <summary>Append to the name being gathered (<see cref="GatheredName"/>); returns its new length.</summary>
    internal int GatherName(int length, ReadOnlySpan<char> part)
    {
        if (length + 1 + part.Length > _nameScratch.Length)
            Array.Resize(ref _nameScratch, (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(length + 1 + part.Length)));
        _nameScratch[length++] = ' ';
        part.CopyTo(_nameScratch.AsSpan(length));
        return length + part.Length;
    }

    internal ReadOnlySpan<char> GatheredName(int length) => _nameScratch.AsSpan(0, length);

    /// <summary>
    /// <paramref name="raw"/> as an accessible name, its whitespace collapsed to single spaces and trimmed. If it is
    /// the name node <paramref name="id"/> had last time, that same string, so an unchanged name costs nothing.
    /// </summary>
    internal string AccessName(int id, ReadOnlySpan<char> raw)
    {
        var text = raw.Trim();
        if (text.IsEmpty) return "";
        if (_collapseScratch.Length < text.Length)
            _collapseScratch = new char[System.Numerics.BitOperations.RoundUpToPowerOf2((uint)text.Length)];
        int n = 0;
        bool space = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space) _collapseScratch[n++] = ' ';
            space = false;
            _collapseScratch[n++] = c;
        }
        var name = _collapseScratch.AsSpan(0, n);
        if (id >= _accessNames.Length)
        {
            int cap = Math.Max(Tree.Capacity, id + 1);
            Array.Resize(ref _accessNames, cap);
            Array.Resize(ref _accessNameGens, cap);
        }
        int gen = Tree.Generation(id);
        if (_accessNameGens[id] == gen && _accessNames[id] is { } last && name.SequenceEqual(last)) return last;
        var made = new string(name);
        _accessNames[id] = made;
        _accessNameGens[id] = gen;
        return made;
    }

    /// <summary>Forget the kept names (idle trim): the next tree makes them again.</summary>
    internal void DropAccessNames() { _accessNames = []; _accessNameGens = []; }

    /// <summary>Counts changes to what apps said about nodes, so an adapter knows the tree changed without a frame.</summary>
    internal int AccessVersion;

    internal AccessInfo AccessRef(Node n)
    {
        int id = Check(n);
        AccessVersion++;
        if ((Ui[id].Flags & UiFlags.Access) != 0) return _access[id];
        Ui[id].Flags |= UiFlags.Access;
        return _access[id] = new AccessInfo();
    }

    internal AccessInfo? AccessOf(int id) => (Ui[id].Flags & UiFlags.Access) != 0 ? _access[id] : null;

    void FreeAccess(int id) => _access.Remove(id);

    /// <summary>Replace all of an editor's text, as one undo step that its bindings hear of.</summary>
    internal void ReplaceAll(int box, ReadOnlySpan<char> text)
    {
        ref var ed = ref EditorRef(box);
        Replace(box, 0, LineChars(ed.Line).Length, text, EditKind.Other);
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
        UiStore.Current.AccessRef(node).Role = role;
        return node;
    }

    /// <summary>
    /// The node's name, read by a screen reader. Buttons, links, tabs, headings, list items and cells are otherwise
    /// named by their text; a label replaces that name, and their text still shows as no node of its own.
    /// </summary>
    public static Node Label(this Node node, string label)
    {
        UiStore.Current.AccessRef(node).Label = label;
        return node;
    }

    /// <summary>A name that follows signals.</summary>
    public static Node Label(this Node node, Func<string> label) =>
        node.Bind(label, static (n, v) => UiStore.Current.AccessRef(n).Label = v);

    /// <summary>More about the node, read after its name.</summary>
    public static Node Description(this Node node, string description)
    {
        UiStore.Current.AccessRef(node).Description = description;
        return node;
    }

    /// <summary>A heading at <paramref name="level"/> (1 the highest).</summary>
    public static Node Heading(this Node node, int level = 1)
    {
        var info = UiStore.Current.AccessRef(node);
        info.Role = Signals.Role.Heading;
        info.Level = level;
        return node;
    }

    /// <summary>Checked, unchecked, or mixed (null); for check boxes, switches, radio buttons and checkable menu items.</summary>
    public static Node Checked(this Node node, Func<bool?> isChecked) =>
        node.Bind(isChecked, static (n, v) => UiStore.Current.AccessRef(n).Checked = (sbyte)(v == null ? 2 : v.Value ? 1 : 0));

    /// <summary>Whether what the node opens (a menu, a tree branch, a disclosure) is open.</summary>
    public static Node Expanded(this Node node, Func<bool> isExpanded) =>
        node.Bind(isExpanded, static (n, v) => UiStore.Current.AccessRef(n).Expanded = (sbyte)(v ? 1 : 0));

    /// <summary>Whether the node is selected in its list, table or tab list.</summary>
    public static Node Selected(this Node node, Func<bool> isSelected) =>
        node.Bind(isSelected, static (n, v) => UiStore.Current.AccessRef(n).Selected = (sbyte)(v ? 1 : 0));

    /// <summary>A value in a range, for sliders and progress bars.</summary>
    public static Node Range(this Node node, Func<double> value, double min, double max) =>
        node.Bind(value, (n, v) => UiStore.Current.AccessRef(n).Range = new AccessRange(v, min, max));

    /// <summary>The value a screen reader reads, when it is not the node's text (a text field's value is its text).</summary>
    public static Node AccessValue(this Node node, Func<string> value) =>
        node.Bind(value, static (n, v) => UiStore.Current.AccessRef(n).Value = v);

    /// <summary>Announce changes to the node's text as they happen: when the reader is idle, or at once.</summary>
    public static Node Live(this Node node, LiveRegion live = LiveRegion.Polite)
    {
        UiStore.Current.AccessRef(node).Live = live;
        return node;
    }

    /// <summary>Leave the node and everything in it out of the accessibility tree (decoration, a duplicate).</summary>
    public static Node AccessibilityHidden(this Node node, bool hidden = true)
    {
        UiStore.Current.AccessRef(node).Hidden = hidden;
        return node;
    }

    /// <summary>
    /// Carry out <paramref name="action"/> when an assistive technology asks: <see cref="AccessAction.Increment"/>
    /// on a slider, <see cref="AccessAction.Expand"/> on a disclosure. The handler gets the value with
    /// <see cref="AccessAction.SetValue"/>. A handler for Click or Focus replaces what the node would do.
    /// </summary>
    public static Node OnAccessAction(this Node node, AccessAction action, Action<string?> handler)
    {
        (UiStore.Current.AccessRef(node).Handlers ??= new(1)).Add((action, handler));
        return node;
    }
}

/// <summary>One node of an accessibility tree: a snapshot of what assistive technology is told about it.</summary>
public sealed class AccessNode
{
    List<AccessNode>? _children;   // made with the first child: most nodes are leaves

    internal AccessNode(Node node, Role role, AccessNode? parent)
    {
        Node = node;
        Role = role;
        Parent = parent;
    }

    /// <summary>The node it describes.</summary>
    public Node Node { get; }
    public Role Role { get; }
    /// <summary>What a screen reader calls it; empty when it has no name.</summary>
    public string Name { get; internal set; } = "";
    public string? Description { get; internal set; }
    /// <summary>A text field's text, or a value the app set.</summary>
    public string? Value { get; internal set; }
    /// <summary>A text field's placeholder.</summary>
    public string? Placeholder { get; internal set; }
    public AccessStates States { get; internal set; }
    /// <summary>A heading's level, else 0.</summary>
    public int Level { get; internal set; }
    public AccessRange? Range { get; internal set; }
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
        if (_children == null) yield break;
        foreach (var c in _children)
        {
            yield return c;
            foreach (var d in c.Descendants()) yield return d;
        }
    }

    /// <summary>Whether this and <paramref name="other"/> say the same about the same node, children by id included.</summary>
    internal bool Same(AccessNode other)
    {
        if (Node != other.Node || Role != other.Role || Name != other.Name || Description != other.Description || Value != other.Value
            || Placeholder != other.Placeholder || States != other.States || Level != other.Level || Range != other.Range
            || Live != other.Live || Bounds != other.Bounds || Children.Count != other.Children.Count) return false;
        for (int i = 0; i < Children.Count; i++)
            if (Children[i].Node != other.Children[i].Node) return false;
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
        if (Name.Length > 0) sb.Append(" \"").Append(Name).Append('"');
        if (Level > 0) sb.Append(" level ").Append(Level);
        if (Value != null) sb.Append(" value=\"").Append(Value).Append('"');
        if (Placeholder != null) sb.Append(" placeholder=\"").Append(Placeholder).Append('"');
        if (Range is { } r) sb.Append(" range=").Append(r.Value).Append(" (").Append(r.Min).Append("..").Append(r.Max).Append(')');
        if (Description != null) sb.Append(" description=\"").Append(Description).Append('"');
        for (var s = AccessStates.Focusable; s <= AccessStates.Busy; s = (AccessStates)((int)s << 1))
            if ((States & s) != 0) sb.Append(' ').Append(StateName(s));
        if (Live != LiveRegion.Off) sb.Append(" live=").Append(Live == LiveRegion.Polite ? "polite" : "assertive");
    }

    static string RoleName(Role r) => r switch
    {
        Role.CheckBox => "checkbox",
        Role.RadioButton => "radio",
        Role.MenuItem => "menuitem",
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
            for (int i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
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
            if (previous?.Find(n.Node) is not { } old || !n.Same(old)) changed.Add(n);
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
            foreach (var c in n.Children) Write(c, depth + 1);
        }
    }

    public override string ToString() => Dump();

    static bool Matches(string name, string? want, bool exact) =>
        want == null || (exact ? name == want : name.Contains(want, StringComparison.OrdinalIgnoreCase));

    internal static AccessNode? Single(IReadOnlyList<AccessNode> found, Role role, string? name, bool allowNone, AccessNode within)
    {
        if (found.Count == 1) return found[0];
        if (found.Count == 0 && allowNone) return null;
        string what = role == Role.Unknown ? $"text \"{name}\"" : name == null ? role.ToString() : $"{role} \"{name}\"";
        throw new InvalidOperationException(
            $"{(found.Count == 0 ? "No" : found.Count.ToString())} nodes match {what}{(found.Count == 0 ? "" : "; expected one")} within:\n{Dump(within)}");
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

    /// <summary>Changes since the last <see cref="Accessibility"/>, to what apps said about nodes.</summary>
    public int AccessVersion => _store.AccessVersion;

    AccessTree? _lastAccess;

    /// <summary>
    /// The accessibility tree as of the last frame. It is made now, walking every node: tools, tests and a platform
    /// adapter ask for it, frames never do. A live node whose name changed since the last tree is announced.
    /// </summary>
    public AccessTree Accessibility()
    {
        var store = _store;
        var root = new AccessNode(_root, Signals.Role.Window, null);
        Fill(root, _root.Id);
        AccessNode? focus = null;
        CollectChildren(_root.Id, root);
        var focused = Focused;
        if (focused.IsAlive) focus = FindIn(root, focused);
        var tree = new AccessTree(root, focus, _lastAccess?.Count ?? 0);   // about as many as last time
        // Live regions: say what changed.
        if (_lastAccess != null && Announced != null)
            foreach (var n in tree.All)
                if (n.Live != LiveRegion.Off && _lastAccess.Find(n.Node) is { } was && LiveText(was) != LiveText(n))
                    Announced(LiveText(n), n.Live);
        _lastAccess = tree;
        return tree;

        static AccessNode? FindIn(AccessNode n, Node target)
        {
            if (n.Node == target) return n;
            foreach (var c in n.Children)
                if (FindIn(c, target) is { } f) return f;
            return null;
        }

        // textIsName: the nodes are inside one named by its content (a list item, a cell), whose name their plain
        // text already is, so that text is not a node of its own.
        void CollectChildren(int id, AccessNode into, bool textIsName = false)
        {
            for (int c = store.Tree.FirstChild(id); c != 0; c = store.Tree.NextSibling(c)) Visit(c, into, textIsName);
        }

        void Visit(int id, AccessNode into, bool textIsName)
        {
            if (store.Tree.StyleOf(id).Hidden) return;
            var info = store.AccessOf(id);
            if (info is { Hidden: true }) return;
            var role = RoleOf(id, info);
            if (role == Signals.Role.Generic)
            {
                CollectChildren(id, into, textIsName);
                return;
            }
            if (textIsName && IsPlainText(id, role, info)) return;
            var node = new AccessNode(new Node(id, store.Tree.Generation(id)), role, into);
            Fill(node, id);
            into.Add(node);
            if (!Leaf(role)) CollectChildren(id, node, NamedByContent(role));
        }

        Role RoleOf(int id, AccessInfo? info) => info?.Role is { } r and not Signals.Role.Unknown ? r : Derive(id, info);

        // Text that is only text: a label, not a heading or a live region the app made of it.
        bool IsPlainText(int id, Role role, AccessInfo? info) =>
            role == Signals.Role.Label && (store.Ui[id].Flags & UiFlags.Text) != 0 && info is null or { Live: LiveRegion.Off };

        void Fill(AccessNode node, int id)
        {
            var info = store.AccessOf(id);
            var flags = store.Ui[id].Flags;
            var states = AccessStates.None;
            if ((flags & UiFlags.Focusable) != 0) states |= AccessStates.Focusable;
            if ((flags & UiFlags.Focused) != 0) states |= AccessStates.Focused;
            if (store.IsDisabled(id)) states |= AccessStates.Disabled;
            string? value = null, placeholder = null;
            if ((flags & UiFlags.Editor) != 0)
            {
                ref var ed = ref store.EditorRef(id);
                if (ed.Multiline) states |= AccessStates.Multiline;
                value = store.GetText(node.Node);
                if (ed.Placeholder != 0) placeholder = store.GetText(new Node(ed.Placeholder, store.Tree.Generation(ed.Placeholder)));
            }
            string name = "";
            if (info != null)
            {
                if (info.Checked >= 0) states |= info.Checked == 1 ? AccessStates.Checked : info.Checked == 2 ? AccessStates.Mixed : 0;
                if (info.Expanded >= 0) states |= info.Expanded == 1 ? AccessStates.Expanded : AccessStates.Collapsed;
                if (info.Selected == 1) states |= AccessStates.Selected;
                name = info.Label ?? "";
                node.Description = info.Description;
                node.Level = info.Level;
                node.Range = info.Range;
                node.Live = info.Live;
                if (info.Value != null) value = info.Value;
            }
            if (name.Length == 0)
            {
                if ((flags & UiFlags.Text) != 0) name = store.AccessName(id, store.TextChars(id));
                else if (NamedByContent(node.Role)) name = TextWithin(id, everything: Leaf(node.Role));
            }
            node.Name = name;
            node.Value = value;
            node.Placeholder = placeholder;
            node.States = states;
            var at = store.WindowOrigin(id);
            ref readonly var box = ref store.Tree.Box(id);
            node.Bounds = new Bounds(at.X, at.Y, box.Width, box.Height);
        }

        Role Derive(int id, AccessInfo? info)
        {
            var flags = store.Ui[id].Flags;
            if ((flags & UiFlags.Editor) != 0) return store.EditorRef(id).Multiline ? Signals.Role.TextArea : Signals.Role.TextField;
            if ((flags & UiFlags.Text) != 0)
                return store.TextChars(id).IsWhiteSpace() ? Signals.Role.Generic : Signals.Role.Label;
            if ((flags & UiFlags.Content) != 0) return info?.Label != null ? Signals.Role.Image : Signals.Role.Generic;
            if (store.Clicks[id] != null) return Signals.Role.Button;
            if ((flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(store.Tree.StyleOf(id))) return Signals.Role.ScrollView;
            if ((flags & UiFlags.Focusable) != 0 || info is { Label: not null } or { Description: not null } or { Checked: >= 0 }
                or { Expanded: >= 0 } or { Selected: >= 0 } or { Live: not LiveRegion.Off })
                return Signals.Role.Group;
            return Signals.Role.Generic;
        }

        // A leaf's name is all the text in it. A list item's or a cell's is its plain text, and what plain boxes in
        // it hold: a button or a field inside it is a node of its own, named by its own content.
        string TextWithin(int id, bool everything)
        {
            int length = 0;
            Gather(id);
            return store.AccessName(id, store.GatheredName(length));

            void Gather(int n)
            {
                for (int c = store.Tree.FirstChild(n); c != 0; c = store.Tree.NextSibling(c))
                {
                    var info = store.AccessOf(c);
                    if (store.Tree.StyleOf(c).Hidden || info is { Hidden: true }) continue;
                    var f = store.Ui[c].Flags;
                    if (!everything)
                    {
                        var role = RoleOf(c, info);
                        if (role == Signals.Role.Generic) { Gather(c); continue; }
                        if (!IsPlainText(c, role, info)) continue;
                    }
                    if (info is { Label: { } label }) length = store.GatherName(length, label);
                    else if ((f & UiFlags.Text) != 0) length = store.GatherName(length, store.TextChars(c));
                    else if ((f & UiFlags.Editor) == 0) Gather(c);
                }
            }
        }

        string LiveText(AccessNode n) => n.Name.Length > 0 ? n.Name : string.Join(' ', n.Descendants().Select(d => d.Name).Where(s => s.Length > 0));
    }

    /// <summary>Roles whose children are part of them, not nodes of their own (a button's label, a field's text).</summary>
    static bool Leaf(Role role) => role is Signals.Role.Button or Signals.Role.CheckBox or Signals.Role.Switch or Signals.Role.RadioButton
        or Signals.Role.Tab or Signals.Role.MenuItem or Signals.Role.Image or Signals.Role.ProgressBar or Signals.Role.Slider
        or Signals.Role.Separator or Signals.Role.TextField or Signals.Role.TextArea or Signals.Role.Label or Signals.Role.Link;

    /// <summary>
    /// Roles named by the text inside them when the app gave no label. Their plain text is their name, so it is
    /// never a node of its own: a leaf takes all its text, and the others (a list item, a cell, a heading, a tooltip)
    /// keep as children what has a role of its own, such as a button or a field.
    /// </summary>
    static bool NamedByContent(Role role) => role is Signals.Role.Button or Signals.Role.Link or Signals.Role.CheckBox or Signals.Role.Switch
        or Signals.Role.RadioButton or Signals.Role.Tab or Signals.Role.MenuItem or Signals.Role.Heading or Signals.Role.Cell
        or Signals.Role.ColumnHeader or Signals.Role.Tooltip or Signals.Role.ListItem;

    static string Collapse(string text)
    {
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.AsSpan().Trim())
        {
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (space && sb.Length > 0) sb.Append(' ');
            space = false;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Do what an assistive technology (or a test) asks of <paramref name="node"/>: click it, focus it, scroll it
    /// into view, or set a text field's text. A handler from <see cref="NodeExtensions.OnAccessAction"/> goes first.
    /// Returns whether anything was done; a disabled node does nothing.
    /// </summary>
    public bool DoAccessAction(Node node, AccessAction action, string? value = null)
    {
        if (!node.IsAlive || _store.IsDisabled(node.Id)) return false;
        int id = node.Id;
        _handlerNode = node;
        try
        {
            if (_store.AccessOf(id)?.Handlers is { } handlers)
                foreach (var (a, run) in handlers)
                    if (a == action)
                    {
                        run(value);
                        return true;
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
                    if ((flags & UiFlags.Focusable) == 0) return false;
                    SetFocus(node);
                    return true;
                case AccessAction.ScrollIntoView:
                    node.ScrollIntoView();
                    return true;
                case AccessAction.SetValue:
                    if ((flags & UiFlags.Editor) == 0 || value == null) return false;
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
