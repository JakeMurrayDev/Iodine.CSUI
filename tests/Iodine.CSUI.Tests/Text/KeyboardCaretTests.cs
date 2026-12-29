using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The on-screen keyboard coming up over a field with focus: the views around it scroll its caret clear, no further than that
/// takes, whether the field had focus before the keyboard came or takes it while it is up, and nothing jumps as it goes.
/// </summary>
public class KeyboardCaretTests
{
    static readonly Size Phone = new(402, 874);
    static readonly WindowInsets Bars = new(new Edges(62, 0, 34, 0), 0);
    const float KeyboardUp = 336, Clear = 874 - KeyboardUp;

    static TestWindow PhoneWindow(Func<Node> app) => new TestWindow(app, Phone).SetInsets(Bars);

    static TestWindow Keyboard(TestWindow w, float height = KeyboardUp) => w.SetInsets(w.Insets with { Keyboard = height });

    static Bounds At(Node n) => n.WindowBounds().Box;

    static Bounds Caret(Node field)
    {
        var at = At(field);
        return field.Store.CaretBox(field.Id).Offset(new Point(at.X, at.Y));
    }

    static Node Gap(float height) => Div().H(height).FlexNone();

    /// <summary>A form that scrolls, as the root or inside a root that doesn't, with a field near its top, its middle and its end.</summary>
    static TestWindow Form(bool atRoot, Node[] fields, out Node view)
    {
        Node made = default;
        var w = PhoneWindow(() =>
        {
            made = Div().OverflowYScroll().FlexCol().Children(
                Gap(50), fields[0] = TextField("one"), Gap(600), fields[1] = TextField("two"), Gap(700), fields[2] = TextField("three"), Gap(20));
            return atRoot ? made.SizeFull() : Div().SizeFull().FlexCol().Children(Gap(40), made.Flex1().MinH(0));
        });
        view = made;
        return w;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_keyboard_scrolls_the_caret_of_the_field_with_focus_above_it(bool atRoot) => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(atRoot, fields, out var view);
        fields[1].Focus();
        w.Draw();
        view.ScrollOffset.Y.Should().Be(0, "it shows where it is");
        float last = 0;
        for (float up = 0; up <= KeyboardUp; up += 12)
        {
            Keyboard(w, up);
            Caret(fields[1]).Bottom.Should().BeLessThanOrEqualTo(874 - up + 0.01f);
            (view.ScrollOffset.Y - last).Should().BeInRange(0, 12.01f, "it moves with the keyboard, no faster");
            last = view.ScrollOffset.Y;
        }

        Caret(fields[1]).Bottom.Should().BeApproximately(Clear, 0.01f, "no further than it takes");
        for (float up = KeyboardUp; up >= 0; up -= 12)
        {
            Keyboard(w, up);
            view.ScrollOffset.Y.Should().Be(last, "the view stays, as there is more of it below");
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_the_end_of_a_form_the_view_goes_back_as_far_as_its_content(bool atRoot) => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(atRoot, fields, out var view);
        w.Wheel(w.Window.Root, 100_000).Advance(TimeSpan.FromSeconds(1));
        float end = view.ScrollOffset.Y;
        fields[2].Focus();
        Keyboard(w);
        Caret(fields[2]).Bottom.Should().BeLessThanOrEqualTo(Clear + 0.01f);
        view.ScrollOffset.Y.Should().BeGreaterThan(end);
        Keyboard(w, 0);
        view.ScrollOffset.Y.Should().BeApproximately(end, 0.01f);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_view_the_person_scrolls_as_the_keyboard_comes_stays_with_the_finger(bool letsGo) => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out var view);
        view.ScrollOffset = new Point(0, 500);
        fields[1].Focus();
        var at = new Point(200, 300);
        w.Draw().TouchDown(1, at);
        for (int i = 0; i < 10; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(10)).TouchMove(1, at += new Point(0, 30));
        }

        view.ScrollOffset.Y.Should().Be(200);
        if (letsGo)
        {
            w.TouchUp(1);
        }

        float last = 200;
        for (float up = 12; up <= KeyboardUp; up += 12)
        {
            Keyboard(w.Advance(TimeSpan.FromMilliseconds(2)), up);
            view.ScrollOffset.Y.Should().BeInRange(letsGo ? 0 : 200, last, "only the finger moves it");
            last = view.ScrollOffset.Y;
        }

        Caret(fields[1]).Bottom.Should().BeGreaterThan(Clear);
        if (letsGo)
        {
            last.Should().BeLessThan(150, "it coasts on");
        }
        else
        {
            w.TouchUp(1);
        }

