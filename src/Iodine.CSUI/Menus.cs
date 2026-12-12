using System.Text;

namespace Iodine.CSUI;

/// <summary>What the OS does itself for an item of the app's menus: the standard items each platform has.</summary>
public enum MenuRole : byte
{
    None,
    /// <summary>macOS: the standard About panel, with the app's name, icon and version.</summary>
    About,
    /// <summary>macOS: Hide the app (⌘H).</summary>
    Hide,
    /// <summary>macOS: Hide Others (⌥⌘H).</summary>
    HideOthers,
    /// <summary>macOS: Show All.</summary>
    ShowAll,
    /// <summary>macOS: the Services submenu, filled by the system.</summary>
    Services,
    /// <summary>Quit the app (⌘Q on macOS, Alt+F4 shown elsewhere): the platform loop gets a quit request.</summary>
    Quit,
    /// <summary>Minimize the window (⌘M on macOS).</summary>
    Minimize,
    /// <summary>Zoom the window (macOS), or maximize and restore it.</summary>
    Zoom,
    /// <summary>Enter or leave full screen (⌃⌘F on macOS).</summary>
    FullScreen,
    /// <summary>macOS: bring all the app's windows to the front.</summary>
    BringAllToFront,
}

/// <summary>
/// One entry of a <see cref="NativeMenu"/>: an item that dispatches an action, one that presses keys, a submenu, a
/// separator, or an item the OS provides (<see cref="MenuRole"/>).
/// </summary>
/// <remarks>
/// An action item's shortcut is the window's key binding for the same action, so the menu always shows what the
/// keymap does; it is enabled while the action would find a handler from the focused node. Enabled, checked and
/// label functions are read as the menu opens (and by the tray, as the signals they read change).
/// </remarks>
public sealed class NativeMenuItem
{
    internal enum ItemKind : byte { Action, Press, Run, Submenu, Separator, Role }

    internal readonly ItemKind Kind;
    internal readonly string Text;
    internal readonly object? ActionValue;
    internal readonly int ActionType;
    internal readonly Keystroke[]? Presses;
    internal readonly NativeMenu? Submenu;
    internal readonly MenuRole Role;
    internal readonly Action? RunAction;
    internal Func<bool>? EnabledWhen, CheckedWhen;
    internal Func<string>? LabelOf;
    internal Keystroke[]? ShortcutKeys;

    NativeMenuItem(ItemKind kind, string text, object? action = null, int actionType = 0, Keystroke[]? presses = null, NativeMenu? submenu = null,
        MenuRole role = MenuRole.None, Action? run = null)
    {
        Kind = kind; Text = text; ActionValue = action; ActionType = actionType; Presses = presses; Submenu = submenu; Role = role; RunAction = run;
    }

    /// <summary>An item that dispatches <paramref name="action"/> from the focused node, as its key binding would.</summary>
    public static NativeMenuItem For<T>(string label, T action) where T : class => new(ItemKind.Action, label, action, TypeKey<T>.Id);

    /// <summary>
    /// An item that presses <paramref name="keys"/> in the window (<c>"secondary-c"</c>), for what the framework does by
    /// key rather than by action, such as a text field's Copy and Paste.
    /// </summary>
    public static NativeMenuItem Press(string label, string keys) => new(ItemKind.Press, label, presses: Keymap.ParseKeys(keys));

    /// <summary>An item that runs <paramref name="run"/>: for what belongs to no window, such as a tray's Show and Quit.</summary>
    public static NativeMenuItem Run(string label, Action run) => new(ItemKind.Run, label, run: run);

    /// <summary>A submenu.</summary>
    public static NativeMenuItem Of(NativeMenu submenu) => new(ItemKind.Submenu, submenu.Title, submenu: submenu);

    /// <summary>A line between groups of items.</summary>
    public static NativeMenuItem Separator() => new(ItemKind.Separator, "");

    /// <summary>An item the OS provides; on a platform without it, the item is left out.</summary>
    public static NativeMenuItem Standard(MenuRole role, string? label = null) => new(ItemKind.Role, label ?? DefaultLabel(role), role: role);

    /// <summary>Enabled while <paramref name="when"/> is true, instead of while the action finds a handler.</summary>
    public NativeMenuItem Enabled(Func<bool> when) { EnabledWhen = when; return this; }

    /// <summary>Shown with a check mark while <paramref name="when"/> is true.</summary>
    public NativeMenuItem Checked(Func<bool> when) { CheckedWhen = when; return this; }

    /// <summary>A label read as the menu opens.</summary>
    public NativeMenuItem Label(Func<string> label) { LabelOf = label; return this; }

