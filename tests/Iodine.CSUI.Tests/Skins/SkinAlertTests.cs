using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What the alerts of the four skins say while they close, and alerts that are open while there is something for them to be about.</summary>
public class SkinAlertTests
{
    sealed record Trouble(string Title, string Message);

    readonly record struct Count(int Files);

    sealed record Skin(
        Func<Signal<bool>, Func<string>, Node> Saying,
        Func<Signal<Trouble?>, Action<Trouble>, Action<Trouble>, Node> About,
        Func<Signal<Count?>, Action<Count>, Node> Counting);

    static readonly Dictionary<string, Skin> s_skins = new()
    {
        ["Mac"] = new(
            static (open, says) => Mac.Alert(open, "Trouble", says, [new("OK", MacButtonRole.Default)]),
            static (about, again, left) => Mac.Alert(about, static t => t.Title, static t => t.Message,
                [new("Again", MacButtonRole.Default, again), new("Leave", MacButtonRole.Cancel, left)]),
            static (about, pressed) => Mac.Alert(about, static c => $"Delete {c.Files} files?", static _ => "They are gone for good.", [new("Delete", MacButtonRole.Destructive, pressed)])),
        ["Win"] = new(
            static (open, says) => Win.ContentDialog(open, "Trouble", says, [new("OK", IsDefault: true)]),
            static (about, again, left) => Win.ContentDialog(about, static t => t.Title, static t => t.Message, [new("Again", again, IsDefault: true), new("Leave", left)]),
            static (about, pressed) => Win.ContentDialog(about, static c => $"Delete {c.Files} files?", static _ => "They are gone for good.", [new("Delete", pressed)])),
        ["Adw"] = new(
            static (open, says) => Adw.AlertDialog(open, "Trouble", says, [new("OK", IsDefault: true)]),
            static (about, again, left) => Adw.AlertDialog(about, static t => t.Title, static t => t.Message, [new("Leave", left), new("Again", again, IsDefault: true)]),
            static (about, pressed) => Adw.AlertDialog(about, static c => $"Delete {c.Files} files?", static _ => "They are gone for good.", [new("Delete", pressed)])),
        ["Ios"] = new(
            static (open, says) => Ios.Alert(open, "Trouble", says, [new("OK", IosButtonRole.Primary)]),
            static (about, again, left) => Ios.Alert(about, static t => t.Title, static t => t.Message,
                [new("Again", IosButtonRole.Primary, again), new("Leave", IosButtonRole.Cancel, left)]),
            static (about, pressed) => Ios.Alert(about, static c => $"Delete {c.Files} files?", static _ => "They are gone for good.", [new("Delete", IosButtonRole.Destructive, pressed)])),
    };

    public static TheoryData<string> Skins() => [.. s_skins.Keys];

    static readonly TimeSpan s_settled = TimeSpan.FromMilliseconds(900);

    static TestWindow Window(Func<Node> alert) => new(() => Div().SizeFull().Child(alert()));

    static bool Shows(TestWindow w, string name) =>
        w.Query(Role.AlertDialog, name) is not null || w.Query(Role.Dialog, name) is not null;

