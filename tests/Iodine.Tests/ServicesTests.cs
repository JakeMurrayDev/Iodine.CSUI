using System.Runtime.ExceptionServices;
using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

/// <summary>Framework services: context, error boundaries and state styles.</summary>
public class ServicesTests
{
    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    static Point Inside(Node n, float dx = 4, float dy = 4) => new(n.WindowPosition.X + dx, n.WindowPosition.Y + dy);

    static void Click(SignalWindow w, Point p)
    {
        w.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(p, MouseButton.Left));
    }

    static readonly Rgba Red = Rgba.Hex(0xFF0000), Blue = Rgba.Hex(0x0000FF), Green = Rgba.Hex(0x00FF00), Grey = Rgba.Hex(0x808080);

    // ---------------------------------------------------------------- context

    static readonly Context<string> Name = new("none");

    [Fact]
    public void A_context_gives_the_nearest_provided_value_and_its_default_elsewhere() => Run(_ =>
    {
        var seen = new List<string>();
        var w = SignalWindow.Mount(NewHost(), () =>
        {
            seen.Add(Name.Value);
            return Div().Children(
                Provide(Name, "outer", () =>
                {
                    seen.Add(Name.Value);
                    return Div().Child(Provide(Name, "inner", () => { seen.Add(Name.Value); return Div(); }));
                }),
                Div().Child(Text(() => { seen.Add(Name.Value); return "x"; })));
        });
        Assert.Equal(["none", "outer", "inner", "none"], seen);
        w.Dispose();
    });

    [Fact]
    public void A_context_reaches_branches_list_rows_and_bindings_made_later() => Run(_ =>
    {
        var show = UI.Signal(false);
        var items = UI.Signal<IReadOnlyList<int>>(Array.Empty<int>());
        var tick = UI.Signal(0);
        var seen = new List<string>();
        var w = SignalWindow.Mount(NewHost(), () => Provide(Name, "app", () =>
            Div()
                .Show(() => show.Value, () => { seen.Add("show " + Name.Value); return Div(); })
                .For(items, i => { seen.Add($"row {i} {Name.Value}"); return Div(); })
                .Bind(() => tick.Value, (n, t) => { if (t > 0) seen.Add($"bind {Name.Value}"); })));
        w.Draw();
        show.Value = true;
        items.Value = [1, 2];
        tick.Value = 1;
        Assert.Equal(["show app", "row 1 app", "row 2 app", "bind app"], seen);
        Assert.False(Name.IsProvided);   // outside the tree
        w.Dispose();
    });

    // ---------------------------------------------------------------- error boundaries

    static Node Fallback(Exception e, Action retry) => Div().Child(Text("failed: " + e.Message));

    static string TextIn(Node n)
    {
        var parts = new List<string>();
        void Walk(Node x)
        {
            if ((UiStore.Current.Ui[x.Id].Flags & UiFlags.Text) != 0) parts.Add(x.Text);
            foreach (var c in x.ChildNodes) Walk(c);
        }
        Walk(n);
        return string.Join("|", parts);
    }

    [Fact]
    public void A_boundary_shows_its_fallback_when_its_content_throws_while_built_and_frees_what_was_made() => Run(_ =>
    {
        var host = NewHost();
        int before = UI.LiveCounts.Nodes;
        Node root = default;
        var w = SignalWindow.Mount(host, () => root = Div().Children(Text("before"))
            .ErrorBoundary(() =>
            {
                var half = Div().Child(Div().Child(Text("half")));
                throw new InvalidOperationException("broken");
            }, Fallback)
            .Child(Text("after")));
        w.Draw();
        Assert.Equal("before|failed: broken|after", TextIn(root));
        w.Dispose();
        Assert.Equal(before, UI.LiveCounts.Nodes);
    });

    [Fact]
    public void A_binding_that_throws_when_it_runs_again_shows_the_fallback_and_retry_builds_the_content_again() => Run(_ =>
    {
        var value = UI.Signal(1);
        Action retry = null!;
        Node root = default;
        var w = SignalWindow.Mount(NewHost(), () => root = Div().ErrorBoundary(
            () => Div().Child(Text(() => value.Value < 0 ? throw new ArgumentException("negative") : "value " + value.Value)),
            (e, r) => { retry = r; return Div().Child(Text("failed: " + e.Message)); }));
        w.Draw();
        Assert.Equal("value 1", TextIn(root));
        value.Value = -1;
        Assert.Equal("failed: negative", TextIn(root));
        value.Value = 5;     // the content is gone: nothing reads the value now
        Assert.Equal("failed: negative", TextIn(root));
        retry();
        Assert.Equal("value 5", TextIn(root));
        w.Draw();
    });

    [Fact]
    public void A_handler_that_throws_inside_a_boundary_shows_its_fallback() => Run(_ =>
    {
        Node button = default, root = default;
        var w = SignalWindow.Mount(NewHost(), () => root = Div().SizeFull().ErrorBoundary(
            () => Div().Child(button = Div().W(100).H(40).OnClick(_ => throw new InvalidOperationException("click"))), Fallback));
        w.Draw();
        var at = Inside(button);
        w.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        Assert.True(w.Dispatch(new MouseUpEvent(at, MouseButton.Left)));
        Assert.Equal("failed: click", TextIn(root));
    });

    [Fact]
    public void Without_a_boundary_an_error_is_thrown_on_and_a_failing_fallback_goes_to_the_next_boundary_out() => Run(_ =>
    {
        var value = UI.Signal(1);
        var w = SignalWindow.Mount(NewHost(), () => Div().Child(Text(() => value.Value < 0 ? throw new ArgumentException("bare") : "ok")));
        Assert.Throws<ArgumentException>(() => value.Value = -1);
        w.Dispose();

        Node root = default;
        var w2 = SignalWindow.Mount(NewHost(), () => root = Div().ErrorBoundary(
            () => Div().ErrorBoundary(() => throw new InvalidOperationException("inner"), (e, _) => throw new InvalidOperationException("fallback too")),
            Fallback));
        Assert.Equal("failed: fallback too", TextIn(root));
        w2.Dispose();
    });

    // ---------------------------------------------------------------- state styles

    [Fact]
    public void Hover_and_press_restyle_a_node_and_the_pressed_style_wins() => Run(_ =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().W(100).H(40).Bg(Grey).Hover(s => s.Bg(Blue)).Active(s => s.Bg(Red).P(4))));
        w.Draw();
        Assert.Equal(Grey, box.Style.Background);
        var at = Inside(box);
        w.Dispatch(new MouseMoveEvent(at));
        w.Draw();
        Assert.Equal(Blue, box.Style.Background);
        Assert.Equal(NodeStates.Hover, box.States());
        w.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        w.Draw();
        Assert.Equal(Red, box.Style.Background);
        Assert.Equal(4, box.Style.Padding.Left);   // a variant can change layout too
        w.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(600, 600)));
        w.Draw();
        Assert.Equal(Grey, box.Style.Background);
        Assert.Equal(0, box.Style.Padding.Left);
    });

    [Fact]
    public void A_hover_colour_is_restyled_in_place_without_a_repaint() => Run(_ =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().W(100).H(40).Hover(s => s.Bg(Blue))));
        w.Draw();
        int quad = UiStoreQuad(box);
        Assert.True(quad >= 0);   // kept even while transparent, for the hover to restyle
        w.Dispatch(new MouseMoveEvent(Inside(box)));
        w.Draw();
        Assert.Equal(quad, UiStoreQuad(box));
        Assert.Equal(Blue, box.Style.Background);
    });

    static int UiStoreQuad(Node n) => UiStore.Current.Ui[n.Id].Quad;

    [Fact]
    public void A_bound_background_is_the_base_a_hover_style_wins_over() => Run(_ =>
    {
        var colour = UI.Signal(Grey);
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().W(100).H(40).Bg(colour).Hover(s => s.Bg(Blue))));
        w.Draw();
        Assert.Equal(Grey, box.Style.Background);
        w.Dispatch(new MouseMoveEvent(Inside(box)));
        colour.Value = Green;
        w.Draw();
        Assert.Equal(Blue, box.Style.Background);
        w.Dispatch(new MouseMoveEvent(new Point(600, 600)));
        w.Draw();
        Assert.Equal(Green, box.Style.Background);
    });

    [Fact]
    public void Focus_from_the_keyboard_is_visible_and_focus_from_a_click_is_not() => Run(_ =>
    {
        Node a = default, b = default, group = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            group = Div().FocusWithin(s => s.BorderColor(Green)).Children(
                a = Div().W(100).H(40).Focusable().Focused(s => s.Bg(Blue)).FocusVisible(s => s.BorderColor(Red).Border(2)),
                b = Div().W(100).H(40).Focusable())));
        w.Draw();
        w.Dispatch(new KeyDownEvent(Key.Tab));
        w.Draw();
        Assert.True(a.IsFocused);
        Assert.Equal(NodeStates.Focused | NodeStates.FocusVisible | NodeStates.FocusWithin, a.States());
        Assert.Equal(Red, a.Style.BorderColor);
        Assert.Equal(Green, group.Style.BorderColor);
        Click(w, Inside(b));
        Click(w, Inside(a));
        w.Draw();
        Assert.Equal(Blue, a.Style.Background);
        Assert.NotEqual(Red, a.Style.BorderColor);
        Click(w, new Point(600, 600));
        w.Draw();
        Assert.NotEqual(Green, group.Style.BorderColor);
    });

    [Fact]
    public void A_disabled_node_and_what_it_holds_take_no_events_and_lose_focus() => Run(_ =>
    {
        var off = UI.Signal(false);
        int clicks = 0, keys = 0;
        Node panel = default, button = default, other = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            panel = Div().Disabled(() => off.Value, s => s.Bg(Grey)).Child(
                button = Div().W(100).H(40).Focusable().OnClick(_ => clicks++).OnKeyDown(_ => { keys++; return true; })),
            other = Div().W(100).H(40).Focusable()));
        w.Draw();
        Click(w, Inside(button));
        Assert.Equal(1, clicks);
        Assert.True(button.IsFocused);
        off.Value = true;
        w.Draw();
        Assert.False(button.IsFocused);
        Assert.Equal(Grey, panel.Style.Background);
        Click(w, Inside(button));
        w.Dispatch(new KeyDownEvent(Key.Tab));
        Assert.True(other.IsFocused);     // Tab skips what is disabled
        w.Dispatch(new KeyDownEvent(Key.Tab));
        Assert.True(other.IsFocused);
        Assert.Equal(1, clicks);
        Assert.Equal(0, keys);
        off.Value = false;
        Click(w, Inside(button));
        Assert.Equal(2, clicks);
    });

    // ---------------------------------------------------------------- actions and keymaps

    sealed record Save;
    sealed record Close;
    sealed record GoTo(int Line);

    static Keymap Keys() => new Keymap()
        .Bind("secondary-s", new Save())
        .Bind("escape", new Close())
        .Bind("escape", new Close(), context: "Dialog")
        .Bind("ctrl-g", new GoTo(10), context: "Editor")
        .Bind("cmd-k cmd-s", new GoTo(99));

    [Fact]
    public void A_key_binding_dispatches_its_action_to_the_nearest_handler_on_the_focus_path() => Run(_ =>
    {
        var log = new List<string>();
        Node editor = default, outside = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<Save>(_ => log.Add("app save")).Children(
            Div().KeyContext("Editor").OnAction<GoTo>(g => log.Add("goto " + g.Line)).OnAction<Save>(_ => log.Add("editor save"))
                .Child(editor = Div().W(100).H(40).Focusable()),
            outside = Div().W(100).H(40).Focusable()));
        w.Keymap = Keys();
        w.Draw();
        editor.Focus();
        Assert.True(w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary)));
        Assert.True(w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)));
        outside.Focus();
        Assert.True(w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary)));
        Assert.False(w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)));   // its context is not on the path
        Assert.Equal(["editor save", "goto 10", "app save"], log);
        Assert.True(w.DispatchAction(new GoTo(3)) == false);                    // nobody outside the editor handles it
        editor.Focus();
        Assert.True(w.DispatchAction(new GoTo(3)));
        Assert.Equal("goto 3", log[^1]);
    });

    [Fact]
    public void A_nearer_context_wins_an_unhandled_action_lets_the_next_binding_try_and_sequences_wait_for_their_next_key() => Run(d =>
    {
        var log = new List<string>();
        Node field = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .OnAction<Close>(_ => log.Add("close window")).OnAction<GoTo>(g => log.Add("goto " + g.Line))
            .Child(Div().KeyContext("Dialog").Child(field = Div().W(100).H(40).Focusable())));
        w.Keymap = Keys();
        w.Draw();
        field.Focus();
        // The Dialog binding is nearer, but nothing in the dialog handles Close: the window's binding does.
        Assert.True(w.Dispatch(new KeyDownEvent(Key.Escape)));
        Assert.Equal(["close window"], log);
        Assert.True(w.Dispatch(new KeyDownEvent(Key.K, Modifiers.Super)));
        Assert.Single(w.PendingKeystrokes);
        Assert.True(w.Dispatch(new KeyDownEvent(Key.S, Modifiers.Super)));
        Assert.Equal("goto 99", log[^1]);
        Assert.Empty(w.PendingKeystrokes);
        // A sequence left too long starts again.
        w.Dispatch(new KeyDownEvent(Key.K, Modifiers.Super));
        d.UseManualTime(d.Now + Dispatcher.Ticks(TimeSpan.FromSeconds(2)));
        w.Dispatch(new KeyDownEvent(Key.S, Modifiers.Super));
        Assert.Equal(1, log.Count(l => l == "goto 99"));   // cmd-s alone binds nothing
    });

    [Fact]
    public void Keystrokes_parse_and_print() 
    {
        Assert.Equal(new Keystroke(Key.P, Modifiers.Control | Modifiers.Shift), Keystroke.Parse("ctrl-shift-p"));
        Assert.Equal(new Keystroke(Key.Minus, Modifiers.Control), Keystroke.Parse("ctrl--"));
        Assert.Equal(new Keystroke(Key.F5), Keystroke.Parse("f5"));
        Assert.Equal(new Keystroke(Key.S, ModifierKeys.Primary), Keystroke.Parse("secondary-s"));
        Assert.Throws<FormatException>(() => Keystroke.Parse("hyper-s"));
        Assert.Equal(OperatingSystem.IsMacOS() ? "⇧⌘P" : "Ctrl+Shift+P",
            new Keystroke(Key.P, (OperatingSystem.IsMacOS() ? Modifiers.Super : Modifiers.Control) | Modifiers.Shift).ToString());
        var keymap = Keys();
        Assert.Equal("cmd-k cmd-s".Split(' ').Select(Keystroke.Parse), keymap.BindingsFor<GoTo>().First().Keystrokes);
    }

    // ---------------------------------------------------------------- drag and drop

    sealed record Card(string Name);

    [Fact]
    public void A_drag_carries_its_payload_to_a_target_that_takes_it_with_a_preview_and_no_click() => Run(_ =>
    {
        var dropped = new List<string>();
        int clicks = 0;
        Node source = default, target = default, refuses = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            source = Div().W(100).H(40).OnClick(_ => clicks++).Draggable(() => new Card("a"), c => Div().W(80).H(30).Child(Text(c.Name))),
            target = Div().W(200).H(100).OnDrop<Card>((c, _) => dropped.Add(c.Name)).DragOver(s => s.Bg(Blue)),
            refuses = Div().W(200).H(100).OnDrop<Card>((c, _) => dropped.Add("refused"), accept: c => c.Name != "a")));
        w.Draw();
        var start = Inside(source);
        w.Dispatch(new MouseDownEvent(start, MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(start.X + 2, start.Y)));
        Assert.False(w.IsDragging);                   // not past the slop yet
        w.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        Assert.True(w.IsDragging);
        Assert.Equal(target, w.DropTarget);
        w.Draw();
        Assert.Equal(Blue, target.Style.Background);
        w.Dispatch(new MouseMoveEvent(Inside(refuses, 20, 20)));
        Assert.False(w.DropTarget.IsAlive);
        w.Dispatch(new MouseMoveEvent(Inside(target, 30, 30)));
        w.Dispatch(new MouseUpEvent(Inside(target, 30, 30), MouseButton.Left));
        Assert.Equal(["a"], dropped);
        Assert.Equal(0, clicks);
        Assert.False(w.IsDragging);
        w.Draw();
        Assert.NotEqual(Blue, target.Style.Background);
    });

    [Fact]
    public void Escape_cancels_a_drag_and_files_from_the_system_drop_on_the_node_under_them() => Run(_ =>
    {
        var dropped = new List<string>();
        int before = UI.LiveCounts.Nodes;
        Node source = default, target = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            source = Div().W(100).H(40).Draggable(() => new Card("a"), c => Div().W(80).H(30)),
            target = Div().W(200).H(100).OnDrop<Card>((c, _) => dropped.Add(c.Name)).OnDrop<DroppedFile>((f, _) => dropped.Add(f.Path))));
        w.Draw();
        int mounted = UI.LiveCounts.Nodes;
        var start = Inside(source);
        w.Dispatch(new MouseDownEvent(start, MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        w.Draw();
        Assert.Equal(mounted + 1, UI.LiveCounts.Nodes);   // the preview
        Assert.True(w.Dispatch(new KeyDownEvent(Key.Escape)));
        w.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        Assert.Empty(dropped);
        Assert.Equal(mounted, UI.LiveCounts.Nodes);
        Assert.True(w.Dispatch(new FileDropEvent(Inside(target, 10, 10), "/tmp/photo.png")));
        Assert.False(w.Dispatch(new FileDropEvent(new Point(900, 700), "/tmp/elsewhere.png")));
        Assert.Equal(["/tmp/photo.png"], dropped);
        w.Dispose();
        Assert.Equal(before, UI.LiveCounts.Nodes);
    });

    // ---------------------------------------------------------------- themes

    [Fact]
    public void Tokens_follow_the_system_and_the_chosen_mode_and_a_provided_theme_wins_in_its_subtree() => Run(_ =>
    {
        Themes.Mode = ThemeMode.System;
        Themes.System = SystemTheme.Light;
        Node page = default, side = default, button = default;
        var w = SignalWindow.Mount(NewHost(), () => page = Div().SizeFull().Bg(t => t.Background).Children(
            ProvideTheme(() => Theme.Dark, () => side = Div().W(100).H(100).Bg(t => t.Surface)),
            button = Div().W(100).H(40).Bg(t => t.Accent).Hover(s => s.Bg(Themes.App.AccentHover))));
        w.Draw();
        Assert.Equal(Theme.Light.Background, page.Background);
        Assert.Equal(Theme.Dark.Surface, side.Background);
        w.Dispatch(new MouseMoveEvent(Inside(button)));
        w.Draw();
        Assert.Equal(Theme.Light.AccentHover, button.Style.Background);
        Themes.System = SystemTheme.Dark;
        w.Draw();
        Assert.Equal(Theme.Dark.Background, page.Background);
        Assert.Equal(Theme.Dark.AccentHover, button.Style.Background);   // a hover variant reading a token follows too
        Themes.Mode = ThemeMode.Light;
        w.Draw();
        Assert.Equal(Theme.Light.Background, page.Background);
        Assert.Equal(Theme.Dark.Surface, side.Background);
        Themes.LightTheme = Theme.Light with { Background = Red };
        Assert.Equal(Red, page.Background);
        Themes.LightTheme = Theme.Light;
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void A_state_style_reads_the_theme_provided_to_its_node_and_follows_it() => Run(_ =>
    {
        Themes.Mode = ThemeMode.Light;
        var dark = UI.Signal(true);
        Node inside = default, current = default, outside = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().FlexCol().Children(
            ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, () => Div().FlexCol().Children(
                inside = Div().W(100).H(40).Hover(s => s.Bg(t => t.AccentHover).BorderColor(t => t.Focus)),
                current = Div().W(100).H(40).Hover(s => s.TextColor(Themes.Current.Danger)))),
            outside = Div().W(100).H(40).Hover(s => s.Bg(t => t.AccentHover))));
        void HoverOver(Node n) { w.Dispatch(new MouseMoveEvent(Inside(n))); w.Draw(); }
        w.Draw();
        HoverOver(inside);
        Assert.Equal(Theme.Dark.AccentHover, inside.Style.Background);
        Assert.Equal(Theme.Dark.Focus, inside.Style.BorderColor);
        HoverOver(current);
        Assert.Equal(Theme.Dark.Danger, current.Style.TextColor);   // Themes.Current in a state style is the node's theme
        HoverOver(outside);
        Assert.Equal(Theme.Light.AccentHover, outside.Style.Background);
        HoverOver(inside);
        dark.Value = false;
        w.Draw();
        Assert.Equal(Theme.Light.AccentHover, inside.Style.Background);   // restyled while it stays hovered
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void A_text_field_takes_its_colours_from_its_theme_and_keeps_colours_the_app_gives_it() => Run(_ =>
    {
        Themes.Mode = ThemeMode.Light;
        var dark = UI.Signal(false);
        Node app = default, provided = default, given = default, ownBg = default;
        var colours = new TextFieldColors(Background: Red, Border: Green, FocusBorder: Blue, Selection: Grey, Caret: Red, Placeholder: Grey);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().FlexCol().Children(
            app = TextField("a").W(100),
            ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, () => provided = TextField("b").W(100)),
            given = TextField("c", colors: colours).W(100),
            ownBg = TextField("d").W(100).Bg(Green)));
        w.Draw();
        Assert.Equal(Theme.Light.SurfaceRaised, app.Background);
        Assert.Equal(Theme.Light.BorderStrong, app.Style.BorderColor);
        Assert.Equal(Theme.Light.SurfaceRaised, provided.Background);
        Assert.Equal(Red, given.Background);
        Themes.Mode = ThemeMode.Dark;
        w.Draw();
        Assert.Equal(Theme.Dark.SurfaceRaised, app.Background);
        Assert.Equal(Theme.Dark.BorderStrong, app.Style.BorderColor);
        Assert.Equal(Theme.Light.SurfaceRaised, provided.Background);   // its own theme is still light
        Assert.Equal(Red, given.Background);
        Assert.Equal(Green, given.Style.BorderColor);
        Assert.Equal(Green, ownBg.Background);                          // set by the app, so it stays
        Assert.Equal(Theme.Dark.BorderStrong, ownBg.Style.BorderColor);
        dark.Value = true;
        w.Draw();
        Assert.Equal(Theme.Dark.SurfaceRaised, provided.Background);
        app.Focus();
        w.Draw();
        Assert.Equal(Theme.Dark.Focus, app.Style.BorderColor);
        Themes.Mode = ThemeMode.Light;
        w.Draw();
        Assert.Equal(Theme.Light.Focus, app.Style.BorderColor);
        Assert.Equal(Theme.Light.SurfaceRaised, app.Background);
        Themes.Mode = ThemeMode.System;
    });

    [Fact]
    public void Theme_and_function_bindings_work_on_any_styled_node() => Run(_ =>
    {
        Themes.Mode = ThemeMode.Light;
        var hide = UI.Signal(false);
        VirtualList<int> list = null!;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            list = VirtualList(() => (IReadOnlyList<int>)[1, 2, 3], 20, r => Text(() => $"{r.Item}"))
                .W(100).H(100).Bg(t => t.Surface).BorderColor(t => t.Border).Hidden(() => hide.Value)));
        w.Draw();
        Assert.Equal(Theme.Light.Surface, list.Node.Background);
        Assert.Equal(Theme.Light.Border, list.Node.Style.BorderColor);
        Themes.Mode = ThemeMode.Dark;
        hide.Value = true;
        w.Draw();
        Assert.Equal(Theme.Dark.Surface, list.Node.Background);
        Assert.True(list.Node.Style.Hidden);
        Themes.Mode = ThemeMode.System;
    });
}
