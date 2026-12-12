using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A panel over the app for a task the user finishes or puts aside before going on: settings, a form, a choice with more
/// to it than yes or no. Opened, it holds the window (<see cref="Modal"/>): Tab keeps to it, assistive technology finds
/// only it, and the pointer reaches nothing else, so a press outside lands on its backdrop and closes it. Focus moves in
/// as it opens (its first Tab stop, else the popup) and goes back to its trigger as it closes. Escape closes the dialog
/// on top; a dialog opened from inside another stays above it, and the one under it waits.
/// <code>
/// var edit = new Dialog();
/// Div().Children(
///     edit.Trigger(Div().Child(Text("Edit profile"))),
///     edit.Portal(() => Div().Children(
///         edit.Backdrop(Div().Bg(t => t.Overlay)),
///         edit.Viewport(Div().ItemsCenter().JustifyCenter().Child(
///             edit.Popup(Div().W(400).P(24).Children(
///                 edit.Title(Text("Edit profile")),
///                 edit.Description(Text("Changes are saved when you press Save.")),
///                 edit.Close(Div().Child(Text("Save")))))))));
/// </code>
/// </summary>
public sealed class Dialog
{
    readonly Popup _store;

    /// <summary>A dialog that keeps its own state, starting open or not.</summary>
    public Dialog(bool open = false) : this(Signal(open)) { }

    /// <summary>A dialog whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public Dialog(Signal<bool> open) => _store = OverWindow(open);

    // What a dialog is made of: a popup over the whole window, taking focus, whose transitions always play.
    internal static Popup OverWindow(Signal<bool> open) => new(open)
    {
        Anchored = false,
        TakesFocus = true,
        FocusBackToPrevious = true,
        Instants = PopupInstants.Never,
        Modality = PopupModal.Modal,
    };

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>
    /// How it holds the window while open: <see cref="PopupModal.Modal"/> (the default), the pointer reaching nothing
    /// else; <see cref="PopupModal.TrapFocus"/>, Tab keeping to it but the pointer free, a press outside closing it as it
    /// goes down; or <see cref="PopupModal.None"/>, a dialog beside the app, closed by a click outside or by focus moving out.
    /// </summary>
    public PopupModal Modal { get => _store.Modality; init => _store.Modality = value; }

    /// <summary>A press outside leaves it open: only Escape, a <see cref="Close"/> part, its trigger or code close it.</summary>
    public bool DisablePointerDismissal { get => !_store.PointerDismissal; init => _store.PointerDismissal = !value; }

    /// <summary>
    /// Where focus goes as it opens, given what opened it (null: code): by default its first Tab stop, else the popup
    /// (the popup on touch, so no keyboard comes up). Return <c>default</c> to leave focus where it is.
    /// </summary>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>
    /// Where focus goes as it closes, given what closed it (null: code): by default its trigger, else what held focus
    /// before it opened. Return <c>default</c> to leave focus where it is.
    /// </summary>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Draw order among overlays: higher above lower, then in tree order. A dialog opened from inside another is above it whatever this is.</summary>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Whether it was built inside another dialog's popup, and so opens above that one.</summary>
    public bool Nested => _store.Nested;

    /// <summary>How many dialogs are open above it, each opened from the one under it: for a stack that steps back. Read as a signal.</summary>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>
    /// Make <paramref name="node"/> a trigger: a button that opens the dialog, expanded to assistive technology while it
    /// is open on it, holding <see cref="NodeStates.Open"/> then.
    /// </summary>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>
    /// Where the dialog lives in the tree: a node taking no space that holds what <paramref name="build"/> makes while it
    /// is open or closing, drawn above the window. Place it near the trigger; a dialog whose portal is built inside
    /// another's popup is nested in it. <paramref name="keepMounted"/> builds it once and hides it while closed.
    /// </summary>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>
    /// Make <paramref name="node"/> a backdrop over the whole window, under the popup: a press on it is a press outside.
    /// A nested dialog's is left out, the one under it already covering the window, unless <paramref name="forceRender"/>.
    /// Holds Open, Starting, Ending, Nested and NestedOpen.
    /// </summary>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>
    /// Make <paramref name="node"/> a box over the whole window to hold the popup: to place it (centred, at the top), and
    /// to scroll a popup taller than the window. A press on it outside the popup is a press outside. Holds Open,
    /// Starting, Ending, Nested and NestedOpen.
    /// </summary>
    public Node Viewport(Node node) => _store.Viewport(node);

    /// <summary>
    /// Make <paramref name="node"/> the dialog's surface: a dialog to assistive technology, modal while it holds the
    /// window, named by its <see cref="Title"/> and described by its <see cref="Description"/>, focusable but not a Tab
    /// stop. It holds Open, Starting, Ending, Nested and NestedOpen, and leaves the tree once its transitions end.
    /// </summary>
    public Node Popup(Node node) => _store.Surface(node, Role.Dialog);

