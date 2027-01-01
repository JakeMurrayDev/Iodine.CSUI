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
    [InlineData("removed", false), InlineData("window", false), InlineData("removed", true), InlineData("window", true)]
    public void A_draft_is_kept_when_its_field_goes(string how, bool outside)
    {
        var kept = new Kept();
        var shown = Signal(true);
        Node field = default;
        Memo<string> Upper() => Memo(() => kept.Value.Value.ToUpperInvariant());
        Show(() =>
        {
            var around = Upper();
            return Div().Show(() => shown.Value, () =>
            {
                var upper = outside ? around : Upper();
                return field = TextField().Commits(() => upper.Value, kept.Commit);
            });
        }, w =>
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
            fails = true;
            w.Type("s");
            ((Action)(() => w.Key(Key.Enter))).Should().Throw<InvalidOperationException>();
            fails = false;
            w.Window.ClearFocus();
            value.Should().Be("Foods", "leaving the field asks again");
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

    sealed record Entry(int Id, string Name);

    /// <summary>A virtual list with a field for each name, which shows some of them.</summary>
    sealed class Entries
    {
        public readonly Signal<IReadOnlyList<Entry>> Items = Signal<IReadOnlyList<Entry>>([.. Enumerable.Range(1, 40).Select(static i => new Entry(i, $"Name {i}"))]);
        public readonly List<string> Told = [];
        public VirtualList<Entry> View = null!;
        readonly SelectableList<int>? _list;
        readonly List<(VirtualRow<Entry> Row, Node Field)> _rows = [];

        public Entries(bool keyed)
        {
            if (keyed)
            {
                _list = new SelectableList<int>(new ListCollection<Entry, int>(() => Items.Value, static r => r.Id, static r => r.Name), new SelectionModel<int>(SelectionMode.Single));
            }
        }

        public Node Build()
        {
            View = VirtualList<Entry>(() => Items.Value, 20, row =>
            {
                var field = TextField().Commits(() => row.Item.Name, t =>
                {
                    int id = row.Item.Id;
                    Told.Add($"{id}:={t}");
                    Items.Value = [.. Items.Peek().Select(r => r.Id == id ? r with { Name = t } : r)];
                }).H(20);
                _rows.Add((row, field));
                var cell = Div().H(20).Child(field);
                return _list is null ? cell : _list.Row(cell, row, static r => r.Id);
            });
            return View.Node.H(200).W(200);
        }

        /// <summary>Types over the name in the row that shows an entry.</summary>
        public Node Edit(TestWindow w, int id, string text)
        {
            w.Draw();
            var field = Shown.Single(r => r.Row.Item.Id == id).Field;
            TypeOver(w, field, text);
            return field;
        }

        IEnumerable<(VirtualRow<Entry> Row, Node Field)> Shown => _rows.Where(r => r.Row.Index < Items.Peek().Count && r.Field.Store.IsShown(r.Field.Id)).OrderBy(static r => r.Row.Index);

        /// <summary>Each row shows the name of its own item, those at the top of the list.</summary>
        public void ShowTheirNames(TestWindow w)
        {
            View.ScrollToIndex(0);
            w.Draw();
            var texts = Shown.Select(static r => r.Field.Text).ToList();
            texts.Should().HaveCountGreaterThan(5).And.Equal(Items.Peek().Take(texts.Count).Select(static r => r.Name));
        }
    }

    /// <summary>The rows of a virtual list are used again for other items: a draft is the one's it was typed for.</summary>
    [Theory]
    [InlineData("insert above", false), InlineData("insert above", true)]
    [InlineData("delete above", false), InlineData("delete above", true)]
    [InlineData("filter", false), InlineData("filter", true)]
    [InlineData("scroll", false), InlineData("scroll", true)]
    public void A_draft_goes_to_the_item_its_row_showed(string how, bool keyed)
    {
        var entries = new Entries(keyed);
        Show(entries.Build, w =>
        {
            entries.Edit(w, 3, "Mine");
            var was = entries.Items.Peek();
            switch (how)
            {
                case "insert above":
                    entries.Items.Value = [new Entry(100, "New"), .. was];
                    break;
                case "delete above":
                    entries.Items.Value = [.. was.Skip(1)];
                    break;
                case "filter":
                    entries.Items.Value = [.. was.Where(static r => r.Id % 3 == 0)];
                    break;
                default:
                    entries.View.ScrollToIndex(39);
                    w.Draw();
                    entries.Items.Value = [.. was.Skip(1)];
                    break;
            }

            w.Draw();
            w.Window.ClearFocus();
            w.Draw();
            entries.Told.Should().Equal("3:=Mine");
            entries.ShowTheirNames(w);
        });
    }

    [Fact]
    public void A_draft_in_a_row_whose_item_is_deleted_reaches_no_other_item()
    {
        foreach (bool keyed in new[] { false, true })
        {
            var entries = new Entries(keyed);
            Show(entries.Build, w =>
            {
                entries.Edit(w, 3, "Mine");
                entries.Items.Value = [.. entries.Items.Peek().Where(static r => r.Id != 3)];
                w.Draw();
                w.Window.ClearFocus();
                w.Draw();
                entries.Told.Should().Equal("3:=Mine");
                entries.Items.Peek().Should().OnlyContain(static r => r.Name == $"Name {r.Id}");
                entries.ShowTheirNames(w);
            });
        }
    }

    [Fact]
    public void What_an_input_method_composes_goes_to_the_item_its_row_showed()
    {
        var entries = new Entries(keyed: false);
        Show(entries.Build, w =>
        {
            entries.Edit(w, 3, "Mi");
            w.Window.Dispatch(new CompositionEvent("ne", 2, 0)).Should().BeTrue();
            entries.Items.Value = [new Entry(100, "New"), .. entries.Items.Peek()];
            w.Draw();
            w.Window.ClearFocus();
            w.Draw();
            entries.Told.Should().Equal("3:=Mine");
            entries.ShowTheirNames(w);
        });
    }

    [Fact]
    public void A_draft_is_committed_once_though_something_else_about_its_item_changes()
    {
        foreach (bool keyed in new[] { false, true })
        {
            var entries = new Entries(keyed);
            Show(entries.Build, w =>
            {
                entries.Edit(w, 3, "Mine");
                entries.Items.Value = [.. entries.Items.Peek().Select(static r => r with { Name = r.Name + "!" })];
                w.Draw();
                w.Window.ClearFocus();
                w.Draw();
                entries.Told.Should().Equal("3:=Mine");
                entries.Items.Peek()[3].Name.Should().Be("Name 4!");
            });
        }
    }

    /// <summary>A refused draft waits to be put right in the row of its item, and only there.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void A_draft_that_is_refused_is_not_carried_to_the_next_item_of_its_row(bool keyed)
    {
        var items = Signal<IReadOnlyList<Entry>>([new Entry(1, "One"), new Entry(2, "Two"), new Entry(3, "Three")]);
        List<string> told = [];
        List<(VirtualRow<Entry> Row, Node Field)> rows = [];
        Show(() =>
        {
            var list = new SelectableList<int>(new ListCollection<Entry, int>(() => items.Value, static r => r.Id, static r => r.Name), new SelectionModel<int>(SelectionMode.Single));
            return VirtualList<Entry>(() => items.Value, 20, row =>
            {
                var draft = Signal("");
                var field = TextField(draft).Commits(() => row.Item.Name, t => told.Add($"{row.Item.Id}:={t}")).H(20);
                rows.Add((row, field));
                var cell = Div().H(20).Child(new FormField("name") { Validate = () => draft.Value.Length < 3 ? "Too short" : null }.Control(field, () => draft.Value));
                return keyed ? list.Row(cell, row, static r => r.Id) : cell;
            }).Node.H(200).W(200);
        }, w =>
        {
            IEnumerable<string> Texts() => rows.Where(r => r.Row.Index < items.Peek().Count).OrderBy(static r => r.Row.Index).Select(static r => r.Field.Text);
            TypeOver(w, rows[1].Field, "X");
            w.Window.ClearFocus();
            items.Value = [.. items.Peek().Select(static r => r with { Name = r.Name + "!" })];
            w.Draw();
            Texts().Should().Equal(["One!", keyed ? "X" : "Two!", "Three!"], "the list knows its items by key, or not");
            items.Value = [new Entry(9, "Nine"), .. items.Peek()];
            w.Draw();
            w.Window.ClearFocus();
            w.Draw();
            told.Should().BeEmpty();
            Texts().Should().Equal("Nine", "One!", "Two!", "Three!");
        });
    }

    /// <summary>A form's own way to submit, such as a save on a timer, doesn't take focus from the field first.</summary>
    [Fact]
    public void A_form_submitted_from_code_holds_the_draft_it_shows()
    {
        var name = Signal("Ann");
        string? sent = null;
        var form = new Form { OnSubmit = _ => { sent = name.Peek(); return default; } };
        Node box = default;
        Show(() => form.Root(Div(), () => new FormField("name").Control(box = TextField().Commits(() => name.Value, t => name.Value = t), () => name.Value)), w =>
        {
            TypeOver(w, box, "Bob");
            form.SubmitAsync().AsTask().Result.Should().BeTrue();
            sent.Should().Be("Bob");
            box.IsFocused.Should().BeTrue();
            w.Type("by");
            w.Window.Dispatch(new CompositionEvent("x", 1, 0));
            form.SubmitAsync().AsTask().Result.Should().BeTrue();
            sent.Should().Be("Bob", "an input method is in the middle of a word");
            w.Window.Dispatch(new CompositionEvent(""));
            w.Key(Key.Enter);
            sent.Should().Be("Bobby");
        });
    }

    [Fact]
    public void A_form_submitted_from_code_finds_what_is_wrong_with_the_draft()
    {
        var kept = new Kept();
        var draft = Signal("");
        int submitted = 0;
        var form = new Form { OnSubmit = _ => { submitted++; return default; } };
        FormField field = null!;
        Node box = default;
        Show(() => form.Root(Div(), () => (field = new FormField("memo") { Validate = () => draft.Value.Length < 3 ? "Too short" : null }).Control(box = kept.On(TextField(draft)), () => draft.Value)), w =>
        {
            TypeOver(w, box, "Fo");
            form.SubmitAsync().AsTask().Result.Should().BeFalse();
            (submitted, field.Error, box.Text).Should().Be((0, "Too short", "Fo"));
            kept.Told.Should().BeEmpty();
            w.Type("od");
            form.SubmitAsync().AsTask().Result.Should().BeTrue();
            submitted.Should().Be(1);
            kept.Told.Should().Equal("Food");
        });
    }

    [Theory]
    [InlineData("blur", false), InlineData("Enter", false), InlineData("blur", true), InlineData("Enter", true)]
    public void What_a_server_said_of_the_value_before_refuses_no_later_draft(string how, bool bound)
    {
        var name = Signal("Ann");
        List<string> sent = [];
        var taken = new FormValidationResult();
        taken.Add("name", "Taken");
        Form form = null!;
        form = new Form
        {
            OnSubmit = _ =>
            {
                sent.Add(name.Peek());
                if (name.Peek() == "Ann")
                {
                    form.Report(taken);
                }

                return default;
            },
        };
        FormField field = null!;
        Node box = default;
        Show(() => form.Root(Div(), () => (field = new FormField("name")).Control(
            box = (bound ? TextField(Signal("")) : TextField()).Commits(() => name.Value, t => name.Value = t), () => name.Value)), w =>
        {
            box.Focus();
            w.Key(Key.Enter);
            field.Error.Should().Be("Taken");
            Retype(w, "Bob");
            if (!bound)
            {
                field.Error.Should().BeNull("the person went on from what it is about");
            }

            if (how == "Enter")
            {
                w.Key(Key.Enter);
                sent.Should().Equal("Ann", "Bob");
            }
            else
            {
                w.Window.ClearFocus();
            }

            name.Value.Should().Be("Bob");
            field.Error.Should().BeNull();
        });
    }

    [Fact]
    public void What_was_reported_of_a_draft_refuses_it_until_it_is_edited()
    {
        var kept = new Kept();
        var draft = Signal("");
        var form = new Form();
        var taken = new FormValidationResult();
        taken.Add("memo", "Taken");
        Node box = default;
        Show(() => form.Root(Div(), () => new FormField("memo").Control(box = kept.On(TextField(draft)), () => draft.Value)), w =>
        {
            TypeOver(w, box, "Food");
            form.Report(taken);
            w.Window.ClearFocus();
            kept.Told.Should().BeEmpty();
            box.Focus();
            w.Type("s");
            w.Window.ClearFocus();
            kept.Told.Should().Equal("Foods");

            TypeOver(w, box, "Car");
            form.Report(taken);
            form.SubmitAsync().AsTask().Result.Should().BeTrue("a submit asks again, and nothing finds it wrong now");
            kept.Told.Should().Equal("Foods", "Car");
        });
    }

    /// <summary>The value there was is what is wrong, and the draft what puts it right: refusing it would leave no way out.</summary>
    [Theory]
    [InlineData("blur", false), InlineData("Enter", false), InlineData("goes", false)]
    [InlineData("blur", true), InlineData("Enter", true), InlineData("goes", true)]
    public void A_check_of_the_value_lets_the_draft_that_puts_it_right_through(string how, bool bound)
    {
        var kept = new Kept("");
        var shown = Signal(true);
        int submitted = 0;
        FormField field = null!;
        Node box = default;
        Show(() => Div().Show(() => shown.Value, () => new Form { Timing = FormValidationTiming.OnBlur, OnSubmit = _ => { submitted++; return default; } }.Root(Div(), () =>
        {
            field = new FormField("memo") { Validate = () => kept.Value.Value.Length == 0 ? "Say what it is" : null };
            return field.Control(box = kept.On(bound ? TextField(Signal("")) : TextField()), () => kept.Value.Value);
        })), w =>
        {
            box.Focus();
            w.Key(Key.Enter);
            (field.Error, submitted).Should().Be(("Say what it is", 0));
            w.Type("Food");
            if (how == "Enter")
            {
                w.Key(Key.Enter);
                submitted.Should().Be(1);
            }
            else if (how == "blur")
            {
                w.Window.ClearFocus();
            }
            else
            {
                shown.Value = false;
                w.Draw();
            }

            kept.Told.Should().Equal("Food");
            if (how != "goes")
            {
                field.Error.Should().BeNull();
                TypeOver(w, box, "x");
                w.Key(Key.Backspace);
                w.Window.ClearFocus();
                kept.Told.Should().Equal("Food", "");
                field.Error.Should().Be("Say what it is", "the new value is checked too");
            }
        });
    }

    [Theory]
    [InlineData("rows"), InlineData("panel"), InlineData("window")]
    public void A_draft_that_cant_be_kept_as_its_field_goes_stops_nothing_else(string where)
    {
        var items = Signal<IReadOnlyList<int>>([1, 2, 3, 4]);
        var shown = Signal(true);
        int asked = 0;
        Dictionary<int, Node> fields = [];
        Node Field(int i) => fields[i] = TextField().Label($"Field {i}").Commits(() => "Rent", _ =>
        {
            asked++;
            throw new InvalidOperationException("Full");
        });
        Action<TestWindow> types = w => TypeOver(w, fields[2], "Food");
        if (where == "window")
        {
            Show(() => Field(2), types);
            asked.Should().Be(1);
            return;
        }

        Show(() => where == "rows" ? Div().For(() => items.Value, i => Div().Child(Field(i))) : Div().Show(() => shown.Value, () => Div().Children(Field(1), Field(2))), w =>
        {
            types(w);
            FluentActions.Invoking(() =>
            {
                items.Value = [1, 4];
                shown.Value = false;
                w.Draw();
            }).Should().Throw<InvalidOperationException>().WithMessage("Full", "the app hears of it");
            asked.Should().Be(1);
            w.Draw();
            w.QueryAll(Role.TextField).Select(static f => f.Name).Should().Equal(where == "rows" ? ["Field 1", "Field 4"] : []);
            items.Value = [4, 5];
            shown.Value = true;
            w.Draw();
            w.QueryAll(Role.TextField).Select(static f => f.Name).Should().Equal(where == "rows" ? ["Field 4", "Field 5"] : ["Field 1", "Field 2"]);
            w.Window.CheckInvariants();
        });
    }

    [Theory]
    [InlineData("Enter"), InlineData("goes"), InlineData("boundary goes")]
    public void A_boundary_shows_what_a_commit_threw_which_is_asked_once(string how)
    {
        int asked = 0;
        var shown = Signal(true);
        var around = Signal(true);
        Node box = default;
        Show(() => Div().ErrorBoundary(
            () => Div().Show(() => around.Value, () => Div().ErrorBoundary(
                () => Div().Show(() => shown.Value, () => box = TextField().Commits(() => "Rent", _ =>
                {
                    asked++;
                    throw new InvalidOperationException("Full");
                })),
                static (e, _) => Text("Inner " + e.Message))),
            static (e, _) => Text("Outer " + e.Message)), w =>
        {
            TypeOver(w, box, "Food");
            if (how == "Enter")
            {
                w.Key(Key.Enter);
            }
            else
            {
                (how == "goes" ? shown : around).Value = false;
            }

            w.Draw();
            asked.Should().Be(1);
            w.GetByText(how == "boundary goes" ? "Outer Full" : "Inner Full").Should().NotBeNull();
            w.QueryAll(Role.TextField).Should().BeEmpty();
            w.Window.CheckInvariants();
        });
    }

    [Theory]
    [InlineData("cancelled"), InlineData("moved on")]
    public void A_value_that_changed_while_an_input_method_was_busy_shows_once_it_ends(string how)
    {
        var kept = new Kept();
        Node field = default;
        Show(() => field = kept.On(TextField()), w =>
        {
            field.Focus();
            w.Window.Dispatch(new CompositionEvent("x", 1, 0)).Should().BeTrue();
            kept.Value.Value = "Tax";
            field.Text.Should().Be("Rent", "what is composed isn't typed over");
            if (how == "cancelled")
            {
                w.Window.Dispatch(new CompositionEvent(""));
                field.Text.Should().Be("Tax");
                w.Type("!");
                w.Window.ClearFocus();
                kept.Told.Should().Equal("Tax!");
            }
            else
            {
                w.Window.ClearFocus();
                kept.Told.Should().Equal(["Rentx"], "what was composed is a draft as what is typed is");
            }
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
