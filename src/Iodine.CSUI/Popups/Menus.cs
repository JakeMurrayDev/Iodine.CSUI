using System.Text;

namespace Iodine.CSUI;

/// <summary>Specifies what the OS does itself for an item of the app's menus: the standard items each platform has.</summary>
public enum MenuRole : byte
{
    /// <summary>Specifies no standard item: the app's own.</summary>
    None,
    /// <summary>Specifies the standard About panel, with the app's name, icon and version (macOS).</summary>
    About,
    /// <summary>Specifies Hide, which hides the app (⌘H; macOS).</summary>
    Hide,
    /// <summary>Specifies Hide Others (⌥⌘H; macOS).</summary>
    HideOthers,
    /// <summary>Specifies Show All (macOS).</summary>
    ShowAll,
    /// <summary>Specifies the Services submenu, filled by the system (macOS).</summary>
    Services,
    /// <summary>Specifies Quit, which asks to quit (⌘Q on macOS, Alt+F4 shown elsewhere): see <see cref="Platform.QuitRequested"/>.</summary>
    Quit,
    /// <summary>Specifies Minimize, which minimizes the window (⌘M on macOS).</summary>
    Minimize,
    /// <summary>Specifies Zoom, which zooms the window (macOS), or maximizes and restores it.</summary>
    Zoom,
    /// <summary>Specifies Full Screen, which enters or leaves full screen (⌃⌘F on macOS).</summary>
    FullScreen,
    /// <summary>Specifies Bring All to Front, which brings all the app's windows to the front (macOS).</summary>
    BringAllToFront,
}

