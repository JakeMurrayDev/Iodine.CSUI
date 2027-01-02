using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.IosSkin;

enum Span { Day, Week, Month }

static class IosSkin_
{
    static void Next() { }

    static void Delete() { }

    static void Do(string key) { }

    static void App(IRenderHost host, Signal<string> name, Signal<Span> span, Signal<bool> quiet)
    {
        #region ios-app
        Ios.UseThemes();                        // UIKit's light and dark, in its blue
        SignalWindow.Mount(host, () => Ios.Root(Div().FlexCol().Gap(16).P(20).Children(
            Ios.Label("Trip", IosTextStyle.LargeTitle),
            Ios.TextField(name, "Name"),
            Ios.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
            Ios.Switch(quiet, "Quiet hours"),
            Ios.Button("Continue", IosButtonStyle.Filled, IosButtonRole.Primary, IosControlSize.Large)
                .OnClick(_ => Next()))));
        #endregion
    }

    static Node Buttons(SvgDocument plus, Signal<bool> saving)
    {
        #region ios-buttons
        return Div().FlexRow().Gap(12).Children(
            Ios.Button("Edit"),                                             // plain: the title alone
            Ios.Button("Save", IosButtonStyle.Filled, busy: () => saving.Value),
            Ios.Button("Delete", IosButtonStyle.Tinted, IosButtonRole.Destructive),
            Ios.IconButton(plus, "New trip", IosButtonStyle.Glass));        // the label is for VoiceOver
        #endregion
    }

    static Node Pickers(Signal<string> size, Signal<DateTime> starts, Signal<int> minutes)
    {
        #region ios-pickers
        return Div().FlexCol().Gap(16).Children(
            Ios.Picker(size, [("s", "Small"), ("m", "Medium"), ("l", "Large")], "Size"),
            Ios.DatePicker(starts, IosDatePickerMode.DateAndTime),          // two capsules that open
            Ios.DatePicker(starts, style: IosDatePickerStyle.Inline),       // a calendar in the page
            Ios.Wheels(Ios.Wheel(minutes, () => 60, m => s_minutes[m], "Minutes", loops: true)));
        #endregion
    }

    static readonly string[] s_minutes = [.. Enumerable.Range(0, 60).Select(static m => $"{m} min")];

    static Node Menus(SvgDocument copy)
    {
        #region ios-menus
        string[] actions = ["Copy", "Move", "Delete"];
        var items = new ListCollection<string, string>(() => actions, a => a, a => a);
        var menu = new Menu<string>(items) { OnAction = (key, _) => Do(key) };
        string[] often = ["Never", "Daily", "Weekly"];
        var times = new ListCollection<string, string>(() => often, o => o, o => o);
        var repeat = new SelectionModel<string>();
        return Div().FlexRow().Gap(12).Children(
            Ios.PullDownButton("Options", menu, () => [
                Ios.MenuItem(menu, "Copy", copy),
                Ios.MenuItem(menu, "Move"),
                Ios.MenuSeparator(menu),
                Ios.MenuItem(menu, "Delete", role: IosButtonRole.Destructive)]),
            Ios.PopUpButton(times, repeat, label: "Repeat"));
        #endregion
    }

    static Node About(Action<string> delete)
    {
        #region ios-alert-about
        var deleting = Signal<string?>(null);                       // the file to ask about
        return Div().Children(
            Ios.Button("Delete").OnClick(_ => deleting.Value = "Report.pdf"),
            Ios.Alert(deleting, file => $"Delete “{file}”?", _ => "This can’t be undone.",
            [
                new IosAlertButton<string>("Cancel", IosButtonRole.Cancel),
                new IosAlertButton<string>("Delete", IosButtonRole.Destructive, delete),
            ]));
        #endregion
    }

    static Node Alerts(Signal<bool> asking)
    {
        #region ios-alert
        return Div().Children(
            Ios.Button("Delete", role: IosButtonRole.Destructive).OnClick(_ => asking.Value = true),
            Ios.Alert(asking, "Delete “Holiday”?", "This can’t be undone.", [
                new("Cancel", IosButtonRole.Cancel),
                new("Delete", IosButtonRole.Destructive, Delete)]));
        #endregion
    }
}
