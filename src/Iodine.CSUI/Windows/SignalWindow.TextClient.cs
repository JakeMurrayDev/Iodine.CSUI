using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    TextClient? _textClient;

    /// <summary>
    /// What the host followed before, still standing for that text: as the focus goes to another, the host may yet finish a word
    /// there. The two take turns.
    /// </summary>
    TextClient? _textClientBefore;

    /// <summary>
    /// Whether the host was given <see cref="_textClient"/>. Until then it holds the one before, however often the focus moves,
    /// and that one must go on standing for the text it was given for.
    /// </summary>
    bool _textClientGiven;

    /// <summary>What has the focus changed since the host that edits text itself last heard.</summary>
    bool _textClientStale;

    /// <summary>A long press chose text that the host has yet to follow: its menu shows once it does.</summary>
    bool _editMenuDue;

    /// <summary>Whether the host draws a node's caret and selection itself, as it edits the text there.</summary>
    /// <remarks>
    /// Not while the node is on a screen that moves, as in a swipe back: the host's view lies over all the window draws, so the
    /// caret would show over the screen in front. It is out of sight until the stack is still, with the keyboard still up.
    /// </remarks>
    internal bool HostDraws(int id) => HostCovers(id) && !_store.IsTraveling(id);

    /// <summary>Whether the host edits the text of a node and lies over it, so that the touches there are its own.</summary>
    bool HostCovers(int id) => _textClient is { } client && client.Node.Id == id && client.Node.IsAlive && _windowHost!.CoversText;

    /// <summary>
    /// What on such a host the keyboard is for while a node has the focus: a field, read-only too, selectable text, or a node
    /// that takes typed text. A disabled one takes nothing, though it may keep the focus.
    /// </summary>
    int TextTarget(Node focused) => focused.IsAlive && (_store.Ui[focused.Id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0
        ? _store.IsDisabled(focused.Id) ? 0 : focused.Id
        : TextTaker(focused);

    /// <summary>Has such a host follow what the keyboard is for now, from the next frame on.</summary>
    void FollowText()
    {
        int target = TextTarget(Focused);
        if (target == 0 && _textClient is null or { Node.IsAlive: false })
        {
            return;
        }

        var node = target == 0 ? default : _store.NodeOf(target);
        if (_textClient == null || (_textClientGiven && _textClient.Node != node))
        {
            (_textClient, _textClientBefore) = (_textClientBefore ?? new TextClient(this), _textClient);
            _textClientGiven = false;
        }

        _textClient.Node = node;

        _textClientStale = true;
        _windowHost!.RequestFrame();
    }

    /// <summary>The nearest node from <paramref name="focused"/> up that takes typed text itself, or 0.</summary>
    int TextTaker(Node focused)
    {
        for (int id = focused.IsAlive ? focused.Id : _root.Id; id != 0; id = id == _root.Id ? 0 : _store.Tree.Parent(id))
        {
            ref var h = ref _store.InputOf(id);
            if (!Unsafe.IsNullRef(ref h) && h.TextInput != null && !_store.IsDisabled(id))
            {
                return id;
            }
        }

        return 0;
    }

    /// <summary>After a frame: the host sees where the text is now, and what else than itself changed it.</summary>
    void TellTextHost()
    {
        _textClientStale = false;
        _textClientGiven = true;
        bool there = _textClient is { Node.IsAlive: true };
        _windowHost!.EditText(there ? _textClient : null);
        if (_editMenuDue && there)
        {
            _windowHost.ShowEditMenu();
        }

        _editMenuDue = false;
    }

    /// <summary>
    /// A finger was held on text the host doesn't lie over: a word of it is selected, or the caret goes there in a field the host
    /// is about to take over, and the system's menu shows once the host follows it. Text it does lie over has the host's own long press.
    /// </summary>
    bool HoldText(PointerPress p, Node n)
    {
        if (!HoldsText(n.Id))
        {
            return false;
        }

        Claim(p, new(n, DragKind.Held), p.At, Modifiers.None);
        SetFocus(n);
        if (n.IsAlive && Focused == n)
        {
            TextPressed(n, n, p.At, _windowHost!.CoversText && (_store.Ui[n.Id].Flags & UiFlags.Editor) != 0 ? 1 : 2, Modifiers.None);
            ReleaseTextDrag(n.Id);
            _editMenuDue = true;
        }

        return true;
    }

    bool HoldsText(int id) => _windowHost is { EditsText: true } && (_store.Ui[id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0 && !HostCovers(id);

    /// <summary>Runs an edit of the host's as <see cref="Dispatch"/> runs input: in one batch, an error going to the boundary around what threw.</summary>
    void HostEdit<T>(Node node, T state, Action<UiStore, int, T> edit) where T : allows ref struct
    {
        if (_disposed || !node.IsAlive)
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = node;
        IdleTrim.Touch();
        ResetBlink();
        try { edit(_store, node.Id, state); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }
        }
    }

    /// <summary>What the host puts in place of a range.</summary>
    readonly ref struct HostText(int start, int end, ReadOnlySpan<char> text)
    {
        public readonly int Start = start, End = end;
        public readonly ReadOnlySpan<char> Text = text;
    }

    /// <summary>The focused text as the host sees it.</summary>
    sealed class TextClient(SignalWindow window) : ITextInputClient
    {
        public Node Node;

        UiStore Store => window._store;
        UiFlags Flags => Store.Ui[Node.Id].Flags;
        bool IsEditor => (Flags & UiFlags.Editor) != 0;
        bool HasText => (Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0;

        public ulong Id => AccessKitId(Node, window._root);

        /// <summary>Whether the node or one around it is disabled: until the next frame the host may still ask something of it.</summary>
        bool Off => Store.IsDisabled(Node.Id);

        public TextClientKind Kind => !Node.IsAlive || !HasText ? TextClientKind.Keys
            : IsEditor && !Off && !Store.EditorRef(Node.Id).ReadOnly ? TextClientKind.Editable : TextClientKind.Selectable;

        public bool HasFocus => Node.IsAlive && window.TextTarget(window.Focused) == Node.Id;

        public bool Keyboard => Node.IsAlive && Kind switch
        {
            TextClientKind.Editable => true,
            TextClientKind.Keys => !Unsafe.IsNullRef(ref Store.InputOf(Node.Id)) && Store.InputOf(Node.Id).TextKeyboard,
            _ => false,
        };

        public bool Secret => Node.IsAlive && IsEditor && Store.EditorRef(Node.Id).Secret != null;

        public bool Multiline => Node.IsAlive && IsEditor && Store.EditorRef(Node.Id).Multiline;

        public TextTraits Traits => Node.IsAlive && IsEditor ? Store.EditorRef(Node.Id).Traits.Resolved(Secret)
            : new TextTraits(Capitalization: TextCapitalization.None, Correction: TextCorrection.Off);

        public Rgba Tint => !Node.IsAlive || !HasText ? default
            : (IsEditor ? Store.EditorRef(Node.Id).Colors.Selection : Store.SelectionColorOf(Node.Id)) with { A = 1 };

        public Rgba Caret => Node.IsAlive && IsEditor ? Store.EditorRef(Node.Id).Colors.Caret : Tint;

        public int Version => Node.IsAlive && HasText ? Store.ClientVersion(Node.Id) : 0;

        public int Length => Node.IsAlive && HasText ? Store.ClientChars(Node.Id).Length : 0;

        public int Layout => Node.IsAlive && HasText ? Store.ClientLayout(Node.Id) : 0;

        public bool Upstream => Node.IsAlive && IsEditor && Store.EditorRef(Node.Id).Upstream;

        public (int Anchor, int Caret) Selection => Node.IsAlive && HasText ? Store.ClientSelection(Node.Id) : default;

        public (int Start, int End)? Marked => Node.IsAlive ? Store.ClientMarked(Node.Id) : null;

        /// <summary>Where the text shows: nowhere while a screen carries it (<see cref="HostDraws"/>).</summary>
        public TextClientPlace Place => Node.IsAlive && HasText && !Store.IsTraveling(Node.Id) ? Store.ClientPlace(Node.Id) : default;

        public ReadOnlySpan<char> Text(int start, int end) => Node.IsAlive && HasText ? Store.ClientChars(Node.Id)[start..end] : default;

        public void Select(int anchor, TextSpot caret)
        {
            if (Node.IsAlive && HasText && !Off)
            {
                window.HostEdit(Node, (anchor, caret), static (store, id, s) => store.ClientSelect(id, s.anchor, s.caret));
            }
        }

        public void Insert(ReadOnlySpan<char> text)
        {
            if (!Node.IsAlive || Off)
            {
                return;
            }

            if (IsEditor)
            {
                window.HostEdit(Node, text, static (store, id, s) => store.ClientInsert(id, s));
                return;
            }

            Type(text);
        }

        public void Type(ReadOnlySpan<char> text)
        {
            foreach (var rune in text.EnumerateRunes())
            {
                window.Dispatch(new TextInputEvent(rune));
            }
        }

        public void Erase(int start, int end)
        {
            if (Kind == TextClientKind.Editable)
            {
                window.HostEdit(Node, (start, end), static (store, id, s) => store.ClientErase(id, s.start, s.end));
            }
        }

        public void Underline(int start, int end)
        {
            if (Node.IsAlive && IsEditor)
            {
                Store.ClientUnderline(Node.Id, start, end);
            }
        }

        public void Replace(int start, int end, ReadOnlySpan<char> text)
        {
            if (Kind == TextClientKind.Editable)
            {
                window.HostEdit(Node, new HostText(start, end, text), static (store, id, s) => store.ClientReplace(id, s.Start, s.End, s.Text));
            }
        }

        public void Paste(string text)
        {
            if (Kind == TextClientKind.Editable)
            {
                window.HostEdit(Node, text, static (store, id, s) => store.EditorPaste(id, s));
            }
        }

        public void Compose(string text, int start, int length) => window.Dispatch(new CompositionEvent(text, start, length));

        public void Keep()
        {
            if (Kind == TextClientKind.Editable)
            {
                window.HostEdit(Node, 0, static (store, id, _) => store.ClientKeep(id));
            }
        }

        public bool KeyDown(Key key, Modifiers modifiers, bool repeat) => window.Dispatch(new KeyDownEvent(key, modifiers, repeat));

        public void KeyUp(Key key, Modifiers modifiers) => window.Dispatch(new KeyUpEvent(key, modifiers));

        public bool Edits(Key key, Modifiers modifiers) =>
            Node.IsAlive && !Off && (HasText ? Store.TakesKey(Node.Id, new KeyDownEvent(key, modifiers)) : key == Key.Backspace);

        /// <summary>
        /// Enter goes to the field and what is around it, as on a desktop. If nothing there wants it, a field of one line is
        /// done with, or the next takes over, as the key says: an on-screen keyboard has no other key for either.
        /// </summary>
        /// <remarks>Held down it does that once: the next field, and the one after it, would each be done with in turn.</remarks>
        public void Return(Modifiers modifiers, bool repeat)
        {
            var from = Node;
            if (window.Dispatch(new KeyDownEvent(Key.Enter, modifiers, repeat)) || repeat || !from.IsAlive || window.Focused != from || Multiline || !IsEditor || Off)
            {
                return;
            }

            if (Store.EditorRef(from.Id).Traits.ReturnKey == ReturnKey.Next)
            {
                window._focus.MoveByTab(backward: false);
            }
            else
            {
                window.ClearFocus();
            }
        }

        public bool Can(TextClientCommand command)
        {
            if (!Node.IsAlive || !HasText || Off)
            {
                return false;
            }

            var (anchor, caret) = Selection;
            int length = Length;
            return command switch
            {
                TextClientCommand.SelectAll => Math.Abs(anchor - caret) < length && Command(EditCommand.SelectAll, run: false),
                TextClientCommand.SelectWord => anchor == caret && length > 0 && !Secret && Marked == null,
                TextClientCommand.Bold or TextClientCommand.Italic or TextClientCommand.Underline =>
                    anchor != caret && Kind == TextClientKind.Editable && Store.EditorRef(Node.Id).Rich != null,
                _ => Command(EditCommandOf(command), run: false),
            };
        }

        public void Do(TextClientCommand command)
        {
            if (Can(command))
            {
                window.HostEdit(Node, (this, command), static (store, id, s) => s.Item1.Run(store, id, s.command));
            }
        }

        void Run(UiStore store, int id, TextClientCommand command)
        {
            switch (command)
            {
                case TextClientCommand.SelectWord:
                    var text = store.ClientChars(id);
                    int at = store.ClientSelection(id).Caret;
                    var (start, end) = TextBoundaries.WordAt(text, at);
                    if (end == at && start == at - 1 && start > 0 && char.IsWhiteSpace(text[start]))
                    {
                        (start, end) = TextBoundaries.WordAt(text, start - 1);
                    }

                    store.ClientSelect(id, start, new TextSpot(end));
                    break;
                case TextClientCommand.Bold:
                    store.ToggleFormat(id, FormatFlags.Bold);
                    break;
                case TextClientCommand.Italic:
                    store.ToggleFormat(id, FormatFlags.Italic);
                    break;
                case TextClientCommand.Underline:
                    store.ToggleFormat(id, FormatFlags.Underline);
                    break;
                default:
                    Command(EditCommandOf(command), run: true);
                    break;
            }
        }

        static EditCommand EditCommandOf(TextClientCommand command) => command switch
        {
            TextClientCommand.Cut => EditCommand.Cut,
            TextClientCommand.Copy => EditCommand.Copy,
            TextClientCommand.Paste => EditCommand.Paste,
            TextClientCommand.Delete => EditCommand.Delete,
            TextClientCommand.Undo => EditCommand.Undo,
            TextClientCommand.Redo => EditCommand.Redo,
            _ => EditCommand.SelectAll,
        };

        bool Command(EditCommand command, bool run) => IsEditor
            ? Store.EditorCommand(Node.Id, command, window.Clipboard, run)
            : Store.SelectableCommand(Node.Id, command, window.Clipboard, run);

        public Bounds CaretAt(TextSpot at) => Node.IsAlive && HasText ? Store.ClientCaret(Node.Id, at) : default;

        public void Cover(int start, int end, List<Bounds> into)
        {
            if (Node.IsAlive && HasText)
            {
                Store.ClientCover(Node.Id, start, end, into);
            }
        }

        public TextSpot At(Point point) => Node.IsAlive && HasText ? Store.ClientSpotAt(Node.Id, point) : default;

        public (int Start, int End) LineAt(TextSpot at) => Node.IsAlive && HasText ? Store.ClientLine(Node.Id, at) : default;

        public TextSpot Below(TextSpot at, int lines) => Node.IsAlive && HasText ? Store.ClientBelow(Node.Id, at, lines) : default;

        public int Step(int index, int characters) => Node.IsAlive && HasText ? Store.ClientStep(Node.Id, index, characters) : 0;

        public bool RightToLeft(int index) => Node.IsAlive && HasText && Store.ClientRightToLeft(Node.Id);

        public void Ended()
        {
            if (!window._disposed && Node.IsAlive && window.Focused == Node)
            {
                window.ClearFocus();
            }
        }
    }
}
