using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a skin gives a node, such as a tooltip or a flyout, leaves the node where it is in a layout; and the Windows
/// skin's dialogs that hold a form, its toasts, and the surface an app's own popup is drawn on.
/// </summary>
public class SkinPopupTests
{
    sealed record Save;

    static float Opacity(Node node) => node.Store.EffectsRef(node.Id).Opacity;

    static float ShiftOf(Node node) => node.Store.EffectsRef(node.Id).Transform is { } t ? t.Matrix.M31 : 0;

    static Point Middle(AccessNode node) => new(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2);

    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(400), Rested = TimeSpan.FromSeconds(2);

    static TestWindow Window(Func<Node> build) => new(() => Win.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(200).Child(build())));

    public static TheoryData<string> Givers() => [.. s_givers.Keys];

    static readonly Dictionary<string, Func<Node, Node>> s_givers = new()
    {
        ["Win.ToolTip"] = static n => Win.ToolTip(n, "Says"),
        ["Win.ToolTip worked out"] = static n => Win.ToolTip(n, static () => "Says"),
        ["Win.ToolTip with keys"] = static n => Win.ToolTip(n, "Says", new Save()),
        ["Win.Flyout"] = static n => Win.Flyout(n, static () => Text("Inside")),
        ["Mac.Tooltip"] = static n => Mac.Tooltip(n, "Says"),
        ["Mac.Popover"] = static n => Mac.Popover(n, static () => Text("Inside")),
        ["Adw.Tooltip"] = static n => Adw.Tooltip(n, "Says"),
        ["Adw.Popover"] = static n => Adw.Popover(n, static () => Text("Inside")),
        ["Ios.Tooltip"] = static n => Ios.Tooltip(n, "Says"),
        ["Ios.Popover"] = static n => Ios.Popover(n, static () => Text("Inside")),
    };

    [Theory]
    [MemberData(nameof(Givers))]
    public void A_node_given_a_popup_is_laid_out_as_without_one(string giver) => TestWindow.Run(() =>
    {
        Node node = default, given = default, last = default;
        using var w = new TestWindow(() => Div().ItemsStart().Child(Div().W(300).H(60).FlexRow().Children(
            given = s_givers[giver](node = Div().H(30).Label("Node").Role(Role.Button)).Flex1(), last = Div().Size(20).FlexNone())));
        given.Should().Be(node);
        (node.WindowBounds().Box.Width, last.WindowPosition.X).Should().Be((280, 280));
        w.Hover(node).Advance(Rested);
        w.Click(node).Advance(Settled);
        (node.WindowBounds().Box.Width, last.WindowPosition.X).Should().Be((280, 280), "nor does it move as it opens");
    });

    [Fact]
    public void Every_popup_a_skin_gives_a_node_has_a_case_here() =>
        new[] { typeof(Win), typeof(Mac), typeof(Adw), typeof(Ios) }
            .SelectMany(static t => t.GetMethods().Where(static m => m.Name is "ToolTip" or "Tooltip" or "Flyout" or "Popover").Select(m => t.Name + "." + m.Name))
            .Distinct().Should().BeSubsetOf(s_givers.Keys);

    /// <summary>A popup's part follows its row in the list, where it is not a row to be measured or counted.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_iPhone_lists_rows_are_dragged_to_the_same_place_with_popovers_or_without(bool popovers) => TestWindow.Run(() =>
    {
        IReadOnlyList<string> names = ["One", "Two", "Three", "Four"];
        var moves = new List<(int, int)>();
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull()).Child(Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(() => names,
            n => popovers ? Ios.Popover(Ios.Row(n), static () => Text("Inside")) : Ios.Row(n), editing: static () => true, onMove: (from, to) => moves.Add((from, to))))), new Size(390, 800));
        w.Advance(Rested);
        var handles = w.QueryAll(Role.Image, IosStrings.Reorder);
        float row = Middle(handles[1]).Y - Middle(handles[0]).Y;
        foreach (var (from, to) in new[] { (0, 2), (3, 1) })
        {
            var at = Middle(handles[from]);
            w.TouchDown(1, at);
            for (int i = 1; i <= 10; i++)
            {
                w.TouchMove(1, at + new Point(0, row * (to - from) * i / 10)).Advance(TimeSpan.FromMilliseconds(16));
            }

            w.TouchUp(1).Advance(Rested);
        }

        moves.Should().Equal((0, 2), (3, 1));
    });

    [Fact]
    public void A_flyout_goes_in_line_with_its_triggers_start_and_focus_goes_where_it_says() => TestWindow.Run(() =>
    {
        Node second = default;
        using var w = Window(() => Win.Flyout(Win.Button("Filter").W(60), () => Div().W(300).Children(Win.Button("First"), second = Win.Button("Second")),
            Side.Bottom, align: Alignment.Start, initialFocus: _ => second));
        var filter = w.Get(Role.Button, "Filter").Bounds;
        w.Click(w.Get(Role.Button, "Filter")).Advance(Settled);
        w.Tree.Focus!.Name.Should().Be("Second");
        var inside = w.Get(Role.Button, "First").Bounds;
        inside.X.Should().Be(filter.X + 17, "its edge and its space are all that is between");
        inside.Y.Should().BeGreaterThan(filter.Bottom);
    });

    [Fact]
    public void A_flyout_opens_centered_above_its_trigger_as_WinUIs_does() => TestWindow.Run(() =>
    {
        using var w = Window(() => Win.Flyout(Win.Button("Filter").W(60), static () => Div().W(100).H(20).Label("Inside").Role(Role.Group)));
        var filter = w.Get(Role.Button, "Filter").Bounds;
        w.Click(w.Get(Role.Button, "Filter")).Advance(Settled);
        w.Get(Role.Group, "Inside").Bounds.Bottom.Should().BeLessThan(filter.Y);
        Middle(w.Get(Role.Group, "Inside")).X.Should().BeApproximately(filter.X + filter.Width / 2, 0.5f);
    });

    [Fact]
    public void A_tooltip_ends_with_the_keys_bound_to_its_action_now() => TestWindow.Run(() =>
    {
        var keymap = new Keymap();
        keymap.Bind("ctrl-s", new Save());
        var words = Signal("Saves");
        using var w = Window(() => Div().FlexRow().Gap(20).Children(
            Win.ToolTip(Win.Button("Save"), "Save the file", new Save()), Win.ToolTip(Win.Button("Keys"), "", new Save()), Win.ToolTip(Win.Button("Says"), () => words.Value)));
        w.Window.Keymap = keymap;
        w.Hover(w.Get(Role.Button, "Save")).Advance(Rested);
        w.Window.Tips!.Said.Should().Be("Save the file (Ctrl+S)");
        keymap.Bind("ctrl-shift-s", new Save());
        w.Draw();
        w.Window.Tips!.Said.Should().Be("Save the file (Ctrl+Shift+S)", "it follows the keymap while it shows");
        w.Hover(w.Get(Role.Button, "Keys")).Advance(Rested);
        w.Window.Tips!.Said.Should().Be("Ctrl+Shift+S");
        w.Window.Keymap = new Keymap();
        w.Draw().Hover(w.Get(Role.Button, "Save")).Advance(Rested);
        w.Window.Tips!.Said.Should().Be("Save the file");
        w.Hover(w.Get(Role.Button, "Says")).Advance(Rested);
        words.Value = "Saves it now";
        w.Draw();
        w.Window.Tips!.Said.Should().Be("Saves it now");
    });

    sealed class Entry
    {
        public readonly Signal<bool> Open = Signal(false);
        public readonly Signal<string> Payee = Signal("");
        public readonly List<string> Added = [];
        public TaskCompletionSource? Wait;
        public int Pressed, Left;

        public Node Page() => Div().FlexCol().ItemsStart().Gap(8).OnAction<Save>(_ => Open.Value = true).Children(
            Win.Button("New").OnClick(_ => Open.Value = true), Win.TextBox(Signal(""), header: "Search"),
            Win.ContentDialog(Open, "New entry", Fields,
                [new WinDialogButton("Add", () => Pressed++, IsDefault: true), new WinDialogButton("Cancel", () => Left++)], width: 460));

        Node Fields()
        {
            var form = new Form
            {
                OnSubmit = async stop =>
                {
                    if (Wait is { } wait)
                    {
                        await wait.Task.WaitAsync(stop);
                    }

                    Added.Add(Payee.Peek());
                },
            };
            return form.Root(Div().FlexCol(), () =>
            {
                var payee = new FormField("payee") { Validate = () => Payee.Value.Length == 0 ? "Say who" : null };
                return Div().FlexCol().Children(payee.Control(Win.TextBox(Payee, header: "Payee"), () => Payee.Value), payee.ErrorText(Div()), Win.TextBox(Signal(""), header: "Note"));
            });
        }
    }

    [Fact]
    public void A_dialogs_default_button_submits_the_form_in_it_and_closes_it_once_that_is_done() => TestWindow.Run(() =>
    {
        var entry = new Entry();
        using var w = Window(entry.Page);
        entry.Open.Value = true;
        w.Draw().Advance(Settled);
        w.Get(Role.Dialog, "New entry").Bounds.Width.Should().Be(460);
        w.Tree.Focus!.Name.Should().Be("Payee");
        w.Key(Key.Enter).Draw();
        (entry.Open.Value, entry.Pressed).Should().Be((true, 0));
        w.GetByText("Say who").Should().NotBeNull();
        entry.Wait = new TaskCompletionSource();
        w.Type("Baker").Key(Key.Enter).Draw();
        (entry.Open.Value, entry.Pressed).Should().Be((true, 0), "the submit runs");
        w.Get(Role.Button, "Add").States.Should().HaveFlag(AccessStates.Disabled);
        entry.Wait.SetResult();
        w.Draw().Draw();
        (entry.Open.Value, entry.Pressed, entry.Left).Should().Be((false, 1, 0));
        entry.Added.Should().Equal("Baker");
    });

    [Fact]
    public void Escape_leaves_a_dialog_whose_form_is_being_submitted() => TestWindow.Run(() =>
    {
        var entry = new Entry { Wait = new TaskCompletionSource() };
        using var w = Window(entry.Page);
        entry.Open.Value = true;
        w.Draw().Type("Baker").Key(Key.Enter).Draw();
        w.Key(Key.Escape).Draw();
        (entry.Open.Value, entry.Left).Should().Be((false, 1));
        entry.Wait.SetResult();
        w.Draw().Draw();
        (entry.Added.Count, entry.Pressed).Should().Be((0, 0));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Escape_only_closes_a_dialog_with_a_form_whose_default_button_is_last(bool form) => TestWindow.Run(() =>
    {
        var open = Signal(true);
        int pressed = 0, submitted = 0;
        using var w = Window(() => Win.ContentDialog(open, "Name it", () => form
            ? new Form { OnSubmit = _ => { submitted++; return default; } }.Root(Div(), static () => Win.TextBox(Signal(""), header: "Name"))
            : Win.TextBox(Signal(""), header: "Name"), [new WinDialogButton("Cancel"), new WinDialogButton("Done", () => pressed++, IsDefault: true)]));
        w.Draw().Key(Key.Escape).Draw();
        open.Value.Should().BeFalse();
        (submitted, pressed).Should().Be((0, form ? 0 : 1), "without a form the last button still stands for Escape");
        open.Value = true;
        w.Draw().Click(w.Get(Role.Button, "Done")).Draw().Draw();
        (open.Value, submitted, pressed).Should().Be((false, form ? 1 : 0, form ? 1 : 2));
    });

    [Fact]
    public void A_dialog_gives_focus_back_to_the_button_or_the_field_it_was_opened_from() => TestWindow.Run(() =>
    {
        var entry = new Entry();
        using var w = Window(entry.Page);
        var keymap = new Keymap();
        keymap.Bind("ctrl-n", new Save());
        w.Window.Keymap = keymap;
        w.Click(w.Get(Role.Button, "New")).Draw();
        entry.Open.Value.Should().BeTrue();
        w.Key(Key.Escape).Advance(Settled);
        w.Tree.Focus!.Name.Should().Be("New");
        w.Click(w.Get(Role.TextField, "Search")).Key(Key.N, Modifiers.Control).Draw();
        entry.Open.Value.Should().BeTrue();
        w.Key(Key.Escape).Advance(Settled);
        w.Tree.Focus!.Name.Should().Be("Search");
    });

    [Fact]
    public void A_dialogs_button_can_wait_or_refuse_and_Escape_asks_the_last_one_the_same() => TestWindow.Run(() =>
    {
        var open = Signal(true);
        var heard = new List<string>();
        var deleting = new TaskCompletionSource<bool>();
        bool leave = false;
        using var w = Window(() => Win.ContentDialog(open, "Delete it?", "It is gone for good.", [
            new WinDialogButton("Delete", () => heard.Add("deleted"), IsDefault: true) { Closing = _ => new ValueTask<bool>(deleting.Task) },
            new WinDialogButton("Cancel", () => heard.Add("left")) { Closing = _ => ValueTask.FromResult(leave) },
        ]));
        w.Draw().Key(Key.Escape).Draw();
        (open.Value, heard.Count).Should().Be((true, 0), "the last button refused");
        w.Key(Key.Enter).Draw();
        w.Get(Role.Button, "Delete").States.Should().HaveFlag(AccessStates.Disabled);
        open.Value.Should().BeTrue();
        deleting.SetResult(true);
        w.Draw().Draw();
        open.Value.Should().BeFalse();
        heard.Should().Equal("deleted");
        open.Value = leave = true;
        w.Draw().Key(Key.Escape).Draw();
        open.Value.Should().BeFalse();
        heard.Should().Equal("deleted", "left");
    });

    [Fact]
    public void An_apps_own_popup_opens_on_the_skins_surface_as_a_flyout_does() => TestWindow.Run(() =>
    {
        var popover = new Popover();
        Node own = default;
        using var w = Window(() => popover.Trigger(Win.Button("Open")).FollowedBy(popover.Portal(() => popover.Positioner(Div()).Child(
            popover.Popup(own = Win.PopupSurface(() => popover.Status).P(16).Child(Text("Own")))))));
        w.Click(w.Get(Role.Button, "Open"));
        Opacity(own).Should().Be(0);
        w.Advance(Settled);
        Opacity(own).Should().Be(1);
        popover.Hide();
        w.Draw();
        own.IsAlive.Should().BeTrue("it fades out");
        w.Advance(Settled).Draw();
        own.IsAlive.Should().BeFalse();
    });

    static AccessNode Toast(TestWindow w, string title) => w.Get(Role.Dialog, title);

    [Fact]
    public void Toasts_stack_from_the_corner_up_and_the_rest_come_down_as_one_closes() => TestWindow.Run(() =>
    {
        var toasts = new Toasts { Limit = 2 };
        bool undone = false;
        using var w = Window(() => Win.Toasts(toasts));
        toasts.Add(new ToastOptions { Title = "One" });
        toasts.Add(new ToastOptions { Title = "Two", Description = "With more to say", Type = "error", Action = new ToastAction("Undo", () => undone = true) });
        w.Advance(Settled).Advance(Settled);
        var (one, two) = (Toast(w, "One").Bounds, Toast(w, "Two").Bounds);
        (two.Right, two.Bottom).Should().Be((1280 - 16, 800 - 16), "the newest is in the corner");
        two.Width.Should().Be(364);
        one.Bottom.Should().BeApproximately(two.Y - 12, 0.1f);
        w.QueryAll(Role.Button, "Undo").Should().ContainSingle();
        w.Click(w.Get(Role.Button, "Undo"));
        undone.Should().BeTrue();
        w.Hover(new Point(5, 5));
        toasts.Close(toasts.List[0].Id);
        w.Advance(Settled).Advance(Settled);
        Toast(w, "One").Bounds.Bottom.Should().Be(800 - 16);
        w.Key(Key.F6).Draw();
        toasts.Expanded.Should().BeTrue("F6 opens the stack though focus was left there by a toast that closed");
        w.Click(w.Get(Role.Button, "Close")).Advance(Settled);
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void A_toast_past_the_limit_waits_unseen_and_each_closes_by_itself() => TestWindow.Run(() =>
    {
        var toasts = new Toasts { Limit = 1 };
        Node stack = default;
        using var w = Window(() => stack = Win.Toasts(toasts));
        toasts.Add(new ToastOptions { Title = "One", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Two" });
        w.Advance(Settled).Advance(Settled);
        stack.ChildNodes.Select(Opacity).Should().Equal(1, 0);
        w.Advance(TimeSpan.FromSeconds(5)).Advance(Settled).Advance(Settled);
        stack.ChildNodes.Select(Opacity).Should().Equal(1);
        Toast(w, "One").Should().NotBeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_toast_is_swiped_off_the_edge_it_is_by(bool mirrored) => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = Window(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, () => Win.Toasts(toasts)));
        toasts.Add(new ToastOptions { Title = "One" });
        w.Advance(Settled).Advance(Settled);
        var at = Middle(Toast(w, "One"));
        Toast(w, "One").Bounds.X.Should().Be(mirrored ? 16 : 1280 - 16 - 364);
        Drag(w, at, mirrored ? 60 : -60).Advance(Settled);
        toasts.List.Should().ContainSingle("it goes the other way");
        Drag(w, at, mirrored ? -60 : 60).Advance(Settled).Draw();
        toasts.List.Should().BeEmpty();
    });

    static TestWindow Drag(TestWindow w, Point from, float by)
    {
        w.Hover(from);
        w.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left));
        for (int i = 0; i <= 6; i++)
        {
            w.Window.Dispatch(new MouseMoveEvent(from + new Point(by * i / 6, 0)));
            w.Draw();
        }

        w.Window.Dispatch(new MouseUpEvent(from + new Point(by, 0), MouseButton.Left));
        return w.Draw();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_toast_slides_in_or_only_fades_where_less_motion_is_asked_for(bool calm) => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = calm;
        try
        {
            var toasts = new Toasts();
            using var w = Window(() => Win.Toasts(toasts));
            toasts.Add(new ToastOptions { Title = "One" });
            w.Draw().Advance(TimeSpan.FromMilliseconds(50));
            var one = Toast(w, "One").Node;
            (ShiftOf(one) > 1, Opacity(one) is > 0 and < 1).Should().Be((!calm, true), "it is on its way");
            w.Advance(Settled);
            (ShiftOf(one), Opacity(one)).Should().Be((0, 1));
            toasts.Close();
            w.Draw().Advance(TimeSpan.FromMilliseconds(50));
            (ShiftOf(one) > 1, Opacity(one) is > 0 and < 1).Should().Be((!calm, true), "and out again");
        }
        finally
        {
            Preferences.ReduceMotion = false;
        }
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_toast_followed_by_the_pointer_or_swiped_allocates_nothing() => TestWindow.Run(() =>
        {
            var toasts = new Toasts { Timeout = TimeSpan.Zero };
            using var w = Window(() => Win.Toasts(toasts));
            toasts.Add(new ToastOptions { Title = "One", Description = "Says", Type = "success", Action = new ToastAction("Undo", static () => { }) });
            toasts.Add(new ToastOptions { Title = "Two" });
            w.Advance(Settled).Advance(Settled);
            var at = Middle(Toast(w, "Two"));
            w.CheckAllocations(i => w.Hover(at + new Point(i & 7, 0)));
            w.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
            w.CheckAllocations(i => w.Window.Dispatch(new MouseMoveEvent(at + new Point(i * 5 % 30, 0))));
            toasts.List[0].Swiping.Should().BeTrue();
        });
    }
}
