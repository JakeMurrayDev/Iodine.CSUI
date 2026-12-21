using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using C = Iodine.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Docs.ScopedComponents;

static class Settings
{
    #region scoped-tabs
    static Node TabList() => Tabs.List(Div().FlexRow().Children(
        Tabs.Tab(Div().P(8).Child(Text("Profile")), "profile"),
        Tabs.Tab(Div().P(8).Child(Text("Privacy")), "privacy")));

    static Node Account() => Tabs.Root("profile", () => Div().FlexCol().Children(
        TabList(),
        Tabs.Panel(Div(), "profile", () => Text("Edit your profile")),
        Tabs.Panel(Div(), "privacy", () => Text("Privacy settings"))));
    #endregion

    #region scoped-picker
    static Node Destination(string[] names)
    {
        var items = new ListCollection<string, string>(() => names, s => s, s => s);
        return Select<string>.Root(items, () => Div().FlexCol().Children(
            Select<string>.Trigger(Div().W(180).H(36).Label("Destination")
                .Child(Select<string>.ValueText(Div(), "Choose a berth"))),
            Select<string>.Popover(() =>
            {
                var rows = C.VirtualList<string>.Root(() => names, 32, () =>
                    Select<string>.Item(Div().H(32)
                        .When(NodeStates.Highlighted, s => s.Bg(t => t.Selection))
                        .Child(Select<string>.ItemText(
                            Text(() => C.VirtualList<string>.Required.Item))),
                        static (string name) => name));
                Select<string>.Current!.Layout = rows;
                return Div().W(180).Bg(t => t.Surface).Child(Select<string>.List(rows.Node).H(240));
            })));
    }
    #endregion

    #region scoped-field
    static Node Email(Signal<string> email) =>
        C.FormField.Root("Email", () => Div().FlexCol().Children(
            C.FormField.Label(Text("Email address")),
            C.FormField.Control(TextField(email), () => email.Value),
            C.FormField.ErrorText(Div())),
            validate: () => email.Value.Length == 0 ? "Enter an email address" : null);

    static Node Contact()
    {
        var email = Signal("");
        return C.Form.Root(Div().FlexCol(), () =>
        {
            var form = C.Form.Current!;
            return Div().FlexCol().Children(
                Email(email),
                C.Form.SubmitButton(Div().P(6).Child(Text("Save"))),
                Div().P(6).Child(Text("Reset")).OnClick(_ => form.Reset()));
        }, onReset: () => email.Value = "");
    }
    #endregion
}
