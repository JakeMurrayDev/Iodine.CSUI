using System.Text;

namespace Iodine.Signals;

/// <summary>One key pressed with modifiers: <c>⌘S</c>, <c>Ctrl+Shift+P</c>, <c>Escape</c>.</summary>
public readonly record struct Keystroke(Key Key, Modifiers Modifiers = Modifiers.None)
{
    /// <summary>
    /// Parse one keystroke: modifiers and a key joined by <c>-</c>, such as <c>cmd-s</c>, <c>ctrl-shift-p</c>,
    /// <c>alt-left</c> or <c>escape</c>. <c>secondary</c> (or <c>mod</c>) is ⌘ on macOS and Ctrl elsewhere.
    /// </summary>
    public static Keystroke Parse(string text)
    {
        var mods = Modifiers.None;
        var parts = text.Split('-');
        // A trailing "-" names the minus key: "ctrl--".
        int last = parts.Length - 1;
        string keyName = parts[last];
        if (keyName.Length == 0 && last > 0 && parts[last - 1].Length == 0) { keyName = "minus"; last--; }
        for (int i = 0; i < last; i++)
            mods |= parts[i].ToLowerInvariant() switch
            {
                "cmd" or "command" or "super" or "win" or "meta" => Modifiers.Super,
                "ctrl" or "control" => Modifiers.Control,
                "alt" or "option" or "opt" => Modifiers.Alt,
                "shift" => Modifiers.Shift,
                "secondary" or "mod" or "primary" => ModifierKeys.Primary,
                "" => Modifiers.None,
                var m => throw new FormatException($"Unknown modifier '{m}' in '{text}'."),
            };
        return new Keystroke(ParseKey(keyName, text), mods);
    }

    static Key ParseKey(string name, string text)
    {
        var n = name.ToLowerInvariant();
        if (n.Length == 1)
        {
            char c = n[0];
            if (c is >= 'a' and <= 'z') return (Key)((int)Key.A + (c - 'a'));
            if (c is >= '0' and <= '9') return (Key)((int)Key.D0 + (c - '0'));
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
        if (n.Length >= 2 && n[0] == 'f' && int.TryParse(n.AsSpan(1), out int f) && f is >= 1 and <= 12) return (Key)((int)Key.F1 + (f - 1));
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
            _ => throw new FormatException($"Unknown key '{name}' in '{text}'."),
        };
    }

    /// <summary>As the platform's menus show it: <c>⇧⌘P</c> on macOS, <c>Ctrl+Shift+P</c> elsewhere.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        string key = KeyLabel(Key);
        if (OperatingSystem.IsMacOS())
        {
            if ((Modifiers & Modifiers.Control) != 0) sb.Append('⌃');
            if ((Modifiers & Modifiers.Alt) != 0) sb.Append('⌥');
            if ((Modifiers & Modifiers.Shift) != 0) sb.Append('⇧');
            if ((Modifiers & Modifiers.Super) != 0) sb.Append('⌘');
            return sb.Append(key).ToString();
        }
        if ((Modifiers & Modifiers.Control) != 0) sb.Append("Ctrl+");
        if ((Modifiers & Modifiers.Alt) != 0) sb.Append("Alt+");
        if ((Modifiers & Modifiers.Shift) != 0) sb.Append("Shift+");
        if ((Modifiers & Modifiers.Super) != 0) sb.Append("Win+");
        return sb.Append(key).ToString();
    }

    static string KeyLabel(Key k) => k switch
    {
        >= Key.A and <= Key.Z => ((char)('A' + (k - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F12 => "F" + (k - Key.F1 + 1),
        Key.Enter => OperatingSystem.IsMacOS() ? "↩" : "Enter",
        Key.Escape => OperatingSystem.IsMacOS() ? "⎋" : "Esc",
        Key.Backspace => OperatingSystem.IsMacOS() ? "⌫" : "Backspace",
        Key.Delete => OperatingSystem.IsMacOS() ? "⌦" : "Del",
        Key.Left => "←", Key.Right => "→", Key.Up => "↑", Key.Down => "↓",
        Key.Minus => "-", Key.Equal => "=", Key.Comma => ",", Key.Period => ".", Key.Slash => "/",
        Key.Semicolon => ";", Key.Apostrophe => "'", Key.LeftBracket => "[", Key.RightBracket => "]",
        Key.Backslash => "\\", Key.Grave => "`",
        _ => k.ToString(),
    };
}

/// <summary>A key binding: keystrokes (one, or a sequence such as <c>secondary-k secondary-s</c>) that dispatch an action in a key context.</summary>
public sealed class KeyBinding
{
    internal readonly Keystroke[] Keys;
    internal readonly int Context;      // 0: everywhere
    internal readonly int ActionType;
    internal readonly int Order;

    internal KeyBinding(Keystroke[] keys, object action, int actionType, int context, int order)
    {
        (Keys, Action, ActionType, Context, Order) = (keys, action, actionType, context, order);
    }

    /// <summary>The action the binding dispatches.</summary>
    public object Action { get; }
    /// <summary>The keystrokes, in order.</summary>
    public IReadOnlyList<Keystroke> Keystrokes => Keys;
    /// <summary>The key context it applies in, or null for everywhere.</summary>
    public string? ContextName => Context == 0 ? null : KeyContexts.Name(Context);

    /// <summary>The keystrokes as the platform's menus show them, separated by spaces.</summary>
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
            if (s_ids.TryGetValue(name, out int id)) return id;
            s_ids[name] = id = s_names.Count;
            s_names.Add(name);
            return id;
        }
    }

    public static string Name(int id)
    {
        lock (s_ids) return s_names[id];
    }
}

