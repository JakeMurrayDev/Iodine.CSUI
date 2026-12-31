using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

using C = Iodine.CSUI.Components;

namespace Iodine.CSUI.Tests;

/// <summary>What Android is told of a window, as the app's thread writes it and Android's main thread keeps it.</summary>
public class AndroidAccessTests
{
    static readonly Size Window = new(400, 400);

    /// <summary>Android's side of a window: what it holds after each update, and what changed that it is told of.</summary>
    sealed class Phone
    {
        readonly TestWindow _w;
        public readonly AccessMirror Mirror = new();
        public List<AccessChange> Changes = [];
        public AccessNews News = null!;
        public string Update = "";

        public Phone(TestWindow w)
        {
            _w = w;
            w.Draw();
            Take(true);
        }

        public void Take(bool full = false)
        {
            _w.Draw();
            (News, Update) = _w.Window.AccessKitNews(full);
            Changes = Mirror.Apply(News);
        }

        public ulong Id(Node node) => SignalWindow.AccessKitId(node, _w.Tree.Root.Node);

        public AccessFacts this[Role role, string name] => Mirror.Find(Id(_w.Get(role, name).Node))!;

        public AccessFacts this[Node node] => Mirror.Find(Id(node))!;

        public ulong Under(float x, float y) => Mirror.Under(new Point(x, y));
    }

