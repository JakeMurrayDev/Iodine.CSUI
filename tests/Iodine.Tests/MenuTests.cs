using System.Runtime.ExceptionServices;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>The menu model: what each item shows and does, which both the macOS and the Windows menus are built from.</summary>
public class MenuTests
{
    static void Run(Action body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                Dispatcher.Current.UseManualTime();
                body();
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    sealed record Save;
    sealed record Close;
    sealed record GoTo(int Line);

    static string Shown(Keystroke[]? keys) => keys == null ? "" : string.Join(" ", keys.Select(k => k.ToString()));

    [Fact]
    public void An_item_shows_the_keymap_binding_for_its_action_one_valid_everywhere_first_then_the_newest() => Run(() =>
    {
        var keymap = new Keymap()
            .Bind("ctrl-g", new GoTo(10), context: "Editor")
            .Bind("secondary-s", new Save())
            .Bind("secondary-shift-s", new Save())
            .Bind("escape", new Close(), context: "Dialog")
            .Bind("secondary-k secondary-w", new Close());

        Assert.Equal(Shown(Keymap.ParseKeys("secondary-shift-s")), Shown(MenuItem.For("Save", new Save()).ShortcutIn(keymap)));
        Assert.Equal(Shown(Keymap.ParseKeys("secondary-k secondary-w")), Shown(MenuItem.For("Close", new Close()).ShortcutIn(keymap)));
        // Only a binding for an equal action counts; with only contextual ones, the newest of those.
        Assert.Equal(Shown(Keymap.ParseKeys("ctrl-g")), Shown(MenuItem.For("Go to 10", new GoTo(10)).ShortcutIn(keymap)));
        Assert.Null(MenuItem.For("Go to 3", new GoTo(3)).ShortcutIn(keymap));
        // Set by hand, it wins; a press item shows its own keys.
        Assert.Equal(Shown(Keymap.ParseKeys("f5")), Shown(MenuItem.For("Save", new Save()).Shortcut("f5").ShortcutIn(keymap)));
        Assert.Equal(Shown(Keymap.ParseKeys("secondary-c")), Shown(MenuItem.Press("Copy", "secondary-c").ShortcutIn(keymap)));

        // Windows shows it after a tab.
        var save = MenuItem.For("Save", new Save());
        Assert.Equal("Save\t" + Shown(Keymap.ParseKeys("secondary-shift-s")), save.LabelWithShortcut("Save", keymap));
        Assert.Equal("Go to 3", MenuItem.For("Go to 3", new GoTo(3)).LabelWithShortcut("Go to 3", keymap));
    });

    [Fact]
    public void An_item_is_enabled_while_its_action_finds_a_handler_from_focus_and_reads_its_state_as_the_menu_opens() => Run(() =>
    {
        Node editor = default, outside = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<Save>(_ => { }).Children(
            Div().OnAction<GoTo>(_ => { }).Child(editor = Div().W(100).H(40).Focusable()),
            outside = Div().W(100).H(40).Focusable()));
        w.Draw();
        var goTo = MenuItem.For("Go to", new GoTo(1));
        var save = MenuItem.For("Save", new Save());

        outside.Focus();
        Assert.False(goTo.StateIn(w).Enabled);
        Assert.True(save.StateIn(w).Enabled);
        editor.Focus();
        Assert.True(goTo.StateIn(w).Enabled);
        Assert.False(goTo.StateIn(null).Enabled);   // no window: nothing to act on

        var on = new Signal<bool>(false);
        var count = new Signal<int>(2);
        var item = MenuItem.For("Save", new Save()).Enabled(() => count.Value > 3).Checked(() => on.Value).Label(() => $"Save {count.Value}");
        Assert.Equal((false, false, "Save 2"), item.StateIn(w));
        on.Value = true;
        count.Value = 4;
        Assert.Equal((true, true, "Save 4"), item.StateIn(w));
        Assert.Equal((true, false, ""), MenuItem.Separator().StateIn(w));
        w.Dispose();
    });

