using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>
/// An icon in the menu bar's status area (macOS) or the taskbar's notification area (Windows, Linux), with a menu.
/// The menu is a <see cref="NativeMenu"/> like a window's: action items dispatch to <c>target</c>'s focused node, press
/// items press keys there, <see cref="NativeMenuItem.Run"/> items run their function, and a Quit item asks to quit, as
/// the app menu's does (<see cref="Platform.QuitRequested"/>).
/// </summary>
/// <remarks>
/// A tray's menu opens without telling the app, so it can't read item state as it opens, as the menu bar does.
/// Instead each item's <see cref="NativeMenuItem.Enabled"/>, <see cref="NativeMenuItem.Checked"/> and <see cref="NativeMenuItem.Label"/>
/// functions run in an effect that updates the entry whenever a signal they read changes, and a submenu made by a function
/// (<see cref="NativeMenuItem.Of(string, Func{NativeMenu})"/>) is made again as the signals that function reads change. An action
/// item with no enabled function is enabled while there is a target. On Linux the tray needs a desktop with a StatusNotifier
/// host; where there is none, <see cref="Create"/> throws.
/// </remarks>
public sealed unsafe partial class Tray : IDisposable
{
    const uint Button = 0x1, Checkbox = 0x2, SubmenuFlag = 0x4, Checked = 0x40000000, Disabled = 0x80000000;

