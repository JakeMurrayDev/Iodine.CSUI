using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    static readonly SvgDocument s_picture = SvgDocument.Parse("""<svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8" fill="none" stroke="currentColor" stroke-width="2"/></svg>""");

    /// <summary>What an iPhone's screen is built of: its lists, bars, tabs and sheets, built, and moved by a finger.</summary>
    static void Screens(AddRow add)
    {
        var phone = new Size(402, 874);
        var frame = TimeSpan.FromMilliseconds(1000 / 60.0);
        var bars = new WindowInsets(new Edges(62, 0, 34, 0), 0);

        static Node Groups()
        {
            return Ios.List(IosListStyle.InsetGrouped, Group, Group, Group);

            static Node Group()
            {
                var rows = new Node[10];
                for (int i = 0; i < rows.Length; i++)
                {
                    rows[i] = Ios.SwipeActions(Ios.Row("A row of a list", value: static () => "12", icon: s_picture, accessory: IosAccessory.Chevron).OnClick(static _ => { }),
                        static () => [new("Delete", static () => { }) { Icon = s_picture, Destructive = true }, new("Flag", static () => { }) { Icon = s_picture }]);
                }

                return Ios.Section("Header", "A footer says what the rows do.", rows);
            }
        }

        static Node Page() => Ios.Page(new()
        {
            Title = static () => "Inbox",
            Large = true,
            Trailing = static () => [Ios.BarButton("Edit", static () => { })],
        }, Groups);

        TestWindow App(Func<Node> page) => new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(page())), phone).SetInsets(bars);

        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            var shown = Signal(true);
            using var w = App(() => Div().SizeFull().Show(() => shown.Value, Page));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add("build and remove an iPhone page with a list of 30 rows (two frames)", Micro.Time(rebuild, 100, warmup: 20),
                "bar, large title, three groups with header and footer; each row: icon, title, value, chevron, swipes", budget: 250_000);
        });

        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            using var w = App(Page);
            int i = 0;
            w.TouchDown(1, new Point(200, 700)).TouchMove(1, new Point(200, 640));
            add("an iPhone page scrolled by a finger, its large title going under the bar", Micro.Time(() => w.TouchMove(1, new Point(200, 640 - (i++ % 40 is var at && at < 20 ? at * 5 : 200 - at * 5))), 4000), "frame");
            w.TouchUp(1).Advance(TimeSpan.FromSeconds(2));
            var row = w.QueryAll(Iodine.CSUI.Role.ListItem)[2].Bounds;
            float y = row.Y + row.Height / 2;
            w.TouchDown(1, new Point(350, y)).TouchMove(1, new Point(300, y));
            add("an iPhone row swiped aside by a finger", Micro.Time(() => w.TouchMove(1, new Point(300 - (i++ % 40 is var at && at < 20 ? at * 5 : 200 - at * 5), y)), 4000), "row and two buttons moved, frame");
            w.TouchUp(1);
        });

        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            var chosen = Signal(0);
            using var w = App(() => Ios.Tabs(new(chosen, [new(static () => "One", s_picture, Page), new(static () => "Two", s_picture, Page), new(static () => "Three", s_picture, Page)])));
            int i = 0;
            Action choose = () =>
            {
                chosen.Value = i++ % 2;
                for (int f = 0; f < 21; f++)
                {
                    w.Advance(frame);
                }
            };
            add("another tab of an iPhone app chosen (21 frames)", Micro.Time(choose, 400, warmup: 40), "one page hidden and one shown, the tab's shape moved each frame");
        });

        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.IOS;
            var open = Signal(false);
            using var w = App(() => Div().SizeFull().Children(Page(), Ios.Sheet(open, Page, new() { Detents = [IosDetent.Medium, IosDetent.Large] })));
            var gone = TimeSpan.FromSeconds(2);
            Preferences.ReduceMotion = true;
            Action shows = () => { open.Value = true; w.Draw(); w.Advance(frame); open.Value = false; w.Draw(); w.Advance(gone); };
            add("an iPhone sheet with a list of 30 rows built on open, closed and removed, without motion", Micro.Time(shows, 100, warmup: 20), "the page in it built and freed", budget: 280_000);
            Preferences.ReduceMotion = false;
            open.Value = true;
            w.Draw();
            w.Advance(gone);
            int i = 0;
            w.TouchDown(1, new Point(200, 440)).TouchMove(1, new Point(200, 410));
            add("an iPhone sheet dragged by a finger", Micro.Time(() => w.TouchMove(1, new Point(200, 410 - (i++ % 40 is var at && at < 20 ? at * 8 : 320 - at * 8))), 4000), "sheet moved, the page behind dimmed, no layout, frame");
            w.TouchUp(1);
        });
    }
}
