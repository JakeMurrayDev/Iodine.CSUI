using System.Text;

namespace Iodine.CSUI;

/// <summary>Represents one key pressed with modifiers: <c>⌘S</c>, <c>Ctrl+Shift+P</c>, <c>Escape</c>.</summary>
/// <param name="Key">The key pressed.</param>
/// <param name="Modifiers">The modifier keys held with it.</param>
public readonly record struct Keystroke(Key Key, Modifiers Modifiers = Modifiers.None)
{
    /// <summary>Parses one keystroke: modifiers and a key joined by <c>-</c>.</summary>
    /// <remarks>
    /// Examples are <c>cmd-s</c>, <c>ctrl-shift-p</c>, <c>alt-left</c> and <c>escape</c>. <c>secondary</c> (or
    /// <c>mod</c>) is ⌘ on macOS and iOS and Ctrl elsewhere. A trailing <c>-</c> names the minus key: <c>ctrl--</c>.
    /// </remarks>
    /// <param name="text">The keystroke as text.</param>
    /// <returns>The keystroke.</returns>
    /// <exception cref="FormatException"><paramref name="text"/> names a modifier or key that doesn't exist.</exception>
    public static Keystroke Parse(string text)
    {
        var mods = Modifiers.None;
        var parts = text.Split('-');
        int last = parts.Length - 1;
        string keyName = parts[last];
        if (keyName.Length == 0 && last > 0 && parts[last - 1].Length == 0) { keyName = "minus"; last--; }
        for (int i = 0; i < last; i++)
        {
            mods |= parts[i].ToLowerInvariant() switch
            {
                "cmd" or "command" or "super" or "win" or "meta" => Modifiers.Super,
                "ctrl" or "control" => Modifiers.Control,
                "alt" or "option" or "opt" => Modifiers.Alt,
                "shift" => Modifiers.Shift,
                "secondary" or "mod" or "primary" => ModifierKeys.Primary,
                "" => Modifiers.None,
                var m => throw new FormatException($"Iodine: Unknown modifier '{m}' in '{text}'."),
            };
        }

        return new Keystroke(ParseKey(keyName, text), mods);
    }

    static Key ParseKey(string name, string text)
    {
        var n = name.ToLowerInvariant();
        if (n.Length == 1)
        {
            char c = n[0];
            if (c is >= 'a' and <= 'z')
            {
                return (Key)((int)Key.A + (c - 'a'));
            }

            if (c is >= '0' and <= '9')
            {
                return (Key)((int)Key.D0 + (c - '0'));
            }

            switch (c)
            {
                case '=': return Key.Equal;
                case '[': return Key.LeftBracket;
                case ']': return Key.RightBracket;
                case '\\': return Key.Backslash;
                case ';': return Key.Semicolon;
                case '\'': return Key.Apostrophe;
                case ',': return Key.Comma;
                case '.': return Key.Period;
                case '/': return Key.Slash;
                case '`': return Key.Grave;
            }
        }
        if (n.Length >= 2 && n[0] == 'f' && int.TryParse(n.AsSpan(1), out int f) && f is >= 1 and <= 12)
        {
            return (Key)((int)Key.F1 + (f - 1));
        }

        return n switch
        {
            "space" => Key.Space,
            "enter" or "return" => Key.Enter,
            "escape" or "esc" => Key.Escape,
            "tab" => Key.Tab,
            "backspace" => Key.Backspace,
            "delete" or "del" => Key.Delete,
            "insert" => Key.Insert,
            "left" => Key.Left,
            "right" => Key.Right,
            "up" => Key.Up,
            "down" => Key.Down,
            "home" => Key.Home,
            "end" => Key.End,
            "pageup" => Key.PageUp,
            "pagedown" => Key.PageDown,
            "minus" => Key.Minus,
            "equal" or "plus" => Key.Equal,
            _ => throw new FormatException($"Iodine: Unknown key '{name}' in '{text}'."),
        };
    }

    /// <inheritdoc />
    /// <remarks>The keystroke reads as the platform's menus show it: <c>⇧⌘P</c> on macOS and iOS, <c>Ctrl+Shift+P</c> elsewhere.</remarks>
    public override string ToString() => TextOn(PlatformConventions.RunningPlatform);

    /// <summary>The keystroke as a platform's menus show it.</summary>
    internal string TextOn(PlatformKind platform)
    {
        var sb = new StringBuilder();
        bool apple = platform.IsApple();
        string key = KeyLabel(Key, apple);
        if (apple)
        {
            if ((Modifiers & Modifiers.Control) != 0)
            {
                sb.Append('⌃');
            }

            if ((Modifiers & Modifiers.Alt) != 0)
            {
                sb.Append('⌥');
            }

            if ((Modifiers & Modifiers.Shift) != 0)
            {
                sb.Append('⇧');
            }

            if ((Modifiers & Modifiers.Super) != 0)
            {
                sb.Append('⌘');
            }

            return sb.Append(key).ToString();
        }
        if ((Modifiers & Modifiers.Control) != 0)
        {
            sb.Append("Ctrl+");
        }

        if ((Modifiers & Modifiers.Alt) != 0)
        {
            sb.Append("Alt+");
        }

        if ((Modifiers & Modifiers.Shift) != 0)
        {
            sb.Append("Shift+");
        }

        if ((Modifiers & Modifiers.Super) != 0)
        {
            sb.Append("Win+");
        }

        return sb.Append(key).ToString();
    }

    static string KeyLabel(Key k, bool apple) => k switch
    {
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "F" + (k - Key.F1 + 1),
        Key.Enter => apple ? "↩" : "Enter",
        Key.Escape => apple ? "⎋" : "Esc",
        Key.Backspace => apple ? "⌫" : "Backspace",
        Key.Delete => apple ? "⌦" : "Del",
        Key.Left => "←",
        Key.Right => "→",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Minus => "-",
        Key.Equal => "=",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Slash => "/",
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.LeftBracket => "[",
        Key.RightBracket => "]",
        Key.Backslash => "\\",
        Key.Grave => "`",
        _ => k.ToString(),
    };
}