    /// <summary>
    /// Show <paramref name="keys"/> instead of the key binding found for the action. On macOS the menu takes these keys
    /// itself; on Windows they are shown only, so bind them in the window's keymap as well for them to act everywhere.
    /// </summary>
    public NativeMenuItem Shortcut(string keys) { ShortcutKeys = Keymap.ParseKeys(keys); return this; }

    static string DefaultLabel(MenuRole role) => role switch
    {
        MenuRole.About => "About",
        MenuRole.Hide => "Hide",
        MenuRole.HideOthers => "Hide Others",
        MenuRole.ShowAll => "Show All",
        MenuRole.Services => "Services",
        MenuRole.Quit => OperatingSystem.IsMacOS() ? "Quit" : "Exit",
        MenuRole.Minimize => "Minimize",
        MenuRole.Zoom => OperatingSystem.IsMacOS() ? "Zoom" : "Maximize",
        MenuRole.FullScreen => OperatingSystem.IsMacOS() ? "Enter Full Screen" : "Full Screen",
        MenuRole.BringAllToFront => "Bring All to Front",
        _ => "",
    };

    /// <summary>Whether this platform has the item: roles only macOS has are left out elsewhere.</summary>
    internal bool OnThisPlatform => Kind != ItemKind.Role || OperatingSystem.IsMacOS()
        || Role is MenuRole.Quit or MenuRole.Minimize or MenuRole.Zoom or MenuRole.FullScreen;

    /// <summary>
    /// The keystrokes the item shows: those set with <see cref="Shortcut"/>, a press item's own, the platform's for a
    /// standard item, or the newest binding in <paramref name="keymap"/> for an equal action, one valid everywhere
    /// first.
    /// </summary>
    internal Keystroke[]? ShortcutIn(Keymap keymap)
    {
        if (ShortcutKeys != null)
        {
            return ShortcutKeys;
        }

        switch (Kind)
        {
            case ItemKind.Press: return Presses;
            case ItemKind.Role: return RoleShortcut(Role);
            case ItemKind.Action:
                KeyBinding? best = null;
                var list = keymap.List;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var b = list[i];
                    if (b.ActionType != ActionType || !Equals(b.Action, ActionValue))
                    {
                        continue;
                    }

                    if (b.Context == null)
                    {
                        return b.Keys;   // the newest one valid everywhere
                    }

                    best ??= b;
                }
                return best?.Keys;
            default: return null;
        }
    }

    static Keystroke[]? RoleShortcut(MenuRole role) => role switch
    {
        MenuRole.Quit => [OperatingSystem.IsMacOS() ? new Keystroke(Key.Q, Modifiers.Super) : new Keystroke(Key.F4, Modifiers.Alt)],
        MenuRole.Hide => [new Keystroke(Key.H, Modifiers.Super)],
        MenuRole.HideOthers => [new Keystroke(Key.H, Modifiers.Super | Modifiers.Alt)],
        MenuRole.Minimize when OperatingSystem.IsMacOS() => [new Keystroke(Key.M, Modifiers.Super)],
        MenuRole.FullScreen when OperatingSystem.IsMacOS() => [new Keystroke(Key.F, Modifiers.Super | Modifiers.Control)],
        _ => null,
    };

    /// <summary>The item's state in <paramref name="window"/> now, as the menu shows it when it opens.</summary>
    internal (bool Enabled, bool Checked, string Label) StateIn(SignalWindow? window)
    {
        bool enabled = EnabledWhen != null ? EnabledWhen() : Kind switch
        {
            ItemKind.Action => window != null && window.CanDispatch(ActionType),
            ItemKind.Press => window != null,
            _ => true,
        };
        return (enabled, CheckedWhen?.Invoke() ?? false, LabelOf?.Invoke() ?? Text);
    }

    /// <summary>
    /// Do what the item does in <paramref name="window"/>: dispatch its action, or press its keys as if typed. Returns
    /// whether something took it. Standard items are the platform's to do.
    /// </summary>
    internal bool Invoke(SignalWindow? window)
    {
        switch (Kind)
        {
            case ItemKind.Action:
                if (window == null || EnabledWhen != null && !EnabledWhen())
                {
                    return false;
                }

                return window.DispatchAction(ActionType, ActionValue!);
            case ItemKind.Run:
                if (EnabledWhen != null && !EnabledWhen())
                {
                    return false;
                }

                RunAction!();
                return true;
            case ItemKind.Press:
                if (window == null)
                {
                    return false;
                }

                bool taken = false;
                foreach (var k in Presses!)
                {
                    taken |= window.Dispatch(new KeyDownEvent(k.Key, k.Modifiers));
                    window.Dispatch(new KeyUpEvent(k.Key, k.Modifiers));
                }
                return taken;
            default:
                return false;
        }
    }

    /// <summary>
    /// Whether the keymap does what the item does when its keys are pressed: a press item's keys, or an action item's
    /// binding found in the keymap. Such a key equivalent is delivered as a key press; any other the menu runs itself.
    /// </summary>
    internal bool KeymapOwnsShortcut => Kind == ItemKind.Press || Kind == ItemKind.Action && ShortcutKeys == null;

    /// <summary>The label with its shortcut after a tab, as Windows menus show it: <c>Save\tCtrl+S</c>.</summary>
    internal string LabelWithShortcut(string label, Keymap keymap)
    {
        if (ShortcutIn(keymap) is not { Length: > 0 } keys)
        {
            return label;
        }

        var sb = new StringBuilder(label).Append('\t');
        for (int i = 0; i < keys.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(keys[i].ToString());
        }
        return sb.ToString();
    }
}

