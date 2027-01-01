using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class AccessTextTests
{
    static void NeedsAccessKit()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }
    }

    static int Pushed(string update) => System.Text.RegularExpressions.Regex.Count(update, @"\(#\d+, Node \{");

    static AccessRuns RunsOf(Node field)
    {
        var runs = new AccessRuns { Field = field };
        field.Store.TextRuns(field.Id, default, runs);
        return runs;
    }

    /// <summary>A row's cells say less, or more, than the name the app gave the row; what the row names goes by that.</summary>
    [Fact]
    public void A_label_that_has_a_name_gives_that_and_not_its_text() => TestWindow.Run(() =>
    {
        var name = Signal("Baker, 9 euros");
        Node row = default;
        using var w = new TestWindow(() => Div().Children(
            row = Div().Role(Role.Row).Label(() => name.Value).Child(Text("Baker 2027-01-02 9")),
            Div().Role(Role.CheckBox).Checked(static () => false).LabelledBy(row)));
        w.Get(Role.CheckBox, "Baker, 9 euros");
        name.Value = "Baker, 10 euros";
        w.Draw().Get(Role.CheckBox, "Baker, 10 euros");
        name.Value = "";
        w.Draw().Get(Role.CheckBox, "Baker 2027-01-02 9");
    });

    [Fact]
    public void A_name_a_library_gives_gives_way_to_the_apps_whichever_comes_first() => TestWindow.Run(() =>
    {
        Node words = default;
        using var w = new TestWindow(() => Div().Children(
            words = Text("By its words"),
            Div().Role(Role.Button).DefaultLabel("Library").Child(Text("+")),
            Div().Role(Role.Button).Label("App first").DefaultLabel("Library").Child(Text("+")),
            Div().Role(Role.Button).DefaultLabel("Library").Label("App second").Child(Text("+")),
            Div().Role(Role.Button).LabelledBy(words).DefaultLabel("Library").Child(Text("+")),
            Div().Role(Role.Button).DefaultLabel("Library").LabelledBy(words).Child(Text("+"))));
        w.QueryAll(Role.Button).Select(static b => b.Name).Should().Equal("Library", "App first", "App second", "By its words", "By its words");
    });

    [Fact]
    public void A_name_a_library_writes_follows_what_it_reads_and_gives_way_to_the_apps() => TestWindow.Run(() =>
    {
        var day = Signal(13);
        Node words = default;
        using var w = new TestWindow(() => Div().Children(
            words = Text("By its words"),
            Div().Role(Role.Button).DefaultLabel(t => t.Append("Day ").Append(day.Value)),
            Div().Role(Role.Button).Label("App first").DefaultLabel(t => t.Append("Day ").Append(day.Value)),
            Div().Role(Role.Button).DefaultLabel(t => t.Append("Day ").Append(day.Value)).Label("App second"),
            Div().Role(Role.Button).DefaultLabel(t => t.Append("Day ").Append(day.Value)).LabelledBy(words),
            Div().Role(Role.Button).DefaultLabel(t => t.Append("Day ").Append(day.Value)).DefaultLabel("The last one"),
            Div().Role(Role.Button).DefaultLabel("The first one").DefaultLabel(t => t.Append("Day ").Append(day.Value))));
        w.QueryAll(Role.Button).Select(static b => b.Name).Should().Equal("Day 13", "App first", "App second", "By its words", "The last one", "Day 13");
        day.Value = 14;
        w.QueryAll(Role.Button).Select(static b => b.Name).Should().Equal("Day 14", "App first", "App second", "By its words", "The last one", "Day 14");
    });

    [Fact]
    public void A_name_a_library_writes_allocates_nothing_until_it_is_asked_for() => TestWindow.Run(() =>
    {
        var day = Signal(10);
        using var w = new TestWindow(() => Div().Child(Div().Role(Role.Button).DefaultLabel(t => t.Append("Day ").Append(day.Value))));
        w.CheckAllocations(i => day.Value = 10 + i % 20);
        day.Value = 42;
        w.Get(Role.Button).Name.Should().Be("Day 42");
    });

    [Fact]
    public void What_a_library_says_a_node_is_gives_way_to_a_click_and_to_the_app() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div().Children(
            Div().DefaultRole(Role.ListItem).Child(Text("Row")),
            Div().DefaultRole(Role.ListItem).OnClick(static _ => { }).Child(Text("Opens")),
            Div().Role(Role.Option).DefaultRole(Role.ListItem).Child(Text("Chosen"))));
        w.Tree.Root.Children.Select(static n => (n.Role, n.Name)).Should().Equal((Role.ListItem, "Row"), (Role.Button, "Opens"), (Role.Option, "Chosen"));
    });

    [Fact]
    public void A_box_named_or_described_by_another_node_is_a_group_as_one_with_a_name_of_its_own_is() => TestWindow.Run(() =>
    {
        Node label = default, hint = default;
        using var w = new TestWindow(() => Div().Children(
            label = Text("First day"), hint = Text("Such as 1 5 2027"),
            Div().Label("First day").Child(Div().Size(10)),
            Div().LabelledBy(label).Child(Div().Size(10)),
            Div().DescribedBy(hint).Child(Div().Size(10))));
        w.QueryAll(Role.Group, "First day").Should().HaveCount(2);
        w.QueryAll(Role.Group).Should().Contain(static n => n.Description == "Such as 1 5 2027");
    });

    [Fact]
    public void A_text_areas_lines_reach_the_platform_as_text_runs_with_the_selection_in_them()
    {
        NeedsAccessKit();
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().P(10).Children(TextArea("Hello world\nSecond", rows: 3).W(300)));
            var area = w.Get(Role.TextArea);
            w.Click(area);
            ulong first = SignalWindow.AccessKitRunId(area.Node, 0), second = SignalWindow.AccessKitRunId(area.Node, 1);
            var full = w.Window.AccessKitUpdate(full: true);
            full.Should().Contain($"(#{first}, Node {{ role: TextRun, value: \"Hello world\\n\", character_lengths: [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], word_starts: [0, 6], character_positions: [0.0, ");
            full.Should().Contain($"(#{second}, Node {{ role: TextRun, value: \"Second\", character_lengths: [1, 1, 1, 1, 1, 1], word_starts: [0]");
            full.Should().Contain($"actions: [Focus, ScrollIntoView, SetTextSelection, SetValue], children: [#{first}, #{second}]");
            System.Text.RegularExpressions.Regex.Count(full, "text_direction: LeftToRight").Should().Be(2, "AccessKit finds no character of a run that doesn't say which way it runs");
            full.Should().Contain($"text_selection: TextSelection {{ anchor: TextPosition {{ node: #{second}, character_index: 6 }}, focus: TextPosition {{ node: #{second}, character_index: 6 }} }}");

            w.Key("left");
            var moved = w.Window.AccessKitUpdate(full: false);
            Pushed(moved).Should().Be(1);
            moved.Should().Contain($"focus: TextPosition {{ node: #{second}, character_index: 5 }}");

            w.Key("shift-up");
            w.Window.AccessKitUpdate(full: false).Should().Contain($"anchor: TextPosition {{ node: #{second}, character_index: 5 }}, focus: TextPosition {{ node: #{first}, character_index: ");

            w.Key("right").Type("X");
            var typed = w.Window.AccessKitUpdate(full: false);
            Pushed(typed).Should().Be(2);
            typed.Should().Contain($"(#{second}, Node {{ role: TextRun, value: \"SeconXd\"");
            typed.Should().NotContain($"(#{first},");

            w.Key("home").Key("enter");
            var split = w.Window.AccessKitUpdate(full: false);
            split.Should().Contain($"(#{second}, Node {{ role: TextRun, value: \"\\n\"");
            split.Should().Contain($"(#{SignalWindow.AccessKitRunId(area.Node, 2)}, Node {{ role: TextRun, value: \"SeconXd\"");
            Pushed(w.Window.AccessKitUpdate(full: false)).Should().Be(0);
        });
    }

    [Fact]
    public void A_screen_reader_selects_text_through_the_runs_and_is_refused_on_a_disabled_field_or_anothers_runs()
    {
        TestWindow.Run(() =>
        {
            var busy = Signal(false);
            using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(8).Children(
                TextArea("Hello world\nSecond", rows: 3).W(300).Disabled(() => busy.Value),
                TextField("other").W(200)));
            var area = w.Get(Role.TextArea).Node;
            var other = w.Get(Role.TextField).Node;
            w.Window.AccessKitSelectText(area, 0, 6, 1, 3);
            area.Selection.Should().Be((6, 15));

            ((IAccessSource)GetBridge(w)).SelectText(SignalWindow.AccessKitId(area, w.Tree.Root.Node), SignalWindow.AccessKitRunId(other, 0), 0, SignalWindow.AccessKitRunId(other, 0), 2);
            area.Selection.Should().Be((6, 15));

            busy.Value = true;
            w.Draw();
            w.Window.AccessKitSelectText(area, 0, 0, 0, 2);
            area.Selection.Should().Be((6, 15));
        });
    }

    [Fact]
    public void A_selection_a_screen_reader_makes_in_a_field_without_focus_reaches_it_and_a_single_line_fields_value_is_its_runs()
    {
        NeedsAccessKit();
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(8).Children(
                TextField("Ada").W(200),
                TextArea("Hello world\nSecond", rows: 3).W(300)));
            var field = w.Get(Role.TextField).Node;
            var area = w.Get(Role.TextArea).Node;
            w.Click(w.Get(Role.TextField));
            var full = w.Window.AccessKitUpdate(full: true);
            full.Should().Contain($"(#{SignalWindow.AccessKitRunId(field, 0)}, Node {{ role: TextRun, value: \"Ada\"");
            full.Should().NotContain("value: \"Ada\", bounds");
            full.Should().Contain("role: MultilineTextInput").And.Contain("value: \"Hello world\\nSecond\"");

            w.Window.AccessKitSelectText(area, 0, 6, 1, 3);
            w.Draw();
            var selected = w.Window.AccessKitUpdate(full: false);
            selected.Should().Contain($"text_selection: TextSelection {{ anchor: TextPosition {{ node: #{SignalWindow.AccessKitRunId(area, 0)}, character_index: 6 }}, focus: TextPosition {{ node: #{SignalWindow.AccessKitRunId(area, 1)}, character_index: 3 }} }}");
            Pushed(w.Window.AccessKitUpdate(full: false)).Should().Be(0);
        });
    }

    [Fact]
    public void A_window_does_nothing_to_a_node_of_another_that_assistive_technology_asks_every_window_about() => TestWindow.Run(() =>
    {
        int pressed = 0;
        using var other = new TestWindow(() => Div().Children(TextField("there"), Div().Role(Role.Button).Label("Send").OnClick(_ => pressed++).Size(40)));
        using var w = new TestWindow(() => Div().Child(TextField("here")));
        var button = other.Get(Role.Button);
        ulong id = SignalWindow.AccessKitId(button.Node, other.Tree.Root.Node);

        ((IAccessSource)GetBridge(w)).Perform(AccessKit.ActionClick, id, null, null);
        pressed.Should().Be(0);
        ((IAccessSource)GetBridge(other)).Perform(AccessKit.ActionClick, id, null, null);
        pressed.Should().Be(1);
    });

    static object GetBridge(TestWindow w)
    {
        w.Window.AccessKitSelectText(w.Get(Role.TextField).Node, 0, 0, 0, 0);
        return typeof(SignalWindow).GetField("_accessBridge", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w.Window)!;
    }

    [Fact]
    public void Runs_hold_at_most_255_graphemes_follow_wrapping_and_right_to_left_text_and_hide_a_revealed_password()
    {
        TestWindow.Run(() =>
        {
            var shown = Signal(false);
            Node longField = default, wrapped = default, rtl = default, secret = default;
            using var w = new TestWindow(() => Div().SizeFull().P(10).Gap(8).Children(
                longField = TextField(new string('a', 600)).W(200),
                wrapped = TextArea("one two three four five six seven eight", rows: 4).W(90),
                rtl = TextField("שלום עולם").W(200),
                secret = SecureField("p👨‍👩‍👧s").Revealed(() => shown.Value).W(200)));

            var runs = RunsOf(longField);
            runs.Count.Should().Be(3);
            (runs.Runs[0].Chars, runs.Runs[1].Chars, runs.Runs[2].Chars).Should().Be((255, 255, 90));
            runs.Runs[1].TextStart.Should().Be(255);
            runs.Runs[1].Bounds.X.Should().BeGreaterThan(runs.Runs[0].Bounds.X);

            runs = RunsOf(wrapped);
            runs.Count.Should().BeGreaterThan(1);
            for (int i = 1; i < runs.Count; i++)
            {
                runs.Runs[i].TextStart.Should().Be(runs.Runs[i - 1].TextEnd);
                runs.Runs[i].Bounds.Y.Should().BeGreaterThan(runs.Runs[i - 1].Bounds.Y);
            }

            runs.Runs[runs.Count - 1].TextEnd.Should().Be(wrapped.Text.Length);

            runs = RunsOf(rtl);
            runs.RightToLeft.Should().BeTrue();
            runs.Runs[0].Chars.Should().Be(9);
            var r0 = runs.Runs[0];
            for (int c = 0; c < r0.Chars; c++)
            {
                r0.Positions[c].Should().BeGreaterThanOrEqualTo(0);
                (r0.Positions[c] + r0.Widths[c]).Should().BeLessThanOrEqualTo(r0.Bounds.Width + 0.01f);
            }

            r0.Positions[0].Should().Be(0, "right to left, a character's place is counted from the run's right edge");
            r0.Positions[3].Should().BeGreaterThan(r0.Positions[0]);
            (r0.Positions[8] + r0.Widths[8]).Should().BeApproximately(r0.Bounds.Width, 0.01f);
            r0.Widths[8].Should().BeApproximately(r0.Widths[3], 0.1f, "the last character is the fourth again, and as wide");

            runs = RunsOf(secret);
            runs.Count.Should().Be(1);
            runs.Runs[0].Chars.Should().Be(3);
            shown.Value = true;
            w.Draw();
            RunsOf(secret).Count.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("abc שלום def")]
    [InlineData("שלום abc")]
    [InlineData("abc שלום")]
    [InlineData("שלום 12 עולם")]
    public void Where_the_direction_changes_a_character_covers_none_of_its_neighbors(string text) => TestWindow.Run(() =>
    {
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().P(10).Child(field = TextField(text).W(300)));
        var run = RunsOf(field).Runs[0];
        run.Chars.Should().Be(text.Length);
        var edges = Enumerable.Range(0, run.Chars).Select(i => (Left: run.Positions[i], Right: run.Positions[i] + run.Widths[i])).Order().ToList();
        edges[0].Left.Should().BeApproximately(0, 0.01f);
        edges[^1].Right.Should().BeApproximately(run.Bounds.Width, 0.01f);
        for (int i = 1; i < edges.Count; i++)
        {
            edges[i].Left.Should().BeApproximately(edges[i - 1].Right, 0.01f);
        }
    });

    [Theory]
    [InlineData(14f)]
    [InlineData(13.3f)]
    public void Runs_carried_over_an_edit_match_runs_laid_out_afresh_through_random_edits(float fontSize)
    {
        TestWindow.Run(() =>
        {
            const string Words = "one two three four five six seven eight nine ten eleven twelve ";
            var rng = new Random(7);
            using var w = new TestWindow(() => Div().SizeFull().P(10).Children(TextArea(Words + "\n" + Words + Words + "\n\n" + Words, rows: 8).W(160).TextSize(fontSize)));
            var area = w.Get(Role.TextArea).Node;
            w.Click(w.Get(Role.TextArea));
            var kept = new AccessRuns { Field = area };
            area.Store.TextRuns(area.Id, default, kept);
            string[] inserts = ["x", " ", "word ", "\n", "longerword ", "\u05E9\u05DC\u05D5\u05DD "];
            for (int step = 0; step < 400; step++)
            {
                int length = area.Text.Length;
                int at = rng.Next(length + 1);
                switch (rng.Next(4))
                {
                    case 0:
                    case 1:
                        area.Select(at, at);
                        foreach (var rune in inserts[rng.Next(inserts.Length)].EnumerateRunes())
                        {
                            w.Window.Dispatch(rune.Value == '\n' ? new KeyDownEvent(Key.Enter) : new TextInputEvent(rune));
                        }

                        break;
                    case 2:
                        area.Select(at, Math.Min(length, at + rng.Next(1, 12)));
                        w.Window.Dispatch(new KeyDownEvent(Key.Backspace));
                        break;
                    default:
                        area.Text = area.Text.Insert(at, inserts[rng.Next(inserts.Length)]);
                        break;
                }

                if (rng.Next(3) == 0)
                {
                    continue;
                }

                w.Draw();
                area.Store.TextRuns(area.Id, default, kept);
                var fresh = new AccessRuns { Field = area };
                area.Store.TextRuns(area.Id, default, fresh);
                kept.Count.Should().Be(fresh.Count, "step {0}", step);
                for (int i = 0; i < fresh.Count; i++)
                {
                    var (k, f) = (kept.Runs[i], fresh.Runs[i]);
                    (k.TextStart, k.TextEnd, k.Chars, k.Words, k.Plain).Should().Be((f.TextStart, f.TextEnd, f.Chars, f.Words, f.Plain), "step {0}, run {1}", step, i);
                    (Near(k.Bounds.X, f.Bounds.X) && Near(k.Bounds.Width, f.Bounds.Width)).Should().BeTrue("step {0}, run {1}", step, i);
                    (k.Bounds.Y, k.Bounds.Height).Should().Be((f.Bounds.Y, f.Bounds.Height), "step {0}, run {1}", step, i);
                    k.Lengths.AsSpan(0, k.Chars).SequenceEqual(f.Lengths.AsSpan(0, f.Chars)).Should().BeTrue();
                    for (int c = 0; c < k.Chars; c++)
                    {
                        (Near(k.Positions[c], f.Positions[c]) && Near(k.Widths[c], f.Widths[c])).Should().BeTrue("step {0}, run {1}, character {2}", step, i, c);
                    }

                    k.WordStarts.AsSpan(0, k.Words).SequenceEqual(f.WordStarts.AsSpan(0, f.Words)).Should().BeTrue();
                }

                (kept.AnchorRun, kept.AnchorChar, kept.FocusRun, kept.FocusChar).Should().Be((fresh.AnchorRun, fresh.AnchorChar, fresh.FocusRun, fresh.FocusChar));
            }
        });
    }

    [Fact]
    public void Runs_are_laid_out_again_when_characters_move_though_the_text_is_as_wide_as_before() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().P(10).Children(RichTextArea("one two one two\nand", rows: 3).W(300)));
        var area = w.Get(Role.TextArea).Node;
        w.Click(w.Get(Role.TextArea));
        area.Select(0, 3);
        area.Formatting.SetSize(30);
        w.Draw();
        var kept = RunsOf(area);
        for (int turn = 0; turn < 4; turn++)
        {
            int large = turn % 2 == 0 ? 8 : 0;
            Reactive.Batch(() =>
            {
                area.Select(0, area.Text.Length);
                area.Formatting.SetSize(0);
                area.Select(large, large + 3);
                area.Formatting.SetSize(30);
                if (turn > 1)
                {
                    area.Select(area.Text.Length, area.Text.Length);
                    w.Window.Dispatch(new TextInputEvent(new System.Text.Rune('x')));
                }
            });
            w.Draw();
            area.Store.TextRuns(area.Id, default, kept);
            var fresh = RunsOf(area);
            for (int c = 0; c < fresh.Runs[0].Chars; c++)
            {
                Near(kept.Runs[0].Positions[c], fresh.Runs[0].Positions[c]).Should().BeTrue("turn {0}, character {1}", turn, c);
            }
        }
    });

    static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-2f;

    [Fact]
    public void Moving_the_caret_and_selecting_with_a_screen_reader_reading_allocate_nothing()
    {
        NeedsAccessKit();
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().P(10).Children(TextArea("Hello world\nSecond line of text\nThird", rows: 4).W(300)));
            w.Click(w.Get(Role.TextArea));
            w.Window.AccessKitWriteOnly(full: true);
            long bytes = Allocation.Steady(i =>
            {
                w.Window.Dispatch(new KeyDownEvent((i & 3) switch { 0 => Key.Left, 1 => Key.Up, 2 => Key.Right, _ => Key.Down }, (i & 4) != 0 ? Modifiers.Shift : Modifiers.None));
                w.Window.Draw();
                w.Window.AccessKitWriteOnly(full: false);
            }, 80, 80);
            bytes.Should().Be(0);
        });
    }
}
