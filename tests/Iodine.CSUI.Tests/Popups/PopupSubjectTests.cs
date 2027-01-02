using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A popup that is open while there is something for it to be about, and words that stay while a popup closes.</summary>
public class PopupSubjectTests
{
    [Fact]
    public void Its_signal_and_the_value_follow_each_other() => TestWindow.Run(() =>
    {
        var value = Signal<string?>(null);
        PopupSubject<string> about = null!;
        using var w = new TestWindow(() => { about = PopupSubject.Of(value); return Div(); });
        about.Open.Value.Should().BeFalse();
        FluentActions.Invoking(() => about.Value).Should().Throw<InvalidOperationException>().WithMessage("Iodine: *");
        value.Value = "One";
        (about.Open.Value, about.Value).Should().Be((true, "One"));
        value.Value = "Two";
        (about.Open.Value, about.Value).Should().Be((true, "Two"));
        about.Open.Value = false;
        value.Value.Should().BeNull();
        about.Value.Should().Be("Two");
        about.Open.Value = true;
        about.Open.Value.Should().BeFalse("there is nothing for it to be about");
        value.Value = "Two";
        about.Open.Value.Should().BeTrue("the same again is there again");
        value.Value = null;
        (about.Open.Value, about.Value).Should().Be((false, "Two"));
    });

    [Fact]
    public void A_value_set_as_the_popup_closes_keeps_it_open() => TestWindow.Run(() =>
    {
        var value = Signal<int?>(1);
        PopupSubject<int> about = null!;
        using var w = new TestWindow(() => { about = PopupSubject.Of(value); return Div(); });
        Batch(() =>
        {
            value.Value = 2;
            about.Open.Value = false;
        });
        (about.Open.Value, value.Value, about.Value).Should().Be((true, 2, 2));
    });

    [Fact]
    public void A_popup_closed_as_its_view_goes_clears_the_value_unless_another_is_there() => TestWindow.Run(() =>
    {
        var value = Signal<string?>("One");
        var page = Signal(true);
        PopupSubject<string> about = null!;
        using var w = new TestWindow(() => Div().Show(() => page.Value, () => { about = PopupSubject.Of(value); return Div(); }));
        page.Value = false;
        value.Value.Should().Be("One", "the view went, and nobody closed the popup");
        page.Value = true;
        about.Open.Value.Should().BeTrue();
        Batch(() => (page.Value, about.Open.Value) = (false, false));
        value.Value.Should().BeNull();

        (page.Value, value.Value) = (true, "One");
        Batch(() => (page.Value, about.Open.Value, value.Value) = (false, false, "Two"));
        value.Value.Should().Be("Two", "it is what comes next");
    });

    [Fact]
    public void An_answer_clears_the_value_first_so_that_an_equal_one_is_another() => TestWindow.Run(() =>
    {
        var value = Signal<string?>("One");
        PopupSubject<string> about = null!;
        using var w = new TestWindow(() => { about = PopupSubject.Of(value); return Div(); });
        about.Answer(asked => { value.Value.Should().BeNull(); value.Value = asked; }).Should().BeFalse();
        (about.Open.Value, value.Value).Should().Be((true, "One"));
        Batch(() =>
        {
            about.Answer(asked => value.Value = asked).Should().BeFalse();
            about.Open.Value = false;
        });
        (about.Open.Value, value.Value).Should().Be((true, "One"), "the button closes the popup once it has done what it does");

        FluentActions.Invoking(() => about.Answer(static _ => throw new InvalidOperationException("Broken"))).Should().Throw<InvalidOperationException>().WithMessage("Broken");
        (about.Open.Value, value.Value).Should().Be((true, "One"));

        about.Answer(null).Should().BeTrue();
        (about.Open.Value, value.Value, about.Value).Should().Be((true, null, "One"), "the popup closes itself, and says why");
        about.Open.Value = false;
        value.Value = "One";
        about.Open.Value.Should().BeTrue();
        Batch(() => about.Answer(null));
        about.Open.Value.Should().BeFalse("nothing else closed it");
    });

    [Fact]
    public void An_answer_about_an_earlier_value_leaves_the_one_there_now() => TestWindow.Run(() =>
    {
        var value = Signal<string?>("One");
        PopupSubject<string> about = null!;
        using var w = new TestWindow(() => { about = PopupSubject.Of(value); return Div(); });
        var told = new List<string>();
        var asked = about.Value;
        value.Value = "Two";
        about.Answer(asked, told.Add).Should().BeFalse();
        told.Should().Equal("One");
        (about.Open.Value, value.Value).Should().Be((true, "Two"));

        FluentActions.Invoking(() => about.Answer(asked, _ => { value.Value = null; throw new InvalidOperationException("Broken"); })).Should().Throw<InvalidOperationException>();
        value.Value.Should().BeNull("the value put back is one that the answer cleared, and it was about another");

        value.Value = "Two";
        about.Answer("Two", told.Add).Should().BeTrue();
        told.Should().Equal("One", "Two");
        value.Value.Should().BeNull();
    });

    [Fact]
    public void A_dialog_of_the_apps_own_opens_from_a_value() => TestWindow.Run(() =>
    {
        var value = Signal<string?>(null);
        using var w = new TestWindow(() =>
        {
            var about = PopupSubject.Of(value);
            var dialog = new Dialog(about.Open);
            return Div().SizeFull().Child(dialog.Portal(() => dialog.Popup(Div().Size(100).Children(
                dialog.Title(Text(() => about.Value)), dialog.Close(Div().Size(20).Label("Close"))))));
        });
        value.Value = "Anna";
        w.Draw().Get(Role.Dialog, "Anna").Should().NotBeNull();
        w.Click(w.Get(Role.Button, "Close")).Draw();
        value.Value.Should().BeNull();
        w.Query(Role.Dialog, "Anna").Should().BeNull();
    });

    [Fact]
    public void What_is_read_while_a_dialog_is_open_is_not_read_as_it_closes() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var says = Signal("One");
        int reads = 0;
        Node words = default;
        using var w = new TestWindow(() =>
        {
            var dialog = new Dialog(open);
            return Div().SizeFull().Child(dialog.Portal(() => dialog.Popup(Div().Size(100)
                .Opacity(() => dialog.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 100, Easing.Linear)
                .Child(words = Text(dialog.WhileOpen(() => { reads++; return says.Value; }))))));
        });
        w.Draw().Advance(TimeSpan.FromMilliseconds(200));
        says.Value = "Two";
        w.Draw();
        (words.Text, reads).Should().Be(("Two", 2));
        open.Value = false;
        says.Value = "Three";
        w.Draw();
        (words.IsAlive, words.Text, reads).Should().Be((true, "Two", 2));
        open.Value = true;
        w.Draw();
        words.Text.Should().Be("Three", "it opened again before it had gone");
    });
}