/// <summary>
/// Represents a key binding: keystrokes (one, or a sequence such as <c>secondary-k secondary-s</c>) that dispatch an
/// action where a key context expression holds (see <see cref="Keymap"/>), or everywhere.
/// </summary>
public sealed class KeyBinding
{
    internal readonly Keystroke[] Keys;
    internal readonly KeyContextExpr? Context;
    internal readonly int ActionType;
    internal readonly int Order;
    internal readonly int Source;
    internal Keymap? Map;

    internal void Unbound() => Map?.Remove(this);

    internal KeyBinding(Keystroke[] keys, object? action, int actionType, KeyContextExpr? context, int order, int source = 0)
    {
        (Keys, Action, ActionType, Context, Order, Source) = (keys, action, actionType, context, order, source);
    }

    /// <summary>Gets the action the binding dispatches.</summary>
    /// <value>The action, or <see langword="null"/> for a binding that takes the keys away (<c>null</c> in a keymap file).</value>
    public object? Action { get; }

    /// <summary>Gets the binding's keystrokes.</summary>
    /// <value>The keystrokes, in order.</value>
    public IReadOnlyList<Keystroke> Keystrokes => Keys;

    /// <summary>Gets the key context expression the binding applies in, as written.</summary>
    /// <value>The expression, or <see langword="null"/> for a binding that applies everywhere.</value>
    public string? ContextName => Context?.Source;

    /// <inheritdoc />
    /// <remarks>The keystrokes read as the platform's menus show them, separated by spaces.</remarks>
    public override string ToString() => string.Join(" ", Keys);
}

/// <summary>Names of key contexts, as numbers so matching compares integers.</summary>
internal static class KeyContexts
{
    static readonly Dictionary<string, int> s_ids = new();
    static readonly List<string> s_names = [""];

