using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A field that edits what the app keeps elsewhere: it holds the draft, and gives it over once it is finished.</summary>
public sealed class CommittingFieldTests
{
    /// <summary>What an app keeps, such as a record's notes, and what it was told to keep.</summary>
    sealed class Kept(string first = "Rent")
    {
        public readonly Signal<string> Value = Signal(first);
        public readonly List<string> Told = [];
        public Func<string, string> Takes = static t => t;

        public void Commit(string text)
        {
            Told.Add(text);
            Value.Value = Takes(text);
        }

        public Node On(Node field) => field.Commits(() => Value.Value, Commit);
    }

    static void Show(Func<Node> build, Action<TestWindow> check) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().P(20).Child(build()), new Size(400, 300));
        check(w);
    });

    /// <summary>Focuses the field and types over all it holds.</summary>
    static void TypeOver(TestWindow w, Node field, string text)
    {
        field.Focus();
        w.Draw();
        Retype(w, text);
    }

    static void Retype(TestWindow w, string text)
    {
        w.Focused.Select(0, int.MaxValue);
        w.Type(text);
    }

    [Fact]
    public void It_shows_the_value_and_commits_as_focus_leaves()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            field.Text.Should().Be("Rent");
            TypeOver(w, field, "Food");
            kept.Told.Should().BeEmpty("the draft is the field's until it is finished");
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Food");
            field.Text.Should().Be("Food");
            field.Focus();
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Food");
        });
    }

    /// <summary>As for a property said twice: a skin's field may commit already, and the app says otherwise.</summary>
    [Fact]
    public void Only_the_last_declaration_counts()
    {
        var (first, last) = (new Kept(), new Kept("Food"));
        var shown = Signal(true);
        Node field = default;
        Show(() => Div().Show(() => shown.Value, () => field = last.On(first.On(TextField()))), w =>
        {
            field.Text.Should().Be("Food");
            first.Value.Value = "Water";
            field.Text.Should().Be("Food");
            last.Value.Value = "Gas";
            field.Text.Should().Be("Gas");

            TypeOver(w, field, "Power");
            w.Key(Key.Escape);
            field.Text.Should().Be("Gas");
            TypeOver(w, field, "Power");
            w.Key(Key.Enter);
            TypeOver(w, field, "Heat");
            w.Window.ClearFocus();
            TypeOver(w, field, "Light");
            shown.Value = false;
            w.Draw();
            last.Told.Should().Equal("Power", "Heat", "Light");
            first.Told.Should().BeEmpty();
        });
    }

    [Fact]
    public void Nothing_is_committed_for_a_text_that_is_back_to_what_it_was()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            TypeOver(w, field, "Food");
            Retype(w, "Rent");
            w.Window.ClearFocus();
            kept.Told.Should().BeEmpty();
        });
    }

    [Fact]
    public void Enter_commits_a_single_line_and_goes_on_to_what_is_around_it()
    {
        var kept = new Kept();
        Node field = default;
        int around = 0;
        Show(() => Div().OnKeyDown(e =>
        {
            around += e.Key == Key.Enter ? 1 : 0;
            return false;
        }).Child(field = kept.On(TextField())), w =>
        {
            TypeOver(w, field, "Food");
            w.Key(Key.Enter);
            kept.Told.Should().Equal("Food");
            around.Should().Be(1);
            w.Key(Key.Enter);
            kept.Told.Should().Equal("Food");
            around.Should().Be(2);
        });
    }

    [Fact]
    public void Enter_is_a_new_line_in_an_area_which_commits_as_focus_leaves()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextArea()), w =>
        {
            TypeOver(w, field, "Food");
            w.Key(Key.Enter).Type("Milk");
            kept.Told.Should().BeEmpty();
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Food\nMilk");
        });
    }

    [Fact]
    public void Escape_goes_back_to_the_value_and_then_to_what_is_around_it()
    {
        var kept = new Kept();
        Node field = default;
        int around = 0;
        Show(() => Div().OnKeyDown(e =>
        {
            around += e.Key == Key.Escape ? 1 : 0;
            return false;
        }).Child(field = kept.On(TextField())), w =>
        {
            TypeOver(w, field, "Food");
            w.Key(Key.Escape);
            field.Text.Should().Be("Rent");
            field.IsFocused.Should().BeTrue();
            around.Should().Be(0);
            w.Key(Key.Escape);
            around.Should().Be(1, "there is nothing to take back, so a dialog may close");
            w.Window.ClearFocus();
            kept.Told.Should().BeEmpty();
        });
    }

    [Fact]
    public void A_value_that_changes_elsewhere_shows_unless_the_person_is_typing()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            kept.Value.Value = "Car";
            w.Draw();
            field.Text.Should().Be("Car");
            field.Focus();
            kept.Value.Value = "Bus";
            w.Draw();
            field.Text.Should().Be("Bus", "nothing was typed yet");
            TypeOver(w, field, "Food");
            kept.Value.Value = "Tax";
            w.Draw();
            field.Text.Should().Be("Food", "what the person types is not taken from under them");
            w.Key(Key.Escape);
            field.Text.Should().Be("Tax", "the value is the one there is now");
        });
    }

    [Fact]
    public void A_draft_is_committed_over_a_value_that_changed_meanwhile_and_one_typed_back_shows_it()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            TypeOver(w, field, "Food");
            kept.Value.Value = "Tax";
            w.Draw();
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Food");
            TypeOver(w, field, "Fuel");
            kept.Value.Value = "Pay";
            w.Draw();
            Retype(w, "Food");
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Food");
            field.Text.Should().Be("Pay");
        });
    }

    [Theory]
    [InlineData(" Food ", "Food"), InlineData("", "Rent")]
    public void It_shows_what_the_app_kept_of_the_text(string typed, string shown)
    {
        var kept = new Kept { Takes = static t => t.Trim() is { Length: > 0 } some ? some : "Rent" };
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            TypeOver(w, field, "x");
            w.Key(Key.Backspace);
            w.Type(typed);

            w.Window.ClearFocus();
            kept.Told.Should().Equal(typed);
            field.Text.Should().Be(shown);
            field.Focus();
            w.Window.ClearFocus();
            kept.Told.Should().HaveCount(1);
        });
    }

    [Theory]
    [InlineData("removed"), InlineData("window")]
    public void A_draft_is_kept_when_its_field_goes(string how)
    {
        var kept = new Kept();
        var shown = Signal(true);
        Node field = default;
        Show(() => Div().Show(() => shown.Value, () =>
        {
            var upper = Memo(() => kept.Value.Value.ToUpperInvariant());
            return field = TextField().Commits(() => upper.Value, kept.Commit);
        }), w =>
        {
            TypeOver(w, field, "Food");
            if (how == "removed")
            {
                shown.Value = false;
                w.Draw();
                field.IsAlive.Should().BeFalse();
                kept.Told.Should().Equal("Food");
            }
        });
        kept.Told.Should().Equal("Food");
    }

    [Fact]
    public void A_field_that_goes_unedited_tells_nothing()
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            field.Focus();
            kept.Value.Value = "Car";
        });
        kept.Told.Should().BeEmpty();
    }

    [Fact]
    public void Moving_focus_as_it_is_told_commits_once()
    {
        int told = 0;
        string value = "Rent";
        Node field = default;
        Show(() => field = TextField().Commits(() => value, t =>
        {
            told++;
            field.Store.FindWindow(field.Id)!.ClearFocus();
            field.Text.Should().Be("Food", "the draft stays while the app takes it");
            value = t;
        }), w =>
        {
            TypeOver(w, field, "Food");
            w.Key(Key.Enter);
            told.Should().Be(1);
            field.Text.Should().Be("Food");
        });
    }

    [Fact]
    public void A_commit_that_throws_leaves_the_draft_to_try_again()
    {
        bool fails = true;
        string value = "Rent";
        Node field = default;
        Show(() => field = TextField().Commits(() => value, t => value = fails ? throw new InvalidOperationException("Full") : t), w =>
        {
            TypeOver(w, field, "Food");
            ((Action)(() => w.Key(Key.Enter))).Should().Throw<InvalidOperationException>().WithMessage("Full");
            field.Text.Should().Be("Food");
            fails = false;
            w.Key(Key.Enter);
            value.Should().Be("Food");
        });
    }

    [Theory]
    [InlineData(FormValidationTiming.OnSubmit), InlineData(FormValidationTiming.OnBlur), InlineData(FormValidationTiming.OnChange)]
    public void An_invalid_draft_is_not_committed_and_says_why(FormValidationTiming timing)
    {
        var kept = new Kept();
        var draft = Signal("");
        FormField field = null!;
        Node box = default;
        int submitted = 0;
        Show(() => new Form { Timing = timing, OnSubmit = _ => { submitted++; return ValueTask.CompletedTask; } }.Root(Div(), () =>
        {
            field = new FormField("memo") { Validate = () => draft.Value.Length < 3 ? "Too short" : null };
            return field.Control(box = kept.On(TextField(draft)), () => draft.Value);
        }), w =>
        {
            field.IsInvalid.Should().BeFalse();
            TypeOver(w, box, "Fo");
            w.Key(Key.Enter);
            kept.Told.Should().BeEmpty();
            field.Error.Should().Be("Too short");
            box.States.Should().HaveFlag(NodeStates.Invalid);
            submitted.Should().Be(0, "Enter is the field's while it refuses the text");
            w.Window.ClearFocus();
            kept.Told.Should().BeEmpty();
            box.Text.Should().Be("Fo", "the person can put it right");
            box.Focus();
            w.Type("o");
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Foo");
            field.IsInvalid.Should().BeFalse();
        });
        kept.Told.Should().Equal("Foo");
    }

    [Fact]
    public void An_invalid_draft_is_not_kept_when_its_field_goes()
    {
        var kept = new Kept();
        var draft = Signal("");
        Node box = default;
        Show(() => new FormField("memo") { Validate = () => draft.Value.Length < 3 ? "Too short" : null }
            .Control(box = kept.On(TextField(draft)), () => draft.Value), w => TypeOver(w, box, "Fo"));
        kept.Told.Should().BeEmpty();
    }

    [Fact]
    public void A_check_that_reads_a_memo_still_lets_a_draft_be_kept_as_its_field_goes()
    {
        var kept = new Kept();
        var shown = Signal(true);
        Node box = default;
        Show(() => Div().Show(() => shown.Value, () =>
        {
            var draft = Signal("");
            var length = Memo(() => draft.Value.Length);
            return new FormField("memo") { Validate = () => length.Value < 3 ? "Too short" : null }
                .Control(box = kept.On(TextField(draft)), () => draft.Value);
        }), w =>
        {
            TypeOver(w, box, "Food");
            shown.Value = false;
            w.Draw();
            kept.Told.Should().Equal("Food");
        });
    }

    [Fact]
    public void A_bound_signal_holds_the_draft_and_a_password_is_committed_as_typed()
    {
        var kept = new Kept();
        var draft = Signal("old");
        Node field = default, secret = default;
        var code = new Kept("abc");
        Show(() => Div().Children(field = kept.On(TextField(draft)), secret = code.On(SecureField())), w =>
        {
            draft.Value.Should().Be("Rent");
            TypeOver(w, field, "Food");
            draft.Value.Should().Be("Food");
            kept.Value.Value.Should().Be("Rent");
            TypeOver(w, secret, "xyz");
            kept.Told.Should().Equal("Food");
            w.Window.ClearFocus();
            code.Told.Should().Equal("xyz");
        });
    }

    [Theory]
    [InlineData("plain"), InlineData("rows"), InlineData("header")]
    public void The_Windows_text_box_commits(string form)
    {
        var kept = new Kept();
        Node box = default;
        Show(() => box = form switch
        {
            "plain" => Win.TextBox(() => kept.Value.Value, kept.Commit),
            "rows" => Win.TextBox(() => kept.Value.Value, kept.Commit, "Add a note", rows: 4),
            _ => Win.TextBox(Signal(""), header: "Notes").Commits(() => kept.Value.Value, kept.Commit),
        }, w =>
        {
            TypeOver(w, box, "Food");
            w.Key(Key.Enter);
            if (form == "rows")
            {
                w.Get(Role.TextArea, "Add a note").Node.Should().Be(box);
                kept.Told.Should().BeEmpty();
                w.Window.ClearFocus();
            }

            kept.Told.Should().Equal(form == "rows" ? "Food\n" : "Food");
            w.Tree.Find(box.Control)!.Name.Should().Be(form switch { "rows" => "Add a note", "header" => "Notes", _ => "" });
        });
    }

    public static TheoryData<string> Typed => SkinControl.Names(static c => c.IsField && !c.Name.Contains("Number") && !c.Name.Contains("Spin")
        && !c.Name.Contains("Combo") && !c.Name.Contains("Suggest"));

    [Theory]
    [MemberData(nameof(Typed))]
    public void Any_skins_field_commits_by_what_its_method_returned(string name) => TestWindow.Run(() =>
    {
        var control = SkinControl.Named(name);
        control.UseThemes();
        var kept = new Kept();
        Node box = default;
        using var w = new TestWindow(() => control.Root(Div().SizeFull().FlexCol().ItemsStart().P(20).Child(box = kept.On(control.Build()))), new Size(600, 400));
        box.Control.Store.GetText(box.Control).Should().HaveLength(4);
        TypeOver(w, box, "Food");
        kept.Told.Should().BeEmpty();
        w.Window.ClearFocus();
        kept.Told.Should().Equal("Food");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Typing into a field that holds a draft, and passing through one unedited, allocate nothing.</summary>
        [Theory]
        [InlineData("typing"), InlineData("passing")]
        public void A_draft_costs_nothing_until_it_is_committed(string scenario)
        {
            var kept = new Kept();
            Node field = default;
            Show(() => field = Win.TextBox(() => kept.Value.Value, kept.Commit), w =>
            {
                TypeOver(w, field, "Food");
                long bytes = Allocation.Steady(i =>
                {
                    if (scenario == "typing")
                    {
                        w.Key(i % 2 == 0 ? Key.A : Key.Backspace);
                    }
                    else if (i % 2 == 0)
                    {
                        field.Focus();
                    }
                    else
                    {
                        w.Window.ClearFocus();
                    }

                    w.Draw();
                }, 200, 300);
                (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
            });
        }
    }
}