        w.Advance(TimeSpan.FromSeconds(3));
        Keyboard(w, KeyboardUp + 40);
        Caret(fields[1]).Bottom.Should().BeLessThanOrEqualTo(Clear - 40 + 0.01f, "once it rests, a taller keyboard shows the caret");
    });

    [Fact]
    public void A_field_that_shows_above_the_keyboard_moves_nothing() => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out var view);
        fields[0].Focus();
        Keyboard(w);
        view.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void Focus_given_while_the_keyboard_is_up_shows_the_caret_too() => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out var view);
        fields[0].Focus();
        Keyboard(w);
        fields[1].Focus();
        w.Draw();
        Caret(fields[1]).Bottom.Should().BeApproximately(Clear, 0.01f);
        fields[2].Focus();
        w.Draw();
        Caret(fields[2]).Bottom.Should().BeApproximately(Clear, 0.01f);
        fields[0].Focus();
        w.Draw();
        Caret(fields[0]).Y.Should().BeApproximately(62, 0.01f, "below the status bar, not under it");
    });

    [Fact]
    public void Without_a_keyboard_focus_given_by_code_moves_nothing_as_before() => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out var view);
        fields[2].Focus();
        w.Draw();
        view.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void What_was_scrolled_away_stays_away_as_the_keyboard_goes() => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out var view);
        fields[0].Focus();
        Keyboard(w);
        w.Wheel(w.Window.Root, 600).Advance(TimeSpan.FromSeconds(1));
        float at = view.ScrollOffset.Y;
        Caret(fields[0]).Bottom.Should().BeLessThan(0);
        Keyboard(w, 200);
        Keyboard(w, 0);
        view.ScrollOffset.Y.Should().Be(at);
    });

    [Fact]
    public void An_app_that_places_the_insets_itself_still_has_the_caret_shown() => TestWindow.Run(() =>
    {
        Node field = default, view = default;
        using var w = PhoneWindow(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(
            view = Div().SizeFull().OverflowYScroll().FlexCol().Children(Gap(700), field = TextField("here"), Gap(900))));
        field.Focus();
        Keyboard(w);
        Caret(field).Bottom.Should().BeApproximately(Clear, 0.01f, "the view runs under the keyboard, and has more to scroll");
        w.Window.Draw().Should().BeFalse();
    });

    [Fact]
    public void Only_the_outer_of_two_views_makes_up_for_what_is_covered() => TestWindow.Run(() =>
    {
        Node field = default, inner = default, outer = default;
        using var w = PhoneWindow(() => outer = Div().SizeFull().OverflowYScroll().FlexCol().Children(
            Gap(500),
            inner = Div().H(300).FlexNone().OverflowYScroll().FlexCol().Children(Gap(240), field = TextField("here"), Gap(400)),
            Gap(900)));
        field.Focus();
        Keyboard(w);
        Caret(field).Bottom.Should().BeApproximately(Clear, 0.01f);
        inner.ScrollOffset.Y.Should().Be(0, "the field shows in it");
        outer.ScrollOffset.Y.Should().BeGreaterThan(0);
    });

    [Fact]
    public void A_text_area_made_shorter_by_the_keyboard_follows_its_caret() => TestWindow.Run(() =>
    {
        Node area = default;
        string text = string.Join('\n', Enumerable.Range(0, 60).Select(static i => $"Line {i}"));
        using var w = PhoneWindow(() => Div().SizeFull().FlexCol().Child(area = TextArea(text).Flex1().MinH(0)));
        w.Click(new Point(200, 780));
        float caret = Caret(area).Bottom;
        caret.Should().BeGreaterThan(Clear);
        for (float up = 0; up <= KeyboardUp; up += 48)
        {
            Keyboard(w, up);
            Caret(area).Bottom.Should().BeLessThanOrEqualTo(874 - up + 0.01f);
        }

        At(area).Bottom.Should().Be(Clear);
    });

    [Fact]
    public void A_keyboard_sliding_over_a_focused_form_allocates_nothing() => TestWindow.Run(() =>
    {
        var fields = new Node[3];
        using var w = Form(true, fields, out _);
        fields[1].Focus();
        w.CheckAllocations(i => w.SetInsets(Bars with { Keyboard = (i % 40 < 20 ? i % 20 : 19 - (i % 20)) * 17.3f }), steps: 240);
    });

    [Fact]
    public void A_keyboard_sliding_under_a_popup_with_the_field_in_it_and_over_a_long_list_allocates_nothing() => TestWindow.Run(() =>
    {
        int[] items = [.. Enumerable.Range(0, 1000)];
        var pop = new Popover();
        Node field = default, popup = default;
        using var w = PhoneWindow(() => Div().SizeFull().FlexCol().Children(
            Gap(500),
            pop.Trigger(Div().W(100).H(30).FlexNone()),
            pop.Portal(() => pop.Positioner(popup = Div().Child(pop.Popup(Div().W(120).H(200).Child(field = TextField("here")))))),
            VirtualList(() => items, 40, static row => Div().H(40).Child(Text(() => $"{row.Item}"))).StayAtEnd().Flex1().MinH(0)));
        pop.Show();
        w.Advance(TimeSpan.FromSeconds(1));
        w.Window.Focused.Should().Be(field);
        float below = At(popup).Y;
        Keyboard(w);
        At(popup).Y.Should().BeLessThan(below, "the popup is one of what moves");
        w.CheckAllocations(i => w.SetInsets(Bars with { Keyboard = (i % 40 < 20 ? i % 20 : 19 - (i % 20)) * 17.3f }), steps: 240);
    });
}
