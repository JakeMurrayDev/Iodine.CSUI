using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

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
    public void A_Windows_menu_shows_a_separator_only_between_two_items_it_shows() => Run(() =>
    {
        var standard = new NativeMenuBar(NativeMenuBar.App("Demo", NativeMenuItem.Run("Settings", () => { })), NativeMenuBar.Edit(), NativeMenuBar.Window(),
            new NativeMenu("Odd", NativeMenuItem.Separator(), NativeMenuItem.Run("One", () => { }), NativeMenuItem.Separator(), NativeMenuItem.Separator(),
                NativeMenuItem.Run("Two", () => { }), NativeMenuItem.Separator(), NativeMenuItem.Standard(MenuRole.Services)));
        foreach (var menu in standard.Menus)
        {
            var shown = WinMenus.Shown(menu);
            string kinds = string.Join(",", shown.Select(i => i.Kind == NativeMenuItem.ItemKind.Separator ? "|" : i.Text));
            shown.Should().NotBeEmpty(menu.Title);
            shown[0].Kind.Should().NotBe(NativeMenuItem.ItemKind.Separator, kinds);
            shown[^1].Kind.Should().NotBe(NativeMenuItem.ItemKind.Separator, $"{menu.Title} ends {kinds}");
            shown.Zip(shown.Skip(1)).Should().NotContain(p => p.First.Kind == NativeMenuItem.ItemKind.Separator && p.Second.Kind == NativeMenuItem.ItemKind.Separator, kinds);
        }
    });

    [Fact]
    public void An_item_shows_the_keymap_binding_for_its_action_one_valid_everywhere_first_then_the_newest() => Run(() =>
    {
        var keymap = new Keymap()
            .Bind("ctrl-g", new GoTo(10), context: "Editor")
            .Bind("secondary-s", new Save())
            .Bind("secondary-shift-s", new Save())
            .Bind("escape", new Close(), context: "Dialog")
            .Bind("secondary-k secondary-w", new Close());

        Shown(NativeMenuItem.For("Save", new Save()).ShortcutIn(keymap)).Should().Be(Shown(Keymap.ParseKeys("secondary-shift-s")));
        Shown(NativeMenuItem.For("Close", new Close()).ShortcutIn(keymap)).Should().Be(Shown(Keymap.ParseKeys("secondary-k secondary-w")));
        Shown(NativeMenuItem.For("Go to 10", new GoTo(10)).ShortcutIn(keymap)).Should().Be(Shown(Keymap.ParseKeys("ctrl-g")));
        NativeMenuItem.For("Go to 3", new GoTo(3)).ShortcutIn(keymap).Should().BeNull();
        Shown(NativeMenuItem.For("Save", new Save()).Shortcut("f5").ShortcutIn(keymap)).Should().Be(Shown(Keymap.ParseKeys("f5")));
        Shown(NativeMenuItem.Press("Copy", "secondary-c").ShortcutIn(keymap)).Should().Be(Shown(Keymap.ParseKeys("secondary-c")));

        var save = NativeMenuItem.For("Save", new Save());
        save.LabelWithShortcut("Save", keymap).Should().Be("Save\t" + Shown(Keymap.ParseKeys("secondary-shift-s")));
        NativeMenuItem.For("Go to 3", new GoTo(3)).LabelWithShortcut("Go to 3", keymap).Should().Be("Go to 3");
    });

    [Fact]
    public void An_item_is_enabled_while_its_action_finds_a_handler_from_focus_and_reads_its_state_as_the_menu_opens() => Run(() =>
    {
        Node editor = default, outside = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<Save>(_ => { }).Children(
            Div().OnAction<GoTo>(_ => { }).Child(editor = Div().W(100).H(40).Focusable()),
            outside = Div().W(100).H(40).Focusable()));
        w.Draw();
        var goTo = NativeMenuItem.For("Go to", new GoTo(1));
        var save = NativeMenuItem.For("Save", new Save());

        outside.Focus();
        goTo.StateIn(w).Enabled.Should().BeFalse();
        save.StateIn(w).Enabled.Should().BeTrue();
        editor.Focus();
        goTo.StateIn(w).Enabled.Should().BeTrue();
        goTo.StateIn(null).Enabled.Should().BeFalse();

        var on = new Signal<bool>(false);
        var count = new Signal<int>(2);
        var item = NativeMenuItem.For("Save", new Save()).Enabled(() => count.Value > 3).Checked(() => on.Value).Label(() => $"Save {count.Value}");
        item.StateIn(w).Should().Be((false, false, "Save 2"));
        on.Value = true;
        count.Value = 4;
        item.StateIn(w).Should().Be((true, true, "Save 4"));
        NativeMenuItem.Separator().StateIn(w).Should().Be((true, false, ""));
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
        var save = NativeMenuItem.For("Save", new Save());

        editor.Focus();
        save.Invoke(w).Should().BeTrue();
        outside.Focus();
        save.Invoke(w).Should().BeTrue();
        log.Should().Equal(["editor save", "app save"]);

        NativeMenuItem.For("Save", new Save()).Enabled(() => false).Invoke(w).Should().BeFalse();
        NativeMenuItem.For("Go", new GoTo(1)).Invoke(w).Should().BeFalse();

        var goToLog = new List<int>();
        var w2 = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<GoTo>(g => goToLog.Add(g.Line)));
        w2.Keymap = new Keymap().Bind("ctrl-g", new GoTo(7));
        w2.Draw();
        NativeMenuItem.Press("Go", "ctrl-g").Invoke(w2).Should().BeTrue();
        goToLog.Should().Equal([7]);
        w.Dispose();
        w2.Dispose();
    });

    [Fact]
    public void A_bar_lists_every_item_and_leaves_out_what_the_platform_lacks()
    {
        var sub = new NativeMenu("Recent", NativeMenuItem.For("a.txt", new GoTo(1)), NativeMenuItem.For("b.txt", new GoTo(2)));
        var bar = new NativeMenuBar(
            NativeMenuBar.App("Demo", NativeMenuItem.For("Settings", new Save())),
            new NativeMenu("File", NativeMenuItem.For("Save", new Save()), NativeMenuItem.Of(sub), NativeMenuItem.Separator(), NativeMenuItem.For("Close", new Close())),
            NativeMenuBar.Edit(),
            NativeMenuBar.Window());
        var all = bar.Flatten();
        all.SkipWhile(i => i.Text != "Recent").Skip(1).Take(2).Select(i => i.Text).Should().Equal(["a.txt", "b.txt"]);
        all.Should().Contain(i => i.Text == "Select All");

        var app = bar.Menus[0];
        app.Items[0].Text.Should().Be("About Demo");
        app.Items[2].Text.Should().Be("Settings");
        var quit = app.Items[^1];
        quit.Text.Should().Be(OperatingSystem.IsMacOS() ? "Quit Demo" : "Exit Demo");
        quit.OnThisPlatform.Should().BeTrue();
        app.Items.Single(i => i.Text == "Services").OnThisPlatform.Should().Be(OperatingSystem.IsMacOS());
        app.Items.Single(i => i.Text == "Hide Demo").OnThisPlatform.Should().Be(OperatingSystem.IsMacOS());
        Shown(quit.ShortcutIn(new Keymap())).Should().Be(OperatingSystem.IsMacOS() ? "⌘Q" : "Alt+F4");
    }

    [Fact]
    public void A_keystroke_becomes_the_key_equivalent_AppKit_takes()
    {
        MacMenus.Equivalent(new Keystroke(Key.N, Modifiers.Super)).Should().Be(("n", (nint)(1 << 20)));
        MacMenus.Equivalent(new Keystroke(Key.Z, Modifiers.Super | Modifiers.Shift)).Should().Be(("z", (nint)((1 << 20) | (1 << 17))));
        MacMenus.Equivalent(new Keystroke(Key.F1, Modifiers.None)).Should().Be(("", (nint)0));
        MacMenus.Equivalent(new Keystroke(Key.Comma, Modifiers.Super)).Should().Be((",", (nint)(1 << 20)));
        MacMenus.Equivalent(new Keystroke(Key.Down, Modifiers.Control | Modifiers.Alt)).Should().Be(("", (nint)((1 << 18) | (1 << 19))));
    }
}
