using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A panel over the app for a task the user finishes or puts aside before going on: settings, a form, a choice with more
/// to it than yes or no.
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
/// <remarks>
/// <para>Opened, it holds the window (<see cref="Modal"/>): Tab keeps to it, assistive technology finds only it, and the
/// pointer reaches nothing else, so a press outside lands on its backdrop and closes it.</para>
/// <para>Focus moves in as it opens (its first Tab stop, else the popup) and goes back to its trigger as it closes.
/// Escape closes the dialog on top; a dialog opened from inside another stays above it, and the one under it
/// waits.</para>
/// </remarks>
public sealed class Dialog
{
    readonly Popup _store;

    /// <summary>Initializes a new instance of the <see cref="Dialog"/> class.</summary>
    /// <param name="open">Whether the dialog starts open.</param>
    /// <remarks>The dialog keeps its own state.</remarks>
    public Dialog(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="Dialog"/> class.</summary>
    /// <param name="open">The signal that holds whether the dialog is open; the dialog reads and sets it.</param>
    public Dialog(Signal<bool> open) => _store = OverWindow(open);

    internal static Popup OverWindow(Signal<bool> open) => new(open)
    {
        Anchored = false,
        TakesFocus = true,
        FocusBackToPrevious = true,
        Instants = PopupInstants.Never,
        Modality = PopupModal.Modal,
    };

    /// <summary>Gets or initializes the handler asked before the dialog opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the dialog as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the dialog has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the dialog opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes how the dialog holds the window while open.</summary>
    /// <value>
    /// <see cref="PopupModal.Modal"/>, the pointer reaching nothing else; <see cref="PopupModal.TrapFocus"/>, Tab keeping
    /// to it but the pointer free, a press outside closing it as it goes down; or <see cref="PopupModal.None"/>, a dialog
    /// beside the app, closed by a click outside or by focus moving out. The default is <see cref="PopupModal.Modal"/>.
    /// </value>
    public PopupModal Modal { get => _store.Modality; init => _store.Modality = value; }

    /// <summary>Gets or initializes a value indicating whether a press outside leaves the dialog open.</summary>
    /// <value>
    /// <see langword="true"/> if only Escape, a <see cref="Close"/> part, its trigger or code close it; otherwise,
    /// <see langword="false"/>.
    /// </value>
    public bool DisablePointerDismissal { get => !_store.PointerDismissal; init => _store.PointerDismissal = !value; }

    /// <summary>Gets or initializes the function that says where focus goes as the dialog opens.</summary>
    /// <value>
    /// A function given what opened the dialog (<see langword="null"/> for code) that returns the node to focus, or
    /// <c>default</c> to leave focus where it is; or <see langword="null"/> for the default.
    /// </value>
    /// <remarks>By default focus goes to the dialog's first Tab stop, else the popup (the popup on touch, so no keyboard comes up).</remarks>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the dialog closes.</summary>
    /// <value>
    /// A function given what closed the dialog (<see langword="null"/> for code) that returns the node to focus, or
    /// <c>default</c> when it has moved focus itself; or <see langword="null"/> for the default.
    /// </value>
    /// <remarks>
    /// By default focus goes back to the dialog's trigger, else to what held focus before it opened. If the node returned
    /// can't take focus, or there is none and focus is still in the dialog, what had focus last outside it gets it.
    /// </remarks>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Gets or initializes the dialog's draw order among overlays.</summary>
    /// <value>The layer: higher draws above lower, then tree order decides.</value>
    /// <remarks>A dialog opened from inside another is above it whatever this is.</remarks>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>Gets a value indicating whether the dialog is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the dialog is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the dialog is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger, or <c>default</c> if it was opened without one.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing, read as a signal.</summary>
    /// <value>The popup's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets what last opened or closed the dialog, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets a value indicating whether the dialog was built inside another dialog's popup, and so opens above that one.</summary>
    /// <value><see langword="true"/> if the dialog is nested; otherwise, <see langword="false"/>.</value>
    /// <remarks>A nested dialog closes with the dialog it was built in, for the same reason.</remarks>
    public bool Nested => _store.Nested;

    /// <summary>Gets how many dialogs are open above this one, each opened from the one under it, read as a signal.</summary>
    /// <value>The number of nested dialogs open above it.</value>
    /// <remarks>Use it for a stack that steps back.</remarks>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>Makes a node a trigger: a button that opens the dialog.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>The trigger is expanded to assistive technology while the dialog is open on it, and holds <see cref="NodeStates.Open"/> then.</remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>Makes the node where the dialog lives in the tree: it takes no space and holds what a function builds while the dialog is open or closing, drawn above the window.</summary>
    /// <param name="build">The function that builds the dialog's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>Place it near the trigger. A dialog whose portal is built inside another's popup is nested in it.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Makes a node a backdrop over the whole window, under the popup: a press on it is a press outside.</summary>
    /// <param name="node">The backdrop.</param>
    /// <param name="forceRender">Whether a nested dialog draws its backdrop too.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A nested dialog's backdrop is left out, the one under it already covering the window, unless
    /// <paramref name="forceRender"/> is <see langword="true"/>. It holds Open, Starting, Ending, Nested and NestedOpen.
    /// </remarks>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>Makes a node a box over the whole window to hold the popup: to place it (centered, at the top), and to scroll a popup taller than the window.</summary>
    /// <param name="node">The viewport.</param>
    /// <returns>The node.</returns>
    /// <remarks>A press on it outside the popup is a press outside. It holds Open, Starting, Ending, Nested and NestedOpen.</remarks>
    public Node Viewport(Node node) => _store.Viewport(node);

    /// <summary>Makes a node the dialog's surface: a dialog to assistive technology, focusable but not a Tab stop.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is modal while it holds the window, named by its <see cref="Title"/> and described by its
    /// <see cref="Description"/>. It holds Open, Starting, Ending, Nested and NestedOpen, and leaves the tree once its
    /// transitions end.
    /// </remarks>
    public Node Popup(Node node) => _store.Surface(node, Role.Dialog);

    /// <summary>Makes a node the dialog's heading: it names the popup to assistive technology.</summary>
    /// <param name="node">The title.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Makes a node the dialog's description: assistive technology reads it after the name.</summary>
    /// <param name="node">The description.</param>
    /// <returns>The node.</returns>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Makes a node a button that closes the dialog.</summary>
    /// <param name="node">The button.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>Makes a node a button that does something first, and closes the dialog if that says so.</summary>
    /// <param name="node">The button.</param>
    /// <param name="closing">Does what the press asks, and returns whether the dialog closes. It can wait, as for a server.
    /// Its token is cancelled when the person closes the dialog another way first.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <code>
    /// edit.Answer(Button("Save"), async stop =&gt; await store.Save(draft, stop));
    /// </code>
    /// The dialog stays while it waits, and the button is disabled then and keeps focus. An error it ends with goes to the
    /// nearest error boundary around the button, and the dialog stays.
    /// </remarks>
    public Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        _store.Answer(node, closing, disabled);

    /// <summary>Makes a node the button that submits the form in the dialog, and closes the dialog once it has been submitted.</summary>
    /// <param name="node">The button. Enter presses it from anywhere in the dialog where nothing else takes Enter.</param>
    /// <param name="closing">What to do once the form has been submitted, which returns whether the dialog closes; or <see langword="null"/> to only close.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <code>
    /// rename.Popup(Div().Children(
    ///     rename.Title(Text("Rename")),
    ///     form.Root(Div(), () =&gt; NameField(name)),
    ///     rename.Submit(Button("Rename")),
    ///     rename.Close(Button("Cancel"))))
    /// </code>
    /// The button stands anywhere in the popup, inside the form or not. The dialog stays while a field is wrong and while
    /// the submit runs, when the button is disabled and keeps focus. The person closing the dialog meanwhile cancels the
    /// submit. Without a form in the dialog, the button closes it.
    /// </remarks>
    public Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null) =>
        _store.Submit(node.DefaultButton(), closing, disabled);

