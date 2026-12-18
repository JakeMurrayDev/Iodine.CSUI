using AwesomeAssertions;

using Iodine.CSUI.Channel16;
using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The chat's acceptance: what loads above, what arrives below and what comes late, each while the list is read, scrolled,
/// restyled or turned round, with its rows being used again all the while.
/// </summary>
public sealed class Channel16Tests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Size Desk = new(980, 720);

    static readonly string[] Looks = [.. Treatments.All.Select(t => t.Name)];

    static Theme Look(string name) => Treatments.All.Single(t => t.Name == name);

    /// <summary>A radio that answers when the test says so.</summary>
    sealed class Waiting : IRadio
    {
        readonly SeaRadio _sea = new(TimeSpan.Zero);
        readonly List<Action> _answers = [];

        public IReadOnlyList<Station> Stations => _sea.Stations;

        public int Asked { get; private set; }

        public bool Fails { get; set; }

        /// <summary>Whether a message has a picture: the first of every seven, unless a test says otherwise.</summary>
        public Func<int, bool> Pictured { get; init; } = static id => id % 7 == 0;

        public Message Say(string station, int id) => _sea.Say(station, id) with { Picture = Pictured(id) ? new Snapshot(id, $"View {id}") : null };

        public Task<IReadOnlyList<Message>> Before(string station, int id, int count, CancellationToken cancel)
        {
            Asked++;
            return Later<IReadOnlyList<Message>>(() => [.. Enumerable.Range(Math.Max(1, id - count), id - Math.Max(1, id - count)).Select(i => Say(station, i))], cancel);
        }

        public Task<ImageData> Fetch(Snapshot picture, CancellationToken cancel) => Later(() => SeaRadio.Paint(picture.Number), cancel);

        Task<T> Later<T>(Func<T> make, CancellationToken cancel)
        {
            var answer = new TaskCompletionSource<T>();
            _answers.Add(() =>
            {
                if (cancel.IsCancellationRequested)
                {
                    answer.TrySetCanceled(cancel);
                }
                else if (Fails)
                {
                    answer.TrySetException(new IOException("No answer"));
                }
                else
                {
                    answer.TrySetResult(make());
                }
            });
            return answer.Task;
        }

        public int Waits => _answers.Count;

        public void Answer(int at)
        {
            var answer = _answers[at];
            _answers.RemoveAt(at);
            answer();
        }
    }

    sealed class Session : IDisposable
    {
        public Session(string look = "Handset", Size? size = null, TextDirection direction = TextDirection.LeftToRight, float scale = 1, Waiting? radio = null)
        {
            Radio = radio ?? new Waiting();
            App = new Channel16App(Radio, s => [.. Enumerable.Range(Math.Max(1, s.Said - 39), Math.Min(40, s.Said)).Select(i => Radio.Say(s.Name, i))])
            {
                Now = static () => SeaRadio.Opened + TimeSpan.FromMinutes(3),
            };
            App.Treatment.Value = Look(look);
            W = new TestWindow(() => direction == TextDirection.RightToLeft ? Provide(ReadingDirection, direction, App.Build) : App.Build(), size ?? Desk, scale);
            W.Window.Announced += (words, _) => Said.Add(words);
            W.Draw();
        }

        public Waiting Radio { get; }

        public Channel16App App { get; }

        public TestWindow W { get; }

        public List<string> Said { get; } = [];

        public Channel Open => App.Open;

        public Node View => App.Messages.Node;

        /// <summary>How much there is to scroll below what shows.</summary>
        public float Left => View.ContentSize.Height - View.Layout.Height - View.ScrollOffset.Y;

        /// <summary>Everything asked for is answered, and what that asks for too.</summary>
        public Session Answer()
        {
            for (int i = 0; i < 40 && Radio.Waits > 0; i++)
            {
                Radio.Answer(0);
                Land();
            }

            Radio.Waits.Should().Be(0);
            return this;
        }

        /// <summary>What has been answered reaches the window.</summary>
        public void Land()
        {
            for (int i = 0; i < 3; i++)
            {
                W.Advance(TimeSpan.FromMilliseconds(1)).Draw();
            }

            W.Window.CheckInvariants();
        }

        public void Wheel(float by)
        {
            W.Wheel(View, by);
            W.Advance(TimeSpan.FromSeconds(1)).Draw();
        }

        /// <summary>The messages on screen, by what they say and where they are.</summary>
        public List<(Message Message, AccessNode Row, Bounds Box)> Showing()
        {
            var view = View.WindowBounds().Box;
            var all = new List<(Message, AccessNode, Bounds)>();
            foreach (var row in W.QueryAll(Role.ListItem))
            {
                var box = row.Node.WindowBounds().Box;
                if (box.Bottom > view.Y && box.Y < view.Bottom)
                {
                    int at = App.Messages.IndexAtOffset(box.Y + 1 - view.Y - View.Style.Padding.Top + View.ScrollOffset.Y);
                    all.Add((Open.Messages.Peek()[at], row, box));
                }
            }

            all.Should().NotBeEmpty();
            return all;
        }

        public List<(string Node, Bounds Box)> Boxes() => W.Boxes(node =>
        {
            var (box, shown) = (node.WindowBounds().Box, View.WindowBounds().Box);
            return node.Parent == View && (box.Bottom <= shown.Y || box.Y >= shown.Bottom);
        });

        public void Dispose() => W.Dispose();
    }

    /// <summary>Every row on screen says its own message, shows its own picture, or none yet, and is on its own side.</summary>
    static void ShouldSayItsOwn(Session s, string because)
    {
        var view = s.View.WindowBounds().Box;
        float bottom = float.NaN;
        foreach (var (message, row, box) in s.Showing())
        {
            string words = string.Join("\n", row.Below().Prepend(row).Select(static n => n.Name));
            words.Should().Contain(message.Words, because).And.Contain(message.At.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), because);
            var picture = row.Below().FirstOrDefault(static n => n.Role == Role.Image);
            (picture is null || message.Picture is not null).Should().BeTrue($"{because}: message {message.Id} has no picture");
            if (picture is not null)
            {
                picture.Name.Should().Be(message.Picture!.Shows, because);
            }

            int at = message.Id - s.Open.Messages.Peek()[0].Id;
            words.Contains(message.From, StringComparison.Ordinal).Should().Be(message.From != Channel16App.Me && s.Open.StartsTurn(at), $"{because}: message {message.Id} is by {message.From}");
            words.Contains(message.At.ToString("dddd d MMMM", System.Globalization.CultureInfo.CurrentCulture), StringComparison.Ordinal).Should().Be(s.Open.StartsDay(at), $"{because}: message {message.Id}");
            if (!float.IsNaN(bottom))
            {
                box.Y.Should().BeApproximately(bottom, 0.1f, because);
            }

            bottom = box.Bottom;
        }

        s.Showing()[0].Box.Y.Should().BeLessThanOrEqualTo(view.Y + 12, $"{because}: the view is filled from its top");
    }

    [Fact]
    public void Scrolling_up_through_all_of_it_never_moves_what_is_on_screen_by_more_than_the_scroll() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Left.Should().BeApproximately(0, 0.1f);
        var random = new Random(3);
        for (int step = 0; step < 160; step++)
        {
            var kept = s.Showing()[^1];
            float before = kept.Box.Y, offset = s.View.ScrollOffset.Y;
            int by = random.Next(20, 320);
            s.Wheel(-by);
            if (offset > by)
            {
                Where(kept.Message).Should().BeApproximately(before + by, 0.6f, $"step {step}: message {kept.Message.Id}, by {by}");
            }

            while (s.Radio.Waits > 0)
            {
                var top = s.Showing()[0];
                s.Radio.Answer(random.Next(s.Radio.Waits));
                s.Land();
                var now = s.Showing();
                int at = now.FindIndex(x => x.Message.Id == top.Message.Id);
                at.Should().BeGreaterThanOrEqualTo(0, $"step {step}: message {top.Message.Id} was the first on screen");
            }

            ShouldSayItsOwn(s, $"step {step}");
        }

        s.Open.Messages.Peek().Should().HaveCountGreaterThan(200);
        s.Open.Messages.Peek().Select(static m => m.Id).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();

        float Where(Message message) => s.App.Messages.OffsetOf(message.Id - s.Open.Messages.Peek()[0].Id) - s.View.ScrollOffset.Y + s.View.WindowBounds().Box.Y + 8;
    });

    [Fact]
    public void What_is_read_stays_where_it_is_as_earlier_messages_and_pictures_come() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        for (int i = 0; i < 40 && s.Radio.Asked == 0; i++)
        {
            s.Wheel(-200);
        }

        s.Radio.Asked.Should().Be(1, "the first messages are near, so those before them are asked for");
        s.View.ScrollOffset.Y.Should().BeGreaterThan(0);
        while (s.Radio.Waits > 0)
        {
            var before = Reading();
            s.Radio.Answer(0);
            s.Land();
            var now = Reading();
            before.Keys.Should().Contain(key => now.ContainsKey(key));
            var (key, at) = before.First(x => now.ContainsKey(x.Key));
            now[key].Should().BeApproximately(at, 0.6f, $"{key} was the first thing read");
        }

        s.Open.Messages.Peek().Should().HaveCountGreaterThan(40);

        Dictionary<(int Message, string Words), float> Reading()
        {
            var view = s.View.WindowBounds().Box;
            var all = new Dictionary<(int, string), float>();
            foreach (var (message, row, _) in s.Showing())
            {
                Add(row.Node);
                void Add(Node node)
                {
                    if (node.Style.Hidden)
                    {
                        return;
                    }

                    if (!node.FirstChild.IsAlive && $"{node}" is var words && words.StartsWith("text", StringComparison.Ordinal) && node.WindowBounds().Box is var box && box.Y >= view.Y && box.Bottom < view.Bottom)
                    {
                        all.TryAdd((message.Id, words), box.Y);
                    }

                    for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
                    {
                        Add(child);
                    }
                }
            }

            return all;
        }
    });

    [Fact]
    public void The_end_stays_in_view_through_messages_pictures_a_notice_a_tall_draft_and_a_narrower_window() => TestWindow.Run(() =>
    {
        using var s = new Session(radio: new Waiting { Pictured = static id => id > 2395 });
        Ends("it opened");
        while (s.Radio.Waits > 0)
        {
            s.Radio.Answer(0);
            s.Land();
            Ends("a picture came");
        }

        s.App.Hear(s.Open, "Silver Wake", "Passing the breakwater.");
        s.W.Draw();
        Ends("a message came");
        s.Open.Writing.Value = "Silver Wake";
        s.W.Draw();
        Ends("someone is writing");
        s.W.Get(Role.TextArea, "Message").Node.Focus();
        s.Open.Draft.Value = "one\ntwo\nthree\nfour";
        s.W.Draw();
        s.W.Get(Role.TextArea, "Message").Bounds.Height.Should().BeGreaterThan(70, "the field grows with what is in it");
        Ends("the draft is four lines");
        for (int width = 980; width >= 340; width -= 40)
        {
            s.W.Resize(new Size(width, 720));
            Ends($"the window is {width} wide");
        }

        void Ends(string because) => s.Left.Should().BeApproximately(0, 0.6f, because);
    });

    [Fact]
    public void Messages_that_come_while_reading_back_are_counted_and_a_press_goes_to_them() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        s.Wheel(-700);
        var read = s.Showing()[1];
        s.App.Hear(s.Open, "Silver Wake", "Passing the breakwater.");
        s.App.Hear(s.Open, "Quiet Heron", "Copied.");
        s.W.Draw();
        (s.Showing()[1].Message, s.Showing()[1].Box).Should().Be((read.Message, read.Box));
        s.W.Click(s.W.Get(Role.Button, "2 new messages"));
        s.W.Advance(TimeSpan.FromSeconds(1)).Draw();
        s.Left.Should().BeApproximately(0, 0.6f);
        s.Showing()[^1].Message.Words.Should().Be("Copied.");
        s.W.QueryAll(Role.Button).Should().NotContain(static b => b.Name.Contains("new message"));
        s.Open.Unseen.Should().Be(0);

        s.App.Hear(s.App.Channels[1], "Harbour Control", "Berth 3 is free.");
        s.W.Draw();
        s.App.Channels[1].Unseen.Should().Be(1);
        s.W.Get(Role.Option, "Channel 9, Harbour office, 1 new");
    });

    [Fact]
    public void A_message_is_said_once_when_it_comes_and_scrolling_says_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        s.Said.Clear();
        s.App.Hear(s.Open, "Silver Wake", "Passing the breakwater.");
        s.Land();
        s.Said.Should().Equal("Silver Wake: Passing the breakwater.");
        s.App.Hear(s.App.Channels[2], "Quiet Heron", "Copied.");
        s.Land();
        for (int i = 0; i < 30; i++)
        {
            s.Wheel(i < 15 ? -300 : 300);
            s.Answer();
        }

        s.Said.Where(static w => w != "Fetching earlier messages").Should().HaveCount(1, "rows that show another message are not news");
    });

    [Fact]
    public void Enter_sends_and_shift_enter_does_not_and_neither_does_enter_while_composing() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        var field = s.W.Get(Role.TextArea, "Message").Node;
        field.Focus();
        s.W.Get(Role.Button, "Send").Node.IsDisabled.Should().BeTrue();
        s.W.Key(Key.Enter);
        s.Open.Messages.Peek().Should().HaveCount(40, "there was nothing to send");
        s.W.Type("On our way").Key(Key.Enter, Modifiers.Shift).Type("to the bar");
        s.Open.Draft.Peek().Should().Be("On our way\nto the bar");
        s.Wheel(-900);
        s.W.Key(Key.Enter);
        s.W.Draw();
        s.Open.Messages.Peek()[^1].Should().Match<Message>(static m => m.Words == "On our way\nto the bar" && m.From == Channel16App.Me);
        s.Open.Draft.Peek().Should().BeEmpty();
        field.IsFocused.Should().BeTrue();
        s.Left.Should().BeApproximately(0, 0.6f, "what you send is shown");
        s.Said.Should().NotContain(static w => w.Contains("On our way"));

        s.W.Window.Dispatch(new CompositionEvent("みなと", 3, 0));
        s.W.Key(Key.Enter);
        s.Open.Messages.Peek().Should().HaveCount(41, "the Enter was for the input method");
        s.W.Window.Dispatch(new CompositionEvent("", 0, 0));
        s.W.Type("港").Key(Key.Enter);
        s.Open.Messages.Peek()[^1].Words.Should().Be("港");
    });

    [Fact]
    public void Each_channel_keeps_its_draft_and_opens_at_its_end() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        s.W.Get(Role.TextArea, "Message").Node.Focus();
        s.W.Type("Half a thought");
        s.Wheel(-900);
        s.W.Click(s.W.Get(Role.Option, "Channel 80", exact: false));
        s.Answer();
        s.Open.Station.Name.Should().Be("Channel 80");
        s.Open.Messages.Peek().Should().HaveCount(3);
        ShouldSayItsOwn(s, "a channel with three messages");
        s.View.ScrollOffset.Y.Should().Be(0);
        s.W.Get(Role.TextArea, "Message").Value.Should().BeNullOrEmpty();
        s.W.Click(s.W.Get(Role.Option, "Channel 16", exact: false));
        s.Answer();
        s.W.Get(Role.TextArea, "Message").Value.Should().Be("Half a thought");
        s.Left.Should().BeApproximately(0, 0.6f);
    });

    [Fact]
    public void A_mark_stays_with_its_message_as_rows_are_used_again() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Answer();
        var marked = new HashSet<int>();
        for (int i = 0; i < 12; i++)
        {
            s.Wheel(-260);
            s.Answer();
            var mark = s.Showing().Select(static x => (x.Message, Button: x.Row.Below().FirstOrDefault(static n => n.Role == Role.Button)))
                .FirstOrDefault(x => x.Button is { } b && !marked.Contains(x.Message.Id) && b.Bounds.Y > 120 && b.Bounds.Bottom < 600);
            if (mark.Button is not null)
            {
                s.W.Click(mark.Button);
                (s.Open.Understood[mark.Message], mark.Message.Id).Should().Be((true, mark.Message.Id));
                marked.Add(mark.Message.Id);
            }
        }

        marked.Should().HaveCountGreaterThan(5);
        for (int i = 0; i < 14; i++)
        {
            foreach (var (message, row, _) in s.Showing())
            {
                if (row.Below().FirstOrDefault(static n => n.Role == Role.Button) is { } button)
                {
                    ((button.States & AccessStates.Checked) != 0).Should().Be(marked.Contains(message.Id), $"message {message.Id}");
                }
            }

            s.Wheel(260);
        }
    });

    [Fact]
    public void A_radio_that_does_not_answer_says_so_and_leaves_the_rest_alone() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Radio.Fails = true;
        s.Answer();
        s.Wheel(-3000);
        s.Answer();
        s.Wheel(200);
        ShouldSayItsOwn(s, "nothing came");
        s.Open.Messages.Peek().Should().HaveCount(40);
        s.W.Get(Role.Button, "Fetch earlier messages");
        s.Radio.Fails = false;
        s.W.Click(s.W.Get(Role.Button, "Fetch earlier messages"));
        s.Answer();
        s.Open.Messages.Peek().Should().HaveCountGreaterThan(40);
        s.W.Query(Role.Button, "Fetch earlier messages").Should().BeNull();
    });

    public static TheoryData<string, int> Mirrored()
    {
        var data = new TheoryData<string, int>();
        foreach (string look in Looks)
        {
            data.Add(look, 980);
            data.Add(look, 390);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Mirrored))]
    public void Right_to_left_it_is_its_own_mirror_image(string look, int width) => TestWindow.Run(() =>
    {
        List<(string, Bounds)> Standing(TextDirection direction)
        {
            using var s = new Session(look, new Size(width, 720), direction);
            s.Answer().Wheel(-400);
            s.Answer();
            return s.Boxes();
        }

        Standing(TextDirection.RightToLeft).ShouldMirror(Standing(TextDirection.LeftToRight), width, $"{look} at {width}");
    });

    [Theory]
    [MemberData(nameof(Mirrored))]
    public void Every_control_has_a_name_and_room_to_be_pressed(string look, int width) => TestWindow.Run(() =>
    {
        using var s = new Session(look, new Size(width, 720));
        s.Answer();
        s.W.Controls(atLeast: 6).ShouldHaveRoom();
        s.W.ShouldFitLargeText(look);
    });

    [Theory]
    [MemberData(nameof(Mirrored))]
    public void Text_stands_out_in_every_look(string look, int width)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var s = new Session(look, new Size(width, 720), scale: 2, radio: new Waiting { Pictured = static _ => false });
            s.Answer();
            s.Open.Writing.Value = "Silver Wake";
            s.W.ShouldStandOut(gpu);
            s.Wheel(-700);
            s.App.Hear(s.Open, "Silver Wake", "Copied.");
            s.App.Hear(s.App.Channels[1], "Silver Wake", "Copied.");
            s.Open.Draft.Value = "Half a thought";
            s.W.Draw().Advance(TimeSpan.FromSeconds(2)).ShouldStandOut(gpu);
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
            static Picture Shown(string first, string? then)
            {
                using var s = new Session(first);
                s.Answer();
                if (then is not null)
                {
                    s.W.Advance(TimeSpan.FromMilliseconds(30));
                    s.App.Treatment.Value = Look(then);
                    s.W.Draw();
                    s.Answer();
                }

                s.W.Advance(TimeSpan.FromSeconds(4));
                return s.W.Picture();
            }

            foreach (var (from, to) in new[] { (Looks[0], Looks[1]), (Looks[1], Looks[0]) })
            {
                var difference = Shown(from, to).DifferenceFrom(Shown(to, null));
                difference.Pixels.Should().Be(0, $"the window was {from} and is now {to}; what differs is at {difference.Where}, by {difference.Largest}");
            }
        });
    }

    [Fact]
    public void With_less_motion_nothing_moves() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var s = new Session();
        s.Answer();
        Action[] acts =
        [
            () => s.W.Wheel(s.View, -700),
            () => s.App.Hear(s.Open, "Silver Wake", "Passing the breakwater."),
            () => s.W.Click(s.W.Get(Role.Button, "1 new message")),
            () => s.W.Key(Key.PageUp),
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
    public void Through_every_width_and_back_what_is_read_and_what_is_written_stay() => TestWindow.Run(() =>
    {
        using var s = new Session(radio: new Waiting { Pictured = static _ => false });
        s.Answer();
        var field = s.W.Get(Role.TextArea, "Message").Node;
        field.Focus();
        s.W.Type("Half a thought").Key(Key.Left, Modifiers.Shift);
        s.Wheel(-1400);
        s.Answer();
        var read = s.Showing()[0];
        var widths = Enumerable.Range(0, 86).Select(static i => 1400 - i * 12).ToArray();
        foreach (int width in widths.Concat(widths.Reverse()))
        {
            s.W.Resize(new Size(width, 720));
            s.W.Window.CheckInvariants();
            field.IsFocused.Should().BeTrue($"the window is {width} wide");
            field.Selection.Should().Be((14, 13));
            s.Showing()[0].Message.Id.Should().Be(read.Message.Id, $"the window is {width} wide");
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
        using var s = new Session(radio: new Waiting { Pictured = static _ => false });
        s.Answer();
        var window = s.W.Window;
        var middle = s.View.WindowBounds().Box is var b ? new Point(b.X + b.Width / 2, b.Y + b.Height / 2) : default;
        Steady("scrolling", i => window.Dispatch(new ScrollWheelEvent(middle, new Point(0, i % 40 < 20 ? 24 : -24), Precise: true)));
        var open = s.Open;
        Steady("someone starting and stopping to write", i => open.Writing.Value = i % 2 == 0 ? null : "Silver Wake");
        Steady("the window crossing the width where the channels leave", i => s.W.Resize(new Size(600 + i % 2 * 120, 720)));
        Steady("switching the look", i => s.App.Treatment.Value = Treatments.All[i % 2]);

        void Steady(string what, Action<int> act) => s.W.Invoking(w => w.CheckAllocations(act, steps: 200)).Should().NotThrow(what);
    });
}
