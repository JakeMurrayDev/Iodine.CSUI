using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Focus and keyboard routing: which node gets keys, and where keys go when it doesn't want them.</summary>
public class FocusTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));

    static void Click(SignalWindow w, Node n, float dx = 2, float dy = 2)
    {
        var p = n.WindowPosition;
        var at = new Point(p.X + dx, p.Y + dy);
        w.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        w.Dispatch(new MouseUpEvent(at, MouseButton.Left));
    }

    [Fact]
    public void FocusWithin_follows_focus_and_the_nodes_holding_both_keep_it()
    {
        Node outer = default, left = default, right = default, a = default, b = default, c = default, x = default;
        static Node Group(Node n) => n.FocusWithin(s => s.Border(1));   // styled by it, so it holds the state
        var window = SignalWindow.Mount(Host, () => Div().FlexCol().Children(
            outer = Group(Div()).Children(
                left = Group(Div().Focusable()).Children(a = Group(Div().H(20).Focusable()), b = Group(Div().H(20).Focusable())),
                right = Group(Div()).Child(c = Group(Div().H(20).Focusable()))),
            x = Group(Div().H(20).Focusable())));
        window.Draw();
        bool Within(Node n) => (n.States() & NodeStates.FocusWithin) != 0;
        void Expect(params Node[] within)
        {
            foreach (var n in new[] { outer, left, right, a, b, c, x })
            {
                Within(n).Should().Be(within.Contains(n));
            }
        }
        a.Focus();
        Expect(outer, left, a);
        b.Focus();                                   // a sibling: the group and what holds it keep it
        Expect(outer, left, b);
        c.Focus();                                   // across: one side loses it, the other gains it
        Expect(outer, right, c);
        left.Focus();                                // onto the other side's group itself
        Expect(outer, left);
        a.Focus();                                   // down into what it holds
        Expect(outer, left, a);
        left.Focus();                                // back up to what holds it
        Expect(outer, left);
        x.Focus();                                   // out of all of them
        Expect(x);
        window.ClearFocus();
        Expect();
    }

    [Fact]
    public void FocusWithin_stays_on_the_nodes_holding_both_however_deep_focus_moves()
    {
        // Two focusable nodes in branches 70 levels deep that part under one node, so the node holding both lies past
        // the 64 the window notes on the new focus's path and is found by walking up instead.
        Node group = default, fork = default, deep = default, other = default, high = default;
        static Node Styled(Node n) => n.FocusWithin(s => s.Border(1));
        static Node Chain(int levels, Node leaf, ref Node top)
        {
            for (int i = 0; i < levels; i++)
            {
                leaf = Styled(Div()).Child(leaf);
            }

            return top = leaf;
        }
        Node unused = default;
        var window = SignalWindow.Mount(Host, () => Div().Child(group = Styled(Div()).Child(
            fork = Styled(Div()).Children(
                Chain(70, deep = Styled(Div().H(20).Focusable()), ref high),
                Chain(70, other = Styled(Div().H(20).Focusable()), ref unused)))));
        window.Draw();
        static bool Within(Node n) => (n.States() & NodeStates.FocusWithin) != 0;
        deep.Focus();
        (Within(group) && Within(fork) && Within(high) && Within(deep)).Should().BeTrue();
        other.Focus();
        (Within(group) && Within(fork) && Within(unused) && Within(other)).Should().BeTrue();
        (Within(deep) || Within(deep.Parent) || Within(high)).Should().BeFalse();
        deep.Focus();
        (Within(group) && Within(fork) && Within(high) && Within(deep)).Should().BeTrue();
        (Within(other) || Within(unused)).Should().BeFalse();
        window.ClearFocus();
        (Within(group) || Within(fork) || Within(high) || Within(deep)).Should().BeFalse();
    }

    [Fact]
    public void Tab_walks_focusable_nodes_in_tree_order_skipping_hidden_ones_and_wraps()
    {
        Node a = default, b = default, c = default, d = default;
        var showC = Signal(false);
        var window = SignalWindow.Mount(Host, () => Div().FlexCol()
            .Child(a = Div().H(20).Focusable())
            .Child(Div().Child(Div().H(20)).Child(b = Div().H(20).Focusable()))
            .Child(Div().Hidden(() => !showC.Value).Child(c = Div().H(20).Focusable()))
            .Child(Div().H(20))
            .Child(d = Div().H(20).Focusable()));
        window.Draw();
        window.Focused.IsAlive.Should().BeFalse();

        Press(window, Key.Tab).Should().BeTrue();
        window.Focused.Should().Be(a);
        a.IsFocused.Should().BeTrue();
        Press(window, Key.Tab);
        window.Focused.Should().Be(b);
        a.IsFocused.Should().BeFalse();
        Press(window, Key.Tab);
        window.Focused.Should().Be(d);   // c is inside a hidden box
        Press(window, Key.Tab);
        window.Focused.Should().Be(a);   // wraps

        Press(window, Key.Tab, Modifiers.Shift);
        window.Focused.Should().Be(d);
        showC.Value = true;
        Press(window, Key.Tab, Modifiers.Shift);
        window.Focused.Should().Be(c);

        // Tab with another modifier is a shortcut, not focus movement: nothing takes it here.
        Press(window, Key.Tab, Modifiers.Control).Should().BeFalse();
        window.Focused.Should().Be(c);
        window.Dispose();
    }

    [Fact]
    public void A_press_focuses_the_innermost_focusable_node_under_it_and_a_press_elsewhere_blurs()
    {
        Node outer = default, inner = default, plain = default;
        var log = new List<string>();
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol()
            .Child(outer = Div().W(200).H(100).P(20).Focusable().OnFocus(f => log.Add($"outer {f}"))
                .Child(inner = Div().W(50).H(50).Focusable().OnFocus(f => log.Add($"inner {f}"))))
            .Child(plain = Div().W(200).H(100)));
        window.Draw();

        Click(window, inner, 10, 10);
        window.Focused.Should().Be(inner);
        Click(window, outer, 5, 5);
        window.Focused.Should().Be(outer);
        Click(window, plain, 5, 5);
        window.Focused.IsAlive.Should().BeFalse();
        log.Should().Equal(["inner True", "inner False", "outer True", "outer False"]);
        window.Dispose();
    }

    [Fact]
    public void Keys_bubble_from_the_focused_node_up_until_a_handler_takes_them()
    {
        Node leaf = default;
        var log = new List<string>();
        var window = SignalWindow.Mount(Host, () => Div()
            .OnKeyDown(k => { log.Add("root"); return k.Key == Key.R; })
            .OnTextInput(t => { log.Add($"root text {t.Text}"); return true; })
            .Child(Div()
                .OnKeyDown(k => { log.Add("mid"); return k.Key == Key.M; })
                .Child(leaf = Div().H(20).Focusable().OnKeyDown(k => { log.Add("leaf"); return k.Key == Key.L; }))));
        leaf.Focus();   // before the window exists: it takes focus when mounted
        window.Draw();
        window.Focused.Should().Be(leaf);

        Press(window, Key.L).Should().BeTrue();
        log.Should().Equal(["leaf"]);
        log.Clear();
        Press(window, Key.M).Should().BeTrue();
        log.Should().Equal(["leaf", "mid"]);
        log.Clear();
        Press(window, Key.R).Should().BeTrue();
        log.Should().Equal(["leaf", "mid", "root"]);
        log.Clear();
        Press(window, Key.X).Should().BeFalse();
        log.Should().Equal(["leaf", "mid", "root"]);
        log.Clear();

        window.Dispatch(new TextInputEvent(new System.Text.Rune('q'))).Should().BeTrue();
        log.Should().Equal(["root text q"]);
        log.Clear();

        // With nothing focused, only the root is asked.
        window.ClearFocus();
        Press(window, Key.M).Should().BeFalse();
        log.Should().Equal(["root"]);
        window.Dispose();
    }

    [Fact]
    public void A_click_handler_makes_a_button_Tab_reaches_unless_it_says_it_is_not_focusable()
    {
        Node save = default, open = default, backdrop = default, later = default;
        var clicks = new List<string>();
        var window = SignalWindow.Mount(Host, () => Div().FlexCol()
            .Child(save = Div().W(80).H(20).OnClick(_ => clicks.Add("save")))
            .Child(backdrop = Div().W(80).H(20).Focusable(false).OnClick(_ => clicks.Add("backdrop")))   // before
            .Child(later = Div().W(80).H(20).OnClick(_ => clicks.Add("later")).Focusable(false))       // or after
            .Child(open = Div().W(80).H(20).OnClick(_ => clicks.Add("open"))));
        window.Draw();

        // Tab reaches the buttons, in tree order, past the two that opted out; Enter and Space click them.
        Press(window, Key.Tab);
        window.Focused.Should().Be(save);
        Press(window, Key.Enter);
        Press(window, Key.Tab);
        window.Focused.Should().Be(open);
        Press(window, Key.Space);
        window.Dispatch(new KeyUpEvent(Key.Space));
        Press(window, Key.Tab);
        window.Focused.Should().Be(save);                 // and round again
        clicks.Should().Equal(["save", "open"]);

        // The pointer still clicks the ones that opted out, and they take no focus; a button it clicks does.
        Click(window, backdrop);
        window.Focused.IsAlive.Should().BeFalse();
        Click(window, later);
        window.Focused.IsAlive.Should().BeFalse();
        int version = window.Scene.Version;
        Click(window, open);
        window.Focused.Should().Be(open);
        window.Draw();
        window.Scene.Version.Should().Be(version);        // focus from the pointer shows no ring: nothing to paint
        clicks.Should().Equal(["save", "open", "backdrop", "later", "open"]);

        // Saying it is focusable again lets it back in.
        backdrop.Focusable();
        open.Focus();
        Press(window, Key.Tab, Modifiers.Shift);            // past the one still out
        window.Focused.Should().Be(backdrop);
        window.Dispose();
    }

    [Fact]
    public void A_focused_node_with_a_click_handler_clicks_on_Enter_and_when_Space_is_let_go()
    {
        Node button = default, off = default, plain = default, field = default, row = default;
        var clicks = new List<string>();
        var keys = new List<Key>();
        var disabled = Signal(false);
        var window = SignalWindow.Mount(Host, () => Div().FlexCol()
            .OnKeyDown(k => { keys.Add(k.Key); return false; })
            .Child(button = Div().W(80).H(20).Focusable().OnClick(c => clicks.Add($"button {c.Button}")).Active(s => s.P(2)))
            .Child(off = Div().W(80).H(20).Focusable().OnClick(_ => clicks.Add("off")).Disabled(() => disabled.Value))
            .Child(plain = Div().W(80).H(20).Focusable())
            .Child(row = Div().W(80).H(20).Focusable().OnClick(_ => clicks.Add("row selected"))
                .OnKeyDown(k => { if (k.Key != Key.Enter) { return false; } clicks.Add("row opened"); return true; }))
            .Child(field = TextField("x").OnClick(_ => clicks.Add("field"))));
        window.Draw();
        button.Focus();

        // Handlers hear the key first; nothing took it, so the focused node is clicked.
        Press(window, Key.Enter).Should().BeTrue();
        clicks.Should().Equal(["button Left"]);
        keys.Should().Equal([Key.Enter]);
        window.Dispatch(new KeyDownEvent(Key.Enter, IsRepeat: true)).Should().BeTrue();   // a held key clicks once
        clicks.Should().ContainSingle();

        // Space shows the press while it is held and clicks when it comes up.
        Press(window, Key.Space).Should().BeTrue();
        clicks.Should().ContainSingle();
        (button.States() & NodeStates.Active).Should().Be(NodeStates.Active);
        window.Dispatch(new KeyDownEvent(Key.Space, IsRepeat: true)).Should().BeTrue();
        window.Dispatch(new KeyUpEvent(Key.Space)).Should().BeTrue();
        clicks.Count.Should().Be(2);
        (button.States() & NodeStates.Active).Should().Be(NodeStates.None);

        // Focus moving while Space is held cancels the press.
        Press(window, Key.Space);
        plain.Focus();
        (button.States() & NodeStates.Active).Should().Be(NodeStates.None);
        window.Dispatch(new KeyUpEvent(Key.Space));
        clicks.Count.Should().Be(2);

        // So does the node being disabled.
        off.Focus();
        Press(window, Key.Space);
        disabled.Value = true;
        window.Dispatch(new KeyUpEvent(Key.Space));
        clicks.Count.Should().Be(2);
        window.Focused.IsAlive.Should().BeFalse();

        // A node's own handler can give Enter another meaning; Space still clicks it.
        row.Focus();
        Press(window, Key.Enter).Should().BeTrue();
        Press(window, Key.Space);
        window.Dispatch(new KeyUpEvent(Key.Space));
        clicks.Should().Equal(["button Left", "button Left", "row opened", "row selected"]);

        // Not taken: with a modifier, with no click handler, and in a text field, which leaves Enter to its handlers.
        clicks.Clear();
        button.Focus();
        Press(window, Key.Enter, Modifiers.Control).Should().BeFalse();
        plain.Focus();
        Press(window, Key.Enter).Should().BeFalse();
        Press(window, Key.Space).Should().BeFalse();
        field.Focus();
        Press(window, Key.Enter).Should().BeFalse();
        clicks.Should().BeEmpty();
        window.Dispose();
    }

    [Fact]
    public void A_handler_may_remove_the_focused_node()
    {
        var items = Signal<IReadOnlyList<int>>([1, 2]);
        var made = new Dictionary<int, Node>();
        var window = SignalWindow.Mount(Host, () => Div().FlexCol().For(items, i =>
            made[i] = Div().H(20).Focusable().OnKeyDown(k =>
            {
                if (k.Key != Key.Delete)
                {
                    return false;
                }

                items.Value = items.Peek().Where(x => x != i).ToArray();
                return true;
            })));
        window.Draw();
        made[1].Focus();
        Press(window, Key.Delete).Should().BeTrue();
        made[1].IsAlive.Should().BeFalse();
        window.Focused.IsAlive.Should().BeFalse();
        Press(window, Key.Tab);
        window.Focused.Should().Be(made[2]);
        window.Dispose();
    }

    [Fact]
    public void A_subtree_put_after_another_node_in_Tab_order_is_walked_there_both_ways()
    {
        Node a = default, b = default, c = default, p1 = default, p2 = default, popup = default;
        var hideB = Signal(false);
        var window = SignalWindow.Mount(Host, () => Div().FlexCol()
            .Child(a = Div().H(20).Focusable())
            .Child(Div().Hidden(() => hideB.Value).Child(b = Div().H(20).Focusable()))
            .Child(c = Div().H(20).Focusable())
            .Child(popup = Div().Child(p1 = Div().H(20).Focusable()).Child(p2 = Div().H(20).Focusable())));
        window.Draw();
        var order = new List<Node>();
        void Walk(Modifiers m)
        {
            order.Clear();
            for (int i = 0; i < 5; i++)
            {
                Press(window, Key.Tab, m);
                order.Add(window.Focused);
            }
        }

        popup.TabOrderAfter(a);
        a.Focus();
        window.Draw();
        Walk(Modifiers.None);
        order.Should().Equal([p1, p2, b, c, a]);
        Walk(Modifiers.Shift);
        order.Should().Equal([c, b, p2, p1, a]);

        popup.TabOrderAfter(b);
        hideB.Value = true;                    // its anchor is in a hidden box: the popup is walked where it sits
        window.Draw();
        Walk(Modifiers.None);
        order.Should().Equal([c, p1, p2, a, c]);

        hideB.Value = false;
        popup.TabOrderAfter(default);          // back in place
        a.Focus();
        window.Draw();
        Walk(Modifiers.None);
        order.Should().Equal([b, c, p1, p2, a]);
        window.Dispose();
    }
}
