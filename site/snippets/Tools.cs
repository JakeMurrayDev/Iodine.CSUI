using Iodine.CSUI;
using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Docs.Tools;

static class Access
{
    static Node FromNodes(Signal<string> name)
    {
        #region access-free
        return Div().P(10).Gap(6).Children(
            Text("Sign up"),                                         // a label
            TextField(name, "Name").W(200),                          // a text box, its value the text
            Div().OnClick(_ => { }).Child(Text("Create account")),   // a button named "Create account"
            Div().Children(Div().Child(Text("Terms apply"))));      // plain boxes left out: just the label
        #endregion
    }

    static Node Said(Signal<bool> remember, Signal<int> volume, Action close)
    {
        #region access-said
        return Div().Gap(8).Children(
            Text("Preferences").Heading(1),
            // An icon button needs a name: "×" is not one.
            Div().Size(24).OnClick(_ => close()).Label("Close").Child(Text("×")),
            Div().Role(Role.CheckBox).Label("Remember me")
                .Checked(() => remember.Value)
                .OnClick(_ => remember.Value = !remember.Peek()),
            Div().W(160).H(8).Focusable().Role(Role.Slider).Label("Volume")
                .Range(() => volume.Value, 0, 10)
                .OnAccessAction(AccessAction.Increment, _ => volume.Value = Math.Min(10, volume.Peek() + 1))
                .OnAccessAction(AccessAction.Decrement, _ => volume.Value = Math.Max(0, volume.Peek() - 1)),
            Div().AccessibilityHidden().Size(8).RoundedFull().Bg(t => t.Accent));     // decoration
        #endregion
    }

    static Node Lists(Signal<IReadOnlyList<string>> cards)
    {
        #region access-list
        return Div().Role(Role.List).Label("To do").For(cards, title => Text(title).Role(Role.ListItem));
        #endregion
    }

    static Node Status(Signal<string> status)
    {
        #region access-live
        return Div().Role(Role.Status).Live().Child(Text(status));   // read out when its text changes
        #endregion
    }

    static void Tree(SignalWindow window, Node save)
    {
        #region access-tree
        var tree = window.Accessibility();     // objects made now, from the tree it keeps
        var cards = tree.Get(Role.List, "To do").QueryAll(Role.ListItem);
        Console.WriteLine(tree.Focus?.Name);   // what has focus, as a reader names it
        Console.Write(tree.Dump());            // one line a node: role "name" value states

        window.DoAccessAction(save, AccessAction.Click);   // what a screen reader's "press" does
        window.Announce("Saved");                          // read out, politely
        #endregion
        Console.WriteLine(cards.Count);
    }
}

public class BoardTests
{
    #region test
    static Node Board(Signal<IReadOnlyList<string>> cards, Signal<string> draft) =>
        Div().SizeFull().P(16).Gap(8).Children(
            Text("Board").Heading(1),
            TextField(draft, "New card").W(240).OnKeyDown(key =>
            {
                if (key.Key != Key.Enter || draft.Peek().Length == 0)
                {
                    return false;
                }

                cards.Value = [.. cards.Peek(), draft.Peek()];
                draft.Value = "";
                return true;
            }),
            Div().Role(Role.List).Label("To do").For(cards, title => Text(title).Role(Role.ListItem)));

    [Fact]
    public void Enter_adds_the_draft_as_a_card() => TestWindow.Run(() =>
    {
        var cards = Signal<IReadOnlyList<string>>([]);
        var draft = Signal("");
        using var w = new TestWindow(() => Board(cards, draft));

        w.Click(w.Get(Role.TextField)).Type("Write the README").Key("enter");

        var items = w.Get(Role.List, "To do").QueryAll(Role.ListItem);
        Assert.Equal("Write the README", items[0].Name);
        Assert.Equal("", w.Get(Role.TextField).Value);
    });
    #endregion

    #region test-snapshot
    [Fact]
    public void The_board_reads_as_a_screen_reader_would() => TestWindow.Run(() =>
    {
        var cards = Signal<IReadOnlyList<string>>(["Write the README"]);
        using var w = new TestWindow(() => Board(cards, Signal("")));
        Assert.Equal("""
            window
              heading "Board" level 1
              textbox value="" placeholder="New card" focusable
              list "To do"
                listitem "Write the README"

            """, w.Snapshot());
    });
    #endregion
}

static class Tests
{
    static Node Board() => Div();