    static List<string> Words(Node node)
    {
        var words = new List<string>();
        Add(node);
        return words;

        void Add(Node n)
        {
            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 && n.Text is { Length: > 0 } said)
            {
                words.Add(said);
            }

            foreach (var child in n.ChildNodes)
            {
                Add(child);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_message_about_what_goes_as_the_alert_closes_stays_until_it_has_faded(string skin) => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var trouble = Signal<string?>(null);
        Node host = default;
        using var w = Window(() => host = Div().Child(s_skins[skin].Saying(open, () => trouble.Value ?? "")));
        trouble.Value = "The disk is full.";
        open.Value = true;
        w.Draw().Advance(s_settled);
        Words(host).Should().Contain("The disk is full.");
        trouble.Value = "The disk is missing.";
        w.Draw();
        Words(host).Should().Contain("The disk is missing.", "it follows what it says while it is open");
        open.Value = false;
        trouble.Value = null;
        w.Draw();
        Words(host).Should().Contain("The disk is missing.", "it is fading");
        w.Advance(s_settled).Draw();
        Words(host).Should().BeEmpty();
        trouble.Value = "The disk is slow.";
        open.Value = true;
        w.Draw();
        Words(host).Should().Contain("The disk is slow.").And.NotContain("The disk is missing.");
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void An_alert_is_open_while_its_signal_has_a_value_and_clears_it_as_it_closes(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(null);
        var heard = new List<string>();
        Node host = default;
        using var w = Window(() => host = Div().Child(s_skins[skin].About(about, t => heard.Add("again " + t.Title), t => heard.Add("left " + t.Title))));
        w.Draw();
        Words(host).Should().BeEmpty();
        about.Value = new("No disk", "There is none.");
        w.Draw().Advance(s_settled);
        Shows(w, "No disk").Should().BeTrue();
        w.Click(w.Get(Role.Button, "Again")).Draw();
        heard.Should().Equal("again No disk");
        about.Value.Should().BeNull();
        Words(host).Should().Contain(["No disk", "There is none."], "it is fading");
        w.Advance(s_settled).Draw();
        Words(host).Should().BeEmpty();

        about.Value = new("No disk", "There is none.");
        w.Draw().Advance(s_settled).Key(Key.Escape).Draw();
        heard.Should().Equal("again No disk", "left No disk");
        about.Value.Should().BeNull("Escape closes it too");
        w.Advance(s_settled).Draw();

        about.Value = new("Slow disk", "It takes long.");
        w.Draw().Advance(s_settled);
        about.Value = new("Full disk", "No room is left.");
        w.Draw();
        Shows(w, "Full disk").Should().BeTrue("another value shows in the alert that is open");
        Words(host).Should().Contain("No room is left.").And.NotContain("It takes long.");
        about.Value = null;
        w.Draw();
        Words(host).Should().Contain("No room is left.");
        w.Advance(s_settled).Draw();
        Words(host).Should().BeEmpty("the app closes it by clearing the signal");
        heard.Should().HaveCount(2, "no button was pressed");
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_button_that_ends_in_another_value_leaves_the_alert_open_with_that(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(new("First", "It failed."));
        using var w = Window(() => s_skins[skin].About(about, _ => about.Value = new("Second", "It failed again."), static _ => { }));
        w.Draw().Advance(s_settled);
        w.Click(w.Get(Role.Button, "Again")).Draw().Advance(s_settled);
        about.Value!.Title.Should().Be("Second");
        Shows(w, "Second").Should().BeTrue();
        w.Tree.Focus!.Name.Should().NotBeNullOrEmpty();
        w.Key(Key.Escape).Draw().Advance(s_settled).Draw();
        about.Value.Should().BeNull();
        Shows(w, "Second").Should().BeFalse();
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_button_that_ends_in_an_equal_value_leaves_the_alert_open_with_it(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(null);
        int tries = 0;
        using var w = Window(() => s_skins[skin].About(about, asked =>
        {
            about.Value = tries++ switch
            {
                0 => asked,
                1 => new("No disk", "There is none."),
                _ => null,
            };
        }, static _ => { }));
        about.Value = new("No disk", "There is none.");
        w.Draw().Advance(s_settled);
        for (int i = 1; i <= 2; i++)
        {
            w.Click(w.Get(Role.Button, "Again")).Draw().Advance(s_settled).Draw();
            tries.Should().Be(i);
            about.Value.Should().Be(new Trouble("No disk", "There is none."));
            Shows(w, "No disk").Should().BeTrue("it failed again, in the same way");
        }

        w.Click(w.Get(Role.Button, "Again")).Draw().Advance(s_settled).Draw();
        about.Value.Should().BeNull();
        Shows(w, "No disk").Should().BeFalse();
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void An_alert_whose_button_takes_its_page_away_does_not_open_as_the_page_comes_back(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(null);
        var page = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().Show(() => page.Value, () => s_skins[skin].About(about, _ => page.Value = false, _ => page.Value = false)));
        foreach (bool escape in new[] { false, true })
        {
            about.Value = new("No disk", "There is none.");
            w.Draw().Advance(s_settled);
            _ = escape ? w.Key(Key.Escape) : w.Click(w.Get(Role.Button, "Again"));
            w.Draw().Advance(s_settled);
            about.Value.Should().BeNull();
            page.Value = true;
            w.Draw().Advance(s_settled);
            Shows(w, "No disk").Should().BeFalse("it was answered");
        }
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void An_alert_can_be_about_a_struct_even_its_default(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Count?>(null);
        var heard = new List<Count>();
        using var w = Window(() => s_skins[skin].Counting(about, heard.Add));
        foreach (int files in new[] { 0, 3 })
        {
            about.Value = new Count(files);
            w.Draw().Advance(s_settled);
            Shows(w, $"Delete {files} files?").Should().BeTrue();
            w.Click(w.Get(Role.Button, "Delete")).Draw().Advance(s_settled).Draw();
            about.Value.Should().BeNull();
            Shows(w, $"Delete {files} files?").Should().BeFalse();
        }

        heard.Should().Equal(new Count(0), new Count(3));
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_button_that_throws_ends_as_it_does_in_an_alert_with_a_flag(string skin) => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(new("No disk", "There is none."));
        bool fails = true;
        using var w = Window(() => s_skins[skin].About(about, _ =>
        {
            if (fails)
            {
                throw new InvalidOperationException("Broken");
            }
        }, static _ => { }));
        w.Draw().Advance(s_settled);
        FluentActions.Invoking(() => w.Click(w.Get(Role.Button, "Again")).Draw().Advance(s_settled)).Should().Throw<InvalidOperationException>().WithMessage("Broken");
        w.Draw().Advance(s_settled).Draw();
        bool stays = skin == "Win";
        Shows(w, "No disk").Should().Be(stays);
        (about.Value is not null).Should().Be(stays);
        fails = false;
        about.Value = new("No disk", "There is none.");
        w.Draw().Advance(s_settled);
        w.Click(w.Get(Role.Button, "Again")).Draw().Advance(s_settled).Draw();
        about.Value.Should().BeNull();
        Shows(w, "No disk").Should().BeFalse();
    });

    [Fact]
    public void A_Windows_button_that_waits_and_ends_in_an_equal_value_leaves_the_dialog_open() => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(new("First", "It failed."));
        int tries = 0;
        TaskCompletionSource<bool> trying = new();
        using var w = Window(() => Win.ContentDialog(about, static t => t.Title, static t => t.Message, [
            new("Again", _ => about.Value = tries++ == 0 ? new("First", "It failed.") : null, IsDefault: true) { Closing = async (_, _) => await trying.Task },
            new("Leave")]));
        w.Draw().Advance(s_settled);
        for (int i = 1; i <= 2; i++)
        {
            trying = new();
            w.Click(w.Get(Role.Button, "Again")).Draw();
            trying.SetResult(true);
            w.Draw().Draw().Advance(s_settled).Draw();
            tries.Should().Be(i);
            Shows(w, "First").Should().Be(i == 1);
            (about.Value is null).Should().Be(i == 2);
        }
    });

    [Fact]
    public void A_Windows_button_that_waits_acts_on_what_the_user_was_asked_about() => TestWindow.Run(() =>
    {
        var about = Signal<string?>("a.txt");
        var ready = new TaskCompletionSource<bool>();
        var deleted = new List<string>();
        using var w = Window(() => Win.ContentDialog(about, static file => $"Delete {file}?", static _ => "You can't undo this.", [
            new("Delete", deleted.Add, IsDefault: true) { Closing = async (_, _) => await ready.Task },
            new("Cancel")]));
        w.Draw().Advance(s_settled);
        w.Click(w.Get(Role.Button, "Delete")).Draw();
        about.Value = "b.txt";
        w.Draw();
        ready.SetResult(true);
        w.Draw().Draw().Advance(s_settled).Draw();
        deleted.Should().Equal("a.txt");
        about.Value.Should().Be("b.txt", "nobody has answered for it");
        Shows(w, "Delete b.txt?").Should().BeTrue();
        w.Click(w.Get(Role.Button, "Delete")).Draw().Draw().Advance(s_settled).Draw();
        deleted.Should().Equal("a.txt", "b.txt");
        about.Value.Should().BeNull();
    });

    [Fact]
    public void A_Windows_button_can_wait_or_refuse_with_the_value_and_keep_what_comes_of_it() => TestWindow.Run(() =>
    {
        var about = Signal<Trouble?>(new("First", "It failed."));
        var trying = new TaskCompletionSource<bool>();
        string? asked = null;
        using var w = Window(() => Win.ContentDialog(about, static t => t.Title, static t => t.Message, [
            new("Again", _ => about.Value = new("Second", "It failed again."), IsDefault: true) { Closing = async (t, _) => { asked = t.Title; return await trying.Task; } },
            new("Leave")]));
        w.Draw().Advance(s_settled);
        w.Click(w.Get(Role.Button, "Again")).Draw();
        (asked, about.Value!.Title).Should().Be(("First", "First"));
        w.Get(Role.Button, "Again").States.Should().HaveFlag(AccessStates.Disabled);
        trying.SetResult(true);
        w.Draw().Draw().Advance(s_settled);
        about.Value!.Title.Should().Be("Second");
        Shows(w, "Second").Should().BeTrue();
    });
}
