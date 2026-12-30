using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Tests;

public partial class IosMirrorTests
{
    static Case[] Screens =>
    [
        new($"{nameof(Ios.List)} {nameof(Ios.Section)} {nameof(Ios.Row)}", static () => Ios.List(IosListStyle.InsetGrouped,
            static () => Ios.Section("Sound", "What plays when.", Ios.Row("Ringtone", value: static () => "Harbor", icon: Icon(), accessory: IosAccessory.Chevron),
                Ios.Row("Alarm", "Every day", selected: static () => true, accessory: IosAccessory.Checkmark, onInfo: static () => { })),
            static () => Ios.Section(null, null, Ios.Row(Div().H(60), IosAccessory.Chevron))).W(400)),
        new(nameof(Ios.List), static () => Ios.List(IosListStyle.Sidebar, static () => Ios.Section("Mail", null, Ios.Row("Inbox", icon: Icon(), selected: static () => true))).W(300)),
        new(nameof(Ios.List), static () => VirtualRows().H(300)),
        new(nameof(Ios.SwipeActions), static () => Edited().W(400), static w =>
        {
            w.Advance(TimeSpan.FromSeconds(1));
            w.Get(Role.ListItem, "Two").Get(Role.Button, "Delete").Node.Click();
            w.Draw().Advance(TimeSpan.FromMilliseconds(100)).Draw().Advance(TimeSpan.FromSeconds(1)).Draw();
            w.Get(Role.ListItem, "Two").QueryAll(Role.Button).Should().HaveCount(3);
        }),
        new($"{nameof(Ios.NavigationStack)} {nameof(Ios.Page)} {nameof(Ios.BarButton)} {nameof(Ios.BarGroup)} {nameof(Ios.BarDone)}", static () => Div().W(402).H(400).Child(
            Ios.NavigationStack(new ScreenStack<string>(new("Mail", "Inbox"), static s => Ios.Page(new()
            {
                Large = true,
                Subtitle = static () => "3 letters",
                Leading = static () => [Ios.BarButton("Select", static () => { })],
                Trailing = static () => [Ios.BarGroup(Ios.BarButton("Add", static () => { }, Icon()), Ios.BarButton("Sort", static () => { }, Icon())), Ios.BarDone("Done", static () => { })],
                Search = new(Signal("")) { Stacked = true },
            }, static () => Div().H(900).FlexNone())) { Title = static s => s })), static w =>
            {
                w.Wheel(new Point(230, 300), 300);
                w.Draw();
            }),
        new($"{nameof(Ios.Page)} {nameof(Ios.BarClose)} {nameof(Ios.BarSpacer)}", static () => Div().W(402).H(400).Child(Ios.Page(new()
        {
            Title = static () => "A title that is much too long for the room that the buttons leave it",
            Leading = static () => [Ios.BarClose("Close", static () => { })],
            Toolbar = static () => [Ios.BarButton("All", static () => { }), Ios.BarSpacer(), Ios.BarButton("Unread", static () => { }), Ios.BarSpacer(), Ios.BarButton("Write", static () => { }, Icon())],
        }, static () => Div().H(900).FlexNone()))),
        new(nameof(Ios.Tabs), static () => Div().W(402).H(400).Child(TabsOf(0))),
        new(nameof(Ios.Tabs), static () => Div().W(402).H(400).Child(TabsOf(2))),
        new(nameof(Ios.Tabs), static () => Div().W(700).H(520).FlexNone().Child(TabsOf(1))),
        new(nameof(Ios.Tabs), static () => Div().W(700).H(520).FlexNone().Child(TabsOf(1)), static w => w.Click(w.Get(Role.Button, IosStrings.Sidebar)).Advance(TimeSpan.FromSeconds(1)).Draw()),
        new(nameof(Ios.Page), static () => Div().W(402).H(400).Child(Ios.Page(new() { Search = new(Signal("ship")) }, static () => Div().H(900).FlexNone()))),
        new(nameof(Ios.Sheet), static () => Ios.Sheet(Signal(true), Raised, new() { Detents = [IosDetent.Medium, IosDetent.Large] }), static w => w.Advance(TimeSpan.FromSeconds(1)).Draw()),
        new(nameof(Ios.Sheet), static () => Ios.Sheet(Signal(true), Raised), static w => w.Advance(TimeSpan.FromSeconds(1)).Draw()),
        new(nameof(Ios.FullScreenCover), static () => Ios.FullScreenCover(Signal(true), Raised), static w => w.Advance(TimeSpan.FromSeconds(1)).Draw()),
    ];

    static Node Raised() => Ios.Page(new()
    {
        Title = static () => "New",
        Leading = static () => [Ios.BarClose("Close", static () => { })],
        Trailing = static () => [Ios.BarDone("Done", static () => { })],
        Toolbar = static () => [Ios.BarButton("All", static () => { })],
    }, static () => Div().Child(Text("Within")));

    static Node TabsOf(int chosen) => Ios.Tabs(new(Signal(chosen), [new(static () => "Mail", Icon(), static () => Ios.Page(new() { Title = static () => "Mail" }, static () => Div().H(900).FlexNone())),
        new(static () => "Files", Icon(), static () => Ios.Page(new() { Title = static () => "Files", Large = true }, static () => Div().H(900).FlexNone())) { Badge = static () => "12" }])
        { Search = new(Signal("sun"), static () => Div()), Sidebar = true });

    static Node Edited()
    {
        var items = Signal<IReadOnlyList<string>>(["One", "Two"]);
        return Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(() => items.Value,
            static name => Ios.SwipeActions(Ios.Row(name, accessory: IosAccessory.Chevron), static () => [new("Delete", static () => { }) { Destructive = true }, new("Flag", static () => { })]),
            editing: static () => true, onMove: static (_, _) => { }));
    }

    static Node VirtualRows()
    {
        var items = Enumerable.Range(0, 40).ToArray();
        var list = new HL.ListBox<int>(new ListCollection<int, int>(() => items, static i => i, static i => $"Row {i}"));
        return Ios.List(IosListStyle.Plain, list, () => items, static i => i, 52, static row => Ios.Row(Text(() => $"Row {row.Item}"), IosAccessory.Chevron));
    }
}
