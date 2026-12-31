using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What answers an alert in each skin, and that nothing answers one twice: the buttons are still drawn while it fades.</summary>
public class AnsweringTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    public static TheoryData<string, string> Ways()
    {
        var data = new TheoryData<string, string>();
        foreach (string skin in new[] { "iOS alert", "iOS sheet", "Linux", "Mac", "Windows" })
        {
            foreach (string how in new[] { "Return", "Escape", "Space", "a click", "a screen reader" })
            {
                data.Add(skin, how);
            }
        }

        return data;
    }

    static Node Asks(string skin, Signal<bool> open, Action pay, Action cancel) => skin switch
    {
        "iOS alert" => Ios.Root(Ios.Alert(open, "Pay?", "It costs 5 dollars.", [new("Cancel", IosButtonRole.Cancel, cancel), new("Pay", IosButtonRole.Primary, pay)])),
        "iOS sheet" => Ios.Root(Ios.ActionSheet(open, "Pay?", "It costs 5 dollars.", [new("Pay", IosButtonRole.Primary, pay), new("Cancel", IosButtonRole.Cancel, cancel)])),
        "Linux" => Adw.Root(Adw.AlertDialog(open, "Pay?", "It costs 5 dollars.", [new("Cancel", cancel), new("Pay", pay, IsDefault: true)])),
        "Mac" => Mac.Root(Mac.Alert(open, "Pay?", "It costs 5 dollars.", [new("Pay", MacButtonRole.Default, pay), new("Cancel", MacButtonRole.Cancel, cancel)])),
        _ => Win.Root(Win.ContentDialog(open, "Pay?", "It costs 5 dollars.", [new("Pay", pay, IsDefault: true), new("Cancel", cancel)])),
    };

    static void Do(TestWindow w, string how, AccessNode pay)
    {
        switch (how)
        {
            case "Return": w.Key(Key.Enter); break;
            case "Escape": w.Key(Key.Escape); break;
            case "Space": w.Key(Key.Space); break;
            case "a click": w.Click(pay); break;
            default: w.Window.DoAccessAction(pay.Node, AccessAction.Click); break;
        }
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void An_alert_is_answered_once(string skin, string how) => TestWindow.Run(() =>
    {
        var answers = new List<string>();
        var open = Signal(false);
        using var w = new TestWindow(() => Asks(skin, open, () => answers.Add("pay"), () => answers.Add("cancel")));
        open.Value = true;
        w.Advance(Ms(1000));
        var pay = w.Get(Role.Button, "Pay");
        pay.Node.Focus();
        string[] once = [how == "Escape" ? "cancel" : "pay"];
        Do(w, how, pay);
        open.Value.Should().BeFalse();
        answers.Should().Equal(once);
        Do(w, how, pay);
        w.Advance(Ms(60));
        Do(w, how, pay);
        w.Advance(Ms(1000));
        answers.Should().Equal(once);
    });

    [Theory]
    [InlineData("iOS alert")]
    [InlineData("iOS sheet")]
    [InlineData("Linux")]
    [InlineData("Mac")]
    [InlineData("Windows")]
    public void Return_presses_the_primary_button_as_an_alert_opens(string skin) => TestWindow.Run(() =>
    {
        var answers = new List<string>();
        var open = Signal(false);
        using var w = new TestWindow(() => Asks(skin, open, () => answers.Add("pay"), () => answers.Add("cancel")));
        open.Value = true;
        w.Advance(Ms(1000)).Key(Key.Enter).Advance(Ms(1000));
        answers.Should().Equal("pay");
    });

    [Fact]
    public void Without_a_primary_button_Return_presses_the_one_that_has_focus() => TestWindow.Run(() =>
    {
        var answers = new List<string>();
        var open = Signal(false);
        using var w = new TestWindow(() => Ios.Root(Ios.Alert(open, "Delete it?", "It is deleted everywhere.",
            [new("Cancel", IosButtonRole.Cancel, () => answers.Add("cancel")), new("Delete", IosButtonRole.Destructive, () => answers.Add("delete"))])));
        open.Value = true;
        w.Advance(Ms(1000)).Key(Key.Enter).Advance(Ms(1000));
        answers.Should().Equal("cancel");
        open.Value = true;
        w.Advance(Ms(1000));
        w.Get(Role.Button, "Delete").Node.Focus();
        w.Key(Key.Enter).Advance(Ms(1000));
        answers.Should().Equal("cancel", "delete");
    });
}
