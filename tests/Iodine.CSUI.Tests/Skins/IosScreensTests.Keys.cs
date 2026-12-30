using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Pages, sheets and tabs with a keyboard, and with VoiceOver's scrub, which is an Escape.</summary>
public partial class IosScreensTests
{
    /// <summary>What fills a window, with a phone's bars around it.</summary>
    static TestWindow Whole(Func<Node> build, Size? size = null) =>
        Settle(new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(build())), size ?? s_phone, 3).SetInsets(s_bars));

    static Node NewLetter(Action send, Signal<string>? search = null) => Ios.Page(new() { Title = static () => "Letter", Trailing = () => [Ios.BarDone("Send", send)], Search = search is null ? null : new(search) },
        static () => Div().FlexCol().Children(Ios.TextField(Signal(""), "To"), Ios.TextArea(Signal(""), "Text"), Ios.List(IosListStyle.Plain, static () => Ios.Section(null, null, Ios.Row("Ana").OnClick(static _ => { })))));

    [Theory]
    [InlineData(Role.TextField)]
    [InlineData(Role.SearchBox)]
    [InlineData(Role.TextArea)]
    [InlineData(Role.Button)]
    [InlineData(Role.Unknown)]
    public void Return_never_presses_the_main_button_and_Command_Return_does(Role focus) => OnPhone(() =>
    {
        int sent = 0;
        using var w = Whole(() => NewLetter(() => sent++, Signal("")));
        if (focus != Role.Unknown)
        {
            (focus == Role.Button ? w.Get(focus, "Ana") : w.Get(focus)).Node.Focus();
        }

        w.Draw().Key(Key.Enter);
        sent.Should().Be(0);
        w.Key(Key.Enter, ModifierKeys.Primary);
        sent.Should().Be(1);
    });

    [Fact]
    public void Keys_are_the_pages_that_can_be_reached() => OnPhone(() =>
    {
        List<string> done = [];
        Signal<bool> sheet = Signal(false), ready = Signal(true);
        var chosen = Signal(0);
        var path = new ScreenPath<string>("Mail");
        Node Of(string name) => Ios.Page(new()
        {
            Title = () => name,
            Refresh = () => { done.Add("load " + name); return Task.CompletedTask; },
            Trailing = () => [Ios.BarDone("Done", () => done.Add("done " + name), disabled: () => !ready.Value)],
        }, () => Tall(name));
        using var w = Whole(() => Div().SizeFull().Children(
            Ios.Tabs(new(chosen, [new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(path, s => Of(s.Value)))), new(static () => "Files", s_dot, () => Of("Files"))])),
            Ios.Sheet(sheet, () => Of("Sheet"))));
        List<string> Press()
        {
            done.Clear();
            Settle(w).Key(Key.R, ModifierKeys.Primary).Key(Key.Enter, ModifierKeys.Primary);
            return done;
        }

        w.Focused.IsAlive.Should().BeFalse();
        Press().Should().Equal("load Mail", "done Mail");
        path.Push("Letter");
        Press().Should().Equal("load Letter", "done Letter");
        chosen.Value = 1;
        Press().Should().Equal("load Files", "done Files");
        sheet.Value = true;
        Press().Should().Equal("load Sheet", "done Sheet");
        ready.Value = false;
        Press().Should().Equal("load Sheet");
        (ready.Value, sheet.Value, chosen.Value) = (true, false, 0);
        path.Pop();
        Press().Should().Equal("load Mail", "done Mail");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Escape_closes_a_sheet_or_a_cover_as_its_page_does(bool cover) => OnPhone(() =>
    {
        int closes = 0;
        var open = Signal(true);
        var path = new ScreenPath<string>("Letter");
        var closing = Signal(true);
        Node Pages() => Ios.NavigationStack(new ScreenStack<string>(path, s => Ios.Page(new()
        {
            Leading = s.Value == "Letter" ? () => [Div().Show(() => closing.Value, () => Ios.BarClose("Close", () => closes++))] : null,
        }, () => Tall(s.Value))) { Title = static s => s });
        using var w = Whole(() => cover ? Ios.FullScreenCover(open, Pages) : Ios.Sheet(open, Pages));
        w.Key(Key.Escape);
        (closes, open.Value).Should().Be((1, true), "the app decides what closing does");

        path.Push("Picture");
        Settle(w).Key(Key.Escape);
        Settle(w);
        (path.Current, closes, open.Value).Should().Be(("Letter", 1, true), "it goes back first");

        closing.Value = false;
        w.Draw().Key(Key.Escape);
        open.Value.Should().Be(cover, "a cover has no way out but its own buttons");
    });

    [Fact]
    public void Escape_is_for_what_lies_on_top() => OnPhone(() =>
    {
        Signal<bool> upper = Signal(false), lower = Signal(true), ask = Signal(false);
        using var w = Whole(() => Div().SizeFull().Children(
            Ios.FullScreenCover(upper, static () => Ios.Page(new() { Title = static () => "Tour" }, static () => Tall("Tour"))),
            Ios.Sheet(lower, () => Div().SizeFull().Children(Ios.Page(new() { Title = static () => "Letter" }, static () => Tall("Letter")),
                Ios.Alert(ask, "Discard?", null, [new("Keep", IosButtonRole.Cancel), new("Discard", IosButtonRole.Destructive)])))));
        upper.Value = true;
        Settle(w).Key(Key.Escape);
        Settle(w);
        (upper.Value, lower.Value).Should().Be((true, true), "the cover keeps it from the sheet beneath, though that was built last");
        upper.Value = false;
        ask.Value = true;
        Settle(w).Key(Key.Escape);
        Settle(w);
        (ask.Value, lower.Value).Should().Be((false, true));
        w.Key(Key.Escape);
        lower.Value.Should().BeFalse();
    });

    [Fact]
    public void Escape_in_a_sheet_with_tabs_goes_back_in_the_one_that_shows() => OnPhone(() =>
    {
        var open = Signal(true);
        var path = new ScreenPath<string>("Boxes", "Inbox");
        using var w = Whole(() => Ios.Sheet(open, () => Ios.Tabs(new(Signal(1), [new(static () => "Files", s_dot, static () => Tall("Files")),
            new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(path, static s => Ios.Page(new(), () => Tall(s.Value))) { Title = static s => s }))]))));
        w.Get(Role.Dialog, "Inbox");
        w.Key(Key.Escape);
        Settle(w);
        (path.Current, open.Value).Should().Be(("Boxes", true));
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
    });
}
