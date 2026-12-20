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

    #region scoped-field
    static Node Email()
    {
        var email = Signal("");
        return C.FormField.Root("Email", () => Div().FlexCol().Children(
            C.FormField.Label(Text("Email address")),
            C.FormField.Control(TextField(email), () => email.Value),
            C.FormField.ErrorText(Div())),
            validate: () => email.Value.Length == 0 ? "Enter an email address" : null);
    }

    static Node Contact() => C.Form.Root(Div().FlexCol(), () => Div().FlexCol().Children(
        Email(), C.Form.SubmitButton(Div().P(6).Child(Text("Save")))));
    #endregion
}
