using Iodine.Signals;
using static Iodine.Signals.UI;

namespace Iodine.Tests;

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
        Assert.False(window.Focused.IsAlive);

        Assert.True(Press(window, Key.Tab));
        Assert.Equal(a, window.Focused);
        Assert.True(a.IsFocused);
        Press(window, Key.Tab);
        Assert.Equal(b, window.Focused);
        Assert.False(a.IsFocused);
        Press(window, Key.Tab);
        Assert.Equal(d, window.Focused);   // c is inside a hidden box
        Press(window, Key.Tab);
        Assert.Equal(a, window.Focused);   // wraps

        Press(window, Key.Tab, Modifiers.Shift);
        Assert.Equal(d, window.Focused);
        showC.Value = true;
        Press(window, Key.Tab, Modifiers.Shift);
        Assert.Equal(c, window.Focused);

        // Tab with another modifier is a shortcut, not focus movement: nothing takes it here.
        Assert.False(Press(window, Key.Tab, Modifiers.Control));
        Assert.Equal(c, window.Focused);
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
        Assert.Equal(inner, window.Focused);
        Click(window, outer, 5, 5);
        Assert.Equal(outer, window.Focused);
        Click(window, plain, 5, 5);
        Assert.False(window.Focused.IsAlive);
        Assert.Equal(["inner True", "inner False", "outer True", "outer False"], log);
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
        Assert.Equal(leaf, window.Focused);

        Assert.True(Press(window, Key.L));
        Assert.Equal(["leaf"], log);
        log.Clear();
        Assert.True(Press(window, Key.M));
        Assert.Equal(["leaf", "mid"], log);
        log.Clear();
        Assert.True(Press(window, Key.R));
        Assert.Equal(["leaf", "mid", "root"], log);
        log.Clear();
        Assert.False(Press(window, Key.X));
        Assert.Equal(["leaf", "mid", "root"], log);
        log.Clear();

        Assert.True(window.Dispatch(new TextInputEvent(new System.Text.Rune('q'))));
        Assert.Equal(["root text q"], log);
        log.Clear();

        // With nothing focused, only the root is asked.
        window.ClearFocus();
        Assert.False(Press(window, Key.M));
        Assert.Equal(["root"], log);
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
                if (k.Key != Key.Delete) return false;
                items.Value = items.Peek().Where(x => x != i).ToArray();
                return true;
            })));
        window.Draw();
        made[1].Focus();
        Assert.True(Press(window, Key.Delete));
        Assert.False(made[1].IsAlive);
        Assert.False(window.Focused.IsAlive);
        Press(window, Key.Tab);
        Assert.Equal(made[2], window.Focused);
        window.Dispose();
    }
}