/// <summary>
/// Which keystrokes dispatch which actions. An action is any object; a record with no members is the usual
/// kind (<c>sealed record Save;</c>), and one with members carries data (<c>record GoToLine(int Line)</c>).
/// <para>A key press is matched against bindings whose context is on the focus path: the focused node and the
/// nodes holding it, those with <see cref="NodeExtensions.KeyContext"/>. A binding in a context nearer the focus
/// wins over one further out, which wins over a binding with no context; among equals, the one bound last wins.
/// The action then goes to the nearest handler for its type on the focus path. A binding whose action nobody
/// handles there lets the next one try, and with none the key goes on to the nodes' key handlers.</para>
/// </summary>
public sealed class Keymap
{
    [ThreadStatic] static Keymap? t_default;

    /// <summary>The keymap windows on this thread use unless given another.</summary>
    public static Keymap Default => t_default ??= new Keymap();

    readonly List<KeyBinding> _bindings = new();
    int _order;

    /// <summary>The bindings, in the order bound.</summary>
    public IReadOnlyList<KeyBinding> Bindings => _bindings;

    internal List<KeyBinding> List => _bindings;

    /// <summary>
    /// Bind <paramref name="keys"/> (keystrokes separated by spaces: <c>"secondary-s"</c>, <c>"secondary-k secondary-s"</c>) to
    /// <paramref name="action"/>, in nodes with key context <paramref name="context"/> and what they hold, or everywhere.
    /// </summary>
    public Keymap Bind<T>(string keys, T action, string? context = null) where T : class
    {
        var strokes = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Keystroke.Parse).ToArray();
        if (strokes.Length == 0) throw new ArgumentException("A binding needs at least one keystroke.", nameof(keys));
        _bindings.Add(new KeyBinding(strokes, action, TypeKey<T>.Id, context == null ? 0 : KeyContexts.Id(context), _order++));
        return this;
    }

    /// <summary>Remove every binding of <paramref name="keys"/> in <paramref name="context"/>.</summary>
    public Keymap Unbind(string keys, string? context = null)
    {
        var strokes = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Keystroke.Parse).ToArray();
        int ctx = context == null ? 0 : KeyContexts.Id(context);
        _bindings.RemoveAll(b => b.Context == ctx && b.Keys.AsSpan().SequenceEqual(strokes));
        return this;
    }

    /// <summary>The bindings that dispatch an action of type <typeparamref name="T"/>, newest first: for a menu's shortcut label.</summary>
    public IEnumerable<KeyBinding> BindingsFor<T>() where T : class
    {
        for (int i = _bindings.Count - 1; i >= 0; i--)
            if (_bindings[i].ActionType == TypeKey<T>.Id) yield return _bindings[i];
    }
}

/// <summary>A node's key context and action handlers.</summary>
internal sealed class NodeActions
{
    public int Context;
    public readonly List<(int Type, Action<object> Invoke)> Handlers = new(1);

    public Action<object>? Find(int type)
    {
        foreach (var (t, invoke) in Handlers)
            if (t == type) return invoke;
        return null;
    }
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, NodeActions> _actions = new();

    internal NodeActions ActionsRef(Node n)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.Actions) != 0) return _actions[id];
        Ui[id].Flags |= UiFlags.Actions;
        return _actions[id] = new NodeActions();
    }

    internal NodeActions? ActionsOf(int id) => (Ui[id].Flags & UiFlags.Actions) != 0 ? _actions[id] : null;

    void FreeActions(int id) => _actions.Remove(id);
}

public static partial class NodeExtensions
{
    /// <summary>Name the node's key context: bindings for that context apply while focus is in the node.</summary>
    public static Node KeyContext(this Node node, string context)
    {
        UiStore.Current.ActionsRef(node).Context = KeyContexts.Id(context);
        return node;
    }

    /// <summary>
    /// Handle actions of type <typeparamref name="T"/> dispatched while focus is in this node (or from it): by a key
    /// binding, or by <see cref="SignalWindow.DispatchAction{T}(T)"/>. The nearest handler on the focus path runs.
    /// </summary>
    public static Node OnAction<T>(this Node node, Action<T> handler) where T : class
    {
        UiStore.Current.ActionsRef(node).Handlers.Add((TypeKey<T>.Id, o => handler((T)o)));
        return node;
    }
}

