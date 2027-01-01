namespace Iodine.CSUI;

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
    public AccessTree Accessibility()
    {
        _store.SettleTransforms(this, long.MaxValue);
        return UpdateAccess(full: false).Snapshot();
    }

    /// <summary>
    /// The tree of everything that shows, what a modal layer covers and what is inert included, which assistive technology
    /// can't reach. It is made apart from the kept tree, which must be up to date.
    /// </summary>
    internal AccessTree AccessibilityOfAll()
    {
        var all = new AccessRecords(_store, _root) { WithInert = true };
        all.Update(Focused);
        return all.Snapshot();
    }

    /// <summary>The text nodes that show, with the sprites each drew in the last frame that painted it.</summary>
    internal List<(int First, int Count, Node Node)> TextDrawn()
    {
        var texts = new List<(int, int, Node)>();
        _store.TextIn(_root.Id, texts);
        return texts;
    }

    /// <summary>The modal layer that hides the rest of the window from assistive technology now, or 0.</summary>
    int AccessHide => _store.HasModals ? _store.ModalLayer(_root.Id, ModalMode.HideOthers, out _) : 0;

    /// <summary>Whether the kept tree has to be made again from every node: there is none yet, or another layer hides the rest.</summary>
    bool AccessIsNew(int hide) => _access is not { Pass: > 0 } access || hide != access.Hide
        || hide != 0 && (_store.Tree.Generation(hide) != access.HideGen || access.OverVersion != _store.OverModalVersion);

    /// <summary>Whether bringing the kept tree up to date now would look at any node.</summary>
    bool AccessIsStale => AccessIsNew(AccessHide) || _store.Tree.HasChanges(_root.Id) || _store.Tree.HasMoves(_root.Id);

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
        int hide = AccessHide;
        if (full || AccessIsNew(hide))
        {
            access.Update(Focused, hide, hide == 0 ? 0 : _store.Tree.Generation(hide));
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
        var kept = Accessibility();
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

    /// <summary>Does what a node offers by name, as an assistive technology, or a test, asks for it.</summary>
    /// <param name="node">The node to act on.</param>
    /// <param name="name">The action's name, as <see cref="NodeExtensions.OnAccessAction(Node, string, Action)"/> gave it.</param>
    /// <returns>
    /// <see langword="true"/> if the node offers the action now; otherwise, <see langword="false"/>, as for a node that is disabled, freed or
    /// inside one that is <see cref="WindowInput.Inert(Node, bool)"/>.
    /// </returns>
    /// <remarks>An exception from the handler goes to the error boundary around the node.</remarks>
    public bool DoAccessAction(Node node, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!node.IsAlive || _store.AccessOf(node.Id)?.Named is not { } named || _store.IsDisabled(node.Id) || _store.IsInertWithin(node.Id))
        {
            return false;
        }

        _handlerNode = node;
        try
        {
            foreach (var (offered, run) in named)
            {
                if (UI.Untrack(offered) == name)
                {
                    run();
                    return true;
                }
            }

            return false;
        }
        catch (Exception error) when (_store.RouteHandlerError(node, error)) { return true; }
        finally { _handlerNode = default; }
    }

    /// <summary>
    /// Does what an assistive technology, or a test, asks of a node: clicks it, focuses it, scrolls it into view, sets a
    /// text field's text, or scrolls the view it is in.
    /// </summary>
    /// <param name="node">The node to act on.</param>
    /// <param name="action">The action to do.</param>
    /// <param name="value">The new text, for <see cref="AccessAction.SetValue"/>; otherwise ignored.</param>
    /// <returns>
    /// <see langword="true"/> if anything was done; otherwise, <see langword="false"/>, as for a node that is disabled, freed or
    /// inside one that is <see cref="WindowInput.Inert(Node, bool)"/>.
    /// </returns>
    /// <remarks>
    /// <para>A handler from <see cref="NodeExtensions.OnAccessAction(Node, AccessAction, Action{string})"/> goes first. Otherwise a click runs the node's click
    /// handler, or focuses it if it is focusable; focus focuses a focusable node; and a new value replaces a text field's
    /// text as one undo step. The scrolls move the innermost scroll view at or around the node that can go that way by most of
    /// what it shows, at once.</para>
    /// <para>An exception from a handler goes to the error boundary around the node.</para>
    /// </remarks>
    public bool DoAccessAction(Node node, AccessAction action, string? value = null)
    {
        if (!node.IsAlive || _store.IsDisabled(node.Id) || _store.IsInertWithin(node.Id))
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
                    if (_store.HasClick(id))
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
                case AccessAction.ScrollUp:
                    return ScrollPage(id, 0, -1);
                case AccessAction.ScrollDown:
                    return ScrollPage(id, 0, 1);
                case AccessAction.ScrollLeft:
                    return ScrollPage(id, -1, 0);
                case AccessAction.ScrollRight:
                    return ScrollPage(id, 1, 0);
                default:
                    return false;
            }
        }
        catch (Exception error) when (_store.RouteHandlerError(node, error)) { return true; }
        finally { _handlerNode = default; }
    }
}