    public static int Id(string name)
    {
        lock (s_ids)
        {
            if (s_ids.TryGetValue(name, out int id))
            {
                return id;
            }

            s_ids[name] = id = s_names.Count;
            s_names.Add(name);
            return id;
        }
    }

    public static string Name(int id)
    {
        lock (s_ids)
        {
            return s_names[id];
        }
    }
}

/// <summary>Represents which keystrokes dispatch which actions.</summary>
/// <remarks>
/// <para>An action is any object; a record with no members is the usual kind (<c>sealed record Save;</c>), and one
/// with members carries data (<c>record GoToLine(int Line)</c>).</para>
/// <para>A key press is matched against bindings whose context is on the focus path: the focused node and the
/// nodes holding it, those with <see cref="NodeExtensions.KeyContext(Node, string)"/>. A binding in a context nearer
/// the focus wins over one further out, which wins over a binding with no context; among equals, the one bound last
/// wins. The action then goes to the nearest handler for its type on the focus path. A binding whose action nobody
/// handles there lets the next one try, and a binding that takes the keys away, or none at all, lets the key go on to
/// the nodes' key handlers.</para>
/// </remarks>
public sealed partial class Keymap
{
    [ThreadStatic] static Keymap? t_default;

    /// <summary>Gets the keymap windows on this thread use unless given another.</summary>
    /// <value>The thread's default keymap, made on first use.</value>
    public static Keymap Default => t_default ??= new Keymap();

    readonly List<KeyBinding> _bindings = new();
    int _order;
    Signal<int>? _version;

    /// <summary>Initializes a new instance of the <see cref="Keymap"/> class.</summary>
    /// <remarks>The keymap starts with no bindings.</remarks>
    public Keymap()
    {
    }

    /// <summary>Gets the keymap's bindings.</summary>
    /// <value>The bindings, in the order bound.</value>
    public IReadOnlyList<KeyBinding> Bindings => _bindings;

    internal List<KeyBinding> List => _bindings;

    /// <summary>
    /// Binds <paramref name="keys"/> to <paramref name="action"/>, in nodes with key context
    /// <paramref name="context"/> and what they hold, or everywhere.
    /// </summary>
    /// <remarks>
    /// A binding made inside a component (a root function, a <c>Show</c> branch, a list row) belongs to it, as
    /// everything made there does, and goes with it. One made outside lasts until unbound.
    /// </remarks>
    /// <typeparam name="T">The type of the action, by which its handlers are found.</typeparam>
    /// <param name="keys">Keystrokes separated by spaces: <c>"secondary-s"</c>, or a sequence such as <c>"secondary-k secondary-s"</c>.</param>
    /// <param name="action">The action to dispatch.</param>
    /// <param name="context">A key context expression, such as <c>Editor &amp;&amp; mode == insert</c>, or <see langword="null"/> for everywhere.</param>
    /// <returns>This keymap, for chaining.</returns>
    /// <exception cref="FormatException"><paramref name="keys"/> names an unknown key or modifier, or <paramref name="context"/> isn't a valid expression.</exception>
    /// <exception cref="ArgumentException"><paramref name="keys"/> holds no keystroke.</exception>
    public Keymap Bind<T>(string keys, T action, string? context = null) where T : class
    {
        var binding = new KeyBinding(ParseKeys(keys), action, TypeKey<T>.Id, ParseContext(context), _order++);
        Add(binding);
        if (Graph.Current.CurrentOwner != 0)
        {
            binding.Map = this;
            Reactive.OnCleanup(binding, static b => ((KeyBinding)b).Unbound());
        }
        return this;
    }

    internal static Keystroke[] ParseKeys(string keys)
    {
        var strokes = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Keystroke.Parse).ToArray();
        if (strokes.Length == 0)
        {
            throw new ArgumentException("Iodine: A binding needs at least one keystroke.", nameof(keys));
        }

