using System.Globalization;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A child that depends on a value: one for each value that differs, left alone while the value stays equal.</summary>
public class ShowValueTests
{
    sealed record Person(string Name);

    enum Page
    {
        Home,
        Settings,
    }

    [Fact]
    public void A_child_that_follows_the_value_is_built_once_and_keeps_the_last_while_it_leaves() => TestWindow.Run(() =>
    {
        var counts = (Reactive.LiveCounts, UI.LiveCounts);
        var person = Signal<Person?>(null);
        var age = Signal<int?>(null);
        var written = new List<string>();
        int built = 0;
        Node root = default, card = default;
        var w = new TestWindow(() => root = Div().ShowFollowing(() => person.Value, p =>
        {
            built++;
            OnCleanup(() => written.Add("left"));
            return card = Div().Focusable().Child(Text(() =>
            {
                written.Add(p.Value.Name);
                return p.Value.Name;
            }));
        }, () => Text("nobody")).ShowFollowing(() => age.Value, a => Text(() => $"{a.Value}")));
        w.Draw();
        Texts(root).Should().Equal("nobody");

        person.Value = new Person("Ada");
        age.Value = 36;
        w.Draw();
        Texts(root).Should().Equal("Ada", "36");
        card.Focus();
        person.Value = new Person("Grace");
        age.Value = 85;
        w.Draw();
        Texts(root).Should().Equal("Grace", "85");
        (built, card.IsFocused).Should().Be((1, true), "the same child says something else");

        (person.Value, age.Value) = (null, null);
        w.Draw();
        Texts(root).Should().Equal("nobody");
        written.Should().Equal("Ada", "Grace", "left");
        person.Value = new Person("Edith");
        w.Draw();
        (built, Texts(root).Single()).Should().Be((2, "Edith"));

        w.Dispose();
        (Reactive.LiveCounts, UI.LiveCounts).Should().Be(counts);
    });

    [Fact]
    public void Another_value_builds_another_child_and_an_equal_one_leaves_it_with_its_state() => TestWindow.Run(() =>
    {
        var counts = (Reactive.LiveCounts, UI.LiveCounts);
        var person = Signal<Person?>(null);
        var version = Signal(0);
        var built = new List<string>();
        Node root = default, card = default;
        var w = new TestWindow(() => root = Div().Child(Text("before")).Show(
            () => version.Value >= 0 ? person.Value : null,
            p =>
            {
                built.Add(p.Name);
                return card = Div().Focusable().Child(Text(p.Name));
            },
            () => Text("nobody")).Child(Text("after")));
        w.Draw();
        Texts(root).Should().Equal("before", "nobody", "after");

        person.Value = new Person("Ada");
        w.Draw();
        Texts(root).Should().Equal("before", "Ada", "after");
        var ada = card;
        ada.Focus();
        person.Value = new Person("Ada");
        version.Value++;
        w.Draw();
        (built.Count, ada.IsAlive, ada.IsFocused).Should().Be((1, true, true), "an equal value is the same value");

        person.Value = new Person("Grace");
        w.Draw();
        Texts(root).Should().Equal("before", "Grace", "after");
        ada.IsAlive.Should().BeFalse("its child goes with it");
        person.Value = null;
        w.Draw();
        Texts(root).Should().Equal("before", "nobody", "after");
        card.IsAlive.Should().BeFalse();
        built.Should().Equal("Ada", "Grace");

        w.Dispose();
        (Reactive.LiveCounts, UI.LiveCounts).Should().Be(counts);
    });

    [Fact]
    public void What_the_builder_reads_builds_nothing_again_and_its_bindings_follow() => TestWindow.Run(() =>
    {
        var id = Signal("a");
        var count = Signal(1);
        int built = 0;
        Node root = default;
        using var w = new TestWindow(() => root = Div().Show(() => id.Value, i =>
        {
            built += count.Value;
            return Text(() => $"{i}{count.Value}");
        }));
        count.Value = 2;
        w.Draw();
        Texts(root).Should().Equal("a2");
        built.Should().Be(1);
    });

    [Fact]
    public void A_nullable_number_comes_as_a_number_and_a_value_that_is_always_there_always_shows() => TestWindow.Run(() =>
    {
        var selected = Signal<int?>(null);
        var page = Signal(Page.Home);
        Node root = default;
        using var w = new TestWindow(() => root = Div()
            .Show(() => selected.Value, id => Text(Twice(id)))
            .Show(() => selected.Value, id => Text(id.GetType().Name), () => Text("none"))
            .Show(() => page.Value, p => Text(p.ToString())));
        Texts(root).Should().Equal("none", "Home");
        selected.Value = 0;
        page.Value = Page.Settings;
        w.Draw();
        Texts(root).Should().Equal(["0", "Int32", "Settings"], "zero is a value too");
        selected.Value = 21;
        w.Draw();
        Texts(root).Should().Equal("42", "Int32", "Settings");

        static string Twice(int id) => (id * 2).ToString(CultureInfo.InvariantCulture);
    });

    [Fact]
    public void A_builder_that_throws_shows_nothing_and_builds_again_even_for_an_equal_value() => TestWindow.Run(() =>
    {
        var name = Signal<string?>(null);
        var retry = Signal(0);
        bool bad = true;
        Node root = default;
        using var w = new TestWindow(() => root = Div().Show(
            () => retry.Value >= 0 ? name.Value : null,
            n => bad ? throw new InvalidOperationException(n) : Text(n),
            () => Text("none")));
        FluentActions.Invoking(() => name.Value = "Ada").Should().Throw<InvalidOperationException>().WithMessage("Ada");
        w.Draw();
        Texts(root).Should().BeEmpty();
        bad = false;
        retry.Value++;
        w.Draw();
        Texts(root).Should().Equal("Ada");
    });

    static List<string> Texts(Node node)
    {
        var texts = new List<string>();
        Collect(node);
        return texts;

        void Collect(Node n)
        {
            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0)
            {
                texts.Add(n.Text);
            }

            foreach (var child in n.ChildNodes)
            {
                Collect(child);
            }
        }
    }
}
