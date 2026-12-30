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
        seen.Should().Equal(["none", "outer", "inner", "none"]);
        w.Dispose();
    });

    static readonly Context<int> Depth = new(-1);
    static readonly Context<double> Scale = new(-1);

    [Fact]
    public void Contexts_of_different_types_do_not_hide_one_another() => Run(_ =>
    {
        (int, double, string) seen = default;
        var w = SignalWindow.Mount(NewHost(), () => Provide(Depth, 3, () => Provide(Scale, 2.5, () => Provide(Name, "n", () =>
        {
            seen = (Depth.Value, Scale.Value, Name.Value);
            return Div();
        }))));
        seen.Should().Be((3, 2.5, "n"));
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
                .Bind(() => tick.Value, (n, t) => { if (t > 0) { seen.Add($"bind {Name.Value}"); } })));
        w.Draw();
        show.Value = true;
        items.Value = [1, 2];
        tick.Value = 1;
        seen.Should().Equal(["show app", "row 1 app", "row 2 app", "bind app"]);
        Name.IsProvided.Should().BeFalse();
        w.Dispose();
    });

    static Node Fallback(Exception e, Action retry) => Div().Child(Text("failed: " + e.Message));

    static string TextIn(Node n)
    {
        var parts = new List<string>();
        void Walk(Node x)
        {
            if ((UiStore.Current.Ui[x.Id].Flags & UiFlags.Text) != 0)
            {
                parts.Add(x.Text);
            }

            foreach (var c in x.ChildNodes)
            {
                Walk(c);
            }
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
        TextIn(root).Should().Be("before|failed: broken|after");
        w.Dispose();
        UI.LiveCounts.Nodes.Should().Be(before);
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
        TextIn(root).Should().Be("value 1");
        value.Value = -1;
        TextIn(root).Should().Be("failed: negative");
        value.Value = 5;
        TextIn(root).Should().Be("failed: negative");
        retry();
        TextIn(root).Should().Be("value 5");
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
        w.Dispatch(new MouseUpEvent(at, MouseButton.Left)).Should().BeTrue();
        TextIn(root).Should().Be("failed: click");
    });

    [Fact]
    public void Without_a_boundary_an_error_is_thrown_on_and_a_failing_fallback_goes_to_the_next_boundary_out() => Run(_ =>
    {
        var value = UI.Signal(1);
        var w = SignalWindow.Mount(NewHost(), () => Div().Child(Text(() => value.Value < 0 ? throw new ArgumentException("bare") : "ok")));
        FluentActions.Invoking(() => value.Value = -1).Should().ThrowExactly<ArgumentException>();
        w.Dispose();

        Node root = default;
        var w2 = SignalWindow.Mount(NewHost(), () => root = Div().ErrorBoundary(
            () => Div().ErrorBoundary(() => throw new InvalidOperationException("inner"), (e, _) => throw new InvalidOperationException("fallback too")),
            Fallback));
        TextIn(root).Should().Be("failed: fallback too");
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
                UI.EveryFrame(_ => { if (++ticks == 2) { throw new InvalidOperationException("frame"); } });
                return Div().Child(Text("ticking"));
            }, Fallback)));
        w.Draw();
        TextIn(root).Should().Be("waiting|ticking");
        d.AdvanceTime(TimeSpan.FromMilliseconds(20));
        d.RunDue();
        TextIn(root).Should().Be("failed: timer|ticking");
        w.Draw();
        TextIn(root).Should().Be("failed: timer|failed: frame");
        w.Draw();
        ticks.Should().Be(2);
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
        TextIn(root).Should().Be("failed: offline|loading|loading");
        later.SetException(new IOException("timed out"));
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(10) && TextIn(root) != "failed: offline|failed: timed out|could not load: timed out")
        {
            d.RunDue();
            Thread.Sleep(5);
        }
        TextIn(root).Should().Be("failed: offline|failed: timed out|could not load: timed out");
        local.Latest.Should().BeNull();
        w.Dispose();
    });

    [Fact]
    public void Hover_and_press_restyle_a_node_and_the_pressed_style_wins() => Run(_ =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().W(100).H(40).Bg(Grey).Hover(s => s.Bg(Blue)).Active(s => s.Bg(Red).P(4))));
        w.Draw();
        box.Style.Background.Should().Be(Grey);
        var at = Inside(box);
        w.Dispatch(new MouseMoveEvent(at));
        w.Draw();
        box.Style.Background.Should().Be(Blue);
        box.States().Should().Be(NodeStates.Hover);
        w.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        w.Draw();
        box.Style.Background.Should().Be(Red);
        box.Style.Padding.Left.Should().Be(4);
        w.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(600, 600)));
        w.Draw();
        box.Style.Background.Should().Be(Grey);
        box.Style.Padding.Left.Should().Be(0);
    });

    [Fact]
    public void A_hover_colour_is_restyled_in_place_without_a_repaint() => Run(_ =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().W(100).H(40).Hover(s => s.Bg(Blue))));
        w.Draw();
        int quad = UiStoreQuad(box);
        (quad >= 0).Should().BeTrue();
        w.Dispatch(new MouseMoveEvent(Inside(box)));
        w.Draw();
        UiStoreQuad(box).Should().Be(quad);
        box.Style.Background.Should().Be(Blue);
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
        box.Style.Background.Should().Be(Grey);
        w.Dispatch(new MouseMoveEvent(Inside(box)));
        colour.Value = Green;
        w.Draw();
        box.Style.Background.Should().Be(Blue);
        w.Dispatch(new MouseMoveEvent(new Point(600, 600)));
        w.Draw();
        box.Style.Background.Should().Be(Green);
    });

    [Fact]
    public void A_colour_bound_before_a_component_state_that_is_off_still_draws() => Run(_ =>
    {
        var dragging = UI.Signal(false);
        Node token = default, bound = default, text = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Children(
            token = Div().W(100).H(10).Bg(static t => t.BorderStrong).State(NodeStates.Dragging, () => dragging.Value),
            bound = Div().W(100).H(10).Bg(() => Grey).State(NodeStates.Dragging, () => dragging.Value),
            text = Div().W(100).H(10).TextColor(() => Green).State(NodeStates.Checked, false)));
        w.Draw();
        token.Style.Background.Should().Be(Themes.Current.BorderStrong);
        bound.Style.Background.Should().Be(Grey);
        text.Style.TextColor.Should().Be(Green);
        dragging.Value = true;
        w.Draw();
        token.Style.Background.Should().Be(Themes.Current.BorderStrong);
        bound.Style.Background.Should().Be(Grey);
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
        a.IsFocused.Should().BeTrue();
        a.States().Should().Be(NodeStates.Focused | NodeStates.FocusVisible | NodeStates.FocusWithin);
        a.Style.BorderColor.Should().Be(Red);
        group.Style.BorderColor.Should().Be(Green);
        Click(w, Inside(b));
        Click(w, Inside(a));
        w.Draw();
        a.Style.Background.Should().Be(Blue);
        a.Style.BorderColor.Should().NotBe(Red);
        Click(w, new Point(600, 600));
        w.Draw();
        group.Style.BorderColor.Should().NotBe(Green);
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
        clicks.Should().Be(1);
        button.IsFocused.Should().BeTrue();
        off.Value = true;
        w.Draw();
        button.IsFocused.Should().BeFalse();
        panel.Style.Background.Should().Be(Grey);
        Click(w, Inside(button));
        w.Dispatch(new KeyDownEvent(Key.Tab));
        other.IsFocused.Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.Tab));
        other.IsFocused.Should().BeTrue();
        clicks.Should().Be(1);
        keys.Should().Be(0);
        off.Value = false;
        Click(w, Inside(button));
        clicks.Should().Be(2);
    });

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
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)).Should().BeTrue();
        outside.Focus();
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)).Should().BeFalse();
        log.Should().Equal(["editor save", "goto 10", "app save"]);
        (w.DispatchAction(new GoTo(3)) == false).Should().BeTrue();
        editor.Focus();
        w.DispatchAction(new GoTo(3)).Should().BeTrue();
        log[^1].Should().Be("goto 3");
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
        w.Dispatch(new KeyDownEvent(Key.Escape)).Should().BeTrue();
        log.Should().Equal(["close window"]);
        w.Dispatch(new KeyDownEvent(Key.K, Modifiers.Super)).Should().BeTrue();
        w.PendingKeystrokes.Should().ContainSingle();
        w.Dispatch(new KeyDownEvent(Key.S, Modifiers.Super)).Should().BeTrue();
        log[^1].Should().Be("goto 99");
        w.PendingKeystrokes.Should().BeEmpty();
        w.Dispatch(new KeyDownEvent(Key.K, Modifiers.Super));
        d.UseManualTime(d.Now + Dispatcher.Ticks(TimeSpan.FromSeconds(2)));
        w.Dispatch(new KeyDownEvent(Key.S, Modifiers.Super));
        log.Count(l => l == "goto 99").Should().Be(1);
    });

    [Fact]
    public void Keystrokes_parse_and_print()
    {
        Keystroke.Parse("ctrl-shift-p").Should().Be(new Keystroke(Key.P, Modifiers.Control | Modifiers.Shift));
        Keystroke.Parse("ctrl--").Should().Be(new Keystroke(Key.Minus, Modifiers.Control));
        Keystroke.Parse("f5").Should().Be(new Keystroke(Key.F5));
        Keystroke.Parse("secondary-s").Should().Be(new Keystroke(Key.S, ModifierKeys.Primary));
        FluentActions.Invoking(() => Keystroke.Parse("hyper-s")).Should().ThrowExactly<FormatException>();
        new Keystroke(Key.P, (OperatingSystem.IsMacOS() ? Modifiers.Super : Modifiers.Control) | Modifiers.Shift).ToString().Should().Be(OperatingSystem.IsMacOS() ? "⇧⌘P" : "Ctrl+Shift+P");
        var keymap = Keys();
        keymap.BindingsFor<GoTo>().First().Keystrokes.Should().Equal("cmd-k cmd-s".Split(' ').Select(Keystroke.Parse));
    }

    [Theory]
    [InlineData(PlatformKind.MacOS, "⇧⌘P", "⌥⌫", "⌃⌘↩")]
    [InlineData(PlatformKind.IOS, "⇧⌘P", "⌥⌫", "⌃⌘↩")]
    [InlineData(PlatformKind.Linux, "Ctrl+Shift+P", "Ctrl+Backspace", "Ctrl+Win+Enter")]
    [InlineData(PlatformKind.Windows, "Ctrl+Shift+P", "Ctrl+Backspace", "Ctrl+Win+Enter")]
    [InlineData(PlatformKind.Android, "Ctrl+Shift+P", "Ctrl+Backspace", "Ctrl+Win+Enter")]
    public void Shortcuts_take_the_keys_of_the_platforms_own_keyboard_and_show_as_its_menus_do(PlatformKind platform, string palette, string word, string both)
    {
        var keys = ModifierKeys.On(platform);
        new Keystroke(Key.P, keys.Primary | Modifiers.Shift).TextOn(platform).Should().Be(palette);
        new Keystroke(Key.Backspace, keys.Word).TextOn(platform).Should().Be(word);
        new Keystroke(Key.Enter, Modifiers.Control | Modifiers.Super).TextOn(platform).Should().Be(both);
        keys.Line.Should().Be(platform.IsApple() ? Modifiers.Super : Modifiers.None);
        keys.Primary.Should().Be(PlatformConventions.For(platform).ToggleModifier, "a click adds to a selection with the key shortcuts take");
    }

    [Fact]
    public void The_running_platforms_keys_are_the_ones_shortcuts_take() =>
        (ModifierKeys.Primary, ModifierKeys.Word, ModifierKeys.Line).Should().Be(ModifierKeys.On(PlatformConventions.RunningPlatform));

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
            .Bind("ctrl-g", new GoTo(2), "Workspace")
            .Bind("ctrl-h", new GoTo(3), "(Pane || Sidebar) > !Pane && lang == cs")
            .Bind("ctrl-j", new GoTo(4), "Editor > Workspace");
        w.Draw();
        field.Focus();
        w.Dispatch(new KeyDownEvent(Key.I)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.Escape)).Should().BeFalse();
        mode.Value = "insert";
        w.Dispatch(new KeyDownEvent(Key.I)).Should().BeFalse();
        w.Dispatch(new KeyDownEvent(Key.Escape)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.H, Modifiers.Control)).Should().BeTrue();
        w.Dispatch(new KeyDownEvent(Key.J, Modifiers.Control)).Should().BeFalse();
        plain.Focus();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control)).Should().BeTrue();
        log.Should().Equal(["insert", "close", "goto 1", "goto 3", "goto 2"]);

        Message(() => new Keymap().Bind("a", new Insert(), "(Editor && mode == x")).Should().Be("expected ')'");
        Message(() => new Keymap().Bind("a", new Insert(), "Editor && && x")).Should().Be("expected a name, found '&'");
        Message(() => new Keymap().Bind("a", new Insert(), "Editor)")).Should().Be("unexpected ')'");

        static string Message(Action bind)
        {
            var e = FluentActions.Invoking(bind).Should().ThrowExactly<FormatException>().Which;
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
        errors.Select(e => e.ToString()).Order().Should().Equal([
            "5:16: Key context 'Editor &&': expected a name at 10.",
            "6:103: unknown property \"colour\" (a section has \"context\" and \"bindings\")",
            "6:29: unknown action \"test::Nope\" (register it with Keymap.Register)",
            "6:43: Unknown modifier 'hyper' in 'hyper-q'.",
            "6:78: \"test::GoTo\" takes a number",
        ]);

        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        w.Dispatch(new KeyDownEvent(Key.P, Modifiers.Control));
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary));
        log.Should().Equal(["goto 42", "pick left", "key S"]);

        keymap.Load("[ { \"bindings\": { \"ctrl-g\": ").Should().ContainSingle();
        log.Clear();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        log.Should().Equal(["goto 42"]);

        keymap.Load("[]").Should().BeEmpty();
        log.Clear();
        w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        w.Dispatch(new KeyDownEvent(Key.S, ModifierKeys.Primary));
        log.Should().Equal(["goto 1", "save"]);
    });

    static Task RunAsync(Action<Dispatcher> body) => Task.Factory.StartNew(() => Run(body),
        TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    [Fact]
    public Task A_watched_keymap_file_loads_again_when_it_changes() => RunAsync(d =>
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
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (heard.Count < 2 && waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                d.RunDue();
                d.AdvanceTime(Keymap.FileWatch.Quiet);
                Thread.Sleep(5);
            }
            w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
        }
        dir.Delete(recursive: true);
        log.Should().Equal(["goto 1", "goto 2"]);
        heard.Should().AllSatisfy(n => n.Should().Be(0));
    });

    [Fact]
    public void A_watched_keymap_file_loads_once_its_changes_stop_however_late_they_are_heard_and_reports_trouble_watching() => Run(d =>
    {
        Keymap.Register("test::GoTo", (double line) => new GoTo((int)line));
        var dir = Directory.CreateTempSubdirectory("iodine-keymap-");
        var path = Path.Combine(dir.FullName, "keymap.json");
        void Save(int line) => File.WriteAllText(path, "[ { \"bindings\": { \"ctrl-g\": [\"test::GoTo\", " + line + "] } } ]");
        Save(1);
        var log = new List<string>();
        var loads = new List<string>();
        Node field = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().OnAction<GoTo>(g => log.Add("goto " + g.Line))
            .Child(field = Div().W(100).H(40).Focusable()));
        var keymap = w.Keymap = new Keymap();
        var watch = new Keymap.FileWatch(keymap, path, e => loads.Add(string.Join(" | ", e)), listen: false);
        void Heard(Exception? trouble = null)
        {
            var t = new Thread(() => watch.Heard(trouble));
            t.Start();
            t.Join();
            d.RunDue();
        }
        string Press()
        {
            log.Clear();
            w.Dispatch(new KeyDownEvent(Key.G, Modifiers.Control));
            return log.Single();
        }
        var quiet = Keymap.FileWatch.Quiet;
        w.Draw();
        field.Focus();
        loads.Should().Equal([""]);
        Press().Should().Be("goto 1");

        Save(2);
        Heard();
        d.AdvanceTime(quiet / 2);
        Save(3);
        Heard();
        d.AdvanceTime(quiet / 2);
        loads.Should().HaveCount(1);
        Press().Should().Be("goto 1");
        d.AdvanceTime(quiet / 2);
        loads.Should().Equal(["", ""]);
        Press().Should().Be("goto 3");

        Save(4);
        d.AdvanceTime(TimeSpan.FromSeconds(30));
        loads.Should().HaveCount(2);
        Heard();
        Heard();
        d.AdvanceTime(quiet);
        loads.Should().Equal(["", "", ""]);
        Press().Should().Be("goto 4");

        Save(5);
        Heard(new InternalBufferOverflowException("Too many changes at once."));
        d.AdvanceTime(quiet);
        loads[^1].Should().Be("0:0: could not watch the file: Too many changes at once.");
        Press().Should().Be("goto 5");
        Heard();
        d.AdvanceTime(quiet);
        loads[^1].Should().BeEmpty();

        File.Delete(path);
        Heard();
        d.AdvanceTime(quiet);
        loads[^1].Should().StartWith("0:0: could not read the file: ");
        Press().Should().Be("goto 5");

        Save(6);
        Heard();
        watch.Dispose();
        d.AdvanceTime(quiet);
        Heard();
        d.AdvanceTime(quiet);
        loads.Should().HaveCount(6);
        Press().Should().Be("goto 5");
        dir.Delete(recursive: true);
    });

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
        w.IsDragging.Should().BeFalse();
        w.Dispatch(new MouseMoveEvent(Inside(target, 20, 20)));
        w.IsDragging.Should().BeTrue();
        w.DropTarget.Should().Be(target);
        w.Draw();
        target.Style.Background.Should().Be(Blue);
        w.Dispatch(new MouseMoveEvent(Inside(refuses, 20, 20)));
        w.DropTarget.IsAlive.Should().BeFalse();
        w.Dispatch(new MouseMoveEvent(Inside(target, 30, 30)));
        w.Dispatch(new MouseUpEvent(Inside(target, 30, 30), MouseButton.Left));
        dropped.Should().Equal(["a"]);
        clicks.Should().Be(0);
        w.IsDragging.Should().BeFalse();
        w.Draw();
        target.Style.Background.Should().NotBe(Blue);
    });

    [Fact]
    public void A_drag_makes_its_payload_and_preview_inside_what_its_source_is_inside() => Run(_ =>
    {
        var theme = Theme.Light with { RadiusMd = 77 };
        var seen = new List<string>();
        bool bad = false;
        Node source = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().ErrorBoundary(
            () => ProvideTheme(() => theme, () => source = Div().W(100).H(40).Draggable(
                () => { seen.Add("payload " + Themes.Current.RadiusMd); return new Card("a"); },
                _ => { seen.Add("preview " + Themes.Current.RadiusMd); return bad ? throw new FormatException("bad preview") : Div().W(80).H(30); })),
            static (e, _) => Text("caught " + e.Message)));
        w.Draw();
        int mounted = UI.LiveCounts.Nodes;

        void Drag()
        {
            var start = Inside(source);
            w.Dispatch(new MouseDownEvent(start, MouseButton.Left));
            w.Dispatch(new MouseMoveEvent(new Point(start.X + 40, start.Y + 40)));
        }

        Drag();
        w.IsDragging.Should().BeTrue();
        seen.Should().Equal(["payload 77", "preview 77"]);
        w.Dispatch(new MouseUpEvent(new Point(300, 300), MouseButton.Left));
        w.Draw();
        UI.LiveCounts.Nodes.Should().Be(mounted);

        bad = true;
        Drag();
        w.IsDragging.Should().BeFalse("a drag whose preview throws never starts");
        w.Draw();
        w.Accessibility().Dump().Should().Contain("caught bad preview");
        w.Dispatch(new MouseMoveEvent(new Point(310, 300)));
        w.Dispatch(new MouseUpEvent(new Point(310, 300), MouseButton.Left));
        w.CheckInvariants();
        w.Dispose();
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
        UI.LiveCounts.Nodes.Should().Be(mounted + 1);
        w.Dispatch(new KeyDownEvent(Key.Escape)).Should().BeTrue();
        w.Dispatch(new MouseUpEvent(Inside(target, 20, 20), MouseButton.Left));
        dropped.Should().BeEmpty();
        UI.LiveCounts.Nodes.Should().Be(mounted);
        w.Dispatch(new FileDropEvent(Inside(target, 10, 10), "/tmp/photo.png")).Should().BeTrue();
        w.Dispatch(new FileDropEvent(new Point(900, 700), "/tmp/elsewhere.png")).Should().BeFalse();
        dropped.Should().Equal(["/tmp/photo.png"]);
        w.Dispose();
        UI.LiveCounts.Nodes.Should().Be(before);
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

        w.Dispatch(new DropHoverEvent(Inside(files))).Should().BeTrue();
        files.States().HasFlag(NodeStates.DragOver).Should().BeTrue();
        w.DropTarget.Should().Be(files);
        w.Dispatch(new DropHoverEvent(Inside(text))).Should().BeTrue();
        files.States().HasFlag(NodeStates.DragOver).Should().BeFalse();
        text.States().HasFlag(NodeStates.DragOver).Should().BeTrue();
        w.Dispatch(new DropHoverEvent(Inside(plain)));
        outer.States().HasFlag(NodeStates.DragOver).Should().BeTrue();
        w.Dispatch(new DropHoverEvent(Inside(disabled)));
        w.DropTarget.Should().Be(outer);
        w.Dispatch(new DropHoverEvent(default, Ended: true));
        outer.States().HasFlag(NodeStates.DragOver).Should().BeFalse();
        w.DropTarget.IsAlive.Should().BeFalse();

        w.Dispatch(new DropHoverEvent(Inside(files)));
        w.Dispatch(new FileDropEvent(Inside(files), "/tmp/a.png")).Should().BeTrue();
        w.Dispatch(new FileDropEvent(Inside(files), "/tmp/b.txt")).Should().BeTrue();
        w.Dispatch(new DropHoverEvent(default, Ended: true));
        w.Dispatch(new TextDropEvent(Inside(text), "hello")).Should().BeTrue();
        w.Dispatch(new TextDropEvent(Inside(plain), "nobody")).Should().BeFalse();
        w.Dispatch(new TextDropEvent(Inside(disabled), "nobody")).Should().BeFalse();
        dropped.Should().Equal(["files /tmp/a.png", "outer /tmp/b.txt", "text hello"]);
        (files.States() & NodeStates.DragOver).Should().Be(NodeStates.None);
        w.Dispose();
    });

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
        page.Background.Should().Be(Theme.Light.Background);
        side.Background.Should().Be(Theme.Dark.Surface);
        w.Dispatch(new MouseMoveEvent(Inside(button)));
        w.Draw();
        button.Style.Background.Should().Be(Theme.Light.AccentHover);
        Themes.System = SystemTheme.Dark;
        w.Draw();
        page.Background.Should().Be(Theme.Dark.Background);
        button.Style.Background.Should().Be(Theme.Dark.AccentHover);
        Themes.Mode = ThemeMode.Light;
        w.Draw();
        page.Background.Should().Be(Theme.Light.Background);
        side.Background.Should().Be(Theme.Dark.Surface);
        Themes.LightTheme = Theme.Light with { Background = Red };
        page.Background.Should().Be(Red);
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
        inside.Style.Background.Should().Be(Theme.Dark.AccentHover);
        inside.Style.BorderColor.Should().Be(Theme.Dark.Focus);
        HoverOver(current);
        current.Style.TextColor.Should().Be(Theme.Dark.Danger);
        HoverOver(outside);
        outside.Style.Background.Should().Be(Theme.Light.AccentHover);
        HoverOver(inside);
        dark.Value = false;
        w.Draw();
        inside.Style.Background.Should().Be(Theme.Light.AccentHover);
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
        app.Background.Should().Be(Theme.Light.SurfaceRaised);
        app.Style.BorderColor.Should().Be(Theme.Light.BorderStrong);
        provided.Background.Should().Be(Theme.Light.SurfaceRaised);
        given.Background.Should().Be(Red);
        Themes.Mode = ThemeMode.Dark;
        w.Draw();
        app.Background.Should().Be(Theme.Dark.SurfaceRaised);
        app.Style.BorderColor.Should().Be(Theme.Dark.BorderStrong);
        provided.Background.Should().Be(Theme.Light.SurfaceRaised);
        given.Background.Should().Be(Red);
        given.Style.BorderColor.Should().Be(Green);
        ownBg.Background.Should().Be(Green);
        ownBg.Style.BorderColor.Should().Be(Theme.Dark.BorderStrong);
        dark.Value = true;
        w.Draw();
        provided.Background.Should().Be(Theme.Dark.SurfaceRaised);
        app.Focus();
        w.Draw();
        app.Style.BorderColor.Should().Be(Theme.Dark.Focus);
        Themes.Mode = ThemeMode.Light;
        w.Draw();
        app.Style.BorderColor.Should().Be(Theme.Light.Focus);
        app.Background.Should().Be(Theme.Light.SurfaceRaised);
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
        list.Node.Background.Should().Be(Theme.Light.Surface);
        list.Node.Style.BorderColor.Should().Be(Theme.Light.Border);
        Themes.Mode = ThemeMode.Dark;
        hide.Value = true;
        w.Draw();
        list.Node.Background.Should().Be(Theme.Dark.Surface);
        list.Node.Style.Hidden.Should().BeTrue();
        Themes.Mode = ThemeMode.System;
    });
}
