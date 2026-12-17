using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tracker;

/// <summary>
/// One issue's editor: its title, status, priority, labels and a description with formats. It edits the issue's
/// draft, never the issue, so leaving it keeps every change until it is saved or put back.
/// </summary>
static class IssueEditor
{
    public static Node Build(TrackerApp app, int id, bool standalone)
    {
        if (app.Store.Peek(id) is not { } issue)
        {
            return Look.Muted(Text("This issue was deleted.")).P(24);
        }

        var draft = app.Drafts.For(issue);
        var description = RichTextArea(draft.Description.Peek(), "Describe the issue", rows: 10, changed: text =>
        {
            draft.Description.Value = text.ToString();
        });
        description = description.WFull().H(220).P(8).Rounded(6).Border(1).BorderColor(static t => t.Border).Label("Description");
        description.Formatting.SetText(draft.Description.Peek(), draft.Formats.Peek().AsSpan());

        void Capture()
        {
            if (description.IsAlive)
            {
                draft.Formats.Value = Draft.Normalize(description.Formatting.Runs);
                draft.Description.Value = description.Text;
            }
        }

        var registration = app.OnCapture(Capture);
        OnCleanup(() =>
        {
            Capture();
            registration.Dispose();
        });
        bool first = true;
        Effect(() =>
        {
            _ = draft.Resets.Value;
            if (first)
            {
                first = false;
                return;
            }

            Untrack(() => description.Formatting.SetText(draft.Description.Peek(), draft.Formats.Peek().AsSpan()));
        });

        Node Format(string label, string glyph, FormatFlags flags) =>
            Look.ButtonBox(Div()).W(30).Px(0).Label(label).OnClick(_ =>
            {
                description.Formatting.Toggle(flags);
                Capture();
            }).Child(Text(glyph));

        var labels = new Combobox<string>(new ListCollection<string, string>(() => Names.Labels, static l => l, static l => l), draft.Labels);
        Node Chip(string name) => labels.Chip(Div().Flex().ItemsCenter().FlexNone().Gap(4).Pl(8).Pr(2).MinH(22).Rounded(11).TextXs()
            .Bg(static t => t.Selection)
            .Children(Text(name), labels.ChipRemove(Div().Size(16).Rounded(8).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Label("Remove " + name).Hover(static s => s.Bg(static t => t.Border)).Child(Text("×").TextXs().FixedTextSize()), name)), name);

        var root = Div().FlexCol().Gap(14).P(20).SizeFull().OverflowYScroll().Role(Role.Form).Label(() => "Issue " + issue.Key)
            .OnFocus(focused =>
            {
                if (!focused)
                {
                    Capture();
                }
            })
            .Children(
                Div().Flex().ItemsCenter().Gap(8).Children(
                    Look.Muted(Text(issue.Key).FontMono()),
                    Text(() => draft.IsDirty ? "Not saved" : "").TextXs().TextColor(static t => t.Accent),
                    Div().Flex1(),
                    standalone ? Div() : Look.Button("Open in window", () => app.OpenWindow(id))),
                Look.Labelled("Title", Look.Field(TextField(draft.Title, "Title")).WFull().Label("Title")),
                Div().Flex().FlexWrap().Gap(16).Children(
                    Look.Labelled("Status", Look.Segmented("Status", draft.Status, Names.Statuses, Names.Of)),
                    Look.Labelled("Priority", Look.Segmented("Priority", draft.Priority, Names.Priorities, Names.Of))),
                Look.Labelled("Labels", labels.InputGroup(Div().WFull().MinH(32).P(3).Flex().FlexWrap().ItemsCenter().Gap(4).Rounded(6).Border(1)
                    .BorderColor(static t => t.Border).FocusWithin(static s => s.BorderColor(static t => t.Accent))
                    .Children(
                        labels.Chips(Div().Flex().FlexWrap().Gap(4).For<string>(() => draft.Labels.ToImmutableArray(), Chip)),
                        labels.Input(TextField(placeholder: "Add a label")).Border(0).Bg(Rgba.Transparent).Flex1().MinW(100).MinH(24).Px(6).Py(0).Label("Labels")))),
                labels.Popover(() => Div().FlexCol().P(4).W(220).Rounded(8).Border(1).ShadowLg()
                    .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                    .Child(labels.List(Div().FlexCol().MaxH(240).OverflowYScroll().Children(
                        [.. Names.Labels.Select(l => labels.Item(Div().Flex().ItemsCenter().Gap(8).Px(8).Py(4).Rounded(5).Cursor(CursorStyle.Pointer)
                            .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                            .Children(labels.ItemIndicator(Div().W(12), () => l, () => Text("✓").FixedTextSize()), Text(l)), l))]))),
                    new() { SideOffset = 4 }),
                Look.Labelled("Description", Div().FlexCol().Gap(6).Children(
                    Div().Flex().Gap(4).Role(Role.Toolbar).Label("Format").Children(
                        Format("Bold", "B", FormatFlags.Bold),
                        Format("Italic", "I", FormatFlags.Italic),
                        Format("Underline", "U", FormatFlags.Underline),
                        Format("Strikethrough", "S", FormatFlags.Strikethrough)),
                    description)),
                Div().Flex().ItemsCenter().Gap(8).Children(
                    Div().Show(() => draft.Saving.Value, () => Div().Flex().ItemsCenter().Gap(8).Children(
                        Look.Muted(Text("Saving…")),
                        Look.Button("Cancel save", () => app.CancelSave(id)))),
                    Div().Flex1(),
                    Look.Button("Revert", () => app.Revert(id), () => !draft.IsDirty || draft.Saving.Value),
                    Look.Primary("Save", () => _ = app.Save(id), () => !draft.IsDirty || draft.Saving.Value)));
        return root;
    }

    /// <summary>The root of an issue's own window.</summary>
    public static Node Window(TrackerApp app, int id) =>
        Div().SizeFull().Bg(static t => t.Background).TextColor(static t => t.Text).TextSm()
            .OnAction<SaveIssue>(_ => app.SaveLater(id))
            .Child(Build(app, id, standalone: true));
}