/// <summary>A titled list of <see cref="NativeMenuItem"/>s: a menu of the menu bar, a submenu, or the tray's menu.</summary>
public sealed class NativeMenu(string title, params NativeMenuItem[] items)
{
    public string Title { get; } = title;
    public IReadOnlyList<NativeMenuItem> Items { get; } = items;
}

/// <summary>
/// The menus across the top of the screen (macOS) or of the window (Windows), set with
/// <see cref="SignalWindow.MenuBar"/>. Each item acts on the window whose bar it is; on macOS the bar shown is the
/// one of the active window that has one.
/// </summary>
public sealed class NativeMenuBar(params NativeMenu[] menus)
{
    public IReadOnlyList<NativeMenu> Menus { get; } = menus;

    /// <summary>
    /// The application menu: About, the app's own items, then (on macOS) Services, Hide, Hide Others and Show All,
    /// and Quit. macOS shows it under the app's name whatever its title; elsewhere it is titled
    /// <paramref name="appName"/>.
    /// </summary>
    public static NativeMenu App(string appName, params NativeMenuItem[] items)
    {
        var all = new List<NativeMenuItem> { NativeMenuItem.Standard(MenuRole.About, "About " + appName) };
        if (items.Length > 0) { all.Add(NativeMenuItem.Separator()); all.AddRange(items); }
        all.Add(NativeMenuItem.Separator());
        all.Add(NativeMenuItem.Standard(MenuRole.Services));
        all.Add(NativeMenuItem.Separator());
        all.Add(NativeMenuItem.Standard(MenuRole.Hide, "Hide " + appName));
        all.Add(NativeMenuItem.Standard(MenuRole.HideOthers));
        all.Add(NativeMenuItem.Standard(MenuRole.ShowAll));
        all.Add(NativeMenuItem.Separator());
        all.Add(NativeMenuItem.Standard(MenuRole.Quit, (OperatingSystem.IsMacOS() ? "Quit " : "Exit ") + appName));
        return new NativeMenu(appName, [.. all]);
    }

    /// <summary>Undo, Redo, Cut, Copy, Paste and Select All, pressing the keys the text fields take.</summary>
    public static NativeMenu Edit(string title = "Edit") => new(title,
        NativeMenuItem.Press("Undo", "secondary-z"),
        NativeMenuItem.Press("Redo", OperatingSystem.IsMacOS() ? "secondary-shift-z" : "secondary-y"),
        NativeMenuItem.Separator(),
        NativeMenuItem.Press("Cut", "secondary-x"),
        NativeMenuItem.Press("Copy", "secondary-c"),
        NativeMenuItem.Press("Paste", "secondary-v"),
        NativeMenuItem.Press("Select All", "secondary-a"));

    /// <summary>Minimize, Zoom and Full Screen, and on macOS the list of the app's windows.</summary>
    public static NativeMenu Window(string title = "Window") => new(title,
        NativeMenuItem.Standard(MenuRole.Minimize),
        NativeMenuItem.Standard(MenuRole.Zoom),
        NativeMenuItem.Standard(MenuRole.FullScreen),
        NativeMenuItem.Separator(),
        NativeMenuItem.Standard(MenuRole.BringAllToFront));

    /// <summary>The items of every menu, submenus included, in order: what the native menus number.</summary>
    internal List<NativeMenuItem> Flatten()
    {
        var all = new List<NativeMenuItem>();
        foreach (var m in Menus)
        {
            Add(m);
        }

        return all;

        void Add(NativeMenu m)
        {
            foreach (var item in m.Items)
            {
                all.Add(item);
                if (item.Submenu != null)
                {
                    Add(item.Submenu);
                }
            }
        }
    }
}
