using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>An app changes a selection without saying why, and the handler hears that it was the app.</summary>
public sealed class SelectionByAppTests
{
    static readonly int[] s_keys = [1, 2, 3, 4];

    static ListCollection<int, int> Items() => new(static () => s_keys, static k => k, null, static k => k == 4);

    [Fact]
    public void Each_change_of_the_apps_own_says_it_was_the_app() => TestWindow.Run(() =>
    {
        var heard = new List<(ChangeReason Reason, int[] Keys)>();
        var selection = new SelectionModel<int>(SelectionMode.Multiple) { OnChange = (keys, ref d) => heard.Add((d.Reason, keys.ToArray())) };

        selection.Replace(2).Should().BeTrue();
        selection.Replace(2).Should().BeFalse();
        selection.Toggle(3).Should().BeTrue();
        selection.Set([1, 9]).Should().BeTrue();
        selection.SelectAll(Items()).Should().BeTrue();
        selection.Clear().Should().BeTrue();
        selection.Clear().Should().BeFalse();

        heard.Should().OnlyContain(static h => h.Reason == ChangeReason.ImperativeAction);
        heard.Select(static h => string.Join(",", h.Keys)).Should().Equal("2", "2,3", "1,9", "1,2,3", "");
    });

    [Fact]
    public void A_handler_can_refuse_the_apps_change_and_an_empty_selection_can_be_ruled_out() => TestWindow.Run(() =>
    {
        bool refuses = false;
        var selection = new SelectionModel<int>(SelectionMode.Multiple)
        {
            DisallowEmpty = true,
            OnChange = (_, ref d) =>
            {
                if (refuses)
                {
                    d.Cancel();
                }
            },
        };
        selection.Replace(1).Should().BeTrue();
        refuses = true;
        selection.Replace(2).Should().BeFalse();
        refuses = false;
        selection.Clear().Should().BeFalse();
        selection.Keys.Keys.ToArray().Should().Equal(1);
    });

    [Fact]
    public void A_persons_change_never_says_it_was_the_app() => TestWindow.Run(() =>
    {
        var reasons = new List<ChangeReason>();
        var list = new SelectableList<int>(Items(), new SelectionModel<int>(SelectionMode.Multiple) { OnChange = (_, ref d) => reasons.Add(d.Reason) });
        using var w = new TestWindow(() => list.Root(Div().H(200).FlexCol().Children([.. s_keys.Select(k => list.Row(Div().H(20), k))])));
        w.Click(list.RowOf(1)).Key(Key.Down).Key(Key.Escape);
        reasons.Should().HaveCount(3).And.NotContain([ChangeReason.ImperativeAction, ChangeReason.None]);
    });
}
