using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Purser.Views;

/// <summary>The rules that give transactions a category by who they were paid to.</summary>
sealed class RulesPage(PurserApp app)
{
    public Node Build()
    {
        var book = app.Book;
        var matched = Memo(() => book.MatchedByRules().Count);
        return Div().FlexCol().Flex1().MinH(0).OverflowYScroll().Child(Div().FlexCol().Gap(20).P(24).MaxW(820).Children(
            Win.TextBlock("Rules", WinTextStyle.Title).Heading(),
            Look.Muted(Text("A rule gives its category to transactions without one whose payee has its words. The first that fits is used.")),
            Div().FlexRow().FlexWrap().ItemsCenter().Gap(12).Children(
                Win.Button("Use the rules now", WinButtonStyle.Accent, () => matched.Value == 0).OnClick(_ =>
                {
                    var now = book.MatchedByRules();
                    book.Edit(now.Count == 1 ? "1 transaction given a category" : $"{now.Count:N0} transactions given a category", now);
                    app.Changed();
                }),
                Look.Muted(Text(() => matched.Value switch
                {
                    0 => "No transaction without a category fits a rule.",
                    1 => "1 transaction without a category fits a rule.",
                    int many => $"{many:N0} transactions without a category fit a rule.",
                })).Live()),
            Look.Card(Div().FlexCol()).Role(Role.List).Label("Rules").For(() => book.Rules, Row),
            NewRule()));
    }

    Node Row(Rule rule) => Div().FlexRow().ItemsCenter().Gap(16).Px(16).Py(10).BorderB(1).BorderColor(static t => t.Border).Role(Role.ListItem).Children(
        Win.ToggleSwitch(rule.Enabled, $"Payee has “{rule.Words}”").Flex1().MinW(0),
        Look.Muted(Text($"Goes to {rule.Category}")),
        Look.IconButton(Look.Bin, $"Delete the rule for {rule.Words}", () =>
        {
            int at = app.Book.Rules.ToList().IndexOf(rule);
            app.Book.RemoveRule(rule);
            app.Toasts.Add(new()
            {
                Title = "Rule deleted",
                Description = $"Payee has “{rule.Words}”",
                Type = "success",
                Action = new("Undo", () =>
                {
                    if (!app.Book.Rules.Contains(rule))
                    {
                        app.Book.RestoreRule(rule, at);
                    }
                }),
            });
        }));

    Node NewRule()
    {
        var words = Signal("");
        var category = new SelectionModel<string>(SelectionMode.Single);
        var categories = new ListCollection<string, string>(static () => Categories.All, static c => c, static c => c);
        var form = new Form
        {
            ErrorFocus = FormErrorFocus.FirstInvalid,
            OnSubmit = _ =>
            {
                string added = words.Peek().Trim();
                app.Book.AddRule(added, category.TryGetFirst(out var picked) ? picked : Categories.None);
                words.Value = "";
                var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
                category.Clear(ref byCode);
                app.Say("Rule added", $"Payee has “{added}”");
                return default;
            },
            OnReset = null,
        };
        return form.Root(Look.Card(Div().FlexCol().P(20).Gap(14)).Role(Role.Group).Label("New rule"), () =>
        {
            var wordsField = new FormField("words")
            {
                Required = true,
                Validate = () => words.Value.Trim() is not { Length: > 0 } typed ? "Say which words the payee has"
                    : app.Book.Rules.Any(r => r.Words.Equals(typed, StringComparison.OrdinalIgnoreCase)) ? "There is a rule for those words" : null,
            };
            var categoryField = new FormField("category") { Required = true, Validate = () => category.IsEmpty ? "Choose a category" : null };
            return Div().FlexCol().Gap(14).Children(
                Win.TextBlock("New rule", WinTextStyle.BodyStrong),
                Div().FlexRow().FlexWrap().Gap(16).ItemsStart().Children(
                    Div().FlexCol().Gap(8).Flex1().MinW(200).Children(
                        wordsField.Label(Text("Payee has")),
                        Look.Invalid(wordsField.Control(Win.TextBox(words, "Harbour"), () => words.Value)),
                        wordsField.ErrorText(Look.Problem(Div()))),
                    Div().FlexCol().Gap(8).W(200).Children(
                        Look.Control(categoryField, Win.ComboBox(categories, category, "Choose one", "Category"), () => category.TryGetFirst(out var c) ? c : ""),
                        categoryField.ErrorText(Look.Problem(Div())))),
                Win.Button("Add the rule").SelfStart().OnClick(_ => form.RequestSubmit()));
        });
    }
}