    static void Input(TestWindow w)
    {
        #region test-input
        w.Hover(w.Get(Role.Button, "Save"));
        w.Click(w.GetByText("Save")).DoubleClick(w.Get(Role.Label, "Title"));
        w.Drag(w.Get(Role.ListItem, "Card 1"), w.Get(Role.List, "Done"));
        w.Wheel(w.Get(Role.ScrollView), 120);                 // a trackpad's precise delta
        w.Key("secondary-k secondary-t").Tab().Tab(backward: true);
        w.DropFile(w.Get(Role.List, "Done"), "/tmp/notes.txt");
        w.Do(w.Get(Role.Slider, "Volume"), AccessAction.Increment);
        #endregion
    }

    static void Insets(TestWindow w)
    {
        #region test-insets
        w.Resize(new Size(402, 874)).SetInsets(new WindowInsets(new Edges(62, 0, 34, 0), 0));
        w.Click(w.Get(Role.TextField, "Message")).SetInsets(w.Insets with { Keyboard = 336 });
        #endregion
    }

    static void Pictures(TestWindow w)
    {
        #region test-pictures
        w.CheckContrast();                                    // all text, 4.5:1 or more
        w.Picture().ShouldMatch("pictures/board-macos.png");
        #endregion
    }

    static void Allocations(TestWindow w, Node list, Signal<int> count)
    {
        #region test-allocations
        var rows = w.QueryAll(Role.ListItem).Select(row => row.Node).ToArray();
        w.CheckAllocations(i => w.Hover(rows[i % rows.Length]));
        w.CheckAllocations(i => w.Wheel(list, i % 200 < 100 ? 24 : -24));
        w.CheckAllocations(_ => count.Value++, budget: 64);   // the label's new text
        #endregion
    }

    static void Time(TestWindow w)
    {
        #region test-time
        // In frames of 1/60 s: due timers run, animations step, and each frame is drawn.
        w.Advance(TimeSpan.FromMilliseconds(300));
        #endregion
    }

    sealed class MyApp(IRenderHost host)
    {
        public SignalWindow Window { get; } = SignalWindow.Mount(host, Board);
    }

    static void Attached()
    {
        #region test-attach
        using var w = TestWindow.Attach(host => new MyApp(host).Window);
        #endregion
        _ = w.Focused;
    }
}

static class Inspector
{
    static void Shortcut(SignalWindow window, Node row)
    {
        #region inspector
        window.InspectorShortcut = Keystroke.Parse("ctrl-shift-i");   // null turns the shortcut off
        window.InspectorOpen = true;                                  // open it from code, picking
        window.Inspect(row);                                          // or open it on one node
        #endregion
    }
}

static class DevToolsDocs
{
    static IReadOnlyList<string> Search(string query) => [query];

    static void Names(SignalWindow window, Node row, Signal<string> status)
    {
        #region devtools
        var query = Signal("").Named("query");
        var results = Memo(() => Search(query.Value)).Named("results");
        Effect(() => status.Value = $"{results.Value.Count} found").Named("status line");

        var tools = window.OpenDevTools();   // or ⌥⌘I; OpenDevTools(host) for a host of your own
        tools.Select(row);                   // show a node; tools.Pick() picks one in the window
        #endregion
    }

    [Fact]
    public static void Test() => TestWindow.Run(() =>
    {
        #region devtools-test
        Node card = default;
        using var app = new TestWindow(() => Div().Child(card = Div().W(120).H(40)));
        using var dev = TestWindow.Attach(host => app.Window.OpenDevTools(host).Window);
        app.Window.DevTools!.Select(card);
        dev.Click(dev.Get(Role.TextField, "width")).Key("secondary-a").Type("200").Key("enter");
        dev.Click(dev.Get(Role.Button, "Copy as code"));   // dev.Host.ClipboardText is ".W(200)\n"
        #endregion
    });
}

static class HotReloadDocs
{
    sealed class BoardModel { public readonly Signal<int> Cards = Signal(0); }
    static Node Board(BoardModel model) => Text(() => $"{model.Cards.Value} cards");

    static void Mount(IRenderHost host)
    {
        #region hot-reload
        var model = new BoardModel();                           // outside the root function: kept
        var window = SignalWindow.Mount(host, () => Board(model));   // the root function: run again
        #endregion
        window.Dispose();
    }
}

static class Memory
{
    static void Trim()
    {
        #region trim
        Console.WriteLine($"{UI.ReservedBytes / 1_000_000.0:0.0} MB held by this thread");
        UI.TrimExcess();   // give back what lies above the highest live slot
        #endregion
    }

    static void Idle()
    {
        #region idle-trim
        IdleTrim.Delay = TimeSpan.FromMinutes(2);   // quiet this long before trimming (30 s unless set)
        IdleTrim.Trimmed += (before, after) => Console.WriteLine($"trimmed {before} → {after} bytes");
        // IdleTrim.Delay = Timeout.InfiniteTimeSpan turns it off
        #endregion
    }
}