    /// <summary>Does what a <see cref="Answer"/> button does, and closes the dialog if it says so: for a key that stands for the button.</summary>
    /// <param name="closing">What the button does first, or <see langword="null"/> to only close.</param>
    /// <remarks>Nothing happens while it runs already.</remarks>
    public void CloseWith(Func<CancellationToken, ValueTask<bool>>? closing) => _store.CloseWith(closing);

    /// <summary>Gets a value indicating whether a form is built in the dialog, the one <see cref="Submit"/> submits, read as a signal.</summary>
    /// <value><see langword="true"/> if there is one; otherwise, <see langword="false"/>.</value>
    public bool HasForm => _store.HasForm;

    /// <summary>Gets a value indicating whether the dialog waits to close, read as a signal.</summary>
    /// <value><see langword="true"/> while what a button does first runs, or the submit of its form; otherwise, <see langword="false"/>.</value>
    public bool Waiting => _store.Waiting;

    /// <summary>Makes a function that gives what <paramref name="value"/> gives while the dialog is open, and the last of it while the dialog closes.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">Gives the value, read as a signal while the dialog is open and not after.</param>
    /// <returns>The function, for a binding in the dialog's portal.</returns>
    /// <remarks>Use it for words that are about something that goes as the dialog closes, which would be blank while it fades.</remarks>
    public Func<T> WhileOpen<T>(Func<T> value) => _store.WhileOpen(value);

