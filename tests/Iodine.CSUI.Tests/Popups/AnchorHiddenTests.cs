using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class AnchorHiddenTests
{
    sealed class Screen : IDisposable
    {
        public readonly Signal<bool> Open = Signal(false);
        public readonly Signal<IReadOnlyList<int>> Rows = Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 30)]);
        public readonly Signal<bool> Hidden = Signal(false);
        public readonly List<ChangeReason> Closings = [];
        public readonly Dictionary<int, Node> Triggers = [];
        public readonly Popup Popup;
        public readonly TestWindow Window;
        public Node View;

        public Screen(bool closes)
        {
            Popup = new Popup(Open)
            {
                ClosesWhenAnchorHidden = closes,
                OnChange = (bool open, ref ChangeDetails d) =>
                {
                    if (!open)
                    {
                        Closings.Add(d.Reason);
                    }
                },
            };
            Window = new TestWindow(() => Div().FlexCol().Children(
                View = Div().H(100).W(200).FlexCol().OverflowYScroll().For(() => Rows.Value, k =>
                {
                    var row = Div().H(20).FlexNone().Hidden(() => Hidden.Value && k == 1);
                    Popup.AddTrigger(row);
                    return Triggers[k] = row;
                }),
                Popup.Portal(() => Popup.Positioner(Div()).Child(Popup.Surface(Div().W(50).H(30), Role.Dialog)))));
        }

        public void Dispose() => Window.Dispose();
    }

    [Fact]
    public void It_closes_once_its_trigger_scrolls_out_of_sight() => TestWindow.Run(() =>
    {
        using var s = new Screen(closes: true);
        s.Popup.Show(s.Triggers[1]);
        s.Window.Draw().Wheel(new Point(5, 5), 15).Draw();
        s.Open.Value.Should().BeTrue();
        s.Window.Wheel(new Point(5, 5), 60).Draw();
        s.Open.Value.Should().BeFalse();
        s.Closings.Should().Equal(ChangeReason.AnchorHidden);
        s.Window.Wheel(new Point(5, 5), -75).Draw();
        s.Popup.Show(s.Triggers[1]);
        s.Window.Draw();
        s.Open.Value.Should().BeTrue();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_closes_once_its_trigger_is_hidden_or_removed(bool removed) => TestWindow.Run(() =>
    {
        using var s = new Screen(closes: true);
        s.Popup.Show(s.Triggers[1]);
        s.Window.Draw();
        if (removed)
        {
            s.Rows.Value = [.. Enumerable.Range(2, 20)];
        }
        else
        {
            s.Hidden.Value = true;
        }

        s.Window.Draw().Draw();
        s.Open.Value.Should().BeFalse();
        s.Closings.Should().Equal(ChangeReason.AnchorHidden);
    });

    [Fact]
    public void Opened_on_a_trigger_out_of_sight_it_waits_for_it_to_be_seen() => TestWindow.Run(() =>
    {
        using var s = new Screen(closes: true);
        s.Popup.Show(s.Triggers[20]);
        s.Window.Draw().Draw();
        s.Open.Value.Should().BeTrue();
        s.Window.Wheel(new Point(5, 5), 350).Draw();
        s.Open.Value.Should().BeTrue();
        s.Window.Wheel(new Point(5, 5), -350).Draw();
        s.Open.Value.Should().BeFalse();
    });

    [Fact]
    public void It_stays_open_by_default() => TestWindow.Run(() =>
    {
        using var s = new Screen(closes: false);
        s.Popup.Show(s.Triggers[1]);
        s.Window.Draw().Wheel(new Point(5, 5), 200).Draw();
        s.Rows.Value = [5];
        s.Window.Draw();
        s.Open.Value.Should().BeTrue();
        s.Closings.Should().BeEmpty();
    });

    [Fact]
    public void Moved_to_a_trigger_still_to_be_scrolled_to_it_waits_for_that_one() => TestWindow.Run(() =>
    {
        using var s = new Screen(closes: true);
        s.Popup.Show(s.Triggers[1]);
        s.Window.Draw();
        s.Popup.Show(s.Triggers[20]);
        s.Window.Draw().Draw();
        s.Open.Value.Should().BeTrue();
        s.Rows.Value = [.. Enumerable.Range(2, 28)];
        s.Window.Draw().Draw();
        s.Open.Value.Should().BeTrue("the one it left is gone, which is nothing to it");
        s.Window.Wheel(new Point(5, 5), 330).Draw();
        s.Open.Value.Should().BeTrue();
        s.Window.Wheel(new Point(5, 5), -330).Draw();
        s.Open.Value.Should().BeFalse();
        s.Closings.Should().Equal(ChangeReason.AnchorHidden);
    });
}
