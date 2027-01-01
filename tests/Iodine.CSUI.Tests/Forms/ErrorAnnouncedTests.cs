using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A field's error is read out as it appears or changes, once, unless focus goes to the field and has it read there.</summary>
public sealed class ErrorAnnouncedTests
{
    /// <summary>A form of a name and a town, what a screen reader was told, and where its errors show.</summary>
    sealed class Told(FormValidationTiming timing, bool summary = false)
    {
        public readonly Signal<string> Name = Signal(""), Town = Signal("");
        public readonly List<string> Said = [];
        public Form Form = null!;
        public FormField NameField = null!, TownField = null!;
        public TestWindow Window = null!;

        public TestWindow Open()
        {
            Window = new TestWindow(() =>
            {
                Form = new Form { Timing = timing };
                return Form.Root(Div().SizeFull().FlexCol(), () =>
                {
                    NameField = new FormField("name") { Validate = () => Name.Value.Length switch { 0 => "Enter a name", < 3 => "Use 3 letters or more", _ => null } };
                    TownField = new FormField("town") { Validate = () => Town.Value.Length == 0 ? "Enter a town" : null };
                    return Div().FlexCol().Children(
                        summary ? Form.ErrorSummary(Div()).Child(Form.ErrorSummaryTitle(Text("Put these right"))) : Div(),
                        NameField.Label(Text("Name")), NameField.Control(TextField(Name), () => Name.Value), NameField.ErrorText(Div()),
                        TownField.Label(Text("Town")), TownField.Control(TextField(Town), () => Town.Value), TownField.ErrorText(Div()),
                        Form.SubmitButton(Div().H(20).Label("Send")));
                });
            });
            _ = Window.Tree;
            Window.Window.Announced += (text, how) =>
            {
                how.Should().Be(LiveRegion.Polite);
                Said.Add(text);
            };
            return Window;
        }

        public string[] Heard()
        {
            _ = Window.Draw().Tree;
            string[] heard = [.. Said];
            Said.Clear();
            return heard;
        }
    }

    [Fact]
    public void An_error_is_read_out_as_it_appears_and_as_it_changes() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnBlur);
        using var w = told.Open();
        told.NameField.Focus();
        told.Heard().Should().BeEmpty();
        w.Tab();
        told.Heard().Should().Equal("Enter a name");
        told.Heard().Should().BeEmpty("once is enough");
        told.NameField.Focus();
        told.Heard().Should().Equal("Enter a town");
        w.Type("Jo");
        told.Heard().Should().Equal("Use 3 letters or more");
        w.Type("a");
        told.Heard().Should().BeEmpty();
        w.Key(Key.Backspace);
        told.Heard().Should().Equal("Use 3 letters or more");
    });

    [Fact]
    public void A_failed_submit_leaves_the_error_of_the_field_it_goes_to_to_the_field() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnSubmit);
        using var w = told.Open();
        w.Click(w.GetByText("Send"));
        w.Focused.Should().Be(w.Get(Role.TextField, "Name").Node);
        w.Get(Role.TextField, "Name").Description.Should().Be("Enter a name", "it is read with the field");
        told.Heard().Should().Equal("Enter a town");
        w.Type("J");
        told.Heard().Should().Equal("Use 3 letters or more");
    });

    [Fact]
    public void A_submit_from_the_field_that_is_wrong_reads_its_error_out() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnSubmit);
        using var w = told.Open();
        told.NameField.Focus();
        told.Town.Value = "Leiden";
        told.Heard().Should().BeEmpty();
        w.Key(Key.Enter);
        told.Heard().Should().Equal("Enter a name");
    });

    [Fact]
    public void A_summary_that_takes_focus_says_what_is_wrong_for_all_of_them() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnSubmit, summary: true);
        using var w = told.Open();
        w.Click(w.GetByText("Send"));
        told.Heard().Should().BeEmpty();
        told.Name.Value = "J";
        told.Heard().Should().Equal("Use 3 letters or more");
    });

    [Fact]
    public void An_error_a_server_reports_is_read_out() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnSubmit);
        using var w = told.Open();
        (told.Name.Value, told.Town.Value) = ("Joan", "Leiden");
        var result = new FormValidationResult();
        result.Add("town", "We don't deliver there");
        told.Form.Report(result);
        told.Heard().Should().Equal("We don't deliver there");
    });

    [Fact]
    public void What_the_reader_is_sent_is_a_polite_live_region() => TestWindow.Run(() =>
    {
        var told = new Told(FormValidationTiming.OnSubmit);
        using var w = told.Open();
        w.Click(w.GetByText("Send"));
        (w.GetByText("Enter a name").Live, w.GetByText("Enter a town").Live).Should().Be((LiveRegion.Off, LiveRegion.Polite));
    });

    [Fact]
    public void Any_live_node_is_read_out_as_it_appears_but_not_what_a_dialog_gives_back() => TestWindow.Run(() =>
    {
        var shows = Signal(false);
        var open = Signal(false);
        var said = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Text("Here from the start").Live(),
            Div().Show(() => shows.Value, () => Text("Saved").Live()),
            Div().Hidden(() => !open.Value).Modal(() => open.Value ? ModalMode.HideOthers : ModalMode.None).Role(Role.Dialog).Child(Text("Sure?"))));
        w.Window.Announced += (text, _) => said.Add(text);
        _ = w.Tree;
        said.Should().BeEmpty();
        shows.Value = true;
        _ = w.Tree;
        said.Should().Equal("Saved");
        open.Value = true;
        w.Query(Role.Dialog).Should().NotBeNull();
        w.Tree.QueryAll(Role.Label, "Saved").Should().BeEmpty();
        open.Value = false;
        w.Tree.QueryAll(Role.Label, "Saved").Should().HaveCount(1);
        said.Should().Equal("Saved");
    });

    /// <summary>An error that comes and goes as someone types makes nothing once it has shown.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void An_error_that_comes_and_goes_allocates_nothing() => TestWindow.Run(() =>
        {
            var count = Signal(0);
            FormField field = null!;
            using var w = new TestWindow(() =>
            {
                var form = new Form { Timing = FormValidationTiming.OnChange };
                return form.Root(Div().SizeFull().FlexCol(), () =>
                {
                    field = new FormField("count") { Validate = () => (count.Value % 3) switch { 0 => null, 1 => "Too few", _ => "Too many" } };
                    return Div().Children(field.Control(Div().Size(20).Focusable(), () => count.Value), field.ErrorText(Div()));
                });
            });
            count.Value = 1;
            _ = w.Draw();
            field.Error.Should().Be("Too few");
            w.CheckAllocations(i => count.Value = i + 2);
        });
    }
}
