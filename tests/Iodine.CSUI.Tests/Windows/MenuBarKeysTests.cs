using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Alt or F10, pressed alone, gives the keyboard to a menu bar the OS draws in the window. The window decides when,
/// since SDL keeps both keys from Windows.
/// </summary>
public class MenuBarKeysTests
{
    sealed class Counted
    {
        public int Entered;
    }

    static (TestWindow Window, Counted Bar) Window(Func<Node>? build = null)
    {
        var bar = new Counted();
        var w = new TestWindow(build ?? (() => Div().SizeFull()));
        w.Window.EnterMenuBar = () => bar.Entered++;
        w.Draw();
        return (w, bar);
    }

    static bool AltDown(TestWindow w, bool repeat = false) => w.Window.Dispatch(new KeyDownEvent(Key.AltLeft, Modifiers.Alt, repeat));

    static bool AltUp(TestWindow w) => w.Window.Dispatch(new KeyUpEvent(Key.AltLeft, Modifiers.None));

    [Fact]
    public void Alt_or_F10_alone_enters_the_menu_bar_as_it_comes_up() => TestWindow.Run(() =>
    {
        (var w, var bar) = Window();
        using var _ = w;
        AltDown(w).Should().BeFalse();
        bar.Entered.Should().Be(0);
        AltUp(w).Should().BeTrue("the menu bar took it");
        bar.Entered.Should().Be(1);
        AltUp(w).Should().BeFalse();

        w.Window.Dispatch(new KeyDownEvent(Key.F10, Modifiers.None));
        bar.Entered.Should().Be(1);
        w.Window.Dispatch(new KeyUpEvent(Key.F10, Modifiers.None)).Should().BeTrue();
        bar.Entered.Should().Be(2);
    });

    [Fact]
    public void A_key_held_until_it_repeats_still_enters_the_menu_bar() => TestWindow.Run(() =>
    {
        (var w, var bar) = Window();
        using var _ = w;
        AltDown(w);
        AltDown(w, repeat: true);
        AltDown(w, repeat: true);
        AltUp(w).Should().BeTrue();
        bar.Entered.Should().Be(1);

        AltDown(w);
        w.Key(Key.S, Modifiers.Alt);
        AltDown(w, repeat: true);
        AltUp(w);
        bar.Entered.Should().Be(1, "a repeat doesn't bring back an Alt another key was pressed with");
    });

    [Fact]
    public void A_field_with_the_caret_leaves_both_keys_to_the_menu_bar() => TestWindow.Run(() =>
    {
        (var w, var bar) = Window(static () => Div().SizeFull().Child(TextField(Signal("Words"))));
        using var _ = w;
        w.Get(Role.TextField).Node.Focus();
        AltDown(w);
        AltUp(w);
        w.Key(Key.F10);
        bar.Entered.Should().Be(2);
    });

    [Fact]
    public void Alt_with_anything_else_is_not_the_menu_bars() => TestWindow.Run(() =>
    {
        (var w, var bar) = Window();
        using var _ = w;
        foreach (Action between in new Action[]
        {
            () => w.Key(Key.S, Modifiers.Alt),
            () => w.Window.Dispatch(new KeyDownEvent(Key.ShiftLeft, Modifiers.Alt | Modifiers.Shift)),
            () => w.Window.Dispatch(new MouseDownEvent(new Point(5, 5), MouseButton.Left, Modifiers.Alt)),
            () => w.Window.Dispatch(new ScrollWheelEvent(new Point(5, 5), new Point(0, -20), Modifiers.Alt)),
            () => w.Window.Dispatch(new WindowFocusEvent(false)),
            () => w.Window.Dispatch(new KeyUpEvent(Key.X, Modifiers.Alt)),
        })
        {
            AltDown(w);
            between();
            AltUp(w);
            bar.Entered.Should().Be(0);
        }

        w.Key(Key.F10, Modifiers.Shift);
        w.Window.Dispatch(new KeyDownEvent(Key.AltRight, Modifiers.Alt));
        w.Window.Dispatch(new KeyUpEvent(Key.AltRight, Modifiers.None));
        bar.Entered.Should().Be(0, "Shift+F10 opens a context menu, and the right Alt is AltGr on many keyboards");
    });

    [Fact]
    public void A_key_the_app_takes_stays_the_apps() => TestWindow.Run(() =>
    {
        int steps = 0;
        (var w, var bar) = Window(() => Div().SizeFull().Focusable().OnKeyDown(k =>
        {
            steps += k.Key == Key.F10 ? 1 : 0;
            return k.Key == Key.F10;
        }));
        using var _ = w;
        w.Window.Root.Focus();
        w.Key(Key.F10);
        (steps, bar.Entered).Should().Be((1, 0));
        AltDown(w);
        AltUp(w);
        bar.Entered.Should().Be(1);
    });

    [Fact]
    public void Without_a_menu_bar_in_the_window_nothing_takes_them() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div().SizeFull());
        w.Window.MenuBar = new NativeMenuBar(new NativeMenu("File", NativeMenuItem.Separator()));
        w.Window.EnterMenuBar.Should().BeNull();
        AltDown(w);
        AltUp(w).Should().BeFalse();
    });
}