    /// <summary>Make <paramref name="node"/> the dialog's heading: it names the popup to assistive technology.</summary>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Make <paramref name="node"/> the dialog's description: assistive technology reads it after the name.</summary>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Make <paramref name="node"/> a button that closes the dialog.</summary>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>Open it from code, on <paramref name="trigger"/> (one of its triggers, or none): it takes focus as when pressed.</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();
}

/// <summary>
/// A dialog that needs an answer before the user goes on: delete this, discard changes, sign out. It is always modal and
/// a press outside never closes it: only Escape, a <see cref="Close"/> part (its answers), its trigger or code do.
/// Assistive technology announces it as an alert dialog.
/// <code>
/// var discard = new AlertDialog();
/// Div().Children(
///     discard.Trigger(Div().Child(Text("Discard"))),
///     discard.Portal(() => Div().Children(
///         discard.Backdrop(Div().Bg(t => t.Overlay)),
///         discard.Viewport(Div().ItemsCenter().JustifyCenter().Child(
///             discard.Popup(Div().W(360).P(24).Children(
///                 discard.Title(Text("Discard draft?")),
///                 discard.Description(Text("You can't undo this.")),
///                 discard.Close(Div().Child(Text("Cancel"))),
///                 discard.Close(Div().Child(Text("Discard")).OnClick(_ => Discard()))))))));
/// </code>
/// </summary>
public sealed class AlertDialog
{
    readonly Popup _store;

    /// <summary>An alert dialog that keeps its own state, starting open or not.</summary>
    public AlertDialog(bool open = false) : this(Signal(open)) { }

    /// <summary>An alert dialog whose state is <paramref name="open"/>: it reads and sets that signal.</summary>
    public AlertDialog(Signal<bool> open)
    {
        _store = Dialog.OverWindow(open);
        _store.Alert = true;
        _store.PointerDismissal = false;
    }

    /// <summary>Asked before it opens or closes, with why. Cancel to keep it as it is.</summary>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Called once it has finished opening or closing, its transitions done, with whether it opened.</summary>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Where focus goes as it opens, given what opened it (see <see cref="Dialog.InitialFocus"/>).</summary>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Where focus goes as it closes, given what closed it (see <see cref="Dialog.FinalFocus"/>).</summary>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Draw order among overlays: higher above lower, then in tree order.</summary>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>Whether it is open. Read as a signal.</summary>
    public bool Open => _store.Open;

    /// <summary>The trigger it is open on, or was last open on while it closes. Read as a signal.</summary>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Where the popup is in opening or closing. Read as a signal.</summary>
    public TransitionStatus Status => _store.Status;

    /// <summary>What last opened or closed it. Read as a signal.</summary>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Whether it was built inside a dialog's popup, and so opens above that one.</summary>
    public bool Nested => _store.Nested;

    /// <summary>How many dialogs are open above it, each opened from the one under it. Read as a signal.</summary>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>Make <paramref name="node"/> a trigger: a button that opens the alert dialog (see <see cref="Dialog.Trigger"/>).</summary>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>Where the alert dialog lives in the tree (see <see cref="Dialog.Portal"/>).</summary>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Make <paramref name="node"/> a backdrop over the whole window, under the popup: a press on it does nothing.</summary>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>Make <paramref name="node"/> a box over the whole window to hold the popup (see <see cref="Dialog.Viewport"/>).</summary>
    public Node Viewport(Node node) => _store.Viewport(node);

    /// <summary>
    /// Make <paramref name="node"/> the alert dialog's surface: an alert dialog to assistive technology, modal, named by
    /// its <see cref="Title"/> and described by its <see cref="Description"/>, focusable but not a Tab stop.
    /// </summary>
    public Node Popup(Node node) => _store.Surface(node, Role.AlertDialog);

    /// <summary>Make <paramref name="node"/> the alert dialog's heading: it names the popup to assistive technology.</summary>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Make <paramref name="node"/> the alert dialog's description: assistive technology reads it after the name.</summary>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Make <paramref name="node"/> a button that closes the alert dialog: each of its answers is one.</summary>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>Open it from code, on <paramref name="trigger"/> (one of its triggers, or none).</summary>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Close it from code.</summary>
    public void Hide() => _store.Hide();
}

// The parts dialogs share beyond the popup.
static class DialogParts
{
    public static Node Trigger(Popup store, Node node, Func<bool>? disabled)
    {
        var t = store.AddTrigger(node);
        t.OpensOnHover = false;
        t.Disabled = disabled;
        node.Role(Role.Button).Expanded(() => store.OpenOn(t)).OnClick(e => store.Press(t, in e));
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    public static Node Close(Popup store, Node node, Func<bool>? disabled)
    {
        store.Close(node);
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }
}