    /// <summary>Opens the dialog from code: it takes focus as when pressed.</summary>
    /// <param name="trigger">The node it opens from, which gets focus back as it closes: one of its triggers, or any other;
    /// <c>default</c> for what has focus now.</param>
    /// <remarks>It stays open if that node goes, as a row does that a list takes away: focus then goes back to what had it before.</remarks>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the dialog from code.</summary>
    public void Hide() => _store.Hide();
}

/// <summary>
/// A dialog that needs an answer before the user goes on: delete this, discard changes, sign out.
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
/// <remarks>
/// It is always modal and a press outside never closes it: only Escape, a <see cref="Close"/> part (its answers), its
/// trigger or code do. Assistive technology announces it as an alert dialog.
/// </remarks>
public sealed class AlertDialog
{
    readonly Popup _store;

    /// <summary>Initializes a new instance of the <see cref="AlertDialog"/> class.</summary>
    /// <param name="open">Whether the alert dialog starts open.</param>
    /// <remarks>The alert dialog keeps its own state.</remarks>
    public AlertDialog(bool open = false) : this(Signal(open)) { }

    /// <summary>Initializes a new instance of the <see cref="AlertDialog"/> class.</summary>
    /// <param name="open">The signal that holds whether the alert dialog is open; the alert dialog reads and sets it.</param>
    public AlertDialog(Signal<bool> open)
    {
        _store = Dialog.OverWindow(open);
        _store.Alert = true;
        _store.PointerDismissal = false;
    }

    /// <summary>Gets or initializes the handler asked before the alert dialog opens or closes, with why.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    /// <remarks>Canceling the details keeps the alert dialog as it is.</remarks>
    public ChangeHandler<bool>? OnChange { get => _store.OnChange; init => _store.OnChange = value; }