        return strokes;
    }

    internal static KeyContextExpr? ParseContext(string? context) =>
        string.IsNullOrWhiteSpace(context) ? null : KeyContextExpr.Parse(context);

    internal void Add(KeyBinding binding)
    {
        _bindings.Add(binding);
        Changed();
    }

    internal void Remove(KeyBinding binding)
    {
        if (_bindings.Remove(binding))
        {
            Changed();
        }
    }

    /// <summary>The bindings are others now, or a window takes another keymap: what shows one works it out again.</summary>
    internal void Changed()
    {
        if (_version is { } version)
        {
            version.Value = version.Peek() + 1;
        }
    }
    internal int NextOrder() => _order++;

    /// <summary>Removes every binding of <paramref name="keys"/> in <paramref name="context"/>.</summary>
    /// <param name="keys">Keystrokes separated by spaces, as <see cref="Bind{T}(string, T, string)"/> takes them.</param>
    /// <param name="context">The key context expression, as written when bound, or <see langword="null"/> for bindings that apply everywhere.</param>
    /// <returns>This keymap, for chaining.</returns>
    /// <exception cref="FormatException"><paramref name="keys"/> names an unknown key or modifier.</exception>
    /// <exception cref="ArgumentException"><paramref name="keys"/> holds no keystroke.</exception>
    public Keymap Unbind(string keys, string? context = null)
    {
        var strokes = ParseKeys(keys);
        string? ctx = string.IsNullOrWhiteSpace(context) ? null : context;
        if (_bindings.RemoveAll(b => b.Context?.Source == ctx && b.Keys.AsSpan().SequenceEqual(strokes)) > 0)
        {
            Changed();
        }

        return this;
    }

    /// <summary>Returns the binding to show for an action, as a menu item or a tooltip that names its keys does.</summary>
    /// <remarks>
    /// It is the newest that dispatches an action equal to <paramref name="action"/>, one that applies everywhere before
    /// one with a context. Keys a newer binding takes away (<c>null</c> in a keymap file) don't count. Reading it inside a
    /// computation subscribes the computation: it runs again as bindings come and go.
    /// </remarks>
    /// <param name="action">The action.</param>
    /// <returns>The binding, or <see langword="null"/> if no keys dispatch the action.</returns>
    public KeyBinding? BindingFor(object action)
    {
        _ = (_version ??= new Signal<int>(0)).Value;
        return Shown(action);
    }

    internal KeyBinding? Shown(object? action)
    {
        KeyBinding? best = null;
        for (int i = _bindings.Count - 1; i >= 0; i--)
        {
            var b = _bindings[i];
            if (b.Action is null || !Equals(b.Action, action) || TakenAway(i))
            {
                continue;
            }

            if (b.Context is null)
            {
                return b;
            }

            best ??= b;
        }

        return best;
    }

    bool TakenAway(int binding)
    {
        var b = _bindings[binding];
        for (int i = _bindings.Count - 1; i > binding; i--)
        {
            var newer = _bindings[i];
            if (newer.Action is null && newer.Context?.Source == b.Context?.Source && newer.Keys.AsSpan().SequenceEqual(b.Keys))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns the bindings that dispatch an action of type <typeparamref name="T"/>, newest first.</summary>
    /// <remarks>Use it for a menu's or a tooltip's shortcut label.</remarks>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <returns>The bindings, newest first.</returns>
    public IEnumerable<KeyBinding> BindingsFor<T>() where T : class
    {
        for (int i = _bindings.Count - 1; i >= 0; i--)
        {
            if (_bindings[i].ActionType == TypeKey<T>.Id)
            {
                yield return _bindings[i];
            }
        }
    }
}

/// <summary>A node's key context (names, and key=value pairs) and action handlers.</summary>
internal sealed class NodeActions
{
    (int Key, int Value)[] _context = [];
    int _contextCount;
    public readonly List<(int Type, Action<object> Invoke, Func<bool>? When)> Handlers = new(1);

    public bool HasContext => _contextCount > 0;

    public bool HasName(int name)
    {
        for (int i = 0; i < _contextCount; i++)
        {
            if (_context[i].Key == name && _context[i].Value == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The value set for <paramref name="key"/>, or 0 when none is.</summary>
    public int ValueOf(int key)
    {
        for (int i = 0; i < _contextCount; i++)
        {
            if (_context[i].Key == key && _context[i].Value != 0)
            {
                return _context[i].Value;
            }
        }

        return 0;
    }

    public void AddName(int name)
    {
        if (!HasName(name))
        {
            Append(name, 0);
        }
    }

    public void SetValue(int key, int value)
    {
        for (int i = 0; i < _contextCount; i++)
        {
            if (_context[i].Key == key && _context[i].Value != 0) { _context[i].Value = value; return; }
        }

        Append(key, value);
    }

    /// <summary>The context as an expression would test it: <c>Editor mode=insert</c>; empty when none.</summary>
    public string Describe()
    {
        var parts = new string[_contextCount];
        for (int i = 0; i < _contextCount; i++)
        {
            parts[i] = _context[i].Value == 0 ? KeyContexts.Name(_context[i].Key)
                : KeyContexts.Name(_context[i].Key) + "=" + KeyContexts.Name(_context[i].Value);
        }

        return string.Join(" ", parts);
    }

    void Append(int key, int value)
    {
        if (_contextCount == _context.Length)
        {
            Array.Resize(ref _context, Math.Max(2, _contextCount * 2));
        }

        _context[_contextCount++] = (key, value);
    }

    /// <summary>The handler for a type of action, of those that are on now.</summary>
    public Action<object>? Find(int type)
    {
        foreach (var (t, invoke, when) in Handlers)
        {
            if (t == type && (when is null || when()))
            {
                return invoke;
            }
        }

        return null;
    }
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, NodeActions> _actions = new();

    internal NodeActions ActionsRef(Node n)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Actions) != 0)
        {
            return _actions[id];
        }

        Ui[id].Flags |= UiFlags.Actions;
        return _actions[id] = new NodeActions();
    }

    internal NodeActions? ActionsOf(int id) => (Ui[id].Flags & UiFlags.Actions) != 0 ? _actions[id] : null;

    void FreeActions(int id) => _actions.Remove(id);
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Gives the node a key context name: bindings whose context expression names it apply while focus is in the
    /// node.
    /// </summary>
    /// <remarks>A node may have several names, and values (<see cref="KeyContext(Node, string, string)"/>).</remarks>
    /// <param name="node">The node.</param>
    /// <param name="name">The context name, such as <c>Editor</c>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node KeyContext(this Node node, string name)
    {
        node.Store.ActionsRef(node).AddName(KeyContexts.Id(name));
        return node;
    }

    /// <summary>Sets a key context value on the node, for expressions such as <c>mode == insert</c>.</summary>
    /// <param name="node">The node.</param>
    /// <param name="key">The context key, such as <c>mode</c>.</param>
    /// <param name="value">The value, such as <c>insert</c>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node KeyContext(this Node node, string key, string value)
    {
        node.Store.ActionsRef(node).SetValue(KeyContexts.Id(key), KeyContexts.Id(value));
        return node;
    }

    /// <summary>Binds a key context value to <paramref name="value"/>, so <c>mode == insert</c> holds while it returns <c>insert</c>.</summary>
    /// <param name="node">The node.</param>
    /// <param name="key">The context key, such as <c>mode</c>.</param>
    /// <param name="value">The function that returns the value; it runs again when the signals it reads change.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node KeyContext(this Node node, string key, Func<string> value)
    {
        int k = KeyContexts.Id(key);
        var actions = node.Store.ActionsRef(node);
        return node.Bind(value, (_, v) => actions.SetValue(k, KeyContexts.Id(v)));
    }

    /// <summary>
    /// Handles actions of type <typeparamref name="T"/> dispatched while focus is in this node (or from it), by a key
    /// binding or by <see cref="SignalWindow.DispatchAction{T}(T)"/>.
    /// </summary>
    /// <remarks>The nearest handler on the focus path runs.</remarks>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="handler">The handler, given the action.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node OnAction<T>(this Node node, Action<T> handler) where T : class
    {
        node.Store.ActionsRef(node).Handlers.Add((TypeKey<T>.Id, o => handler((T)o), null));
        return node;
    }

    /// <summary>
    /// Handles actions of type <typeparamref name="T"/> as <see cref="OnAction{T}(Node, Action{T})"/> does, but only while
    /// <paramref name="when"/> says so.
    /// </summary>
    /// <remarks>
    /// While it is off, an action goes on to the next handler outward, and <see cref="SignalWindow.CanDispatch{T}"/>, which a
    /// menu enables its items by, answers without it.
    /// </remarks>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="node">The node.</param>
    /// <param name="handler">The handler, given the action.</param>
    /// <param name="when">A function that says whether the handler is on, asked as an action comes by.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node OnAction<T>(this Node node, Action<T> handler, Func<bool> when) where T : class
    {
        node.Store.ActionsRef(node).Handlers.Add((TypeKey<T>.Id, o => handler((T)o), when));
        return node;
    }

    /// <summary>
    /// Has the node undo and redo an app's changes: by the keys of a text field (Primary+Z, with Shift to redo, and Ctrl+Y
    /// but on a Mac), and by the actions <see cref="Edit.Undo"/> and <see cref="Edit.Redo"/>, which a menu dispatches.
    /// </summary>
    /// <remarks>
    /// <para>It answers while focus is in the node, and for the node at the root of a window while nothing has focus. With nothing
    /// to undo it is as if it weren't there: the key goes on, and a menu's Undo is off.</para>
    /// <para>A focused text field that holds steps of its own, undone ones too, keeps the keys and the actions, so a key too
    /// many in it changes nothing elsewhere. A key binding for the same keys comes first.</para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="history">The changes it undoes and redoes.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Undoes(this Node node, ChangeHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        return node.OnAction<Edit.Undo>(_ => history.Undo(), () => history.CanUndo).OnAction<Edit.Redo>(_ => history.Redo(), () => history.CanRedo)
            .OnKeyDown(k => (k.Key, k.Modifiers) switch
            {
                (Key.Z, var m) when m == ModifierKeys.Primary => history.Undo(),
                (Key.Z, var m) when m == (ModifierKeys.Primary | Modifiers.Shift) => history.Redo(),
                (Key.Y, var m) when m == ModifierKeys.Primary && !ApplePlatforms.Running => history.Redo(),
                _ => false,
            });
    }

    /// <summary>Returns the binding to show for an action, from the keymap of the window a node is in.</summary>
    /// <param name="node">The node, such as the button whose tooltip names the keys. Before it is in a window, as while its part
    /// is built, the keymap is <see cref="Keymap.Default"/>.</param>
    /// <param name="action">The action.</param>
    /// <returns>The binding, or <see langword="null"/> if no keys dispatch the action.</returns>
    /// <remarks>It is read as a signal, as <see cref="Keymap.BindingFor"/> is. It follows the window taking another keymap too, and
    /// the node coming into a window.</remarks>
    public static KeyBinding? BindingFor(this Node node, object action) => node.Store.KeymapOf(node.Store.Check(node)).BindingFor(action);
}

