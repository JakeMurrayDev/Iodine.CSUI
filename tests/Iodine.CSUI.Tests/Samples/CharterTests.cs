using System.Collections.Immutable;

using AwesomeAssertions;

using Iodine.CSUI.Charter;
using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The long form's acceptance. Each test uses two features at once: what is wrong with a field and where focus goes,
/// fields made of several and what they say, lists that open in a small window, and all of them after a draft is
/// filled in again.
/// </summary>
public sealed class CharterTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(1080, 800);

    static readonly Draft Complete = new()
    {
        Voyage = Voyage.Expedition,
        Boat = "Fulmar",
        Day = "12",
        Month = "6",
        Year = "2027",
        Days = 9,
        From = "Corfu",
        To = "Pylos",
        Certificate = "Yachtmaster Ocean",
        Number = "YM123456",
        Crew = [new("Iris", true), new("Tom", false)],
        Extras = ["Life raft", "Satellite phone"],
        Name = "Ada",
        Email = "ada@example.org",
        Notes = "A quiet bay",
        Agrees = true,
    };

    static readonly string[] Sections = ["Voyage", "Skipper", "Crew", "Extras", "You"];

    sealed class Shelf(string? text = null) : IShelf
    {
        public string? Text { get; private set; } = text;

        public int Writes { get; private set; }

        public string? Take() => Text;

        public void Put(string? text)
        {
            Text = text;
            Writes++;
        }
    }

    sealed class Session : IDisposable
    {
        public Session(Draft? draft = null, string look = "Chart", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, Shelf? shelf = null, bool open = false, Func<Draft, CancellationToken, ValueTask<Reply>>? office = null)
        {
            Shelf = shelf ?? new Shelf(draft?.Write());
            App = new CharterApp(Shelf, static () => new DateOnly(2027, 4, 1), office ?? (static (_, _) => ValueTask.FromResult(new Reply("CH-1234"))));
            App.Treatment.Value = Treatments.All.Single(t => t.Name == look);
            if (open)
            {
                App.Open.Value = [.. Sections];
            }

            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Draw();
        }

        public CharterApp App { get; }

        public TestWindow W { get; }

        public Shelf Shelf { get; }

        public string[] Wrong => [.. App.Form.Errors.Select(static e => e.Text)];

        public FormField Field(string name) => App.Form.FieldNamed(name)!;

        public void Settle() => W.Draw().Advance(TimeSpan.FromSeconds(1)).Draw();

        public void Press(Role role, string name)
        {
            var node = W.Get(role, name).Node;
            node.ScrollIntoView();
            W.Draw();
            W.Click(W.Get(role, name));
            Settle();
        }

        /// <summary>The button that opens and closes a section, which the list of sections names too.</summary>
        public AccessNode Header(string section) => W.Get(Role.Group, section).Children.First().Below().Prepend(W.Get(Role.Group, section).Children.First()).First(static n => n.Role == Role.Button);

        public void Book() => Press(Role.Button, "Book");

        public void ToTop()
        {
            var page = App.Page;
            page.ScrollOffset = default;
            W.Draw();
        }

        public void Dispose() => W.Dispose();
    }

    [Fact]
    public void A_booking_is_filled_in_from_the_first_field_to_the_last_by_keyboard_and_sent() => TestWindow.Run(() =>
    {
        Draft? sent = null;
        using var s = new Session(office: (draft, _) =>
        {
            sent = draft;
            return ValueTask.FromResult(new Reply("CH-1234"));
        });
        s.Field("voyage").Focus();
        Key(CSUI.Key.Right, CSUI.Key.Right, CSUI.Key.Tab);
        Key(CSUI.Key.Enter);
        s.W.Type("fulm");
        Key(CSUI.Key.Enter, CSUI.Key.Tab);
        foreach (string part in new[] { "12", "6", "2027" })
        {
            s.W.Type(part);
            Key(CSUI.Key.Tab);
        }

        Key(CSUI.Key.Up, CSUI.Key.Up, CSUI.Key.Tab);
        foreach (string harbour in new[] { "corf", "pyl" })
        {
            s.W.Type(harbour);
            Key(CSUI.Key.Enter, CSUI.Key.Tab);
        }

        s.W.Focused.Should().Be(s.Header("Skipper").Node);
        Key(CSUI.Key.Enter, CSUI.Key.Tab, CSUI.Key.Tab);
        Key(CSUI.Key.Enter);
        s.W.Type("yachtmaster").Key(CSUI.Key.Space).Type("oc");
        Key(CSUI.Key.Enter, CSUI.Key.Tab);
        s.W.Type("YM123456");
        Key(CSUI.Key.Tab, CSUI.Key.Enter, CSUI.Key.Tab);
        foreach (string name in new[] { "Iris", "Tom" })
        {
            s.W.Focused.Should().Be(s.W.Get(Role.Button, "Add someone").Node);
            Key(CSUI.Key.Enter);
            s.W.Type(name);
            Key(CSUI.Key.Tab, CSUI.Key.Tab);
            if (name == "Tom")
            {
                Key(CSUI.Key.Space);
            }

            Key(CSUI.Key.Tab);
        }

        Key(CSUI.Key.Tab, CSUI.Key.Enter);
        foreach (var extra in Catalogue.Extras)
        {
            Key(CSUI.Key.Tab);
            if (extra.Offshore)
            {
                Key(CSUI.Key.Space);
            }
        }

        Key(CSUI.Key.Tab, CSUI.Key.Enter, CSUI.Key.Tab);
        s.W.Type("Ada");
        Key(CSUI.Key.Tab);
        s.W.Type("ada@example.org");
        Key(CSUI.Key.Tab);
        s.W.Type("A quiet bay");
        Key(CSUI.Key.Tab);
        s.W.Focused.Should().Be(s.W.Get(Role.CheckBox, "I pay for what I break, and come back with a full tank").Node);
        Key(CSUI.Key.Space, CSUI.Key.Tab, CSUI.Key.Tab);
        s.W.Focused.Should().Be(s.W.Get(Role.Button, "Book").Node);
        s.Wrong.Should().BeEmpty();
        Key(CSUI.Key.Enter);

        sent.Should().NotBeNull("the form was complete, and said: " + string.Join("; ", s.Wrong));
        sent!.Write().Should().Be(Complete.Write());
        s.W.Focused.Should().Be(s.W.Get(Role.Heading, "Booked: CH-1234").Node);
        s.Shelf.Text.Should().BeNull("a booking that was sent is a draft no longer");
        s.App.Keep();
        s.Shelf.Text.Should().BeNull();

        void Key(params ReadOnlySpan<Key> keys)
        {
            foreach (var key in keys)
            {
                s.W.Key(key);
                s.Settle();
                s.W.Window.CheckInvariants();
            }
        }
    });

    public static TheoryData<string, int, int> Windows() => new()
    {
        { "Chart", 1080, 800 },
        { "Chart", 400, 420 },
        { "Watch", 1080, 800 },
        { "Watch", 360, 420 },
    };

    [Theory]
    [MemberData(nameof(Windows))]
    public void Each_thing_to_put_right_leads_to_its_field_in_view_whichever_section_holds_it(string look, int width, int height) => TestWindow.Run(() =>
    {
        using var s = new Session(new Draft { Voyage = Voyage.Passage, Crew = [new("", true)] }, look, new Size(width, height));
        s.Book();
        var summary = s.W.Get(Role.Group, $"{s.Wrong.Length} things to put right");
        summary.Node.IsFocused.Should().BeTrue();
        s.Wrong.Should().Equal("Choose a boat", "Enter your first day", "Choose the harbour it leaves from", "Choose the harbour it ends in", "Choose your certificate",
            "Enter your certificate's number", "Enter the name of crew member 1", "Enter your name", "Enter your email address", "Agree to the terms to book");
        foreach (string wrong in s.Wrong)
        {
            s.App.Open.Value = [];
            s.Settle();
            s.Press(Role.Link, wrong);
            var field = s.App.Form.Errors.Single(e => e.Text == wrong).Field!;
            var focused = s.W.Focused;
            focused.IsAlive.Should().BeTrue(wrong);
            s.W.ShouldShow(focused, $"{wrong}, at {width}×{height}");
            s.App.Open.Peek().Should().ContainSingle(wrong);
            var said = s.W.Tree.Root.Below().Where(n => n.Description?.Contains(wrong, StringComparison.Ordinal) == true);
            said.Should().ContainSingle($"“{wrong}” is said of one control, the one for {field.Name}");
        }
    });

    [Fact]
    public void Fields_that_hang_on_others_follow_them_both_ways() => TestWindow.Run(() =>
    {
        using var s = new Session(Complete with { Voyage = Voyage.Harbour, Days = 3, Certificate = "Day Skipper", Extras = [], To = "" }, open: true);
        s.Book();
        s.App.Booked.Peek().Should().Be("CH-1234", string.Join("; ", s.Wrong));

        s.Press(Role.Button, "Book another");
        s.App.Answers.Read(Complete with { Voyage = Voyage.Harbour, Boat = "Wren", Days = 3, Certificate = "Day Skipper", Extras = [], To = "" });
        s.App.Open.Value = [.. Sections];
        s.Settle();
        s.Book();
        s.Wrong.Should().Equal("The Wren sleeps 2, and you are 3");

        s.Press(Role.Button, "Remove crew member 1");
        s.Wrong.Should().BeEmpty("one fewer comes, and they fit");
        s.Press(Role.RadioButton, "Expedition");
        s.Wrong.Should().Equal("An expedition is 5 days or more", "An expedition needs a Yachtmaster", "An expedition takes a life raft");
        s.Book();
        s.Wrong.Should().Contain("Choose the harbour it ends in", "a field that has only just come is checked once the form is sent");
        s.Press(Role.CheckBox, "Life raft, €180");
        s.Wrong.Should().Contain("An expedition takes a satellite phone");
        s.Press(Role.RadioButton, "One of yours");
        s.Wrong.Should().Contain("The Wren sleeps 2, and you are 3", "ours needs a berth").And.NotContain("An expedition needs a Yachtmaster");
        s.W.Query(Role.TextField, "Certificate number").Should().BeNull();
        s.Press(Role.RadioButton, "Harbour");
        s.Wrong.Should().Equal("The Wren sleeps 2, and you are 3");
        s.Press(Role.RadioButton, "I do");
        s.Wrong.Should().BeEmpty();
        s.App.Answers.Number.Peek().Should().Be("YM123456", "what was filled in comes back with its field");
    });

    [Fact]
    public void A_date_of_three_parts_is_one_field() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var start = s.Field("start");
        start.Focus().Should().BeTrue();
        s.W.Focused.Should().Be(s.W.Get(Role.TextField, "Day").Node);
        s.W.Get(Role.Group, "First day").Description.Should().Contain("For example, 1 5 2027");
        foreach (string typed in new[] { "12", "13", "2027" })
        {
            s.W.Type(typed);
            start.IsTouched.Should().BeFalse("its other parts are still to come");
            s.W.Key(Key.Tab);
        }

        start.IsTouched.Should().BeTrue("focus left its last part");
        s.W.Focused.Should().Be(s.W.Get(Role.TextField, "Days away").Node);
        start.IsInvalid.Should().BeFalse("nothing was sent yet");
        s.Book();
        start.Error.Should().Be("Your first day must be a real date");
        var answers = s.App.Answers;
        foreach (var (day, month, year, wrong) in new[]
        {
            ("12", "", "", "Your first day needs a month"),
            ("12", "6", "", "Your first day needs a year"),
            ("", "6", "2027", "Your first day needs a day"),
            ("", "", "", "Enter your first day"),
            ("29", "2", "2027", "Your first day must be a real date"),
            ("7", "4", "2027", "Your first day must be a week from now, or later"),
            ("8", "4", "2027", (string?)null),
            ("29", "2", "2028", null),
        })
        {
            (answers.Day.Value, answers.Month.Value, answers.Year.Value) = (day, month, year);
            s.W.Draw();
            start.Error.Should().Be(wrong, $"{day}/{month}/{year}");
        }
    });

    [Fact]
    public void A_draft_is_kept_once_a_moment_passes_and_is_there_the_next_time() => TestWindow.Run(() =>
    {
        var shelf = new Shelf();
        using (var s = new Session(shelf: shelf))
        {
            s.Settle();
            shelf.Writes.Should().Be(0, "nothing was filled in");
            s.Field("boat").Focus();
            s.W.Type("fulm").Key(Key.Tab);
            s.W.Type("12");
            shelf.Writes.Should().Be(0, "they are still at it");
            s.W.Advance(CharterApp.KeepAfter).Draw();
            shelf.Writes.Should().Be(1);
            s.W.Get(Role.Status, "Kept");
            s.W.Key(Key.Tab);
            s.W.Type("6");
        }

        Draft.Read(shelf.Text).Should().Be(new Draft { Boat = "Fulmar", Day = "12", Month = "6", Crew = Draft.Read(shelf.Text)!.Crew, Extras = Draft.Read(shelf.Text)!.Extras }, "closing the window keeps the last letter too");
        using (var s = new Session(shelf: shelf))
        {
            int writes = shelf.Writes;
            s.Settle();
            shelf.Writes.Should().Be(writes, "what was read is not written again");
            s.W.Get(Role.TextField, "Month").Value.Should().Be("6");
            s.W.Get(Role.Status, "We kept what you filled in last time.");
            s.Wrong.Should().BeEmpty("a draft that isn't finished isn't wrong");
            s.Field("start").IsDirty.Should().BeFalse("it is what it was when the form opened");

            s.Press(Role.Button, "Start over");
            shelf.Text.Should().BeNull();
            s.W.Get(Role.TextField, "Month").Value.Should().Be("");
            s.App.Answers.Chosen.Should().BeNull();
            s.Settle();
            shelf.Text.Should().BeNull("an empty form is no draft");
        }

        foreach (string broken in new[] { "", "{", "[1]", "{\"Voyage\":\"Moon\"}", "null" })
        {
            using var s = new Session(shelf: new Shelf(broken));
            s.App.Answers.Write().Write().Should().Be(new Draft().Write(), $"“{broken}” is no draft");
        }
    });

    [Fact]
    public void A_draft_kept_in_a_file_is_read_back_and_removed()
    {
        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var shelf = new FileShelf(Path.Combine(folder, "deep", "draft.json"));
        shelf.Take().Should().BeNull();
        shelf.Put(null);
        shelf.Put(new Draft { Name = "Ada" }.Write());
        shelf.Put(Complete.Write());
        Draft.Read(shelf.Take())!.Write().Should().Be(Complete.Write());
        Directory.GetFiles(Path.Combine(folder, "deep")).Should().ContainSingle();
        shelf.Put(null);
        shelf.Take().Should().BeNull();
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void A_boat_the_office_refuses_is_put_right_and_sent_again() => TestWindow.Run(() =>
    {
        int asked = 0;
        using var s = new Session(Complete, office: (draft, _) =>
        {
            asked++;
            return ValueTask.FromResult(draft.Boat == "Fulmar" ? new Reply("", "boat", "The Fulmar is taken that week") : new Reply("CH-7"));
        });
        s.App.Open.Value = ["You"];
        s.Settle();
        s.Book();
        asked.Should().Be(1);
        s.W.Get(Role.Group, "1 thing to put right").Node.IsFocused.Should().BeTrue();
        s.Press(Role.Link, "The Fulmar is taken that week");
        var boat = s.W.Get(Role.ComboBox, "Boat");
        boat.Node.IsFocused.Should().BeTrue("its section was closed, and opened for it");
        boat.Value.Should().Be("Fulmar");
        s.W.Type("great").Draw();
        s.Wrong.Should().BeEmpty("it is another boat now");
        s.Book();
        asked.Should().Be(2);
        s.App.Booked.Peek().Should().Be("CH-7");
    });

    [Fact]
    public void An_office_that_is_closed_is_said_of_the_whole_booking() => TestWindow.Run(() =>
    {
        bool closed = true;
        using var s = new Session(Complete, office: (_, _) => ValueTask.FromResult(closed ? new Reply("", "", "The office is closed today") : new Reply("CH-7")));
        s.Book();
        s.Wrong.Should().Equal("The office is closed today");
        s.W.Get(Role.Group, "1 thing to put right").Node.IsFocused.Should().BeTrue();
        s.W.GetByText("The office is closed today").Role.Should().Be(Role.Label, "there is no field to go to");
        s.W.Get(Role.Navigation).QueryAll(Role.Button).Should().AllSatisfy(static b => b.Name.Should().NotContain("put right"));
        closed = false;
        s.Book();
        s.App.Booked.Peek().Should().Be("CH-7");
    });

    [Theory]
    [InlineData(1080, 800)]
    [InlineData(360, 420)]
    [InlineData(320, 300)]
    public void Each_list_opens_within_the_window_and_shows_what_the_keys_are_on(int width, int height) => TestWindow.Run(() =>
    {
        using var s = new Session(Complete, size: new Size(width, height), open: true);
        foreach (var (name, last) in new[] { ("boat", "Albatross"), ("from", "Zakynthos"), ("to", "Zakynthos"), ("certificate", "Yachtmaster Ocean") })
        {
            var field = s.Field(name);
            field.Focus().Should().BeTrue();
            s.Settle();
            s.W.Key(Key.Down);
            s.Settle();
            var list = s.W.Get(Role.ListBox);
            var window = new Bounds(0, 0, width, height);
            Within(list.Bounds, window, $"{name}'s list");
            for (int i = 0; i < 40 && s.W.Focused.IsAlive; i++)
            {
                s.W.Key(Key.Down).Draw();
                var lit = s.W.QueryAll(Role.Option).Where(static o => (o.Node.States & NodeStates.Highlighted) != 0).ToList();
                lit.Should().ContainSingle($"{name}, {i} down");
                s.W.ShouldShow(lit[0].Node, $"{name}, {i} down, {lit[0].Name}");
                if (lit[0].Name == last)
                {
                    break;
                }
            }

            s.W.Key(Key.Enter);
            s.Settle();
            s.W.Query(Role.ListBox).Should().BeNull();
            field.IsTouched.Should().BeFalse($"{name} still has focus");
        }

        s.App.Answers.Write().Should().Match<Draft>(d => d.Boat == "Albatross" && d.From == "Zakynthos" && d.To == "Zakynthos" && d.Certificate == "Yachtmaster Ocean");

        static void Within(Bounds box, Bounds window, string what)
        {
            box.Y.Should().BeGreaterThanOrEqualTo(window.Y, what);
            box.Bottom.Should().BeLessThanOrEqualTo(window.Bottom, what);
            box.X.Should().BeGreaterThanOrEqualTo(window.X, what);
            box.Right.Should().BeLessThanOrEqualTo(window.Right, what);
            box.Height.Should().BeGreaterThan(40, what);
        }
    });

    [Fact]
    public void The_crew_grows_and_shrinks_with_focus_and_numbers_that_follow() => TestWindow.Run(() =>
    {
        using var s = new Session(open: true);
        s.Press(Role.Button, "Add someone");
        s.W.Type("Iris");
        s.Press(Role.Button, "Add someone");
        s.W.Type("Tom");
        s.Press(Role.Button, "Add someone");
        Names().Should().Equal("Iris", "Tom", "");
        s.W.Focused.Should().Be(Name(3), "the one added is the one to fill in");
        s.Book();
        s.Wrong.Should().Contain("Enter the name of crew member 3");

        s.Press(Role.Button, "Remove crew member 1");
        Names().Should().Equal("Tom", "");
        s.W.Focused.Should().Be(Name(1), "the next one took its place");
        s.Wrong.Should().Contain("Enter the name of crew member 2", "it moved up").And.NotContain("Enter the name of crew member 3");
        s.Press(Role.Button, "Remove crew member 2");
        s.W.Focused.Should().Be(Name(1));
        s.Wrong.Should().NotContain(static w => w.Contains("crew member"));
        s.Press(Role.Button, "Remove crew member 1");
        s.W.Focused.Should().Be(s.W.Get(Role.Button, "Add someone").Node);

        string[] Names() => [.. s.App.Answers.Crew.Peek().Select(static x => x.Name.Peek())];
        Node Name(int place) => s.W.Get(Role.Group, $"Crew member {place}").Get(Role.TextField, "Name").Node;
    });

    [Theory]
    [InlineData(1080, 800)]
    [InlineData(1080, 480)]
    public void A_section_picked_from_the_list_opens_at_the_top_as_far_as_the_page_goes(int width, int height) => TestWindow.Run(() =>
    {
        foreach (string section in Sections)
        {
            using var s = new Session(Complete, size: new Size(width, height));
            s.App.Open.Value = [];
            s.Settle();
            s.W.Click(s.W.Get(Role.Navigation).Get(Role.Button, section));
            s.Settle();
            var page = s.App.Page.WindowBounds().Box;
            float top = s.Header(section).Node.WindowBounds().Box.Y - page.Y, left = s.App.Page.FirstChild.WindowBounds().Box.Bottom - page.Bottom;
            s.Header(section).Node.IsFocused.Should().BeTrue();
            (top < 40 || left < 40).Should().BeTrue($"{section} stands {top} from the top, with {left} more to scroll");
        }
    });

    [Fact]
    public void Every_width_keeps_focus_the_text_and_what_is_wrong_and_stands_the_same_both_ways() => TestWindow.Run(() =>
    {
        using var s = new Session(Complete with { Name = "" }, size: new Size(1400, 900), open: true);
        s.Book();
        var number = s.W.Get(Role.TextField, "Certificate number").Node;
        number.Focus();
        number.Select(2, 5);
        (bool, object, string, int) State() => (number.IsAlive && number.IsFocused, number.Selection, string.Join("|", s.Wrong), s.App.Open.Peek().Length);
        var start = State();
        start.Item1.Should().BeTrue();
        s.ToTop();
        s.W.Draw();
        var down = new Dictionary<int, List<(string, Bounds)>>();
        for (int width = 1400; width >= 320; width -= 8)
        {
            s.W.Resize(new Size(width, 900));
            State().Should().Be(start, $"the window narrowed to {width}");
            down[width] = s.W.Boxes();
            down[width].Max(static b => b.Item2.Right).Should().BeLessThanOrEqualTo(width + 0.5f, $"nothing sticks out at {width}");
        }

        for (int width = 320; width <= 1400; width += 8)
        {
            s.W.Resize(new Size(width, 900));
            State().Should().Be(start, $"the window widened to {width}");
            s.W.Boxes().ShouldStandAs(down[width], $"at {width}, widening and narrowing agree");
        }
    });

    public static TheoryData<string, int> Looks() => new() { { "Chart", 1080 }, { "Chart", 380 }, { "Watch", 1080 }, { "Watch", 380 } };

    [Theory]
    [MemberData(nameof(Looks))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width) => TestWindow.Run(() =>
    {
        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}");

        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(Complete with { Name = "", Number = "" }, look, new Size(width, 900), direction, open: true);
            s.Book();
            s.ToTop();
            s.Settle();
            return s.W.Boxes();
        }
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width) => TestWindow.Run(() =>
    {
        using var s = new Session(Complete with { Name = "", Number = "" }, look, new Size(width, 900), open: true);
        s.Book();
        var names = new HashSet<string>();
        for (float y = 0; y == 0 || !names.Contains("Button Book"); y += 300)
        {
            y.Should().BeLessThan(6000);
            var page = s.App.Page;
            page.ScrollOffset = new Point(0, y);
            s.W.Draw();
            var controls = s.W.Controls(atLeast: 5);
            controls.ShouldHaveRoom();
            names.UnionWith(controls.Select(static c => $"{c.Role} {c.Name}"));
        }

        names.Should().HaveCountGreaterThan(36, "every control passed by");
        s.W.ShouldFitLargeText(look);
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public void Text_stands_out_in_both_looks_with_things_wrong_and_a_list_open(string look, int width)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(Complete with { Name = "", Boat = "" }, look, new Size(width, 900), scale: 2, open: true);
            s.W.ShouldStandOut(gpu);
            s.Book();
            s.W.ShouldStandOut(gpu);
            s.Field("boat").Focus();
            s.Settle();
            s.W.ShouldStandOut(gpu);
            s.W.Key(Key.Down);
            s.Settle();
            s.W.ShouldStandOut(gpu);
        });
    }

    [Theory]
    [InlineData("Chart", "Watch")]
    [InlineData("Watch", "Chart")]
    public void A_look_switched_to_is_the_look_started_in_to_the_pixel(string from, string to)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            static Picture Shown(string first, string? then)
            {
                using var s = new Session(Complete with { Name = "", Boat = "" }, first, open: true);
                s.Book();
                s.Field("boat").Focus();
                s.Settle();
                s.W.Key(Key.Down);
                s.Settle();
                if (then is not null)
                {
                    s.App.Treatment.Value = Treatments.All.Single(t => t.Name == then);
                }

                s.ToTop();
                s.W.Draw().Advance(TimeSpan.FromSeconds(4));
                return s.W.Picture();
            }

            var difference = Shown(from, to).DifferenceFrom(Shown(to, null));
            difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}; what differs is at {difference.Where}, by {difference.Largest}");
        });
    }

    [Fact]
    public void With_less_motion_nothing_moves() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var s = new Session(new Draft { Boat = "Wren" });
        Action[] acts =
        [
            () => s.W.Click(s.Header("Extras")),
            () => _ = s.App.Form.SubmitAsync(),
            () => s.W.Click(s.W.Get(Role.Link, "Enter your name")),
            () => s.W.Click(s.Header("You")),
        ];
        for (int i = 0; i < acts.Length; i++)
        {
            acts[i]();
            s.W.Draw().Advance(TimeSpan.FromMilliseconds(16)).Advance(TimeSpan.FromMilliseconds(16));
            var soon = s.W.Boxes();
            s.W.Advance(TimeSpan.FromSeconds(1));
            s.W.Boxes().ShouldStandAs(soon, $"act {i}");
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
        using var s = new Session(Complete, open: true);
        var window = s.W.Window;
        var middle = new Point(700, 400);
        Steady("pointing at one thing, then another", i => window.Dispatch(new MouseMoveEvent(new Point(middle.X, 60 + i % 30 * 22))));
        Steady("scrolling", i => window.Dispatch(new ScrollWheelEvent(middle, new Point(0, i % 100 < 50 ? -24 : 24), Precise: true)));
        Steady("the window crossing the width where the list of sections goes", i => s.W.Resize(new Size(800 + i % 2 * 120, 800)));
        Steady("switching the look", i => s.App.Treatment.Value = i % 2 == 0 ? Treatments.Watch : Treatments.Chart);
        Steady("going from one field to the next", _ => window.Dispatch(new KeyDownEvent(Key.Tab, Modifiers.None)));

        void Steady(string what, Action<int> act) => s.W.Invoking(w => w.CheckAllocations(act, steps: 200)).Should().NotThrow(what);
    });
}