    static void Run(Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(PlatformKind.Android);
        test();
    });

    [Fact]
    public void A_view_that_can_scroll_is_told_of_before_it_does_and_offers_the_ways_that_are_left() => Run(() =>
    {
        Node view = default;
        using var w = new TestWindow(() => view = Div().SizeFull().OverflowYScroll().FlexCol().Children([.. Enumerable.Range(0, 20).Select(i => Div().H(50).FlexNone().Child(Text("Row " + i)))]), Window, 1);
        var phone = new Phone(w);
        var facts = phone.Mirror.Find(WindowAccessibility.RootId) is { Scroll: not null } root ? root : phone[view];
        facts.Scroll.Should().Be(new AccessScroll(0, 0, 0, 600, false));
        phone.Mirror.Offered(facts).Should().Equal(AndroidActions.ScrollDown);
        phone.Mirror.Ask(facts, AndroidActions.ScrollForward)!.Value.Action.Should().Be(AccessKit.ActionScrollDown);
        phone.Mirror.Ask(facts, AndroidActions.ScrollBackward).Should().BeNull("there is nothing above");
        phone.Update.Should().Contain("scroll_y: 0").And.Contain("scroll_y_max: 600");

        w.Wheel(new Point(200, 200), 600);
        phone.Take();
        facts = phone.Mirror.Find(facts.Id)!;
        facts.Scroll!.Value.Y.Should().Be(600);
        phone.Mirror.Offered(facts).Should().Equal(AndroidActions.ScrollUp);
        phone.Mirror.Ask(facts, AndroidActions.ScrollForward).Should().BeNull("there is nothing below");
    });

    [Fact]
    public void What_is_scrolled_away_is_there_and_does_not_show() => Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().W(400).H(100).OverflowYScroll().FlexCol().Label("List").Children(
            [.. Enumerable.Range(0, 10).Select(i => Div().H(40).FlexNone().Role(Role.Button).Label("Row " + i))])), Window, 2);
        var phone = new Phone(w);
        phone.Mirror.Shown(phone[Role.Button, "Row 0"].Id).Should().Be(new Bounds(0, 0, 800, 80));
        phone.Mirror.Shown(phone[Role.Button, "Row 2"].Id).Should().Be(new Bounds(0, 160, 800, 40), "the view cuts it");
        phone.Mirror.Shown(phone[Role.Button, "Row 5"].Id).IsEmpty.Should().BeTrue();
        phone.Mirror.BoundsOf(phone[Role.Button, "Row 5"].Id).Should().Be(new Bounds(0, 400, 800, 80));
        phone.Mirror.Offered(phone[Role.Button, "Row 0"]).Should().BeEmpty();
        phone.Mirror.Offered(phone[Role.Button, "Row 2"]).Should().Equal(AndroidActions.ShowOnScreen);
        phone.Mirror.Offered(phone[Role.Button, "Row 5"]).Should().Equal(AndroidActions.ShowOnScreen);
        phone.Under(100, 100).Should().Be(phone[Role.Button, "Row 1"].Id);
        phone.Under(100, 500).Should().Be(WindowAccessibility.RootId, "row 6 isn't drawn there");
    });

    [Fact]
    public void A_finger_finds_a_bar_before_what_goes_under_it() => Run(() =>
    {
        Node bar = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().SizeFull().OverflowYScroll().FlexCol().Children(
                bar = Div().Sticky(top: 0).H(40).FlexNone().Role(Role.Toolbar).Label("Bar").Child(Div().W(40).H(40).Role(Role.Button).Label("Add")),
                Div().H(2000).FlexNone().Role(Role.Button).Label("Page"))), Window, 1);
        var phone = new Phone(w);
        phone[bar].Over.Should().NotBeNull();
        w.Wheel(new Point(200, 200), 300);
        phone.Take();
        phone.Under(10, 10).Should().Be(phone[Role.Button, "Add"].Id);
        phone.Under(200, 10).Should().NotBe(phone[Role.Button, "Page"].Id, "the bar covers it there");
        phone.Under(200, 200).Should().Be(phone[Role.Button, "Page"].Id);
    });

    [Fact]
    public void An_editor_is_named_by_its_hint_while_empty_and_after_its_text_else() => Run(() =>
    {
        var name = Signal("");
        using var w = new TestWindow(() => Div().FlexCol().Children(
            TextField(name, "Ada Lovelace").H(30).Label("Name").Description("As on the passport"), TextField(Signal("Kept")).H(30).Label("Fixed").ReadOnly()), Window);
        var phone = new Phone(w);
        var field = phone[Role.TextField, "Name"];
        AccessWording.Class(field).Should().Be("android.widget.EditText");
        AccessWording.Label(field).Should().BeNull("TalkBack reads a content description's letters in place of the text's");
        AccessWording.Hint(field).Should().Be("Name, Ada Lovelace");
        AccessWording.ShowsHint(field).Should().BeTrue();
        AccessWording.More(field).Should().Be("As on the passport");
        AccessWording.Read(field).Should().BeNull("the caret is moved for it");
        phone.Mirror.Offered(field).Should().Equal(AndroidActions.SetText, AndroidActions.Paste);
        phone.Mirror.Ask(field, AndroidActions.SetText, "Grace").Should().Be(new AccessRequest(field.Id) { Action = AccessKit.ActionSetValue, Text = "Grace" });
        phone.Mirror.Ask(field, AndroidActions.Click)!.Value.Action.Should().Be(AccessKit.ActionClick);

        name.Value = "Grace";
        phone.Take();
        field = phone[Role.TextField, "Name"];
        AccessWording.ShowsHint(field).Should().BeFalse();
        AccessWording.More(field).Should().Be("Name, As on the passport");

        var kept = phone[Role.TextField, "Fixed"];
        phone.Mirror.Ask(kept, AndroidActions.SetText, "x").Should().BeNull();
        phone.Mirror.Ask(kept, AndroidActions.Paste).Should().BeNull();
    });

    [Fact]
    public void A_password_is_never_told_and_its_hint_does_not_stand_for_it() => Run(() =>
    {
        var secret = Signal("");
        Node field = default;
        using var w = new TestWindow(() => Div().Child(field = SecureField(secret).H(30).Label("Password")), Window);
        var phone = new Phone(w);
        AccessWording.Hint(phone[field]).Should().Be("Password");
        AccessWording.ShowsHint(phone[field]).Should().BeFalse("TalkBack counts the letters of what stands there");
        secret.Value = "hunter2";
        w.Draw();
        field.Select(0, 7);
        phone.Take();
        phone.Update.Should().NotContain("hunter2");
        phone[field].ToString().Should().NotContain("hunter2");
        phone[field].Is(AccessTraits.HasSelection).Should().BeTrue();
        phone.Mirror.Ask(phone[field], AndroidActions.Copy).Should().BeNull();
        phone.Mirror.Ask(phone[field], AndroidActions.Cut).Should().BeNull();
    });

    [Fact]
    public void Copy_and_cut_are_offered_for_a_selection_and_Android_is_told_when_that_changes() => Run(() =>
    {
        Node field = default;
        var text = Signal("ada lovelace");
        using var w = new TestWindow(() => Div().Child(field = TextField(text).H(30).Label("Name")), Window);
        var phone = new Phone(w);
        w.Click(field);
        phone.Take();
        phone.Mirror.Offered(phone[field]).Should().Equal(AndroidActions.SetText, AndroidActions.Paste);
        field.Select(0, 3);
        phone.Take();
        phone.Mirror.ChangedUnsaid.Should().BeTrue("Android keeps the actions it was given until it hears of a change");
        phone.Mirror.Offered(phone[field]).Should().Equal(AndroidActions.SetText, AndroidActions.Copy, AndroidActions.Cut, AndroidActions.Paste);
        phone.Take();
        phone.Mirror.ChangedUnsaid.Should().BeFalse();
    });

    [Fact]
    public void An_error_is_the_fields_to_tell_and_not_its_labels() => Run(() =>
    {
        var mail = Signal("");
        using var w = new TestWindow(() => C.Form.Root(Div().FlexCol(), () => Div().FlexCol().Children(
            C.Form.SubmitButton(Div().H(30).Role(Role.Button).Label("Send")),
            C.FormField.Root("mail", () => Div().FlexCol().Children(C.FormField.Label(Text("Address")), C.FormField.ErrorText(Div()),
                C.FormField.Control(TextField(mail).H(30), () => mail.Value)), validate: () => mail.Value.Length == 0 ? "Enter an address" : null))), Window);
        var phone = new Phone(w);
        w.Click(w.Get(Role.Button, "Send"));
        phone.Take();
        var field = phone[Role.TextField, "Address"];
        AccessWording.Error(field).Should().Be("Enter an address");
        AccessWording.More(field).Should().BeNull("TalkBack says the error itself");
        phone.Changes.Where(c => (c.Ways & AccessChanges.Error) != 0).Should().ContainSingle().Which.Id.Should().Be(field.Id);
        mail.Value = "a";
        w.Draw();
        w.Click(w.Get(Role.Button, "Send"));
        phone.Take();
        AccessWording.Error(phone[Role.TextField, "Address"]).Should().BeNull();
    });

    [Fact]
    public void A_live_region_tells_of_what_changes_in_it_and_only_then() => Run(() =>
    {
        Signal<int> count = Signal(0), other = Signal(0);
        var shown = Signal(false);
        Node said = default;
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().Role(Role.Status).Live(LiveRegion.Assertive).Children(said = Text(t => t.Append("Said ").Append(count.Value)), Div().Show(() => shown.Value, () => Text("Also this"))),
            Text(t => t.Append("Other ").Append(other.Value))), Window);
        var phone = new Phone(w);
        phone.Mirror.LiveOf(phone[said].Id).Should().Be(2);
        other.Value++;
        phone.Take();
        phone.Changes.Should().ContainSingle().Which.Ways.Should().Be(AccessChanges.Text, "TalkBack says that only with its cursor there");
        count.Value++;
        phone.Take();
        phone.Changes.Should().Equal(new AccessChange(phone[said].Id, AccessChanges.Subtree));
        shown.Value = true;
        phone.Take();
        phone.Changes.Should().ContainSingle().Which.Ways.Should().Be(AccessChanges.Subtree);
        phone.Update.Should().NotContain("live", "AccessKit would tell of it as well");
    });

    [Fact]
    public void An_announcement_goes_with_the_update_once() => Run(() =>
    {
        Node root = default;
        using var w = new TestWindow(() => root = Div().Child(Text("Page")), Window);
        var phone = new Phone(w);
        root.Announce("Saved");
        phone.Take();
        phone.News.Announcement.Should().Be("Saved");
        phone.Update.Should().NotContain("Saved");
        phone.Take();
        phone.News.Announcement.Should().BeNull();
        root.Announce("Saved again");
        phone.Take(full: true);
        phone.News.Announcement.Should().BeNull("a reader that has just come wasn't there to hear it");
    });

    [Fact]
    public void A_dialog_is_told_of_as_it_opens_and_closes_and_can_be_dismissed() => Run(() =>
    {
        var open = Signal(false);
        using var w = new TestWindow(() => Div().FlexCol().Children(Text("Page"),
            Div().Show(() => open.Value, () => Div().Role(Role.Dialog).Label("Leave?").Child(Div().H(20).Role(Role.Button).Label("Stay")))), Window);
        var phone = new Phone(w);
        open.Value = true;
        phone.Take();
        var dialog = phone[Role.Dialog, "Leave?"];
        phone.Changes.Should().Equal(new AccessChange(dialog.Id, AccessChanges.PaneAppeared, "Leave?"));
        AccessWording.Title(dialog).Should().Be("Leave?");
        AccessWording.Label(dialog).Should().BeNull("TalkBack would stop on it, and not on what is in it");
        phone.Mirror.Ask(dialog, AndroidActions.Dismiss)!.Value.Escapes.Should().BeTrue();
        open.Value = false;
        phone.Take();
        phone.Changes.Should().Equal(new AccessChange(WindowAccessibility.RootId, AccessChanges.PaneDisappeared, "Leave?"));
        phone.Mirror.Find(dialog.Id).Should().BeNull();
    });

    [Fact]
    public void A_live_region_a_dialog_covered_is_said_again_only_if_it_changed() => Run(() =>
    {
        var open = Signal(false);
        var count = Signal(0);
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().AccessibilityHidden(() => open.Value).Child(Text(t => t.Append("Pressed ").Append(count.Value)).Live()),
            Div().Show(() => open.Value, () => Div().Role(Role.Dialog).Label("Leave?").Child(Div().H(20).Role(Role.Button).Label("Stay")))), Window);
        var phone = new Phone(w);
        ulong said = phone[Role.Label, "Pressed 0"].Id;
        for (int i = 0; i < 2; i++)
        {
            open.Value = true;
            phone.Take();
            phone.Mirror.Find(said).Should().BeNull("a modal dialog is all there is to read");
            count.Value = i;
            open.Value = false;
            phone.Take();
            phone.Changes.Where(c => c.Id == said).Select(c => c.Ways).Should().Equal(i == 0 ? [] : [AccessChanges.Subtree]);
        }
    });

    [Fact]
    public void Items_are_counted_and_placed() => Run(() =>
    {
        var tab = Signal(1);
        static Node Cell(Role role, string text) => Div().W(100).H(20).Role(role).Child(Text(text));
        using var w = new TestWindow(() => Div().FlexCol().Children(
            Div().FlexRow().Role(Role.TabList).Label("Views").Children([.. Enumerable.Range(0, 3).Select(i => Div().W(50).H(20).Role(Role.Tab).Label("Tab " + i).Selected(() => tab.Value == i))]),
            Div().FlexCol().Role(Role.Table).Label("Tides").Children(
                Div().FlexRow().Role(Role.Row).Children(Cell(Role.ColumnHeader, "Port"), Cell(Role.ColumnHeader, "High")),
                Div().FlexRow().Role(Role.Row).Children(Cell(Role.Cell, "Leith"), Cell(Role.Cell, "6:40"))),
            Div().FlexCol().Role(Role.List).Label("Boats").Children([.. Enumerable.Range(0, 4).Select(i => Div().Child(Div().H(20).Role(Role.ListItem).Label("Boat " + i)))])), Window);
        var phone = new Phone(w);
        phone.Mirror.GridOf(phone[Role.TabList, "Views"]).Should().Be(new AccessGrid(1, 3, false, 1));
        phone.Mirror.PlaceOf(phone[Role.Tab, "Tab 1"]).Should().Be(new AccessPlace(0, 1, false, true));
        phone.Mirror.GridOf(phone[Role.Table, "Tides"]).Should().Be(new AccessGrid(2, 2, false, 0));
        phone.Mirror.PlaceOf(phone[Role.ColumnHeader, "High"]).Should().Be(new AccessPlace(0, 1, true, false));
        phone.Mirror.PlaceOf(phone[Role.Cell, "Leith"]).Should().Be(new AccessPlace(1, 0, false, false));
        phone.Mirror.GridOf(phone[Role.List, "Boats"]).Should().Be(new AccessGrid(4, 1, false, 0));
        phone.Mirror.PlaceOf(phone[Role.ListItem, "Boat 3"]).Should().Be(new AccessPlace(3, 0, false, false));
        AccessWording.Read(phone[Role.Cell, "Leith"]).Should().Be("Leith");
    });

    [Fact]
    public void A_virtual_list_counts_the_items_it_has_not_made() => Run(() =>
    {
        Node list = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(list = ((Node)VirtualList(Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 1000)]), 40,
            static r => Div().H(40).Role(Role.ListItem).Child(Text(t => t.Append("Row ").Append(r.Item)))).SizeFull()).Role(Role.List).Label("Rows")), Window, 1);
        var phone = new Phone(w);
        phone.Mirror.GridOf(phone[list]).Should().Be(new AccessGrid(1000, 1, false, 0));
        phone.Mirror.PlaceOf(phone[Role.ListItem, "Row 3"])!.Value.Row.Should().Be(3);
        w.Wheel(new Point(200, 200), 4000);
        phone.Take();
        phone.Mirror.PlaceOf(phone[Role.ListItem, "Row 103"])!.Value.Row.Should().Be(103);
    });

    [Fact]
    public void Actions_by_name_are_numbered_and_followed() => Run(() =>
    {
        var read = Signal(false);
        using var w = new TestWindow(() => Div().Child(Div().H(40).Role(Role.Button).Label("Letter")
            .OnAccessAction("Delete", () => { }).OnAccessAction(() => read.Value ? "Mark as unread" : "Mark as read", () => { })), Window);
        var phone = new Phone(w);
        var letter = phone[Role.Button, "Letter"];
        letter.Named.Should().Equal("Delete", "Mark as read");
        phone.Mirror.Ask(letter, AccessMirror.FirstNamed + 1).Should().Be(new AccessRequest(letter.Id) { Name = "Mark as read" });
        phone.Mirror.Ask(letter, AccessMirror.FirstNamed + 2).Should().BeNull();
        read.Value = true;
        phone.Take();
        phone[Role.Button, "Letter"].Named.Should().Equal("Delete", "Mark as unread");
        phone.Mirror.ChangedUnsaid.Should().BeTrue();
    });

    [Fact]
    public void After_updates_Android_holds_the_tree_it_would_be_sent_whole() => Run(() =>
    {
        var rng = new Random(7);
        var items = Signal<IReadOnlyList<int>>([1, 2, 3]);
        using var w = new TestWindow(() => Div().SizeFull().OverflowYScroll().FlexCol().For(items, static i => Div().H(60).FlexNone().Role(Role.Group).Label("Item " + i).Child(Text("Text " + i))), Window, 1);
        var phone = new Phone(w);
        for (int step = 0; step < 60; step++)
        {
            items.Value = [.. Enumerable.Range(0, 12).Where(_ => rng.Next(2) == 0).OrderBy(_ => rng.Next())];
            if (rng.Next(3) == 0)
            {
                w.Wheel(new Point(100, 100), rng.Next(-100, 100));
            }

            phone.Take();
            var whole = new AccessMirror();
            whole.Apply(w.Window.AccessKitNews(true).News);
            Dump(phone.Mirror).Should().Be(Dump(whole), $"after step {step}");
        }

        static string Dump(AccessMirror mirror)
        {
            var text = new System.Text.StringBuilder().Append(mirror.Count).AppendLine();
            void Go(ulong id)
            {
                var f = mirror.Find(id)!;
                text.AppendLine($"{f with { Kids = [], Named = [] }}");
                foreach (ulong kid in f.Kids)
                {
                    mirror.ParentOf(kid)!.Id.Should().Be(id);
                    Go(kid);
                }
            }

            Go(WindowAccessibility.RootId);
            return System.Text.RegularExpressions.Regex.Replace(text.ToString(), @"(Kids|Named) = [^,}]*", "");
        }
    });

    [Theory]
    [InlineData(1, "h|i| |\U0001F469\u200D\U0001F680|e\u0301|\n|\n|o|n")]
    [InlineData(2, "hi|\U0001F469\u200D\U0001F680e\u0301|on")]
    [InlineData(8, "hi \U0001F469\u200D\U0001F680e\u0301|on")]
    public void Text_is_read_by_letters_words_and_paragraphs(int piece, string expected)
    {
        const string Text = "hi \U0001F469\u200D\U0001F680e\u0301\n\non";
        Read(true).Should().Equal(expected.Split('|'));
        Read(false).Should().Equal(expected.Split('|').Reverse());

        List<string> Read(bool forward)
        {
            List<string> read = [];
            for (int at = -1; AccessReading.Next(Text, at, piece, forward) is var (start, end); at = forward ? end : start)
            {
                read.Add(Text[start..end]);
            }

            return read;
        }
    }

    /// <summary>Android's main thread and the app's as two queues, so that a test says which goes first.</summary>
    sealed class Threads : AndroidAccess
    {
        public readonly Queue<Action> Main = new(), App = new();
        public readonly List<string> Log = [];

        protected override void Post(Action run) => Main.Enqueue(run);

        protected override void PostToApp(Action run) => App.Enqueue(run);

        protected override void Open(AccessNews first) => Log.Add("open " + (first.IsFull ? "whole" : "part"));

        protected override void Take(AccessNews news) => Log.Add((news.IsFull ? "whole" : "part") + (news.Clicked is { } clicked ? " clicked " + clicked[0] : ""));

        protected override void Close() => Log.Add("close");

        public void Hear(bool listening) => Main.Enqueue(() => Listen(listening));

        public void Want(AccessRequest request) => Main.Enqueue(() => Ask(request));

        public static void Run(Queue<Action> thread)
        {
            while (thread.TryDequeue(out var run))
            {
                run();
            }
        }

        public void RunAll()
        {
            while (Main.Count + App.Count > 0)
            {
                Run(App);
                Run(Main);
            }
        }
    }

    sealed class Source : IAccessSource
    {
        public readonly List<string> Did = [];
        public int Writes;

        public void Write(AccessKitUpdate update, bool full)
        {
            Writes++;
            if (full)
            {
                update.SetRoot(WindowAccessibility.RootId);
            }
        }

        public void Perform(byte action, ulong target, string? text, double? number) => Did.Add($"{action} {target} {text}");

        public IReadOnlyList<string> NamedActions(ulong target) => [];

        public bool Perform(ulong target, string name)
        {
            Did.Add(name);
            return true;
        }

        public void SelectText(ulong target, ulong anchorRun, int anchorIndex, ulong focusRun, int focusIndex) => Did.Add($"select {anchorIndex} {focusIndex}");

        public bool FindsOver(Point at, out ulong found)
        {
            found = 0;
            return false;
        }

        public bool Escape()
        {
            Did.Add("escape");
            return true;
        }

        public bool Edit(ulong target, AccessEdit what)
        {
            Did.Add(what.ToString());
            return true;
        }
    }

    static (Threads Threads, Source Source, WindowAccessibility Window) Attached()
    {
        var threads = new Threads();
        var source = new Source();
        var window = WindowAccessibility.ForAndroid(threads, static () => "Window", static () => 1);
        window.Source = source;
        return (threads, source, window);
    }

    [Fact]
    public void Nothing_is_made_or_sent_while_nothing_listens()
    {
        var (threads, source, window) = Attached();
        threads.RunAll();
        window.Update();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            window.Update();
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
        window.Active.Should().BeFalse();
        threads.RunAll();
        source.Writes.Should().Be(0);
        threads.Log.Should().BeEmpty();
    }

    [Fact]
    public void A_reader_gets_the_whole_tree_first_and_updates_in_order()
    {
        var (threads, _, window) = Attached();
        threads.Hear(true);
        threads.RunAll();
        window.Active.Should().BeTrue();
        window.Update();
        window.Update();
        threads.Main.Should().ContainSingle("the two go in one turn of the main thread");
        threads.RunAll();
        threads.Log.Should().StartWith("open whole").And.EndWith("part").And.NotContain("open part");
    }

    [Fact]
    public void One_that_leaves_and_comes_back_is_sent_no_part_before_the_whole()
    {
        var (threads, _, window) = Attached();
        threads.Hear(true);
        threads.RunAll();
        threads.Log.Clear();
        window.Update();
        threads.Hear(false);
        threads.Hear(true);
        window.Update();
        Threads.Run(threads.Main);
        threads.Log.Should().Equal("part", "part", "close");
        window.Update();
        Threads.Run(threads.Main);
        threads.Log.Should().Equal("part", "part", "close");
        threads.RunAll();
        threads.Log.Should().Equal("part", "part", "close", "open whole");
    }

    [Fact]
    public void A_window_that_closed_is_asked_nothing()
    {
        var (threads, source, window) = Attached();
        threads.Hear(true);
        threads.RunAll();
        threads.Want(new AccessRequest(5) { Escapes = true });
        Threads.Run(threads.Main);
        window.Update();
        window.Dispose();
        threads.RunAll();
        source.Did.Should().BeEmpty();
        threads.Log.Should().EndWith("close");
        threads.Want(new AccessRequest(5) { Escapes = true });
        threads.Hear(false);
        threads.RunAll();
        source.Did.Should().BeEmpty();
    }

    [Fact]
    public void What_is_asked_is_done_and_a_click_is_told_of_with_the_update_after_it()
    {
        var (threads, source, window) = Attached();
        threads.Hear(true);
        threads.RunAll();
        threads.Want(new AccessRequest(5) { Action = AccessKit.ActionClick, Clicks = true });
        threads.Want(new AccessRequest(5) { Name = "Delete" });
        threads.Want(new AccessRequest(5) { Edit = AccessEdit.Cut });
        threads.RunAll();
        source.Did.Should().Equal($"{AccessKit.ActionClick} 5 ", "Delete", "Cut");
        threads.Log.Should().NotContain(l => l.Contains("clicked"));
        window.Update();
        threads.RunAll();
        threads.Log.Should().EndWith("part clicked 5");
    }

    [Theory]
    [InlineData(false, 0, AndroidActions.ScrollForward, AccessKit.ActionScrollRight)]
    [InlineData(true, 100, AndroidActions.ScrollForward, AccessKit.ActionScrollLeft)]
    [InlineData(true, 0, AndroidActions.ScrollBackward, AccessKit.ActionScrollRight)]
    public void Forward_is_the_way_the_text_reads(bool rightToLeft, float x, int action, byte expected)
    {
        var view = new AccessFacts(5, AccessKit.RoleScrollView) { Scroll = new AccessScroll(x, 0, 100, 0, rightToLeft) };
        new AccessMirror().Ask(view, action)!.Value.Action.Should().Be(expected);
        new AccessMirror().Ask(view, action == AndroidActions.ScrollForward ? AndroidActions.ScrollBackward : AndroidActions.ScrollForward).Should().BeNull();
    }
}