    /// <summary>Gets or initializes the handler called once the alert dialog has finished opening or closing, its transitions done.</summary>
    /// <value>The handler, given whether the alert dialog opened, or <see langword="null"/> for none.</value>
    public Action<bool>? OnChangeComplete { get => _store.Completed; init => _store.Completed = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the alert dialog opens.</summary>
    /// <value>A function given what opened it, as for <see cref="Dialog.InitialFocus"/>, or <see langword="null"/> for the default.</value>
    public Func<PointerKind?, Node>? InitialFocus { get => _store.InitialFocusTo; init => _store.InitialFocusTo = value; }

    /// <summary>Gets or initializes the function that says where focus goes as the alert dialog closes.</summary>
    /// <value>A function given what closed it, as for <see cref="Dialog.FinalFocus"/>, or <see langword="null"/> for the default.</value>
    public Func<PointerKind?, Node>? FinalFocus { get => _store.FinalFocusTo; init => _store.FinalFocusTo = value; }

    /// <summary>Gets or initializes the alert dialog's draw order among overlays.</summary>
    /// <value>The layer: higher draws above lower, then tree order decides.</value>
    public int Layer { get => _store.Layer; init => _store.Layer = value; }

    /// <summary>Gets a value indicating whether the alert dialog is open, read as a signal.</summary>
    /// <value><see langword="true"/> if the alert dialog is open; otherwise, <see langword="false"/>.</value>
    public bool Open => _store.Open;

    /// <summary>Gets the trigger the alert dialog is open on, or was last open on while it closes, read as a signal.</summary>
    /// <value>The trigger, or <c>default</c> if it was opened without one.</value>
    public Node ActiveTrigger => _store.ActiveTrigger;

    /// <summary>Gets where the popup is in opening or closing, read as a signal.</summary>
    /// <value>The popup's transition status.</value>
    public TransitionStatus Status => _store.Status;

    /// <summary>Gets what last opened or closed the alert dialog, read as a signal.</summary>
    /// <value>The reason for the last change.</value>
    public ChangeReason Reason => _store.Reason;

    /// <summary>Gets a value indicating whether the alert dialog was built inside a dialog's popup, and so opens above that one.</summary>
    /// <value><see langword="true"/> if the alert dialog is nested; otherwise, <see langword="false"/>.</value>
    public bool Nested => _store.Nested;

    /// <summary>Gets how many dialogs are open above this one, each opened from the one under it, read as a signal.</summary>
    /// <value>The number of nested dialogs open above it.</value>
    public int NestedOpen => _store.NestedOpen;

    /// <summary>Makes a node a trigger: a button that opens the alert dialog.</summary>
    /// <param name="node">The trigger.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the trigger is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Dialog.Trigger"/> does.</remarks>
    public Node Trigger(Node node, Func<bool>? disabled = null) => DialogParts.Trigger(_store, node, disabled);

    /// <summary>Makes the node where the alert dialog lives in the tree.</summary>
    /// <param name="build">The function that builds the alert dialog's content.</param>
    /// <param name="keepMounted">Whether the content is built once and hidden while closed.</param>
    /// <returns>The portal node.</returns>
    /// <remarks>It works as <see cref="Dialog.Portal"/> does.</remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false) => _store.Portal(build, keepMounted);

    /// <summary>Makes a node a backdrop over the whole window, under the popup: a press on it does nothing.</summary>
    /// <param name="node">The backdrop.</param>
    /// <param name="forceRender">Whether a nested alert dialog draws its backdrop too.</param>
    /// <returns>The node.</returns>
    public Node Backdrop(Node node, bool forceRender = false) => _store.Backdrop(node, null, forceRender);

    /// <summary>Makes a node a box over the whole window to hold the popup.</summary>
    /// <param name="node">The viewport.</param>
    /// <returns>The node.</returns>
    /// <remarks>It works as <see cref="Dialog.Viewport"/> does.</remarks>
    public Node Viewport(Node node) => _store.Viewport(node);

    /// <summary>Makes a node the alert dialog's surface: an alert dialog to assistive technology, focusable but not a Tab stop.</summary>
    /// <param name="node">The popup.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is modal, named by its <see cref="Title"/> and described by its <see cref="Description"/>.</remarks>
    public Node Popup(Node node) => _store.Surface(node, Role.AlertDialog);

    /// <summary>Makes a node the alert dialog's heading: it names the popup to assistive technology.</summary>
    /// <param name="node">The title.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node) => _store.Title(node.Heading(2));

    /// <summary>Makes a node the alert dialog's description: assistive technology reads it after the name.</summary>
    /// <param name="node">The description.</param>
    /// <returns>The node.</returns>
    public Node Description(Node node) => _store.Description(node);

    /// <summary>Makes a node a button that closes the alert dialog: each of its answers is one.</summary>
    /// <param name="node">The button.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    public Node Close(Node node, Func<bool>? disabled = null) => DialogParts.Close(_store, node, disabled);

    /// <summary>Makes a node a button that does something first, and closes the alert dialog if that says so.</summary>
    /// <param name="node">The button.</param>
    /// <param name="closing">Does what the press asks, and returns whether the alert dialog closes. It can wait, as for a server.
    /// Its token is cancelled when the person closes the alert dialog another way first.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the button is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The alert dialog stays while it waits, and the button is disabled then and keeps focus. An error it ends with goes to the
    /// nearest error boundary around the button, and the alert dialog stays.
    /// </remarks>
    public Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null) =>
        _store.Answer(node, closing, disabled);

    /// <summary>Gets a value indicating whether the alert dialog waits to close, read as a signal.</summary>
    /// <value><see langword="true"/> while what a button does first runs; otherwise, <see langword="false"/>.</value>
    public bool Waiting => _store.Waiting;

    /// <summary>Makes a function that gives what <paramref name="value"/> gives while the alert dialog is open, and the last of it while the alert dialog closes.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">Gives the value, read as a signal while the alert dialog is open and not after.</param>
    /// <returns>The function, for a binding in the alert dialog's portal.</returns>
    /// <remarks>Use it for words that are about something that goes as the alert dialog closes, which would be blank while it fades.</remarks>
    public Func<T> WhileOpen<T>(Func<T> value) => _store.WhileOpen(value);

    /// <summary>Opens the alert dialog from code.</summary>
    /// <param name="trigger">The node it opens from, which gets focus back as it closes: one of its triggers, or any other;
    /// <c>default</c> for what has focus now.</param>
    /// <remarks>It stays open if that node goes, as a row does that a list takes away: focus then goes back to what had it before.</remarks>
    public void Show(Node trigger = default) => _store.Show(trigger);

    /// <summary>Closes the alert dialog from code.</summary>
    public void Hide() => _store.Hide();
}

static class DialogParts
{
    public static Node Trigger(Popup store, Node node, Func<bool>? disabled)
    {
        var t = store.AddTrigger(node);
        t.OpensOnHover = false;
        t.Disabled = disabled;
        node.Role(Role.Button).HasPopup(AccessPopup.Dialog).Expanded(() => store.OpenOn(t)).Controls(() => store.SurfaceFor(t))
            .OnClick(e => store.Press(t, in e));
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }

    public static Node Close(Popup store, Node node, Func<bool>? disabled)
    {
        store.Close(node);
        return Parts.Button(node, disabled, focusableWhenDisabled: false, inGroup: false);
    }
}