/// <summary>
/// Represents one entry of a <see cref="NativeMenu"/>: an item that dispatches an action, one that presses keys, a
/// submenu, a separator, or an item the OS provides (<see cref="MenuRole"/>).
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
    internal readonly Func<NativeMenu?>? MakeSubmenu;
    internal readonly MenuRole Role;
    internal readonly Action? RunAction;
    internal Func<bool>? EnabledWhen, CheckedWhen;
    internal Func<string>? LabelOf;
    internal Keystroke[]? ShortcutKeys;
    internal string? SymbolName;
    internal bool IsDestructive;

    NativeMenuItem(ItemKind kind, string text, object? action = null, int actionType = 0, Keystroke[]? presses = null, NativeMenu? submenu = null,
        MenuRole role = MenuRole.None, Action? run = null, Func<NativeMenu?>? makeSubmenu = null)
    {
        Kind = kind; Text = text; ActionValue = action; ActionType = actionType; Presses = presses; Submenu = submenu; Role = role; RunAction = run;
        MakeSubmenu = makeSubmenu;
    }

    /// <summary>Makes an item that dispatches <paramref name="action"/> from the focused node, as its key binding would.</summary>
    /// <typeparam name="T">The type of the action.</typeparam>
    /// <param name="label">The item's label.</param>
    /// <param name="action">The action to dispatch.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem For<T>(string label, T action) where T : class => new(ItemKind.Action, label, action, TypeKey<T>.Id);

    /// <summary>Makes an item that presses <paramref name="keys"/> in the window.</summary>
    /// <remarks>It is for what the framework does by key rather than by action, such as a text field's Copy and Paste.</remarks>
    /// <param name="label">The item's label.</param>
    /// <param name="keys">The keys to press, as a keymap writes them: <c>"secondary-c"</c>.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem Press(string label, string keys) => new(ItemKind.Press, label, presses: Keymap.ParseKeys(keys));

    /// <summary>An item that presses keys, enabled while an action of type <typeparamref name="T"/> would find a handler: the Edit menu's.</summary>
    internal static NativeMenuItem PressFor<T>(string label, string keys) where T : class =>
        new(ItemKind.Press, label, actionType: TypeKey<T>.Id, presses: Keymap.ParseKeys(keys));

    /// <summary>Makes an item that runs <paramref name="run"/>, for what belongs to no window, such as a tray's Show and Quit.</summary>
    /// <param name="label">The item's label.</param>
    /// <param name="run">The function to run.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem Run(string label, Action run) => new(ItemKind.Run, label, run: run);

    /// <summary>Makes an item that opens a submenu.</summary>
    /// <param name="submenu">The submenu, whose title labels the item.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem Of(NativeMenu submenu) => new(ItemKind.Submenu, submenu.Title, submenu: submenu);

    /// <summary>Makes an item that opens a submenu made each time it opens, for one whose items change: an app's "Open Recent".</summary>
    /// <remarks>
    /// <para>In the menu bar and in a menu the app draws, <paramref name="submenu"/> is called as the submenu opens, and in a node's native
    /// menu (<see cref="NodeExtensions.NativeContextMenu(Node, Func{NativeMenu})"/>) as that menu opens. A tray's menu opens without
    /// telling the app, so there it is read as a signal: it is called at once, and again when a signal it reads changes.</para>
    /// <para>The keys its items show are those of the window's keymap, which act whether or not the submenu has been opened. Keys set with
    /// <see cref="Shortcut"/> are only shown, on macOS too, where they act while the submenu is open and not otherwise.</para>
    /// </remarks>
    /// <param name="title">The title, which labels the item.</param>
    /// <param name="submenu">Makes the submenu, whose own title isn't shown, or gives <see langword="null"/> for an empty one.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem Of(string title, Func<NativeMenu?> submenu)
    {
        ArgumentNullException.ThrowIfNull(submenu);
        return new(ItemKind.Submenu, title, makeSubmenu: submenu);
    }

    /// <summary>Makes a line between groups of items.</summary>
    /// <returns>The separator.</returns>
    public static NativeMenuItem Separator() => new(ItemKind.Separator, "");

    /// <summary>Makes an item the OS provides; on a platform without it, the item is left out.</summary>
    /// <param name="role">The standard item.</param>
    /// <param name="label">The item's label, or <see langword="null"/> for the platform's usual one.</param>
    /// <returns>The item.</returns>
    public static NativeMenuItem Standard(MenuRole role, string? label = null) => new(ItemKind.Role, label ?? DefaultLabel(role), role: role);

    /// <summary>Makes the item enabled while <paramref name="when"/> returns <see langword="true"/>, instead of while the action finds a handler.</summary>
    /// <param name="when">The function read as the menu opens.</param>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Enabled(Func<bool> when) { EnabledWhen = when; return this; }

    /// <summary>Shows the item with a check mark while <paramref name="when"/> returns <see langword="true"/>.</summary>
    /// <param name="when">The function read as the menu opens.</param>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Checked(Func<bool> when) { CheckedWhen = when; return this; }

    /// <summary>Gives the item a label read as the menu opens.</summary>
    /// <param name="label">The function that returns the label.</param>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Label(Func<string> label) { LabelOf = label; return this; }

    /// <summary>Shows <paramref name="keys"/> instead of the key binding found for the action.</summary>
    /// <remarks>
    /// On macOS the menu takes these keys itself; on Windows they are shown only, so bind them in the window's keymap
    /// as well for them to act everywhere.
    /// </remarks>
    /// <param name="keys">The keys, as a keymap writes them: <c>"secondary-s"</c>.</param>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Shortcut(string keys) { ShortcutKeys = Keymap.ParseKeys(keys); return this; }

    /// <summary>Shows one of Apple's SF Symbols beside the label in a node's own menu, on iOS and macOS.</summary>
    /// <remarks>Windows, the menu bar and a tray's menu show the label alone, as does a system that has no symbol by that name.</remarks>
    /// <param name="name">The symbol's name: <c>"square.and.arrow.up"</c>.</param>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Symbol(string name) { SymbolName = name; return this; }

    /// <summary>Marks the item as one that deletes something or can't be undone: iOS shows it in red.</summary>
    /// <returns>This item, for chaining.</returns>
    public NativeMenuItem Destructive() { IsDestructive = true; return this; }

    static string DefaultLabel(MenuRole role) => role switch
    {
        MenuRole.About => "About",
        MenuRole.Hide => "Hide",
        MenuRole.HideOthers => "Hide Others",
        MenuRole.ShowAll => "Show All",
        MenuRole.Services => "Services",
        MenuRole.Quit => ApplePlatforms.Running ? "Quit" : "Exit",
        MenuRole.Minimize => "Minimize",
        MenuRole.Zoom => ApplePlatforms.Running ? "Zoom" : "Maximize",
        MenuRole.FullScreen => ApplePlatforms.Running ? "Enter Full Screen" : "Full Screen",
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
    internal Keystroke[]? ShortcutIn(Keymap keymap) => OwnKeys ?? (Kind == ItemKind.Action ? keymap.Shown(ActionValue)?.Keys : null);

    /// <summary>The keystrokes the item shows whatever the keymap has: those set for it, those it presses, or the platform's for a standard item.</summary>
    internal Keystroke[]? OwnKeys => ShortcutKeys ?? Presses ?? (Kind == ItemKind.Role ? RoleShortcut(Role) : null);

    static Keystroke[]? RoleShortcut(MenuRole role) => role switch
    {
        MenuRole.Quit => [ApplePlatforms.Running ? new Keystroke(Key.Q, Modifiers.Super) : new Keystroke(Key.F4, Modifiers.Alt)],
        MenuRole.Hide => [new Keystroke(Key.H, Modifiers.Super)],
        MenuRole.HideOthers => [new Keystroke(Key.H, Modifiers.Super | Modifiers.Alt)],
        MenuRole.Minimize when ApplePlatforms.Running => [new Keystroke(Key.M, Modifiers.Super)],
        MenuRole.FullScreen when ApplePlatforms.Running => [new Keystroke(Key.F, Modifiers.Super | Modifiers.Control)],
        _ => null,
    };

    /// <summary>The submenu the item opens now: the one it was given, or one made for this opening.</summary>
    internal NativeMenu? SubmenuNow() => MakeSubmenu != null ? MakeSubmenu() : Submenu;

    /// <summary>
    /// The item's state in <paramref name="window"/> now, as the menu shows it when it opens. A node's own menu acts
    /// <paramref name="from"/> it, any other from the focused node.
    /// </summary>
    internal (bool Enabled, bool Checked, string Label) StateIn(SignalWindow? window, Node from = default) =>
        (EnabledIn(window, from, default), CheckedWhen?.Invoke() ?? false, LabelOf?.Invoke() ?? Text);

    /// <summary>Whether the item can be chosen now: an action dispatched <paramref name="from"/> a node, or keys pressed in the one <paramref name="focused"/>.</summary>
    internal bool EnabledIn(SignalWindow? window, Node from, Node focused) => EnabledWhen != null ? EnabledWhen() : Kind switch
    {
        ItemKind.Action => window != null && window.CanDispatch(ActionType, from),
        ItemKind.Press => window != null && (ActionType == 0 || window.CanDispatch(ActionType, focused)),
        _ => true,
    };

    /// <summary>
    /// Do what the item does in <paramref name="window"/>: dispatch its action, or press its keys as if typed. Returns
    /// whether something took it. Standard items are the platform's to do. An action goes from <paramref name="from"/>, or
    /// from the focused node.
    /// </summary>
    internal bool Invoke(SignalWindow? window, Node from = default)
    {
        switch (Kind)
        {
            case ItemKind.Action:
                if (window == null || EnabledWhen != null && !EnabledWhen())
                {
                    return false;
                }

                return window.DispatchAction(ActionType, ActionValue!, from);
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

/// <summary>Represents a titled list of <see cref="NativeMenuItem"/>s: a menu of the menu bar, a submenu, or the tray's menu.</summary>
/// <param name="title">The menu's title.</param>
/// <param name="items">The menu's items, in order.</param>
public sealed class NativeMenu(string title, params NativeMenuItem[] items)
{
    /// <summary>Gets the menu's title.</summary>
    /// <value>The title shown in the menu bar, or on the item that opens it as a submenu.</value>
    public string Title { get; } = title;

    /// <summary>Gets the menu's items.</summary>
    /// <value>The items, in order.</value>
    public IReadOnlyList<NativeMenuItem> Items { get; } = items;
}

/// <summary>
/// Represents the menus across the top of the screen (macOS) or of the window (Windows), set with
/// <see cref="SignalWindow.MenuBar"/>.
/// </summary>
/// <remarks>
/// Each item acts on the window whose bar it is; on macOS the bar shown is the one of the active window that has one.
/// </remarks>
/// <param name="menus">The menus, from left to right.</param>
public sealed class NativeMenuBar(params NativeMenu[] menus)
{
    /// <summary>Gets the bar's menus.</summary>
    /// <value>The menus, from left to right.</value>
    public IReadOnlyList<NativeMenu> Menus { get; } = menus;

    /// <summary>
    /// Makes the application menu: About, the app's own items, then (on macOS) Services, Hide, Hide Others and Show
    /// All, and Quit.
    /// </summary>
    /// <remarks>macOS shows it under the app's name whatever its title; elsewhere it is titled <paramref name="appName"/>.</remarks>
    /// <param name="appName">The app's name, for the menu's title and its About, Hide and Quit items.</param>
    /// <param name="items">The app's own items, placed after About.</param>
    /// <returns>The menu.</returns>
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
        all.Add(NativeMenuItem.Standard(MenuRole.Quit, (ApplePlatforms.Running ? "Quit " : "Exit ") + appName));
        return new NativeMenu(appName, [.. all]);
    }

    /// <summary>Makes an Edit menu: Undo, Redo, Cut, Copy, Paste and Select All, pressing the keys the text fields take.</summary>
    /// <param name="title">The menu's title.</param>
    /// <returns>The menu.</returns>
    public static NativeMenu Edit(string title = "Edit") => new(title,
        NativeMenuItem.PressFor<CSUI.Edit.Undo>("Undo", "secondary-z"),
        NativeMenuItem.PressFor<CSUI.Edit.Redo>("Redo", ApplePlatforms.Running ? "secondary-shift-z" : "secondary-y"),
        NativeMenuItem.Separator(),
        NativeMenuItem.PressFor<CSUI.Edit.Cut>("Cut", "secondary-x"),
        NativeMenuItem.PressFor<CSUI.Edit.Copy>("Copy", "secondary-c"),
        NativeMenuItem.PressFor<CSUI.Edit.Paste>("Paste", "secondary-v"),
        NativeMenuItem.PressFor<CSUI.Edit.SelectAll>("Select All", "secondary-a"));

    /// <summary>Makes a Window menu: Minimize, Zoom and Full Screen, and on macOS the list of the app's windows.</summary>
    /// <param name="title">The menu's title.</param>
    /// <returns>The menu.</returns>
    public static NativeMenu Window(string title = "Window") => new(title,
        NativeMenuItem.Standard(MenuRole.Minimize),
        NativeMenuItem.Standard(MenuRole.Zoom),
        NativeMenuItem.Standard(MenuRole.FullScreen),
        NativeMenuItem.Separator(),
        NativeMenuItem.Standard(MenuRole.BringAllToFront));

    /// <summary>The items of every menu, submenus included but those made as they open, in order: what the native menus number.</summary>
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
