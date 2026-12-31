using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

using AwesomeAssertions;

using Iodine.CSUI.Flotilla;
using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>Flotilla as a person uses it: its window on a small made-up world, checked against what the world says.</summary>
public sealed class FlotillaTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly TimeSpan s_longest = TimeSpan.FromSeconds(30);

    sealed class Fixture : IDisposable
    {
        readonly NearLink _link;

        public Fixture(int height = 800, int width = 1320)
        {
            Look.UseThemes();
            World = new World(3, WorldSize.Small);
            Fleet = new Fleet();
            Fleet.Link = _link = new NearLink(new Inbox(Dispatcher.Current, Fleet.Take), World, 3);
            Shell = new Shell(Fleet);
            W = TestWindow.Attach(host => SignalWindow.Mount(host, Shell.Build), new Size(width, height));
            Until(() => Open?.Log is { } log && UI.Untrack(() => log.At(log.Count - 1)) is not null);
        }

        public World World { get; }

        public TestWindow W { get; }

        public Fleet Fleet { get; }

        public Shell Shell { get; }

        public Harbor Harbor => _link.Harbor;

        public ChannelState? Open => UI.Untrack(() => Fleet.Open);

        /// <summary>Draws until something holds: pictures are made and read on other threads.</summary>
        public void Until(Func<bool> holds)
        {
            var waiting = Stopwatch.StartNew();
            do
            {
                waiting.Elapsed.Should().BeLessThan(s_longest);
                Thread.Sleep(1);
                Dispatcher.Current.RunDue();
                W.Draw();
            }
            while (!holds());
            W.Draw();
        }

        /// <summary>Makes some things happen on the server, and shows them.</summary>
        public void Storm(int happenings)
        {
            Harbor.Take(new(RequestKind.Storm, happenings * 10));
            Harbor.Pass(TimeSpan.FromSeconds(0.1));
            Harbor.Take(new(RequestKind.Storm, 0));
            Dispatcher.Current.RunDue();
            W.Draw();
        }

        public Message Last(ChannelState channel) => UI.Untrack(() => channel.Log!.At(channel.Log.Count - 1))!;

        public AccessNode Row(Message message) =>
            W.QueryAll(Role.ListItem).Last(n => Words(n).Contains(message.Words, StringComparison.Ordinal));

        public static string Words(AccessNode node) => string.Join(' ', node.Children.Select(Words).Prepend(node.Name));

        public void Dispose()
        {
            Fleet.Call.Leave();
            W.Dispose();
        }
    }

    static void Run(Action<Fixture> test) => TestWindow.Run(() =>
    {
        using var s = new Fixture();
        test(s);
    });

    static Event ThereAndBack(Event happened)
    {
        var parcel = new Parcel();
        Codec.Write(parcel.To, happened, 77);
        using var from = new BinaryReader(new MemoryStream(parcel.Written.ToArray()));
        var back = Codec.ReadEvent(from);
        from.BaseStream.Position.Should().Be(from.BaseStream.Length);
        return back;
    }

    [Theory]
    [InlineData("Sec-WebSocket-Key: a2V5|X-Flotilla-Word: right", true)]
    [InlineData("sec-websocket-key: a2V5|x-flotilla-word: right", true)]
    [InlineData("Sec-WebSocket-Key: a2V5", false)]
    [InlineData("Sec-WebSocket-Key: a2V5|X-Flotilla-Word: wrong", false)]
    [InlineData("Sec-WebSocket-Key: a2V5|X-Flotilla-Word:", false)]
    [InlineData("Sec-WebSocket-Key: a2V5|X-Flotilla-Word: right|Origin: https://example.com", false)]
    [InlineData("X-Flotilla-Word: right", false)]
    public async Task Its_server_answers_only_the_app_that_started_it(string headers, bool answers)
    {
        byte[] asked = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n" + headers.Replace("|", "\r\n", StringComparison.Ordinal) + "\r\n\r\n");
        using var stream = new MemoryStream();
        stream.Write(asked);
        stream.Position = 0;
        using var socket = await Serve.Shake(stream, "right");
        (socket is not null).Should().Be(answers);
        Encoding.ASCII.GetString(stream.ToArray()[asked.Length..]).StartsWith("HTTP/1.1 101", StringComparison.Ordinal).Should().Be(answers);
    }

    [Fact]
    public void Everything_the_server_says_comes_over_the_wire_as_it_was()
    {
        var world = new World(3, WorldSize.Small);
        var said = new List<Event>();
        var harbor = new Harbor(world, said.Add, 3);
        harbor.Welcome();
        harbor.Take(new(RequestKind.LookAt, 0));
        harbor.Take(new(RequestKind.Page, 0, 3));
        harbor.Take(new(RequestKind.Members, 1));
        harbor.Take(new(RequestKind.Say, 0, Words: "Ahoy"));
        harbor.Take(new(RequestKind.Storm, 5000));
        harbor.Pass(TimeSpan.FromSeconds(0.1));

        said.Select(static e => e.GetType()).Distinct().Should().HaveCount(9);
        foreach (var e in said)
        {
            var back = ThereAndBack(e);
            back.Should().BeEquivalentTo(e, static how => how.PreferringRuntimeMemberTypes().Excluding(static m => m.Path == "Sent"));
            back.Sent.Should().Be(back is Welcomed or PageCame or MembersCame ? 0 : 77);
        }
    }

    [Theory]
    [InlineData((int)MediaKind.Avatar, 5, 1), InlineData((int)MediaKind.Emoji, 4, 1), InlineData((int)MediaKind.Emoji, 5, 2)]
    [InlineData((int)MediaKind.Sticker, 2, 2), InlineData((int)MediaKind.Gif, 1, 2), InlineData((int)MediaKind.Photo, 1, 1)]
    public void A_picture_the_server_makes_is_read_with_all_its_frames(int kind, int number, int frames)
    {
        var image = ImageData.Decode(new Artist().Draw(new Media((MediaKind)kind, number)));
        (image.Animation?.FrameCount ?? 1).Should().BeGreaterThanOrEqualTo(frames);
        (image.Animation is null).Should().Be(frames == 1);
        image.Pixels.Span.IndexOfAnyExcept((byte)0).Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void The_people_are_in_order_in_their_groups_however_they_come_and_go() => TestWindow.Run(() =>
    {
        var random = new Random(5);
        Member[] members = [.. Enumerable.Range(0, 700).Select(i => new Member(i, "P" + i, (Attendance)random.Next(4), i % 9 == 0))];
        var roster = new Roster(members.Length);
        roster.Add(300, members[300..]);
        roster.Count.Should().Be(0, "what comes first isn't here");
        roster.Add(0, members[..300]);
        roster.Add(0, members[..300]);
        roster.IsWhole.Should().BeFalse();
        roster.Add(300, members[300..]);
        roster.IsWhole.Should().BeTrue();

        for (int round = 0; round < 40; round++)
        {
            for (int i = 0; i < 25; i++)
            {
                int place = random.Next(members.Length);
                members[place] = members[place] with { Presence = (Attendance)random.Next(4) };
                roster.Set(place, members[place].Presence);
            }

            var expected = new List<RosterLine>();
            foreach (var (kind, of) in new (LineKind, Func<Member, bool>)[]
            {
                (LineKind.Crew, static m => m.Presence != Attendance.Offline && m.Crew),
                (LineKind.Here, static m => m.Presence != Attendance.Offline && !m.Crew),
                (LineKind.Gone, static m => m.Presence == Attendance.Offline),
            })
            {
                int[] places = [.. Enumerable.Range(0, members.Length).Where(i => of(members[i]))];
                if (places.Length > 0)
                {
                    expected.Add(new(roster, kind, places.Length));
                    expected.AddRange(places.Select(p => new RosterLine(roster, LineKind.Person, p)));
                }
            }

            roster.Should().Equal(expected);
        }
    });

    [Fact]
    public void The_window_opens_on_the_last_messages_of_the_first_channel() => Run(static s =>
    {
        s.Open!.Shape.Id.Should().Be(0);
        s.Open.Log!.Count.Should().Be(3_000);
        var last = s.Last(s.Open);
        last.Words.Should().Be(s.World.Message(0, 2_999, default).Words);
        s.Row(last).Should().NotBeNull();
        s.W.Get(Role.List, "People").Should().NotBeNull();
        s.W.GetByText(s.World.Community(0)).Should().NotBeNull();
    });

    [Fact]
    public void Going_from_community_to_community_shows_each_ones_messages_and_people() => Run(static s =>
    {
        int[] moreThanAreKeptAndBack = [1, 8, 17, 24, 9, 0, 16, 2];
        foreach (int id in moreThanAreKeptAndBack)
        {
            var channel = s.Fleet.ChannelOf(id);
            s.Fleet.LookAt(channel);
            s.W.Draw();
            s.Until(() => UI.Untrack(() => channel.Log!.At(channel.Log.Count - 1)) is not null);
            s.Row(s.Last(channel)).Should().NotBeNull();
            channel.Community.People!.IsWhole.Should().BeTrue();
            channel.Community.People.Count.Should().BeGreaterThan(s.World.MembersOf(s.World.CommunityOf(id)));
        }

        UI.Untrack(() => s.Fleet.Communities).Count(static c => c.People is not null).Should().BeLessThanOrEqualTo(4);
    });

    [Fact]
    public void What_is_written_is_said_with_return_and_a_reaction_goes_on_and_off() => Run(static s =>
    {
        int count = s.Open!.Log!.Count;
        s.W.Click(s.Shell.Talk.Field);
        s.W.Type("Lines away");
        s.W.Key("enter");
        s.Until(() => s.Open.Log.Count == count + 1);
        var last = s.Last(s.Open);
        (last.Words, last.By).Should().Be(("Lines away", Harbor.Me));
        s.Row(last).Should().NotBeNull();
        s.Shell.Talk.Draft.Value.Should().BeEmpty();

        s.Fleet.React(new Spot(s.Open.Log, count), 3);
        s.Until(() => s.Last(s.Open).Reactions.Length == 1);
        s.Last(s.Open).Reactions[0].Should().Be(new Reaction(3, 1, true));
        s.W.Get(Role.Button, s.Fleet.EmojiName(3), exact: false).Should().NotBeNull();
        s.Fleet.React(new Spot(s.Open.Log, count), 3);
        s.Until(() => s.Last(s.Open).Reactions.Length == 0);
    });

    [Fact]
    public void A_message_of_more_stretches_than_a_row_has_shows_all_of_its_words() => Run(static s =>
    {
        var wordsAndEmojiByTurns = new List<Piece>();
        string words = "";
        for (int i = 0; i < 20; i++)
        {
            string what = i % 2 == 0 ? "w" + i + " " : s.Fleet.EmojiName(i) + " ";
            wordsAndEmojiByTurns.Add(new Piece(i % 2 == 0 ? PieceKind.Words : PieceKind.Emoji, words.Length, what.Length, i));
            words += what;
        }

        var log = s.Open!.Log!;
        log.Add(new Message(log.Count, 1, "Someone", DateTime.UtcNow, words, [.. wordsAndEmojiByTurns], null, []));
        s.W.Draw();
        string shown = Fixture.Words(s.W.QueryAll(Role.ListItem).Last(static n => Fixture.Words(n).Contains("w0 ", StringComparison.Ordinal)));
        for (int i = 0; i < 20; i += 2)
        {
            shown.Should().Contain("w" + i + " ");
        }
    });

    [Theory]
    [InlineData(760)]
    [InlineData(1000)]
    [InlineData(1320)]
    public void The_engines_figures_and_rates_all_show_at_any_width(int width) => TestWindow.Run(() =>
    {
        using var s = new Fixture(480, width);
        var strip = s.W.Get(Role.Region, "Engine").Node;
        foreach (var shown in new[] { "Frame, middle", "Missed, ours", "Event to screen", "Allocated", "Memory" }.Select(name => s.W.GetByText(name)).Concat([s.W.Get(Role.RadioButton, "None"), s.W.Get(Role.RadioButton, "5,000")]))
        {
            var node = shown.Node;
            var (at, size, edge) = (node.WindowPosition, node.Layout, strip.WindowPosition);
            (at.X + size.Width).Should().BeLessThanOrEqualTo(width, shown.Name);
            (at.Y + size.Height).Should().BeLessThanOrEqualTo(480, shown.Name);
            at.Y.Should().BeGreaterThanOrEqualTo(edge.Y, shown.Name);
        }
    });

    [Theory]
    [InlineData(ThemeMode.Light)]
    [InlineData(ThemeMode.Dark)]
    public void Everything_stands_out_in_both_themes(ThemeMode mode) => Run(s =>
    {
        var asked = Themes.Mode;
        try
        {
            Themes.Mode = mode;
            s.Fleet.Call.Join(s.Open!.Community.Channels.First(static c => c.Shape.Voice));
            s.W.Advance(TimeSpan.FromSeconds(1)).ShouldStandOut(gpu);
        }
        finally
        {
            Themes.Mode = asked;
        }
    });

    [Theory]
    [InlineData(760)]
    [InlineData(1320)]
    public void Everything_fits_for_a_person_who_asks_for_large_text(int width) => TestWindow.Run(() =>
    {
        using var s = new Fixture(860, width);
        s.W.ShouldFitLargeText($"the chat at {width}");
    });

    [Fact]
    public void A_storm_shows_all_of_what_was_said_and_counts_what_was_said_elsewhere() => Run(static s =>
    {
        int before = s.Open!.Log!.Count, unread = s.World.Shapes().SelectMany(static c => c.Channels).Sum(static c => c.Unread);
        int mentions = UI.Untrack(() => s.Fleet.Communities).Sum(static c => c.Mentions.Peek());
        for (int i = 0; i < 30; i++)
        {
            s.Storm(100);
        }

        int said = s.Open.Log.Count - before;
        said.Should().BeInRange(20, 120);
        s.Row(s.Last(s.Open)).Should().NotBeNull();
        var channels = UI.Untrack(() => s.Fleet.Communities).SelectMany(static c => c.Channels).ToList();
        channels.Sum(static c => c.Unread.Peek()).Should().BeGreaterThan(unread + 100);
        UI.Untrack(() => s.Fleet.Communities).Sum(static c => c.Mentions.Peek()).Should().BeGreaterThan(mentions);
        foreach (var community in UI.Untrack(() => s.Fleet.Communities))
        {
            community.Unread.Peek().Should().Be(community.Channels.Count(static c => c.Unread.Peek() > 0));
        }

        s.W.Snapshot().Should().NotContain("\uFFFD");
    });

    [Fact]
    public void Its_meter_counts_what_a_thread_works_and_not_what_it_waits()
    {
        long before = Meter.Worked;
        Thread.Sleep(200);
        double waited = (Meter.Worked - before) / 1e6;
        waited.Should().BeInRange(0, 10, "of 200 ms asleep");

        double most = 0;
        long began = Stopwatch.GetTimestamp();
        for (int i = 0; i < 60 || (most < 0.8 && Stopwatch.GetElapsedTime(began) < TimeSpan.FromSeconds(10)); i++)
        {
            long from = Stopwatch.GetTimestamp();
            before = Meter.Worked;
            while (Stopwatch.GetElapsedTime(from).TotalMilliseconds < 5)
            {
            }

            double worked = (Meter.Worked - before) / 1e6;
            most = Math.Max(most, worked / Stopwatch.GetElapsedTime(from).TotalMilliseconds);
        }

        most.Should().BeInRange(0.8, 1.1, "of the time it spins, where nothing else takes the processor");
    }

    [Fact]
    public void A_call_shows_whoever_is_in_it_and_leaving_it_stops_its_pictures() => Run(static s =>
    {
        var call = s.Open!.Community.Channels.First(static c => c.Shape.Voice);
        s.W.Click(s.W.Get(Role.Button, "Join the call in " + call.Shape.Name));
        s.Until(() => s.Fleet.Call.In == call && s.Fleet.Call.Cameras.All(static x => x.FramesWritten > 0));
        s.W.QueryAll(Role.Group).Count(n => call.People.Any(p => n.Name.StartsWith(p.Name, StringComparison.Ordinal))).Should().BeGreaterThanOrEqualTo(Math.Min(9, call.People.Length));

        s.W.Click(s.W.Get(Role.Button, "Leave the call in " + call.Shape.Name));
        s.Until(() => UI.Untrack(() => s.Fleet.Call.In) is null);
        s.W.QueryAll(Role.Group).Should().NotContain(n => call.People.Any(p => n.Name.StartsWith(p.Name, StringComparison.Ordinal)));
    });

    [Fact]
    public void A_call_that_is_over_leaves_none_of_its_pictures_behind() => Run(static s =>
    {
        var cameras = JoinAndLeave(s);
        s.Until(() =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return !cameras.IsAlive;
        });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference JoinAndLeave(Fixture s)
    {
        s.Fleet.Call.Join(s.Open!.Community.Channels.First(static c => c.Shape.Voice));
        var cameras = new WeakReference(s.Fleet.Call.Cameras[0]);
        s.Until(() => ((ImageStream)cameras.Target!).FramesWritten > 0);
        s.Fleet.Call.Leave();
        s.W.Draw();
        return cameras;
    }

    /// <summary>What the app allocates on the UI thread, frames included.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        const int UpAndDown = 200;

        [Fact]
        public void Reading_what_a_thread_worked_allocates_nothing()
        {
            long worked = Meter.Worked, before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000; i++)
            {
                worked = Math.Max(worked, Meter.Worked);
            }

            (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
            worked.Should().BePositive();
        }

        [Fact]
        public void Scrolling_messages_already_here_allocates_nothing() => Run(static s =>
        {
            Node view = s.Shell.Talk.List;
            void Step(int i) => s.W.Wheel(view, i % UpAndDown < UpAndDown / 2 ? 40 : -40);
            for (int i = 0; i < UpAndDown; i++)
            {
                Step(i);
                s.Until(static () => true);
            }

            s.Until(() => s.Fleet.Pictures.Awaited == 0);
            int clean = 0;
            for (int passes = 0; clean < 5; passes++)
            {
                passes.Should().BeLessThan(80, "each row grows once, when it first gets one of the longest messages");
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < UpAndDown; i++)
                {
                    Step(i);
                }

                clean = GC.GetAllocatedBytesForCurrentThread() == before ? clean + 1 : 0;
            }

            s.W.CheckAllocations(Step, steps: 4 * UpAndDown);
        });
    }
}
