using System.Collections.Immutable;
using System.Diagnostics;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class PeopleProbes
{
    static readonly (byte R, byte G, byte B)[] Colors = [(220, 30, 30), (30, 170, 60), (40, 70, 220), (230, 170, 20)];

    static People Make(int count, Func<int, string?>? photo = null) => new()
    {
        Items = Signal<IReadOnlyList<Berth>>([.. Enumerable.Range(0, count).Select(i => new Berth(i, "Keeper " + i, "Dock " + i % 4, photo?.Invoke(i)))]),
    };

    static AccessNode Person(TestWindow w, int i) =>
        w.Tree.QueryAll(Role.Option).First(n => n.Name.Contains("Keeper " + i + " ", StringComparison.Ordinal));

    static string Keys(People app) => string.Join(",", app.Selection.ToImmutableArray().Order());

    public static void Register()
    {
        Runner.Add("people.selection.shared", Outcome.Holds, "One selection model backs the list and the grid", () =>
        {
            var app = Make(30);
            return Kit.Window(app.Build, w =>
            {
                w.Click(Person(w, 2));
                var mod = PlatformConventions.Current.ToggleModifier;
                w.Click(Person(w, 5), modifiers: mod);
                string list = Keys(app);
                w.Click(w.Get(Role.Button, "Toggle layout"));
                string grid = Keys(app);
                bool says = Person(w, 5).Has(AccessStates.Selected);
                return new(list == "2,5" && grid == list && says, $"list {list}, grid {grid}, grid row reports selected={says}");
            });
        });

        Runner.Add("people.keys.list", Outcome.Holds, "Arrow keys, typing and End move through a virtual list, unbuilt rows included", () =>
        {
            var app = Make(2000);
            return Kit.Window(app.Build, w =>
            {
                w.Click(Person(w, 0)).Key(Key.Down).Key(Key.Down);
                int two = app.List!.FocusedIndex;
                w.Key(Key.End);
                int end = app.List.FocusedIndex;
                return new(two == 2 && end == 1999, $"Down twice → {two}, End → {end} of 2000");
            });
        });

        Runner.Add("people.keys.grid", Outcome.Holds, "Down in the grid view moves to the card below", () =>
        {
            var app = Make(30);
            return Kit.Window(app.Build, w =>
            {
                w.Click(w.Get(Role.Button, "Toggle layout"));
                w.Click(Person(w, 0));
                var first = Person(w, 0).Bounds;
                int perRow = Enumerable.Range(1, 29).First(i => Person(w, i).Bounds.Y > first.Y + 4);
                w.Key(Key.Down);
                int down = app.List!.FocusedIndex;
                w.Key(Key.Right);
                return new(down == perRow && app.List.FocusedIndex == perRow + 1, $"{perRow} cards a row; Down → card {down}, then Right → card {app.List.FocusedIndex}");
            });
        });

        Runner.Add("people.reorder", Outcome.Holds, "Reversing the items keeps selection and focus on the same keys", () =>
        {
            var app = Make(40);
            return Kit.Window(app.Build, w =>
            {
                w.Click(Person(w, 3));
                app.Items.Value = [.. app.Items.Peek().Reverse()];
                w.Draw();
                app.List!.TryGetFocused(out int focused);
                return new(Keys(app) == "3" && focused == 3, $"selected {Keys(app)}, focused key {focused}, now at index {app.List.FocusedIndex}");
            });
        });

        Runner.Add("people.alt.recycled", Outcome.Holds, "A recycled row's picture is named for the person it now shows", Alt);

        Runner.Add("people.image.delayed", Outcome.Holds, "A load that lands after its row was recycled is not shown on the new row", Delayed);

        Runner.Add("image.load.open", Outcome.Holds, "Loading an image never blocks the caller, even while the file opens", OpenBlocks);

        Runner.Add("image.shared.consumer", Outcome.Holds, "A consumer can share loads: one caller's cancel leaves the others, a failure is retried, a changed file loads again", Shared);

        Runner.Add("people.image.failed", Outcome.Holds, "A missing file shows the fallback and does not throw", () =>
        {
            var app = Make(3, static i => i == 1 ? "/no/such/file.bmp" : null);
            return Kit.Window(app.Build, w =>
            {
                Kit.Until(static () => false, () => w.Draw(), 60);
                return new(w.Tree.QueryAll(Role.Image).Count == 0, "no image in the tree, fallback letters shown: " + string.Join(" ", w.Tree.Root.Descendants().Select(n => n.Name).Where(static n => n.Length == 1)));
            });
        });

        Runner.Add("people.image.source", Outcome.Holds, "Avatar can take an image already in memory, or an app's own loader", () =>
        {
            var picture = ImageData.FromRgba(2, 2, new byte[16], premultiplied: true);
            Avatar held = new(), fetched = new();
            return Kit.Bare(() => Div().Children(
                held.Root(Div().Size(32).Child(held.ImageFrom(Div().SizeFull(), () => picture))),
                fetched.Root(Div().Size(32).Child(fetched.Image(Div().SizeFull(), static () => "berth/7", load: (_, _) => Task.FromResult(picture))))), w =>
            {
                for (int i = 0; i < 100 && fetched.Status != ImageLoadingStatus.Loaded; i++)
                {
                    Thread.Sleep(5);
                    w.Advance(TimeSpan.FromMilliseconds(5));
                }

                return new(held.Status == ImageLoadingStatus.Loaded && fetched.Status == ImageLoadingStatus.Loaded, $"an image in memory is {held.Status}, one from the app's loader {fetched.Status}");
            });
        });

        Runner.Add("people.grid.virtual", Outcome.Holds, "A grid of 5,000 cards builds only what shows", () =>
        {
            var app = Make(5000);
            return Kit.Window(app.Build, w =>
            {
                int before = UI.LiveCounts.Nodes;
                app.AsGrid.Value = true;
                var clock = Stopwatch.StartNew();
                w.Window.Draw();
                double ms = clock.Elapsed.TotalMilliseconds;
                return new(UI.LiveCounts.Nodes < 400, $"{before:n0} nodes as a list, {UI.LiveCounts.Nodes:n0} as a grid; {ms:0} ms to switch");
            });
        });
    }

    static Finding Alt()
    {
        string dir = Kit.Folder();
        string file = Path.Combine(dir, "a.bmp");
        File.WriteAllBytes(file, Kit.Bmp(16, 200, 0, 0));
        var app = Make(200, _ => file);
        return Kit.Window(app.Build, w =>
        {
            Kit.Until(() => Person(w, 0).Name.StartsWith("Keeper", StringComparison.Ordinal), () => w.Draw());
            string loaded = Person(w, 0).Name;
            app.Rows!.ScrollToIndex(120, ScrollAlign.Start);
            w.Draw().Draw();
            Kit.Until(static () => false, () => w.Draw(), 100);
            var rows = w.Tree.QueryAll(Role.Option).Select(static n => n.Name).ToList();
            var wrong = rows.Where(static n => n.Split("Keeper ").Skip(1).Select(static part => part.Split(' ')[0]).Distinct().Count() != 1).ToList();
            return new(rows.Count > 5 && wrong.Count == 0, $"at first a row reads \"{loaded}\"; after scrolling {wrong.Count} of {rows.Count} rows name two people, as \"{wrong.FirstOrDefault()}\"");
        });
    }

    static Finding Shared()
    {
        string file = Path.Combine(Kit.Folder(), "a.bmp");
        File.WriteAllBytes(file, Kit.Bmp(900, 10, 20, 30));
        var images = new SharedImages();
        using var leaves = new CancellationTokenSource();
        var first = images.Get(file, leaves.Token);
        var second = images.Get(file);
        leaves.Cancel();
        bool cancelled = false;
        try { first.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        var kept = second.GetAwaiter().GetResult();
        bool same = ReferenceEquals(images.Get(file).GetAwaiter().GetResult(), kept);
        int once = images.Decodes;
        File.WriteAllBytes(file, Kit.Bmp(16, 200, 0, 0));
        bool fresh = images.Get(file).GetAwaiter().GetResult().Width == 16;
        string missing = file + ".gone";
        bool failed = false, retried;
        try { images.Get(missing).GetAwaiter().GetResult(); }
        catch (FileNotFoundException) { failed = true; }
        File.WriteAllBytes(missing, Kit.Bmp(16, 0, 0, 200));
        retried = images.Get(missing).GetAwaiter().GetResult().Width == 16;
        GC.KeepAlive(kept);
        return new(cancelled && same && once <= 2 && fresh && failed && retried, $"first cancelled={cancelled}, second got it, later callers share it={same} after {once} decode(s), changed file reloaded={fresh}, failure retried={failed && retried}");
    }

    static Finding OpenBlocks()
    {
        string pipe = Path.Combine(Kit.Folder(), "slow.bmp");
        using (var make = Process.Start("mkfifo", pipe))
        {
            make.WaitForExit();
        }

        Task<ImageData>? load = null;
        var caller = new Thread(() => load = ImageData.LoadAsync(pipe)) { IsBackground = true };
        caller.Start();
        bool returned = caller.Join(300);
        using (var write = new FileStream(pipe, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            write.Write(Kit.Bmp(8, 1, 2, 3));
        }

        caller.Join(2000);
        return new(returned, $"LoadAsync returned to its caller within 300 ms={returned} on a file that is slow to open; it returned once the file opened={load is not null}");
    }

    static Finding Delayed()
    {
        string dir = Kit.Folder();
        string slow = Path.Combine(dir, "slow.bmp"), quick = Path.Combine(dir, "quick.bmp");
        File.WriteAllBytes(slow, Kit.Bmp(4000, Colors[0].R, Colors[0].G, Colors[0].B));
        File.WriteAllBytes(quick, Kit.Bmp(32, Colors[1].R, Colors[1].G, Colors[1].B));
        long begin = Stopwatch.GetTimestamp();
        ImageData.LoadAsync(slow).GetAwaiter().GetResult();
        double slowMs = Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
        var app = new People { Items = Signal<IReadOnlyList<Berth>>([new Berth(0, "Slow", "", slow)]) };
        return Kit.Gpu(app.Build, (window, host) =>
        {
            app.Items.Value = [new Berth(1, "Quick", "", quick)];
            window.Draw();
            var at = app.Rows!.Node.WindowPosition;
            (byte R, byte G, byte B) Shown() => host.Pixel(at.X + 4 + 9, at.Y + 5);
            long start = Stopwatch.GetTimestamp();
            bool landed = Kit.Until(() => Like(Shown(), Colors[1]), () => window.Draw());
            double quickMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bool strayed = Kit.Until(() => Like(Shown(), Colors[0]), () => window.Draw(), (int)(slowMs * 3) + 100);
            return new Finding(landed && !strayed, $"the old row's 4000² file takes {slowMs:0} ms alone; the new row's showed after {quickMs:0} ms (landed={landed}) and the old one replaced it={strayed}. Last pixel {Shown()}");
        }, 400, 200);
    }

    static bool Like((byte R, byte G, byte B) a, (byte R, byte G, byte B) b) => Math.Abs(a.R - b.R) < 12 && Math.Abs(a.G - b.G) < 12 && Math.Abs(a.B - b.B) < 12;
}