    [LibraryImport("SDL3", EntryPoint = "SDL_CreateTray")] private static partial IntPtr CreateTray(SDL_Surface* icon, byte* tooltip);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayIcon")] private static partial void SetTrayIcon(IntPtr tray, SDL_Surface* icon);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayTooltip")] private static partial void SetTrayTooltip(IntPtr tray, byte* tooltip);
    [LibraryImport("SDL3", EntryPoint = "SDL_CreateTrayMenu")] private static partial IntPtr CreateTrayMenu(IntPtr tray);
    [LibraryImport("SDL3", EntryPoint = "SDL_CreateTraySubmenu")] private static partial IntPtr CreateTraySubmenu(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_InsertTrayEntryAt")] private static partial IntPtr InsertTrayEntryAt(IntPtr menu, int pos, byte* label, uint flags);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayEntryLabel")] private static partial void SetTrayEntryLabel(IntPtr entry, byte* label);
    [LibraryImport("SDL3", EntryPoint = "SDL_GetTrayEntryLabel")] private static partial byte* GetTrayEntryLabel(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayEntryChecked")] private static partial void SetTrayEntryChecked(IntPtr entry, byte on);
    [LibraryImport("SDL3", EntryPoint = "SDL_GetTrayEntryChecked")] private static partial byte GetTrayEntryChecked(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayEntryEnabled")] private static partial void SetTrayEntryEnabled(IntPtr entry, byte on);
    [LibraryImport("SDL3", EntryPoint = "SDL_GetTrayEntryEnabled")] private static partial byte GetTrayEntryEnabled(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_SetTrayEntryCallback")]
    private static partial void SetTrayEntryCallback(IntPtr entry, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> callback, IntPtr userdata);
    [LibraryImport("SDL3", EntryPoint = "SDL_RemoveTrayEntry")] private static partial void RemoveTrayEntry(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_GetTrayEntryParent")] private static partial IntPtr GetTrayEntryParent(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_GetTrayEntries")] private static partial IntPtr* GetTrayEntries(IntPtr menu, int* count);
    [LibraryImport("SDL3", EntryPoint = "SDL_ClickTrayEntry")] private static partial void ClickTrayEntry(IntPtr entry);
    [LibraryImport("SDL3", EntryPoint = "SDL_DestroyTray")] private static partial void DestroyTray(IntPtr tray);

    IntPtr _tray;
    SDL_Surface* _icon;
    GCHandle _self;
    readonly Owner _owner;
    readonly SignalWindow? _target;
    readonly List<Entry> _entries = new();

    /// <summary>A native entry and its item, in the native menu it is in and with the one it opens. The native entry changes if it has to be made again.</summary>
    sealed class Entry(IntPtr native, NativeMenuItem item, uint flags, IntPtr menu)
    {
        public IntPtr Native = native;
        public readonly NativeMenuItem Item = item;
        public uint Flags = flags;
        public readonly IntPtr Menu = menu;
        public IntPtr Submenu;
    }

    Tray(SignalWindow? target)
    {
        _target = target;
        _owner = Graph.Current.CreateRoot();
    }

    /// <summary>
    /// Puts <paramref name="icon"/> in the tray with <paramref name="tooltip"/> and <paramref name="menu"/>.
    /// </summary>
    /// <param name="icon">The icon.</param>
    /// <param name="tooltip">The text shown over the icon.</param>
    /// <param name="menu">The menu the icon opens.</param>
    /// <param name="target">The window whose focused node action and press items act on, or <see langword="null"/> for
    /// none.</param>
    /// <returns>The tray. Dispose it to take it away.</returns>
    public static Tray Create(ImageData icon, string tooltip, NativeMenu menu, SignalWindow? target = null)
    {
        Platform.Start();
        if (!SDL_IsMainThread())
        {
            throw new InvalidOperationException("Iodine: Create a tray on the UI thread: the one the windows run on.");
        }

        var tray = new Tray(target);
        try
        {
            tray._icon = SdlImages.Surface(icon);
            var utf8 = Platform.RentUtf8(tooltip);
            fixed (byte* t = utf8)
            {
                tray._tray = CreateTray(tray._icon, t);
            }

            Platform.ReturnUtf8(utf8);
            if (tray._tray == 0)
            {
                throw new InvalidOperationException("Iodine: SDL_CreateTray failed: " + SDL_GetError());
            }

            tray._self = GCHandle.Alloc(tray);
            Reactive.RunWithOwner(tray._owner, () => { tray.Fill(CreateTrayMenu(tray._tray), menu); return 0; });
            return tray;
        }
        catch
        {
            tray.Dispose();
            throw;
        }
    }

    /// <summary>Sets the text shown over the icon.</summary>
    /// <value>The tooltip text.</value>
    public string Tooltip
    {
        set
        {
            if (_tray == 0)
            {
                return;
            }

            var utf8 = Platform.RentUtf8(value);
            fixed (byte* t = utf8)
            {
                SetTrayTooltip(_tray, t);
            }

            Platform.ReturnUtf8(utf8);
        }
    }

    /// <summary>Changes the icon, for a badge or a state.</summary>
    /// <param name="icon">The new icon.</param>
    public void SetIcon(ImageData icon)
    {
        if (_tray == 0)
        {
            return;
        }

        var surface = SdlImages.Surface(icon);
        SetTrayIcon(_tray, surface);
        if (_icon != null)
        {
            SDL_DestroySurface(_icon);
        }

        _icon = surface;
    }

    /// <inheritdoc />
    /// <remarks>Disposing the tray takes its icon and menu away.</remarks>
    public void Dispose()
    {
        _owner.Dispose();
        if (_tray != 0)
        {
            DestroyTray(_tray);
        }

        _tray = 0;
        if (_icon != null)
        {
            SDL_DestroySurface(_icon);
        }

        _icon = null;
        if (_self.IsAllocated)
        {
            _self.Free();
        }

        _entries.Clear();
    }

    void Fill(IntPtr menu, NativeMenu model)
    {
        foreach (var item in model.Items)
        {
            if (item.Kind == NativeMenuItem.ItemKind.Role && item.Role != MenuRole.Quit)
            {
                continue;
            }

            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                InsertTrayEntryAt(menu, -1, null, Button);
                continue;
            }
            uint flags = item.Kind == NativeMenuItem.ItemKind.Submenu ? SubmenuFlag : item.CheckedWhen != null ? Checkbox : Button;
            var (enabled, on, label) = State(item);
            if (!enabled)
            {
                flags |= Disabled;
            }

            if (on)
            {
                flags |= Checked;
            }

            IntPtr entry;
            var utf8 = Platform.RentUtf8(label);
            fixed (byte* l = utf8)
            {
                entry = InsertTrayEntryAt(menu, -1, l, flags);
            }

            Platform.ReturnUtf8(utf8);
            if (entry == 0)
            {
                throw new InvalidOperationException("Iodine: SDL_InsertTrayEntryAt failed: " + SDL_GetError());
            }

            var e = new Entry(entry, item, flags, menu);
            _entries.Add(e);
            if (item.Kind == NativeMenuItem.ItemKind.Submenu)
            {
                e.Submenu = CreateTraySubmenu(entry);
                if (item.MakeSubmenu != null)
                {
                    FollowSubmenu(e);
                }
                else
                {
                    Fill(e.Submenu, item.Submenu!);
                }

                continue;
            }

            SetTrayEntryCallback(entry, &Clicked, GCHandle.ToIntPtr(_self));
            if (item.EnabledWhen != null || item.CheckedWhen != null || item.LabelOf != null)
            {
                Follow(e);
            }
        }
    }

    /// <summary>Keep a submenu's entries current: an effect that calls the function that makes it and puts its items in place of the last.</summary>
    void FollowSubmenu(Entry entry) => Reactive.Effect(() =>
    {
        var made = entry.Item.SubmenuNow();
        using var untracked = Reactive.UntrackScope();
        if (_tray == 0)
        {
            return;
        }

        int count;
        var list = GetTrayEntries(entry.Submenu, &count);
        while (count > 0)
        {
            RemoveTrayEntry(list[count - 1]);
            list = GetTrayEntries(entry.Submenu, &count);
        }

        Forget(entry.Submenu);
        if (made != null)
        {
            Fill(entry.Submenu, made);
        }
    });

    /// <summary>Lets go of the entries that were in a native menu, and in those it opened.</summary>
    void Forget(IntPtr menu)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (i < _entries.Count && _entries[i] is var e && e.Menu == menu)
            {
                _entries.RemoveAt(i);
                if (e.Submenu != 0)
                {
                    Forget(e.Submenu);
                }
            }
        }
    }

    (bool Enabled, bool Checked, string Label) State(NativeMenuItem item) => (
        item.EnabledWhen?.Invoke() ?? (item.Kind is not (NativeMenuItem.ItemKind.Action or NativeMenuItem.ItemKind.Press) || _target != null),
        item.CheckedWhen?.Invoke() ?? false,
        item.LabelOf?.Invoke() ?? item.Text);

    /// <summary>Keep the entry's state current: an effect that reads the item's functions and sets what changed.</summary>
    void Follow(Entry entry)
    {
        bool first = true;
        var item = entry.Item;
        Reactive.Effect(() =>
        {
            var (enabled, on, label) = State(item);
            if (first) { first = false; return; }
            if (_tray == 0)
            {
                return;
            }

            bool wasEnabled = (entry.Flags & Disabled) == 0;
            if (enabled != wasEnabled)
            {
                entry.Flags = enabled ? entry.Flags & ~Disabled : entry.Flags | Disabled;
                if (OperatingSystem.IsMacOS() && (entry.Flags & Checkbox) == 0)
                {
                    Remake(entry, label);
                }
                else
                {
                    SetTrayEntryEnabled(entry.Native, enabled ? (byte)1 : (byte)0);
                }
            }
            if (item.CheckedWhen != null)
            {
                SetTrayEntryChecked(entry.Native, on ? (byte)1 : (byte)0);
            }

            if (item.LabelOf != null)
            {
                var utf8 = Platform.RentUtf8(label);
                fixed (byte* l = utf8)
                {
                    SetTrayEntryLabel(entry.Native, l);
                }

                Platform.ReturnUtf8(utf8);
            }
        });
    }

    /// <summary>Replace the entry's native entry with one made with its flags now, at the same place in its menu.</summary>
    void Remake(Entry entry, string label)
    {
        var menu = GetTrayEntryParent(entry.Native);
        int count, at = -1;
        var list = GetTrayEntries(menu, &count);
        for (int i = 0; i < count; i++)
        {
            if (list[i] == entry.Native) { at = i; break; }
        }

        if (at < 0)
        {
            return;
        }

        RemoveTrayEntry(entry.Native);
        IntPtr made;
        var utf8 = Platform.RentUtf8(label);
        fixed (byte* l = utf8)
        {
            made = InsertTrayEntryAt(menu, at, l, entry.Flags);
        }

        Platform.ReturnUtf8(utf8);
        if (made == 0)
        {
            throw new InvalidOperationException("Iodine: SDL_InsertTrayEntryAt failed: " + SDL_GetError());
        }

        SetTrayEntryCallback(made, &Clicked, GCHandle.ToIntPtr(_self));
        entry.Native = made;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Clicked(IntPtr userdata, IntPtr entry)
    {
        try
        {
            var tray = (Tray)GCHandle.FromIntPtr(userdata).Target!;
            if (SDL_IsMainThread())
            {
                tray.Choose(entry);
            }
            else
            {
                Platform.Post(() => tray.Choose(entry));
            }
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    void Choose(IntPtr entry)
    {
        foreach (var e in _entries)
        {
            if (e.Native != entry)
            {
                continue;
            }

            var item = e.Item;
            if (item.Kind == NativeMenuItem.ItemKind.Role)
            {
                Platform.AskToQuit();
            }
            else
            {
                item.Invoke(_target);
            }

            return;
        }
    }

    /// <summary>
    /// The entry with this label: whether it is enabled and checked, and its place in its menu, as SDL has them.
    /// (SDL's macOS tray reports enabled only for checkbox entries, and its Windows tray reports none enabled, as it
    /// tests the menu item's state for <c>MFS_ENABLED</c>, which is 0; for those, the flags it was last given.)
    /// </summary>
    internal (bool Found, bool Enabled, bool Checked, int Index) EntryState(string label)
    {
        foreach (var e in _entries)
        {
            if (Marshal.PtrToStringUTF8((IntPtr)GetTrayEntryLabel(e.Native)) != label)
            {
                continue;
            }

            int count, at = -1;
            var list = GetTrayEntries(GetTrayEntryParent(e.Native), &count);
            for (int i = 0; i < count; i++)
            {
                if (list[i] == e.Native)
                {
                    at = i;
                }
            }

            bool enabled = OperatingSystem.IsWindows() || (OperatingSystem.IsMacOS() && (e.Flags & Checkbox) == 0) ? (e.Flags & Disabled) == 0 : GetTrayEntryEnabled(e.Native) != 0;
            return (true, enabled, GetTrayEntryChecked(e.Native) != 0, at);
        }
        return default;
    }

    /// <summary>Click the entry with this label as the OS does when it is chosen.</summary>
    internal bool Click(string label)
    {
        foreach (var e in _entries)
        {
            if (Marshal.PtrToStringUTF8((IntPtr)GetTrayEntryLabel(e.Native)) == label) { ClickTrayEntry(e.Native); return true; }
        }

        return false;
    }
}
