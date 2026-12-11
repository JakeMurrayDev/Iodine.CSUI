using System.Runtime.ExceptionServices;
using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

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

    static readonly Context<int> Depth = new(-1);
    static readonly Context<double> Scale = new(-1);

    [Fact]
    public void Contexts_of_different_types_do_not_hide_one_another() => Run(_ =>
    {
        // The first context made of each type once shared a key, so the nearer one hid the other.
        (int, double, string) seen = default;
        var w = SignalWindow.Mount(NewHost(), () => Provide(Depth, 3, () => Provide(Scale, 2.5, () => Provide(Name, "n", () =>
        {
            seen = (Depth.Value, Scale.Value, Name.Value);
            return Div();
        }))));
        Assert.Equal((3, 2.5, "n"), seen);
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

    [Fact]
    public void A_timer_or_frame_callback_that_throws_inside_a_boundary_shows_its_fallback() => Run(d =>
    {
        Node root = default;
        int ticks = 0;
        var w = SignalWindow.Mount(NewHost(), () => root = Div().SizeFull().Children(
            Div().ErrorBoundary(() =>
            {
                UI.After(TimeSpan.FromMilliseconds(10), () => throw new InvalidOperationException("timer"));
                return Div().Child(Text("waiting"));
            }, Fallback),
            Div().ErrorBoundary(() =>
            {
                UI.EveryFrame(_ => { if (++ticks == 2) throw new InvalidOperationException("frame"); });
                return Div().Child(Text("ticking"));
            }, Fallback)));
        w.Draw();
        Assert.Equal("waiting|ticking", TextIn(root));
        d.AdvanceTime(TimeSpan.FromMilliseconds(20));
        d.RunDue();
        Assert.Equal("failed: timer|ticking", TextIn(root));
        w.Draw();
        Assert.Equal("failed: timer|failed: frame", TextIn(root));
        w.Draw();
        Assert.Equal(2, ticks);   // the content went, and its frame callback with it
        w.Dispose();
    });

    [Fact]
    public void A_failed_load_read_through_Value_shows_the_boundary_and_one_read_through_State_stays_where_it_is() => Run(d =>
    {
        var later = new TaskCompletionSource<string>();
        Resource<string> local = null!;
        Node root = default;
        var w = SignalWindow.Mount(NewHost(), () => root = Div().Children(
            Div().ErrorBoundary(() =>
            {
                var r = UI.Resource(() => "now", (_, _) => Task.FromException<string>(new IOException("offline")));
                return Div().Child(Text(() => r.Value ?? "loading"));
            }, Fallback),
            Div().ErrorBoundary(() =>
            {
                var r = UI.Resource(() => "later", (_, _) => later.Task);
                return Div().Child(Text(() => r.Value ?? "loading"));
            }, Fallback),
            Div().Child(Text(() =>
            {
                local ??= UI.Resource(() => "here", (_, _) => later.Task);
                return local.State == ResourceState.Errored ? "could not load: " + local.Error!.Message : local.Value ?? "loading";
            }))));
        Assert.Equal("failed: offline|loading|loading", TextIn(root));
        later.SetException(new IOException("timed out"));
        // Each failure comes back through the dispatcher, posted from whichever thread the task completes on.
        for (int i = 0; i < 200 && !TextIn(root).EndsWith("timed out"); i++) { d.RunDue(); Thread.Sleep(5); }
        Assert.Equal("failed: offline|failed: timed out|could not load: timed out", TextIn(root));
        Assert.Null(local.Latest);   // Latest never throws
        w.Dispose();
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
    public void A_colour_bound_before_a_component_state_that_is_off_still_draws() => Run(_ =>
    {
        // A slider marks its track with Dragging, off until a drag, after the app has given the track its colour.
        // The first state moved the bound background into the node's base style and left the node unresolved,
        // so the track drew with no background until a state changed.
        var dragging = UI.Signal(false);
        Node token = default, bound = default, text = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            token = Div().W(100).H(10).Bg(static t => t.BorderStrong).State(NodeStates.Dragging, () => dragging.Value),
            bound = Div().W(100).H(10).Bg(() => Grey).State(NodeStates.Dragging, () => dragging.Value),
            text = Div().W(100).H(10).TextColor(() => Green).State(NodeStates.Checked, false)));
        w.Draw();
        Assert.Equal(Themes.Current.BorderStrong, token.Style.Background);
        Assert.Equal(Grey, bound.Style.Background);
        Assert.Equal(Green, text.Style.TextColor);
        dragging.Value = true;
        w.Draw();
        Assert.Equal(Themes.Current.BorderStrong, token.Style.Background);
        Assert.Equal(Grey, bound.Style.Background);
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

    sealed record Insert;
    sealed record Pick(string Pane);

    [Fact]
    public void Context_expressions_test_names_values_and_what_holds_what_and_the_deepest_match_wins() => Run(_ =>
    {
        var log = new List<string>();
        var mode = UI.Signal("normal");
        Node field = default, plain = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().KeyContext("Workspace")
            .OnAction<Insert>(_ => log.Add("insert")).OnAction<Close>(_ => log.Add("close")).OnAction<GoTo>(g => log.Add("goto " + g.Line))
            .Children(
                Div().KeyContext("Pane").Child(
                    Div().KeyContext("Editor").KeyContext("mode", () => mode.Value).KeyContext("lang", "cs")
                        .Child(field = Div().W(100).H(40).Focusable())),
                plain = Div().W(100).H(40).Focusable()));
        w.Keymap = new Keymap()
            .Bind("i", new Insert(), "Editor && mode == normal")
            .Bind("escape", new Close(), "Editor && mode != normal")
            .Bind("ctrl-g", new GoTo(1), "Workspace > Editor")
            .Bind("ctrl-g", new GoTo(2), "Workspace")                       // shallower: loses to the one above in the editor
            .Bind("ctrl-h", new GoTo(3), "(Pane || Sidebar) > !Pane && lang == cs")
            .Bind("ctrl-j", new GoTo(4), "Editor > Workspace");             // the wrong way round: never
        w.Draw();
        field.Focus();
        Assert.True(w.Dispatch(new KeyDownEvent(Key.I)));
        Assert.False(w.Dispatch(new KeyDownEvent(Key.Escape)));
        mode.Value = "insert";
        Assert.False(w.Dispatch(new KeyDownEvent(Key.I)));
        Assert.True(w.Dispatch(new KeyDownEvent(Key.Escape)));
        Assert.True(w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)));
        Assert.True(w.Dispatch(new KeyDownEvent(Key.H, Modifiers.Control)));
        Assert.False(w.Dispatch(new KeyDownEvent(Key.J, Modifiers.Control)));
        plain.Focus();
        Assert.True(w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)));
        Assert.Equal(["insert", "close", "goto 1", "goto 3", "goto 2"], log);

        Assert.Equal("expected ')'", Message(() => new Keymap().Bind("a", new Insert(), "(Editor && mode == x")));
        Assert.Equal("expected a name, found '&'", Message(() => new Keymap().Bind("a", new Insert(), "Editor && && x")));
        Assert.Equal("unexpected ')'", Message(() => new Keymap().Bind("a", new Insert(), "Editor)")));

        static string Message(Action bind)
        {
            var e = Assert.Throws<FormatException>(bind);
            return e.Message[(e.Message.IndexOf(": ", StringComparison.Ordinal) + 2)..e.Message.LastIndexOf(" at ", StringComparison.Ordinal)];
        }
    });

    [Fact]
    public void A_keymap_file_layers_over_code_says_where_it_is_wrong_and_a_broken_one_changes_nothing() => Run(_ =>
    {
        Keymap.Register("test::Save", () => new Save());
        Keymap.Register("test::GoTo", (double line) => new GoTo((int)line));
        Keymap.Register("test::Pick", (string pane) => new Pick(pane));
        var log = new List<string>();
        Node field = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .OnAction<Save>(_ => log.Add("save")).OnAction<GoTo>(g => log.Add("goto " + g.Line)).OnAction<Pick>(p => log.Add("pick " + p.Pane))
            .OnKeyDown(k => { log.Add("key " + k.Key); return true; })
            .Child(Div().KeyContext("Editor").Child(field = Div().W(100).H(40).Focusable())));
        var keymap = w.Keymap = new Keymap().Bind("secondary-s", new Save()).Bind("ctrl-g", new GoTo(1));
        w.Draw();
        field.Focus();

        var errors = keymap.Load("""
            // the user's keys
            [
              { "bindings": { "ctrl-g": ["test::GoTo", 42], "ctrl-p": ["test::Pick", "left"], } },
              { "context": "Editor", "bindings": { "secondary-s": null } },
              { "context": "Editor &&", "bindings": { "ctrl-x": "test::Save" } },
              { "bindings": { "ctrl-y": "test::Nope", "hyper-q": "test::Save", "ctrl-z": ["test::GoTo", "ten"] }, "colour": 1 }
            ]
            """);
        Assert.Equal([   // as strings sort: 6:103 before 6:29
            "5:16: Key context 'Editor &&': expected a name at 10.",
            "6:103: unknown property \"colour\" (a section has \"context\" and \"bindings\")",
            "6:29: unknown action \"test::Nope\" (register it with Keymap.Register)",
            "6:43: Unknown modifier 'hyper' in 'hyper-q'.",
            "6:78: \"test::GoTo\" takes a number",
        ], errors.Select(e => e.ToString()).Order());

        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));             // the file's binding is newer than the code's
        w.Dispatch(new KeyDownEvent(Key.P, Modifiers.Control));
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary));          // taken away in the editor: on to the handler
        Assert.Equal(["goto 42", "pick left", "key S"], log);

        Assert.Single(keymap.Load("[ { \"bindings\": { \"ctrl-g\": "));   // half written: what it bound stays
        log.Clear();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        Assert.Equal(["goto 42"], log);

        Assert.Empty(keymap.Load("[]"));                                       // emptied: the code's bindings are back
        log.Clear();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary));
        Assert.Equal(["goto 1", "save"], log);
    });

    [Fact]
    public void A_watched_keymap_file_loads_again_when_it_changes() => Run(d =>
    {
        Keymap.Register("test::GoTo", (double line) => new GoTo((int)line));
        var dir = Directory.CreateTempSubdirectory("iodine-keymap-");
        var path = Path.Combine(dir.FullName, "keymap.json");
        File.WriteAllText(path, """[ { "bindings": { "ctrl-g": ["test::GoTo", 1] } } ]""");
        var log = new List<string>();
        var heard = new List<int>();
        Node field = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<GoTo>(g => log.Add("goto " + g.Line))
            .Child(field = Div().W(100).H(40).Focusable()));
        var keymap = w.Keymap = new Keymap();
        using (keymap.Watch(path, e => heard.Add(e.Count)))
        {
            w.Draw();
            field.Focus();
            w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
            File.WriteAllText(path, """[ { "bindings": { "ctrl-g": ["test::GoTo", 2] } } ]""");
            for (int i = 0; i < 400 && heard.Count < 2; i++) { d.RunDue(); Thread.Sleep(10); }
            w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        }
        dir.Delete(recursive: true);
        Assert.Equal(["goto 1", "goto 2"], log);
        Assert.All(heard, n => Assert.Equal(0, n));
    });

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

    [Fact]
    public void Something_held_over_the_window_from_another_app_marks_the_innermost_node_that_takes_files_or_text() => Run(_ =>
    {
        var dropped = new List<string>();
        Node outer = default, files = default, text = default, plain = default, disabled = default;
        var w = SignalWindow.Mount(NewHost(), () => outer = Div().SizeFull().DragOver(s => s.Bg(Grey)).OnDrop<DroppedFile>((f, _) => dropped.Add("outer " + f.Path)).Children(
            files = Div().W(200).H(80).DragOver(s => s.Bg(Blue)).OnDrop<DroppedFile>((f, _) => dropped.Add("files " + f.Path), accept: f => f.Path.EndsWith(".png")),
            text = Div().W(200).H(80).DragOver(s => s.Bg(Green)).OnDrop<DroppedText>((t, _) => dropped.Add("text " + t.Text)),
            plain = Div().W(200).H(80),
            disabled = Div().W(200).H(80).Disabled(() => true).OnDrop<DroppedText>((t, _) => dropped.Add("disabled"))));
        w.Draw();

        Assert.True(w.Dispatch(new DropHoverEvent(Inside(files))));
        Assert.True(files.States().HasFlag(NodeStates.DragOver));
        Assert.Equal(files, w.DropTarget);
        Assert.True(w.Dispatch(new DropHoverEvent(Inside(text))));   // what it holds is unknown yet: text takers count too
        Assert.False(files.States().HasFlag(NodeStates.DragOver));
        Assert.True(text.States().HasFlag(NodeStates.DragOver));
        w.Dispatch(new DropHoverEvent(Inside(plain)));               // nothing there takes it: the ancestor that does
        Assert.True(outer.States().HasFlag(NodeStates.DragOver));
        w.Dispatch(new DropHoverEvent(Inside(disabled)));
        Assert.Equal(outer, w.DropTarget);
        w.Dispatch(new DropHoverEvent(default, Ended: true));        // it left
        Assert.False(outer.States().HasFlag(NodeStates.DragOver));
        Assert.False(w.DropTarget.IsAlive);

        // Dropped: files to file takers (accept decides now), text to text takers.
        w.Dispatch(new DropHoverEvent(Inside(files)));
        Assert.True(w.Dispatch(new FileDropEvent(Inside(files), "/tmp/a.png")));
        Assert.True(w.Dispatch(new FileDropEvent(Inside(files), "/tmp/b.txt")));    // not accepted: the outer node takes it
        w.Dispatch(new DropHoverEvent(default, Ended: true));
        Assert.True(w.Dispatch(new TextDropEvent(Inside(text), "hello")));
        Assert.False(w.Dispatch(new TextDropEvent(Inside(plain), "nobody")));
        Assert.False(w.Dispatch(new TextDropEvent(Inside(disabled), "nobody")));
        Assert.Equal(["files /tmp/a.png", "outer /tmp/b.txt", "text hello"], dropped);
        Assert.Equal(NodeStates.None, files.States() & NodeStates.DragOver);
        w.Dispose();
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