public sealed partial class SignalWindow
{
    /// <summary>Gets or sets the bindings this window matches key presses against.</summary>
    /// <value>The keymap; <see cref="Iodine.CSUI.Keymap.Default"/> unless set.</value>
    public Keymap Keymap
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            var was = field;
            field = value;
            was.Changed();
        }
    } = Keymap.Default;

    /// <summary>Gets or sets how long a key sequence waits for its next keystroke.</summary>
    /// <value>The time after which a sequence typed in part lapses; one second by default.</value>
    public static TimeSpan SequenceTimeout { get; set; } = TimeSpan.FromSeconds(1);

    readonly List<(NodeActions Actions, int Depth)> _contextPath = new();
    readonly List<(KeyBinding Binding, int Depth)> _candidates = new();
    readonly List<Keystroke> _pending = new();
    long _pendingAt;

    /// <summary>Gets the keystrokes of a sequence typed so far, waiting for the rest.</summary>
    /// <value>The keystrokes typed, in order; empty while no sequence is waiting.</value>
    public IReadOnlyList<Keystroke> PendingKeystrokes => _pending;

    /// <summary>
    /// Dispatches <paramref name="action"/> from the focused node (or the root, with nothing focused) to the nearest
    /// handler for its type.
    /// </summary>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns><see langword="true"/> if a handler ran; otherwise, <see langword="false"/>.</returns>
    public bool DispatchAction<T>(T action) where T : class
    {
        using var _ = Reactive.BatchScope();
        return Deliver(TypeKey<T>.Id, action, Focused.IsAlive ? Focused : _root);
    }

    /// <summary>Returns whether an action of type <typeparamref name="T"/> would find a handler from the focused node now.</summary>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <returns><see langword="true"/> if a handler would run; otherwise, <see langword="false"/>.</returns>
    public bool CanDispatch<T>() where T : class => CanDispatch(TypeKey<T>.Id, default);

    /// <summary>Whether an action of the type with key <paramref name="type"/> would find a handler now, from a node, or from the focused one if none is given.</summary>
    internal bool CanDispatch(int type, Node from)
    {
        from = From(from);
        return EditTarget(type, from, run: false) || (!KeepsUndo(type, from) && FindHandler(type, from, out _) != null);
    }

    /// <summary>Whether the action is an undo or a redo that a text field keeps for itself, having steps of its own.</summary>
    bool KeepsUndo(int type, Node from) =>
        (type == TypeKey<Edit.Undo>.Id || type == TypeKey<Edit.Redo>.Id) && from.IsAlive && (_store.Ui[from.Id].Flags & UiFlags.Editor) != 0 && _store.HasUndoSteps(from.Id);

    /// <summary>
    /// An edit action dispatched from a focused text field, text area or selectable text, which handles it itself:
    /// whether it applies there, and with <paramref name="run"/>, done.
    /// </summary>
    bool EditTarget(int type, Node from, bool run)
    {
        int command = Array.IndexOf(EditActionTypes.Ids, type);
        if (command < 0 || !from.IsAlive || _store.IsDisabled(from.Id))
        {
            return false;
        }

        var flags = _store.Ui[from.Id].Flags;
        return (flags & UiFlags.Editor) != 0 ? _store.EditorCommand(from.Id, (EditCommand)command, Clipboard, run)
            : (flags & UiFlags.Selectable) != 0 && _store.SelectableCommand(from.Id, (EditCommand)command, Clipboard, run);
    }

    /// <summary>Dispatch an action whose type is known only by its key (a menu item's), from a node, or from the focused one if none is given.</summary>
    internal bool DispatchAction(int type, object action, Node from)
    {
        using var _ = Reactive.BatchScope();
        return Deliver(type, action, From(from));
    }

    /// <summary>The focused node where no other is given. One given that is gone stays: nothing hears what was meant for it.</summary>
    Node From(Node from) => from != default ? from : Focused.IsAlive ? Focused : _root;

    /// <summary>Dispatches <paramref name="action"/> from <paramref name="from"/> up to the root, to the nearest handler for its type.</summary>
    /// <remarks><paramref name="from"/> need not have focus.</remarks>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="from">The node to start looking for a handler at.</param>
    /// <param name="action">The action.</param>
    /// <returns><see langword="true"/> if a handler ran; otherwise, <see langword="false"/>.</returns>
    public bool DispatchAction<T>(Node from, T action) where T : class
    {
        using var _ = Reactive.BatchScope();
        return Deliver(TypeKey<T>.Id, action, from);
    }

    bool Deliver(int type, object action, Node from)
    {
        if (EditTarget(type, from, run: true))
        {
            return true;
        }

        if (KeepsUndo(type, from) || FindHandler(type, from, out var node) is not { } invoke)
        {
            return false;
        }

        _handlerNode = node;
        invoke(action);
        return true;
    }

    Action<object>? FindHandler(int type, Node from, out Node node)
    {
        var tree = _store.Tree;
        node = default;
        if (!from.IsAlive)
        {
            return null;
        }

        for (int id = from.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
        {
            if (_store.ActionsOf(id) is not { } actions || actions.Handlers.Count == 0 || _store.IsDisabled(id))
            {
                continue;
            }

            if (actions.Find(type) is { } invoke)
            {
                node = _store.NodeOf(id);
                return invoke;
            }
        }
        return null;
    }

    /// <summary>
    /// Match a key press against the keymap: complete a binding (and dispatch its action), wait for the rest of a
    /// sequence, or pass. Bindings are tried nearest context first, newest first among equals.
    /// </summary>
    bool MatchBindings(in KeyDownEvent k)
    {
        var bindings = Keymap.List;
        if (bindings.Count == 0 || k.Key.IsModifier())
        {
            return false;
        }

        if (_pending.Count > 0 && _dispatcher.Now - _pendingAt > Dispatcher.Ticks(SequenceTimeout))
        {
            _pending.Clear();
        }

        _contextPath.Clear();
        var tree = _store.Tree;
        var start = Focused.IsAlive ? Focused : _root;
        int depth = 0;
        for (int id = start.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
        {
            depth++;
        }

        for (int id = start.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
        {
            depth--;
            if (_store.ActionsOf(id) is { HasContext: true } a)
            {
                _contextPath.Add((a, depth));
            }
        }

        var stroke = new Keystroke(k.Key, k.Modifiers);
        int typed = _pending.Count + 1;
        bool prefix = false;
        _candidates.Clear();
        foreach (var b in bindings)
        {
            if (b.Keys.Length < typed)
            {
                continue;
            }

            bool match = b.Keys[typed - 1] == stroke;
            for (int i = 0; match && i < _pending.Count; i++)
            {
                match = b.Keys[i] == _pending[i];
            }

            if (!match)
            {
                continue;
            }

            int at = ContextDepth(b.Context);
            if (at < -1)
            {
                continue;
            }

            if (b.Keys.Length == typed)
            {
                _candidates.Add((b, at));
            }
            else
            {
                prefix = true;
            }
        }
        if (_candidates.Count > 0)
        {
            for (int i = 1; i < _candidates.Count; i++)
            {
                for (int j = i; j > 0 && ByPriority(_candidates[j - 1], _candidates[j]) > 0; j--)
                {
                    (_candidates[j - 1], _candidates[j]) = (_candidates[j], _candidates[j - 1]);
                }
            }

            foreach (var (b, _) in _candidates)
            {
                if (b.Action is null)
                {
                    break;
                }

                if (Deliver(b.ActionType, b.Action, start))
                {
                    _pending.Clear();
                    return true;
                }
            }
        }
        if (prefix)
        {
            _pending.Add(stroke);
            _pendingAt = _dispatcher.Now;
            return true;
        }
        bool wasPending = _pending.Count > 0;
        _pending.Clear();
        return wasPending && MatchBindings(k);
    }

    static int ByPriority((KeyBinding Binding, int Depth) a, (KeyBinding Binding, int Depth) b)
    {
        int c = b.Depth.CompareTo(a.Depth);
        return c != 0 ? c : b.Binding.Order.CompareTo(a.Binding.Order);
    }

    /// <summary>
    /// How deep the innermost level where the binding's context holds sits on the focus path: -1 for a binding
    /// with no context, below that when it holds nowhere.
    /// </summary>
    int ContextDepth(KeyContextExpr? context)
    {
        if (context is null)
        {
            return -1;
        }

        for (int level = 0; level < _contextPath.Count; level++)
        {
            if (context.MatchesAt(_contextPath, level))
            {
                return _contextPath[level].Depth;
            }
        }

        return -2;
    }
}
