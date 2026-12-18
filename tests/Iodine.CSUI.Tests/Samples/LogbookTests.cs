using System.Text;

using Iodine.CSUI.Logbook;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The document editor's acceptance: comments stay on their words whatever is typed, composed, undone or set by a screen
/// reader; the tools are beside what is selected wherever it has been scrolled; and the outline says where one is.
/// </summary>
public sealed class LogbookTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(1240, 820);

    static readonly string[] Looks = [.. Treatments.All.Select(static t => t.Name)];

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    sealed class Session : IDisposable
    {
        public Session(string look = "Fair copy", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, LogbookApp? app = null)
        {
            App = app ?? new LogbookApp(Voyage.Text, Voyage.Runs, Voyage.Remarks());
            App.Treatment.Value = Look(look);
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Window.CaretBlinkInterval = TimeSpan.Zero;
            W.Window.Announced += (words, _) => Said.Add(words);
            Settle();
        }

        public LogbookApp App { get; }

        public TestWindow W { get; }

        public List<string> Said { get; } = [];

        public Node Editor => App.Editor;

        public LogDocument Document => App.Document;

        public AccessNode? Tools => W.Query(Role.Toolbar);

        /// <summary>Slides and fades are over. Time stands still otherwise.</summary>
        public Session Settle()
        {
            for (int i = 0; i < 4; i++)
            {
                W.Advance(TimeSpan.FromMilliseconds(300)).Draw();
            }

            return this;
        }

        public void Select(string words)
        {
            int at = Editor.Text.IndexOf(words, StringComparison.Ordinal);
            at.Should().BeGreaterThanOrEqualTo(0);
            Scroll(Math.Max(0, Editor.TextBounds(at, words.Length, Editor.Parent).Y - 300));
            Editor.Focus();
            Editor.Select(at, at + words.Length);
            W.Draw();
        }

        public void Scroll(float to)
        {
            var page = App.Page;
            page.ScrollOffset = new Point(0, to);
            W.Draw();
        }

        public string WordsOf(Remark remark) => Editor.Text.Substring(remark.Start, remark.Length);

        public void Dispose() => W.Dispose();
    }

    static Bounds Seen(Node node) => node.WindowBounds().Box;

    /// <summary>Every mark is behind its words, every comment is level with them or right under the one above, and none is over another.</summary>
    static void ShouldStandBesideTheirWords(Session s, string because)
    {
        var paper = s.Editor.Parent;
        var from = new Point(-Seen(paper).X, -Seen(paper).Y);
        float end = 0, gap = s.App.Treatment.Value.Get<LogTokens>().Unit * 2;
        foreach (var remark in s.Document.Remarks.Value)
        {
            var words = s.Editor.TextBounds(remark.Start, remark.Length, paper);
            if (remark.Length > 0)
            {
                var mark = Seen(remark.Mark).Offset(from);
                mark.Y.Should().BeApproximately(words.Y, 0.01f, because);
                mark.Right.Should().BeApproximately(words.Right, 0.01f, because);
            }

            if (remark.Card.Value is { IsAlive: true } card)
            {
                var box = Seen(card).Offset(from);
                box.Y.Should().BeApproximately(Math.Max(end, words.Y), 0.01f, $"{because}: {remark.By}’s comment on “{remark.Quote}”");
                end = box.Bottom + gap;
            }
        }
    }

    static void ShouldListItsHeadings(Session s, string because)
    {
        string text = s.Editor.Text;
        var lines = new List<(int, string)>();
        for (int at = 0; at <= text.Length;)
        {
            int end = text.IndexOf('\n', at) is >= 0 and var found ? found : text.Length;
            int first = at;
            while (first < end && s.Editor.Formatting.At(first).Size < LogDocument.HeadingSize)
            {
                first++;
            }

            int last = first;
            while (last < end && s.Editor.Formatting.At(last).Size >= LogDocument.HeadingSize)
            {
                last++;
            }

            if (text[first..last].Trim() is { Length: > 0 } title)
            {
                lines.Add((first, title));
            }

            at = end + 1;
        }

        s.Document.Chapters.Value.Select(static c => (c.Start, c.Title.Value)).Should().Equal(lines, because);
    }

    static LogbookApp Plain()
    {
        var text = new StringBuilder();
        var runs = new List<FormatRun>();
        var remarks = new List<Remark>();
        for (int i = 0; i < 6; i++)
        {
            runs.Add(new FormatRun(text.Length, 5, new TextFormat(Size: LogDocument.HeadingSize)));
            text.Append("day ").Append(i).Append("\nwind and sea and little of either, ");
            string quote = new string((char)('A' + i), 6) + " " + new string((char)('A' + i), 5 + i * 9);
            remarks.Add(new Remark("Mara", "Is that so?", quote, text.Length));
            text.Append(quote).Append(", and then the watch was changed\nslept until four\n\n");
        }

        return new LogbookApp(text.ToString(), [.. runs], remarks);
    }

    public static TheoryData<int, int, bool> Walks()
    {
        var data = new TheoryData<int, int, bool>();
        for (int seed = 0; seed < 8; seed++)
        {
            data.Add(seed, seed % 4 == 3 ? 390 : seed % 4 == 2 ? 900 : 1240, seed % 2 == 1);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void Comments_stay_on_their_words_whatever_is_typed_composed_or_undone(int seed, int width, bool undoes) => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(width, 700), app: Plain());
        var random = new Random(seed);
        var window = s.W.Window;
        var all = s.Document.Remarks.Value.ToArray();
        s.Editor.Focus();
        bool composing = false;
        for (int step = 0; step < 220; step++)
        {
            string act = "";
            int length = s.Editor.Text.Length;
            if (!composing)
            {
                int from = random.Next(length + 1), to = random.Next(3) == 0 ? Math.Min(length, from + random.Next(30)) : from;
                if (random.Next(3) == 0)
                {
                    var near = all[random.Next(all.Length)];
                    from = Math.Clamp(near.Start + random.Next(-3, near.Length + 4), 0, length);
                    to = Math.Clamp(from + random.Next(-4, 5), 0, length);
                }

                s.Editor.Select(from, to);
                act = $"select {from}..{to}, ";
            }

            switch (random.Next(undoes ? 12 : 9))
            {
                case 0 or 1:
                    composing = false;
                    Act("type", () => s.W.Type("xy z"));
                    break;
                case 2:
                    Act("erase", () => s.W.Key(Key.Backspace));
                    break;
                case 3:
                    Act("erase a word", () => s.W.Key(Key.Backspace, ModifierKeys.Word));
                    break;
                case 4:
                    Act("a new line", () => s.W.Key(Key.Enter));
                    break;
                case 5 or 6:
                    composing = true;
                    Act("compose", () => window.Dispatch(new CompositionEvent("かなかな"[..random.Next(1, 5)], 1, 0)));
                    break;
                case 7:
                    composing = false;
                    Act("compose no more", () => window.Dispatch(new CompositionEvent("", 0, 0)));
                    break;
                case 8:
                    Act("bold", () => s.W.Key(Key.B, ModifierKeys.Primary));
                    break;
                case 9 or 10:
                    Act("undo", () => s.W.Key(Key.Z, ModifierKeys.Primary));
                    break;
                default:
                    Act("redo", () => s.W.Key(Key.Z, ModifierKeys.Primary | Modifiers.Shift));
                    break;
            }

            string text = s.Editor.Text, because = $"seed {seed}, step {step}: {act}";
            foreach (var remark in all)
            {
                (remark.Start >= 0 && remark.Length >= 0 && remark.Start + remark.Length <= text.Length).Should().BeTrue(because);
                if (text.Contains(remark.Quote, StringComparison.Ordinal))
                {
                    s.WordsOf(remark).Should().Be(remark.Quote, because);
                }

                if (!undoes)
                {
                    text.Remove(remark.Start, remark.Length).Should().NotContain(remark.Quote[..1], because);
                }
            }

            ShouldStandBesideTheirWords(s, because);
            ShouldListItsHeadings(s, because);

            void Act(string what, Action run)
            {
                act += what;
                run();
                s.W.Draw();
            }
        }

        if (undoes)
        {
            window.Dispatch(new CompositionEvent("", 0, 0));
            for (int i = 0; i < 500; i++)
            {
                s.W.Key(Key.Z, ModifierKeys.Primary);
            }

            s.Editor.Text.Should().Be(new Session(app: Plain()).Editor.Text);
            all.Select(s.WordsOf).Should().Equal(all.Select(static r => r.Quote), "everything was undone");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_text_set_by_a_screen_reader_keeps_the_comments_whose_words_are_in_it(bool composing) => TestWindow.Run(() =>
    {
        using var s = new Session();
        var all = s.Document.Remarks.Value;
        s.Editor.Focus();
        s.Editor.Select(40, 40);
        if (composing)
        {
            s.W.Window.Dispatch(new CompositionEvent("かな", 1, 0));
        }

        string text = "A line more\n" + Voyage.Text.Replace("thirty-five knots", "a great deal of wind", StringComparison.Ordinal);
        s.W.Do(s.W.Get(Role.TextArea, "The log"), AccessAction.SetValue, text);
        s.W.Draw();
        s.Editor.Text.Should().Be(text);
        foreach (var remark in all)
        {
            (remark.Length == 0 ? "" : s.WordsOf(remark)).Should().Be(remark.Quote == "thirty-five knots" ? "" : remark.Quote);
        }

        ShouldStandBesideTheirWords(s, "the text was set");
        s.W.QueryAll(Role.Button, "Its words are gone").Should().ContainSingle();
        s.W.Key(Key.Z, ModifierKeys.Primary);
        s.Editor.Text.Should().Be(Voyage.Text);
        all.Select(s.WordsOf).Should().Equal(all.Select(static r => r.Quote));
    });

    public static TheoryData<int, TextDirection, string> Windows() => new()
    {
        { 1240, TextDirection.LeftToRight, "Fair copy" }, { 900, TextDirection.RightToLeft, "Night watch" }, { 390, TextDirection.LeftToRight, "Night watch" }, { 390, TextDirection.RightToLeft, "Fair copy" },
    };

    [Theory]
    [MemberData(nameof(Windows))]
    public void The_tools_are_beside_what_is_selected_wherever_it_is_scrolled(int width, TextDirection direction, string look) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 700), direction);
        string text = s.Editor.Text;
        int shown = 0, hidden = 0;
        foreach (var (from, to) in new[] { (0, 8), (text.IndexOf("Dolphins", StringComparison.Ordinal), 0), (900, 1400), (600, 2600), (text.Length - 9, text.Length) })
        {
            int end = to == 0 ? from + 8 : to;
            s.Editor.Focus();
            s.Editor.Select(from, end);
            s.W.Draw();
            float range = s.App.Page.ScrollState().Range.Height;
            for (float at = 0; at <= range; at += 61)
            {
                s.Scroll(at);
                s.Settle();
                string because = $"{from}..{end} at {at} of {range}";
                var page = Seen(s.App.Page);
                var words = s.Editor.TextBounds(from, end - from).Offset(new Point(0, -s.App.Page.ScrollOffset.Y));
                bool shows = words.Bottom > page.Y + 1 && words.Y < page.Bottom - 1;
                if (words.Bottom > page.Y - 1 != words.Bottom > page.Y + 1 || words.Y < page.Bottom - 1 != words.Y < page.Bottom + 1)
                {
                    continue;
                }

                (s.Tools is not null).Should().Be(shows, because);
                if (s.Tools is not { } tools)
                {
                    hidden++;
                    continue;
                }

                shown++;
                var box = Seen(tools.Node.Parent);
                var visible = words.Intersect(new Bounds(words.X, page.Y, words.Width, page.Height));
                (box.X >= 0 && box.Y >= 0 && box.Right <= width && box.Bottom <= 700).Should().BeTrue($"{because}: the tools are at {box}");
                string where = $"{because}: the tools are at {box}, what shows of the words at {visible}";
                if (words.Y >= page.Y || box.Y - page.Y is < 0 or > 14)
                {
                    Math.Max(visible.Y - box.Bottom, box.Y - visible.Bottom).Should().BeInRange(0, 14, where);
                }

                (box.Right > visible.X && box.X < visible.Right).Should().BeTrue(because);
            }
        }

        shown.Should().BeGreaterThan(40);
        hidden.Should().BeGreaterThan(40);
    });

    [Fact]
    public void The_tools_work_by_pointer_and_by_key_and_keep_what_is_selected() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var word = s.Editor.TextBounds(Voyage.Text.IndexOf("mainsail", StringComparison.Ordinal), 8);
        s.W.DoubleClick(new Point(word.X + 20, word.Y + 10)).Draw();
        s.Settle();
        Selected().Should().Be("mainsail");
        s.W.Click(s.W.Get(Role.Button, "Bold")).Draw();
        s.Editor.IsFocused.Should().BeTrue();
        Selected().Should().Be("mainsail");
        s.Editor.Formatting.Has(FormatFlags.Bold).Should().BeTrue();
        (s.W.Get(Role.Button, "Bold").States & AccessStates.Checked).Should().NotBe(0);
        (s.W.Get(Role.Button, "Italic").States & AccessStates.Checked).Should().Be(0);

        s.W.Key(Key.F10, Modifiers.Alt).Draw();
        s.W.Get(Role.Button, "Bold").Node.IsFocused.Should().BeTrue();
        s.W.Key(Key.Right).Key(Key.Space).Draw();
        s.Editor.Formatting.Has(FormatFlags.Italic).Should().BeTrue();
        s.Tools.Should().NotBeNull();
        s.W.Key(Key.Escape);
        s.Settle();
        s.Tools.Should().BeNull("Escape puts them away");
        s.Editor.IsFocused.Should().BeTrue();
        Selected().Should().Be("mainsail");
        s.W.Key(Key.Right, Modifiers.Shift);
        s.Settle();
        s.Tools.Should().NotBeNull("something else is selected");
        s.W.Key(Key.Right);
        s.Settle();
        s.Tools.Should().BeNull("nothing is selected");

        s.Select("Seven fathoms");
        s.Settle();
        s.W.Click(s.W.Get(Role.Button, "Heading")).Draw();
        ShouldListItsHeadings(s, "a heading more");
        s.Document.Chapters.Value.Should().HaveCount(11);
        Selected().Should().Be("Seven fathoms");
        s.W.Click(s.W.Get(Role.Button, "Heading")).Draw();
        s.Document.Chapters.Value.Should().HaveCount(10);
        s.W.Click(s.W.Get(Role.Button, "Look: Fair copy")).Draw();
        s.Editor.IsFocused.Should().BeTrue("switching the look leaves the caret");

        string Selected() => s.Editor.Selection is var (a, c) ? s.Editor.Text[Math.Min(a, c)..Math.Max(a, c)] : "";
    });

    [Theory]
    [InlineData(1240)]
    [InlineData(900)]
    [InlineData(390)]
    public void A_comment_is_written_where_its_words_are_and_resolved(int width) => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(width, 760));
        s.Select("grey sky");
        s.Settle();
        s.W.Click(s.W.Get(Role.Button, "Comment"));
        s.Settle();
        s.W.Get(Role.TextField, "Comment").Node.IsFocused.Should().BeTrue();
        (s.W.Get(Role.Button, "Add").States & AccessStates.Disabled).Should().NotBe(0);
        s.W.Type("It was blue by noon").Key(Key.Enter);
        s.Settle();
        s.Said.Should().Equal(["Comment added"]);
        var mine = s.Document.Remarks.Value[0];
        (mine.By, mine.Words, mine.Quote, s.WordsOf(mine)).Should().Be(("You", "It was blue by noon", "grey sky", "grey sky"));
        s.Editor.IsFocused.Should().BeTrue();
        s.App.Near.Should().Be(mine);
        s.Editor.Select(0, 0);
        s.W.Type("The log. ").Draw();
        s.WordsOf(mine).Should().Be("grey sky");
        ShouldStandBesideTheirWords(s, "words above it");

        s.Select("north-west");
        s.Settle();
        s.W.Click(s.W.Get(Role.Button, "Comment"));
        s.Settle();
        s.W.Type("never ");
        float here = s.App.Page.ScrollOffset.Y;
        s.Scroll(here + 2000);
        s.Settle();
        s.Scroll(here);
        s.Settle();
        s.W.Type("mind").Draw();
        s.W.Get(Role.TextField, "Comment").Value.Should().Be("never mind", "a comment being written stays, wherever the page is scrolled");
        s.W.Key(Key.Escape);
        s.Settle();
        s.Document.Remarks.Value.Should().HaveCount(8, "Escape leaves the comment unwritten");
        s.Editor.IsFocused.Should().BeTrue();
        s.Tools.Should().NotBeNull();
        s.Editor.Select(0, 0);
        s.Scroll(0);
        s.Settle();
        if (width < LogbookApp.MarginFrom)
        {
            s.W.Click(s.W.Get(Role.Button, "Comments, 8"));
            s.Settle();
        }

        s.W.Click(s.W.Get(Role.Button, "Resolve You’s comment"));
        s.Settle();
        s.Document.Remarks.Value.Should().HaveCount(7).And.NotContain(mine);
        s.Said[^1].Should().Be("Comment resolved");
        s.W.Window.Focused.IsAlive.Should().BeTrue("focus is not lost with the comment");
        s.W.Click(s.W.QueryAll(Role.Button, "Go to its words")[1]);
        s.Settle();
        s.App.Near!.Quote.Should().Be("without lights");
        s.Editor.IsFocused.Should().BeTrue();
        s.W.ShouldShow(s.App.Near.Mark, "its words show");
    });

    [Theory]
    [MemberData(nameof(Windows))]
    public void The_outline_says_where_one_is_and_goes_there(int width, TextDirection direction, string look) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 700), direction);
        var all = s.Document.Chapters.Value;
        all.Should().HaveCount(10);
        float unit = s.App.Treatment.Value.Get<LogTokens>().Unit, range = s.App.Page.ScrollState().Range.Height;
        for (float at = 0; at <= range; at += 37)
        {
            s.Scroll(at);
            float top = Seen(s.App.Page).Y + (unit * 8) + s.App.Page.ScrollOffset.Y;
            var here = all.LastOrDefault(c => s.Editor.TextBounds(c.Start, 0).Y <= top) ?? all[0];
            s.App.Here.Should().Be(here, $"at {at}");
        }

        foreach (int i in new[] { 4, 9, 0, 7, 8 })
        {
            if (width < LogbookApp.OutlineFrom)
            {
                s.W.Click(s.W.Get(Role.Button, "Contents"));
                s.Settle();
            }

            var link = s.W.Get(Role.Link, all[i].Title.Value);
            link.Node.ScrollIntoView();
            s.Settle().W.Click(link);
            s.Settle();
            s.App.Here.Should().Be(all[i]);
            var words = s.Editor.TextBounds(all[i].Start, 0).Offset(new Point(0, -s.App.Page.ScrollOffset.Y));
            var page = Seen(s.App.Page);
            words.Y.Should().BeInRange(page.Y - 0.5f, i == 0 ? page.Y + 90 : page.Y + 1, $"{all[i].Title.Value} is at the top");
            s.Editor.Selection.Should().Be((all[i].Start, all[i].Start));
            if (width >= LogbookApp.OutlineFrom)
            {
                s.W.QueryAll(Role.Link).Where(static l => l.Current).Select(static l => l.Name).Should().Equal([all[i].Title.Value]);
            }
        }
    });

    [Fact]
    public void Typing_anywhere_keeps_the_caret_in_view_and_what_is_beside_it_level() => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(900, 600));
        s.Editor.Focus();
        foreach (int at in new[] { 0, 1500, Voyage.Text.Length, 700 })
        {
            s.Editor.Select(at, at);
            for (int i = 0; i < 12; i++)
            {
                s.W.Type("and then ");
                if (i % 4 == 3)
                {
                    s.W.Key(Key.Enter);
                }

                var caret = s.Editor.TextBounds(s.Editor.Selection.Caret, 0).Offset(new Point(0, -s.App.Page.ScrollOffset.Y));
                var page = Seen(s.App.Page);
                (caret.Y >= page.Y - 0.5f && caret.Bottom <= page.Bottom + 0.5f).Should().BeTrue($"typing at {at}: the caret is at {caret}, the page at {page}");
                ShouldStandBesideTheirWords(s, $"typing at {at}");
            }
        }
    });

    [Theory]
    [InlineData("Fair copy")]
    [InlineData("Night watch")]
    public void The_window_grows_and_shrinks_around_what_is_selected(string look) => TestWindow.Run(() =>
    {
        using var s = new Session(look);
        s.Select("a stanchion bent on the port quarter");
        s.Settle();
        var selection = s.Editor.Selection;
        foreach (int width in Enumerable.Range(0, 151).Select(static i => 340 + (Math.Abs(75 - i) * 12)).Concat([1120, 1119, 800, 799, 1240]))
        {
            s.W.Resize(new Size(width, 760));
            s.W.Draw();
            s.Editor.IsFocused.Should().BeTrue($"{width} wide");
            s.Editor.Selection.Should().Be(selection);
            s.W.Query(Role.Navigation).Should().Match<AccessNode?>(n => n != null == width >= LogbookApp.OutlineFrom, $"{width} wide");
            ShouldStandBesideTheirWords(s, $"{width} wide");
            foreach (var control in s.W.Controls(atLeast: 3).Where(static c => c.Role == Role.Button && c.Node.Parent.IsAlive))
            {
                var box = Seen(control.Node);
                (box.X >= -0.5f && box.Right <= width + 0.5f).Should().BeTrue($"{width} wide: {control} is at {box}");
            }
        }
    });

    public static TheoryData<string, int, string> Standings()
    {
        var data = new TheoryData<string, int, string>();
        foreach (string look in Looks)
        {
            foreach (int width in new[] { 1240, 390 })
            {
                data.Add(look, width, "reading");
                data.Add(look, width, "tools");
                data.Add(look, width, "writing");
            }

            data.Add(look, 390, "comments");
            data.Add(look, 900, "contents");
        }

        return data;
    }

    static void Arrange(Session s, string what)
    {
        switch (what)
        {
            case "tools" or "writing":
                s.Select("crossed ahead without lights at 03:20. Nobody was hurt");
                s.Settle();
                if (what == "writing")
                {
                    s.W.Click(s.W.Get(Role.Button, "Comment"));
                }

                break;
            case "comments":
                s.W.Click(s.W.Get(Role.Button, "Comments, 7"));
                break;
            case "contents":
                s.W.Click(s.W.Get(Role.Button, "Contents"));
                break;
        }

        s.W.Hover(new Point(1, 1));
        s.Settle();
    }

    [Theory]
    [InlineData("Fair copy", 1240, "reading")]
    [InlineData("Night watch", 1240, "reading")]
    [InlineData("Fair copy", 900, "contents")]
    [InlineData("Night watch", 390, "contents")]
    [InlineData("Fair copy", 390, "comments")]
    [InlineData("Night watch", 390, "comments")]
    public void Right_to_left_it_is_its_own_mirror_image_but_for_the_words(string look, int width, string what) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 760), direction);
            Arrange(s, what);
            var paper = s.Editor.Parent;
            return s.W.Boxes(node => node.Parent == paper && node != s.Editor);
        }

        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}, {what}");
    });

    [Fact]
    public void A_heading_is_one_heading_however_its_letters_look() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var title = s.Document.Chapters.Value[1];
        s.Editor.Focus();
        s.Editor.Select(title.Start + 4, title.Start + 7);
        s.W.Key(Key.B, ModifierKeys.Primary).Draw();
        s.Document.Chapters.Value.Should().HaveCount(10);
        title.Title.Value.Should().Be("The banks");
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width, string what) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 760));
        Arrange(s, what);
        s.W.Controls(atLeast: 4).ShouldHaveRoom();
        s.W.ShouldFitLargeText(look);
    });

    [Theory]
    [MemberData(nameof(Standings))]
    public void Text_stands_out_in_every_look(string look, int width, string what)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(look, new Size(width, 760), scale: 2);
            Arrange(s, what);
            s.W.ShouldStandOut(gpu);
        });
    }

    [Fact]
    public void A_look_switched_to_is_the_look_started_in_to_the_pixel()
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            static Picture Shown(string first, string? then, string what)
            {
                using var s = new Session(first);
                if (then is not null)
                {
                    s.App.Treatment.Value = Look(then);
                    s.Settle();
                }

                Arrange(s, what);
                return s.W.Picture();
            }

            foreach (string what in new[] { "reading", "tools", "writing" })
            {
                foreach (var (from, to) in new[] { (Looks[0], Looks[1]), (Looks[1], Looks[0]) })
                {
                    var difference = Shown(from, to, what).DifferenceFrom(Shown(to, null, what));
                    difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}, {what}; what differs is at {difference.Where}, by {difference.Largest}");
                }
            }
        });
    }

    [Fact]
    public void With_less_motion_the_page_goes_to_a_heading_at_once() => TestWindow.Run(() =>
    {
        bool before = Preferences.ReduceMotion;
        try
        {
            Preferences.ReduceMotion = true;
            using var s = new Session();
            Action[] acts = [() => s.W.Click(s.W.Get(Role.Link, "Weather")), () => s.App.Go(s.Document.Remarks.Value[^1]), () => s.Select("Saw the church")];
            for (int i = 0; i < acts.Length; i++)
            {
                acts[i]();
                s.W.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
                var soon = s.W.Boxes();
                s.Settle();
                s.W.Boxes().ShouldStandAs(soon, $"act {i}");
            }
        }
        finally
        {
            Preferences.ReduceMotion = before;
        }
    });

    [Fact]
    public void Switching_the_look_for_hours_keeps_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.ShouldKeepNothing(i => s.App.Treatment.Value = Treatments.All[i % 2]);
    });

    [Fact]
    public void Steady_use_allocates_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var window = s.W.Window;
        s.Editor.Focus();
        s.Editor.Select(300, 300);
        s.Settle();
        Steady("typing and erasing", i => _ = i % 2 == 0 ? s.W.Type("x") : s.W.Key(Key.Backspace));
        Steady("the arrows", i => s.W.Key(i % 60 < 30 ? Key.Down : Key.Up));
        Steady("composing", i => window.Dispatch(new CompositionEvent(i % 2 == 0 ? "か" : "かな", 1, 0)));
        window.Dispatch(new CompositionEvent("", 0, 0));
        s.Editor.Select(800, 820);
        s.Settle();
        Steady("selecting more and less", i => s.W.Key(i % 20 < 10 ? Key.Right : Key.Left, Modifiers.Shift));
        var middle = s.App.Page.MiddleInWindow;
        Steady("scrolling with the tools out", i => window.Dispatch(new ScrollWheelEvent(middle, new Point(0, i % 80 < 40 ? -30 : 30), Precise: true)));
        Steady("bold and not", i => s.Editor.Formatting.Toggle(FormatFlags.Bold));
        Steady("switching the look", i => s.App.Treatment.Value = Treatments.All[i % 2]);
        Steady("the window going wider and narrower", i => s.W.Resize(new Size(1150 + i % 2 * 40, 800)));

        void Steady(string what, Action<int> act) => s.W.Invoking(w => w.CheckAllocations(act, steps: 240)).Should().NotThrow(what);
    });
}