    [Fact]
    public void Choosing_an_item_dispatches_its_action_from_focus_or_presses_its_keys() => Run(() =>
    {
        var log = new List<string>();
        Node editor = default, outside = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<Save>(_ => log.Add("app save")).Children(
            Div().OnAction<Save>(_ => log.Add("editor save")).Child(editor = Div().W(100).H(40).Focusable()),
            outside = Div().W(100).H(40).Focusable()));
        w.Keymap = new Keymap().Bind("ctrl-g", new GoTo(7));
        w.Draw();
        var save = MenuItem.For("Save", new Save());

        editor.Focus();
        Assert.True(save.Invoke(w));
        outside.Focus();
        Assert.True(save.Invoke(w));
        Assert.Equal(["editor save", "app save"], log);

        // Disabled by hand: choosing it (as a key equivalent might) does nothing.
        Assert.False(MenuItem.For("Save", new Save()).Enabled(() => false).Invoke(w));
        // No handler for its action: not taken.
        Assert.False(MenuItem.For("Go", new GoTo(1)).Invoke(w));

        // A press item types its keys: the keymap decides what they do.
        var goToLog = new List<int>();
        var w2 = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<GoTo>(g => goToLog.Add(g.Line)));
        w2.Keymap = new Keymap().Bind("ctrl-g", new GoTo(7));
        w2.Draw();
        Assert.True(MenuItem.Press("Go", "ctrl-g").Invoke(w2));
        Assert.Equal([7], goToLog);
        w.Dispose();
        w2.Dispose();
    });

    [Fact]
    public void A_bar_lists_every_item_and_leaves_out_what_the_platform_lacks()
    {
        var sub = new Menu("Recent", MenuItem.For("a.txt", new GoTo(1)), MenuItem.For("b.txt", new GoTo(2)));
        var bar = new MenuBar(
            MenuBar.App("Demo", MenuItem.For("Settings", new Save())),
            new Menu("File", MenuItem.For("Save", new Save()), MenuItem.Of(sub), MenuItem.Separator(), MenuItem.For("Close", new Close())),
            MenuBar.Edit(),
            MenuBar.Window());
        var all = bar.Flatten();
        Assert.Equal(["a.txt", "b.txt"], all.SkipWhile(i => i.Text != "Recent").Skip(1).Take(2).Select(i => i.Text));
        Assert.Contains(all, i => i.Text == "Select All");

        var app = bar.Menus[0];
        Assert.Equal("About Demo", app.Items[0].Text);
        Assert.Equal("Settings", app.Items[2].Text);
        var quit = app.Items[^1];
        Assert.Equal(OperatingSystem.IsMacOS() ? "Quit Demo" : "Exit Demo", quit.Text);
        Assert.True(quit.OnThisPlatform);
        Assert.Equal(OperatingSystem.IsMacOS(), app.Items.Single(i => i.Text == "Services").OnThisPlatform);
        Assert.Equal(OperatingSystem.IsMacOS(), app.Items.Single(i => i.Text == "Hide Demo").OnThisPlatform);
        Assert.Equal(OperatingSystem.IsMacOS() ? "⌘Q" : "Alt+F4", Shown(quit.ShortcutIn(new Keymap())));
    }

    [Fact]
    public void A_keystroke_becomes_the_key_equivalent_AppKit_takes()
    {
        Assert.Equal(("n", (nint)(1 << 20)), MacMenus.Equivalent(new Keystroke(Key.N, Modifiers.Super)));
        Assert.Equal(("z", (nint)((1 << 20) | (1 << 17))), MacMenus.Equivalent(new Keystroke(Key.Z, Modifiers.Super | Modifiers.Shift)));
        Assert.Equal(("", (nint)0), MacMenus.Equivalent(new Keystroke(Key.F1, Modifiers.None)));
        Assert.Equal((",", (nint)(1 << 20)), MacMenus.Equivalent(new Keystroke(Key.Comma, Modifiers.Super)));
        Assert.Equal(("", (nint)((1 << 18) | (1 << 19))), MacMenus.Equivalent(new Keystroke(Key.Down, Modifiers.Control | Modifiers.Alt)));
    }
}
