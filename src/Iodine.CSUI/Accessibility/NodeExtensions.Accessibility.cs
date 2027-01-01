using System.Text;

namespace Iodine.CSUI;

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
    /// Says what the node is for when the app says nothing else, as a library does for a part the app may make a button of.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="role">What it is.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// <see cref="Role(Node, Role)"/> wins over it, whether it comes before or after, and so does a click handler, which makes
    /// the node a button: a row of a list is a list item until it opens something.
    /// </remarks>
    public static Node DefaultRole(this Node node, Role role)
    {
        node.Store.AccessRef(node).DefaultRole = role;
        return node;
    }

    /// <summary>
    /// Sets the node's name, which a screen reader reads.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The name.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// <para>Buttons, links, tabs, headings, list items and cells are otherwise named by their text. A label replaces that name,
    /// and their text still shows as no node of its own.</para>
    /// <para>A node that stands for a control (<see cref="StandsFor"/>), as the box around a skin's field does, names the
    /// control, and so it is with a description.</para>
    /// </remarks>
    public static Node Label(this Node node, string label)
    {
        var control = node.Store.ControlOf(node);
        node.Store.Declare(control, Declared.Label);
        node.Store.AccessRef(control).Label = label;
        return node;
    }

    /// <summary>
    /// Sets the node's name from a function read as a signal, so the name follows what the function reads.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The function that gives the name.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Label(this Node node, Func<string> label)
    {
        node.Store.ControlOf(node).Declare(Declared.Label, label, static (n, v) => n.Store.AccessRef(n).Label = v);
        return node;
    }

    /// <summary>
    /// Gives the node a name for when the app gives it none, as a library does for a part that has no words of its own.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="label">The name.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// <see cref="Label(Node, string)"/> and <see cref="LabelledBy"/> win over it, whether they come before it or after. It
    /// wins over the node's text, so a button that shows only a sign is still named in words.
    /// </remarks>
    public static Node DefaultLabel(this Node node, string label)
    {
        var control = node.Store.ControlOf(node);
        node.Store.Declare(control, Declared.DefaultLabel);
        node.Store.AccessRef(control).DefaultLabel = label;
        return node;
    }

    /// <summary>
    /// Gives the node a name for when the app gives it none, written by <paramref name="write"/>, now and whenever anything
    /// it reads changes: <c>.DefaultLabel(t => t.Append(day.Value, "D"))</c>.
    /// </summary>
    /// <param name="node">The node to name.</param>
    /// <param name="write">Writes the name into the builder it is given.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// For a part that is given another meaning often, such as a day of a calendar whose month turns. A change makes no
    /// string until a screen reader asks for it, and a name that comes out the same changes nothing.
    /// </remarks>
    public static Node DefaultLabel(this Node node, Action<TextBuilder> write)
    {
        node.Store.Declare(node.Store.ControlOf(node), Declared.DefaultLabel, write, static (n, w) => n.Store.WriteDefaultLabel(n, w));
        return node;
    }

    /// <summary>
    /// Sets a description of the node from a function read as a signal, which a screen reader says after its name.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="description">The function that gives the description; an empty string for none.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Description(this Node node, Func<string> description)
    {
        node.Store.ControlOf(node).Declare(Declared.Description, description, static (n, v) => n.Store.AccessRef(n).Description = v.Length == 0 ? null : v);
        return node;
    }

    /// <summary>
    /// Sets a description of the node, which a screen reader says after its name.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="description">The description.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Description(this Node node, string description)
    {
        var control = node.Store.ControlOf(node);
        node.Store.Declare(control, Declared.Description);
        node.Store.AccessRef(control).Description = description;
        return node;
    }

    /// <summary>
    /// Sets what a control says of a part, read after what the app says of it with
    /// <see cref="Description(Node, Func{string})"/> or <see cref="DescribedBy(Node, Node)"/>.
    /// </summary>
    /// <param name="node">The part, which the app made.</param>
    /// <param name="description">Computes what the control says, such as "sorted descending", or an empty string for nothing.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is for a library that makes controls of the app's nodes: the app's description stays, in whichever order the
    /// two were given. Like any property, the last <c>PartDescription</c> given to a node replaces the one before.
    /// </remarks>
    public static Node PartDescription(this Node node, Func<string> description) =>
        node.Declare(Declared.PartDescription, description, static (n, v) => n.Store.AccessRef(n).PartDescription = v.Length == 0 ? null : v);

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
    /// The name follows the label's text as it changes, and wins over <see cref="Label(Node, string)"/>. A label that
    /// <see cref="Label(Node, string)"/> names, such as a table's row, gives that name in place of its text. A picker's text is
    /// what is chosen, so only such a name counts there. One label can name several nodes.
    /// Pressing the label is the control's business: the headless check box, radio button and switch make their labels
    /// press them.
    /// </remarks>
    public static Node LabelledBy(this Node node, Node label)
    {
        node.Store.Link(node.Store.ControlOf(node), label);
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
    public static Node DescribedBy(this Node node, Node description) => node.DescribedBy([description]);

    /// <summary>
    /// Describes the node by the text in several other nodes, read after its name in the order given: a field by its hint and
    /// then by its error.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="descriptions">The nodes whose text describes <paramref name="node"/>, or none to describe it by no other
    /// node.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The description follows those texts as they change. They take the place of the nodes an earlier call gave.
    /// </remarks>
    public static Node DescribedBy(this Node node, params ReadOnlySpan<Node> descriptions)
    {
        node.Store.LinkDescriptions(node.Store.ControlOf(node), descriptions);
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
        node.Declare(Declared.ActiveDescendant, highlighted, static (n, to) => n.Store.SetActiveDescendant(n, to));

    /// <summary>Tells assistive technology which node the node controls: the popup a trigger opens, the panel a tab shows.</summary>
    /// <param name="node">The node that controls, such as a trigger.</param>
    /// <param name="controlled">
    /// A function read as a signal that gives the node it controls, or <see langword="default"/> for none, as while a
    /// popup is closed and its content isn't built.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A screen reader can then move from the trigger to what it opened. A node with no role of its own, such as a plain
    /// panel, is a group to assistive technology while something controls it, so there is a node to point at; one hidden
    /// from assistive technology isn't said. Like any property, the last <c>Controls</c> given to a node replaces the one
    /// before.
    /// </remarks>
    public static Node Controls(this Node node, Func<Node> controlled) =>
        node.Declare(Declared.Controls, controlled, static (n, to) => n.Store.SetControls(n, to));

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
                else if ((store.Ui[c].Flags & UiFlags.Text) != 0) { Space(sb); sb.Append(store.WordsIn(c, 0, store.TextChars(c).Length)); }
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
        node.Declare(Declared.Current, isCurrent, static (n, v) => n.Store.AccessRef(n).Current = v);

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
        node.Declare(Declared.Checked, isChecked, static (n, v) =>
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
        node.Declare(Declared.Expanded, isExpanded, static (n, v) =>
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
        node.Declare(Declared.Expanded, isExpanded, static (n, v) => SetExpanded(n, v));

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
        node.Declare(Declared.Selected, isSelected, static (n, v) => SetSelected(n, v));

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
        node.Declare(Declared.Range, value, (n, v) => n.Store.AccessRef(n).Range = new AccessRange(v, min, max));

    /// <summary>
    /// Gives the node a value in a range that changes too, such as the page of a book still being laid out.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="range">
    /// A function read as a signal that gives the value and the least and greatest there are; a value of <see cref="double.NaN"/>
    /// says there is none now.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Range(this Node node, Func<AccessRange> range) =>
        node.Declare(Declared.Range, range, static (n, v) => n.Store.AccessRef(n).Range = v);

    /// <summary>
    /// Gives the node a level, such as a tree item's depth.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="level">A function read as a signal that gives the level, from 1 at the top.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node AccessLevel(this Node node, Func<int> level) =>
        node.Declare(Declared.AccessLevel, level, static (n, v) => n.Store.AccessRef(n).Level = v);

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
        node.Declare(Declared.AccessValue, value, static (n, v) => n.Store.AccessRef(n).Value = v);

    /// <summary>
    /// Sets the value a screen reader reads, written by <paramref name="write"/>, now and whenever anything it reads changes:
    /// <c>.AccessValue(t => t.Append(speed.Value, "0").Append(" knots"))</c>.
    /// </summary>
    /// <param name="node">The node to describe.</param>
    /// <param name="write">Writes the value into the builder it is given.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// For a value that changes often. A change makes no string until a screen reader asks for it, and a value that comes
    /// out the same changes nothing.
    /// </remarks>
    public static Node AccessValue(this Node node, Action<TextBuilder> write)
    {
        node.Store.Declare(node, Declared.AccessValue, write, static (n, w) => n.Store.WriteAccessValue(n, w));
        return node;
    }

    /// <summary>
    /// Has changes to the node's text announced as they happen.
    /// </summary>
    /// <param name="node">The node whose changes are announced.</param>
    /// <param name="live">When changes are announced: once the reader is idle, or at once.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// The window raises <see cref="SignalWindow.Announced"/> with the node's new name when its accessibility tree, brought up
    /// to date, finds that it changed, or that the node has appeared with text in it. What shows when the tree is first made, or
    /// again as a dialog opens or closes, isn't announced.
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
        node.Declare(Declared.AccessibilityModal, isModal, static (n, v) => n.Store.AccessRef(n).Modal = v);

    /// <summary>
    /// Leaves the node and everything in it out of the accessibility tree, as for decoration or a duplicate.
    /// </summary>
    /// <param name="node">The node to leave out.</param>
    /// <param name="hidden"><see langword="true"/> to leave the node out; <see langword="false"/> to put it back.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node AccessibilityHidden(this Node node, bool hidden = true)
    {
        node.Store.Declare(node, Declared.AccessibilityHidden);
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
        node.Declare(Declared.AccessibilityHidden, hidden, static (n, v) => { if ((n.Store.AccessOf(n.Id)?.Hidden ?? false) != v) { n.Store.AccessRef(n).Hidden = v; } });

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

    /// <summary>
    /// Offers an action by name to people who use an assistive technology, for what others do with a gesture: deleting a row
    /// that is swiped away, or loading a list again by pulling it down.
    /// </summary>
    /// <param name="node">The node the action is for. It needs a role or text to be read.</param>
    /// <param name="name">What the action does, in a word or two, as the assistive technology says it.</param>
    /// <param name="handler">The function that carries the action out.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// VoiceOver on iPhone and iPad offers a node's named actions when the person flicks up or down on it, in the order they
    /// were added, and Voice Control and Switch Control offer them too. TalkBack on Android has them under Actions in its menu.
    /// Screen readers on a computer don't offer them, so what a named action does needs a key or a menu there as well.
    /// </remarks>
    public static Node OnAccessAction(this Node node, string name, Action handler)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return node.OnAccessAction(() => name, handler);
    }

    /// <summary>
    /// Offers an action to people who use an assistive technology, by a name that changes, or only some of the time.
    /// </summary>
    /// <param name="node">The node the action is for.</param>
    /// <param name="name">A function that gives the action's name when the assistive technology asks, or <see langword="null"/> while there is nothing to do.</param>
    /// <param name="handler">The function that carries the action out.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>It is offered as <see cref="OnAccessAction(Node, string, Action)"/> says.</remarks>
    public static Node OnAccessAction(this Node node, Func<string?> name, Action handler)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(handler);
        var access = node.Store.AccessRef(node);
        (access.Named ??= new(1)).Add((name, handler));
        return node;
    }
}