public sealed partial class SignalWindow
{
    /// <summary>The bindings this window matches key presses against. <see cref="Keymap.Default"/> unless set.</summary>
    public Keymap Keymap { get; set; } = Keymap.Default;

    /// <summary>How long a key sequence waits for its next keystroke.</summary>
    public static TimeSpan SequenceTimeout { get; set; } = TimeSpan.FromSeconds(1);

    readonly List<(int Context, int Depth)> _contextPath = new();
    readonly List<KeyBinding> _candidates = new();
    readonly List<Keystroke> _pending = new();
    long _pendingAt;

    /// <summary>The keystrokes of a sequence typed so far, waiting for the rest.</summary>
    public IReadOnlyList<Keystroke> PendingKeystrokes => _pending;

    /// <summary>
    /// Dispatch <paramref name="action"/> from the focused node (or the root, with nothing focused) to the
    /// nearest handler for its type. Returns whether one ran.
    /// </summary>
    public bool DispatchAction<T>(T action) where T : class
    {
        using var _ = Reactive.BatchScope();
        return Deliver(TypeKey<T>.Id, action, Focused.IsAlive ? Focused : _root);
    }

    /// <summary>Whether an action of type <typeparamref name="T"/> would find a handler from the focused node now.</summary>
    public bool CanDispatch<T>() where T : class => FindHandler(TypeKey<T>.Id, Focused.IsAlive ? Focused : _root, out _) != null;

    /// <summary>Dispatch from <paramref name="from"/> up to the root (it need not have focus).</summary>
    public bool DispatchAction<T>(Node from, T action) where T : class
    {
        using var _ = Reactive.BatchScope();
        return Deliver(TypeKey<T>.Id, action, from);
    }

    bool Deliver(int type, object action, Node from)
    {
        if (FindHandler(type, from, out var node) is not { } invoke) return false;
        _handlerNode = node;
        invoke(action);
        return true;
    }

    Action<object>? FindHandler(int type, Node from, out Node node)
    {
        var tree = _store.Tree;
        node = default;
        if (!from.IsAlive) return null;
        for (int id = from.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
        {
            if (_store.ActionsOf(id) is not { } actions || actions.Handlers.Count == 0 || _store.IsDisabled(id)) continue;
            if (actions.Find(type) is { } invoke)
            {
                node = new Node(id, tree.Generation(id));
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
        var bindings = Keymap.List;   // a List, so the loop below makes no enumerator object
        if (bindings.Count == 0 || k.Key.IsModifier()) return false;
        if (_pending.Count > 0 && _dispatcher.Now - _pendingAt > Dispatcher.Ticks(SequenceTimeout)) _pending.Clear();

        // The key contexts on the focus path, innermost first, with their depth from the root.
        _contextPath.Clear();
        var tree = _store.Tree;
        var start = Focused.IsAlive ? Focused : _root;
        int depth = 0;
        for (int id = start.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id)) depth++;
        for (int id = start.Id; id != 0; id = id == _root.Id ? 0 : tree.Parent(id))
        {
            depth--;
            if (_store.ActionsOf(id) is { Context: > 0 } a) _contextPath.Add((a.Context, depth));
        }

        var stroke = new Keystroke(k.Key, k.Modifiers);
        int typed = _pending.Count + 1;
        bool prefix = false;
        _candidates.Clear();
        foreach (var b in bindings)
        {
            if (b.Keys.Length < typed || ContextDepth(b.Context) < -1) continue;
            bool match = b.Keys[typed - 1] == stroke;
            for (int i = 0; match && i < _pending.Count; i++) match = b.Keys[i] == _pending[i];
            if (!match) continue;
            if (b.Keys.Length == typed) _candidates.Add(b);
            else prefix = true;
        }
        if (_candidates.Count > 0)
        {
            // Insertion sort: there are seldom more than two, and it allocates nothing.
            for (int i = 1; i < _candidates.Count; i++)
                for (int j = i; j > 0 && ByPriority(_candidates[j - 1], _candidates[j]) > 0; j--)
                    (_candidates[j - 1], _candidates[j]) = (_candidates[j], _candidates[j - 1]);
            foreach (var b in _candidates)
                if (Deliver(b.ActionType, b.Action, start))
                {
                    _pending.Clear();
                    return true;
                }
        }
        if (prefix)
        {
            // The start of a longer binding: wait for the next keystroke.
            _pending.Add(stroke);
            _pendingAt = _dispatcher.Now;
            return true;
        }
        bool wasPending = _pending.Count > 0;
        _pending.Clear();
        // A sequence broken off: try the key on its own.
        return wasPending && MatchBindings(k);
    }

    int ByPriority(KeyBinding a, KeyBinding b)
    {
        int c = ContextDepth(b.Context).CompareTo(ContextDepth(a.Context));
        return c != 0 ? c : b.Order.CompareTo(a.Order);
    }

    /// <summary>How deep the binding's context sits on the focus path: -1 for no context, below that if absent.</summary>
    int ContextDepth(int context)
    {
        if (context == 0) return -1;
        foreach (var (c, d) in _contextPath)
            if (c == context) return d;
        return -2;
    }
}
