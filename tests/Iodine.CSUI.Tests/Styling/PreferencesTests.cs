using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a person asks of every app: less motion, which the framework's own obeys, more contrast, opaque surfaces and
/// larger text, which an app reads.
/// </summary>
public class PreferencesTests
{
    static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16), Second = TimeSpan.FromSeconds(1);

    public static TheoryData<StyleProps> Props =>
    [
        StyleProps.Background, StyleProps.BorderColor, StyleProps.TextColor, StyleProps.Opacity, StyleProps.Transform,
        StyleProps.CornerRadii, StyleProps.Shadow, StyleProps.BorderWidths, StyleProps.Width, StyleProps.Height,
        StyleProps.Padding, StyleProps.Margin, StyleProps.Gap,
    ];

    static void Change(Node n, StyleProps prop)
    {
        _ = prop switch
        {
            StyleProps.Background => n.Bg(Rgba.White),
            StyleProps.BorderColor => n.BorderColor(Rgba.White),
            StyleProps.TextColor => n.TextColor(Rgba.White),
            StyleProps.Opacity => n.Opacity(0.5f),
            StyleProps.Transform => n.Transform(Transform.Translate(20, 0)),
            StyleProps.CornerRadii => n.Rounded(9),
            StyleProps.Shadow => n.Shadow(new BoxShadow(Rgba.Black, new Point(0, 4), 8, 0)),
            StyleProps.BorderWidths => n.Border(5),
            StyleProps.Width => n.W(150),
            StyleProps.Height => n.H(150),
            StyleProps.Padding => n.P(12),
            StyleProps.Margin => n.M(12),
            StyleProps.Gap => n.Gap(12),
            _ => throw new ArgumentOutOfRangeException(nameof(prop), prop, null),
        };
    }

    [Theory, MemberData(nameof(Props))]
    public void With_less_motion_a_transition_fades_but_moves_nothing(StyleProps prop) => TestWindow.Run(() =>
    {
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexRow().Child(
            node = Div().Size(100).FlexNone().Bg(Rgba.Black).TextColor(Rgba.Black).Border(1).BorderColor(Rgba.Black).Rounded(1).P(1).M(1).Gap(1)
                .Transition(StyleProps.All, TimeSpan.FromMilliseconds(200))));
        w.Advance(Frame);
        Preferences.ReduceMotion = true;
        Change(node, prop);
        w.Draw();
        node.IsTransitioning().Should().Be(prop is not (StyleProps.Transform or StyleProps.BorderWidths or StyleProps.Width
            or StyleProps.Height or StyleProps.Padding or StyleProps.Margin or StyleProps.Gap));
    });

    static TestWindow Skinned(Func<Node> build) => new(() => Mac.Root(Div().SizeFull().FlexCol().Gap(8).P(8).ItemsStart().Child(build())));

    /// <summary>Something that moves as it opens, closes, flips or is swiped, and what sets it off.</summary>
    static (TestWindow Window, Action<TestWindow> Act) Scene(string name)
    {
        switch (name)
        {
            case "switch":
                return (Skinned(() => Mac.Switch(Signal(false), "Wi-Fi")), static w => w.Click(w.Get(Role.Switch, "Wi-Fi")));
            case "disclosure":
                return (Skinned(() => Mac.Disclosure("Details", static () => Div().H(80).Child(Text("Hidden detail")))), static w => w.Click(w.Get(Role.Button, "Details")));
            case "popover":
                return (Skinned(() => Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"))), static w => w.Click(w.Get(Role.Button, "Rename…")));
            case "progress bar":
                return (Skinned(static () => Mac.ProgressBar(static () => null)), static _ => { });
            case "Windows switch":
                return (Skinned(() => Win.ToggleSwitch(Signal(false), "Wi-Fi")), static w => w.Click(w.Get(Role.Switch, "Wi-Fi")));
            case "Windows expander":
                return (Skinned(() => Win.Expander("Details", static () => Div().H(80).Child(Text("Hidden detail"))).W(300)), static w => w.Click(w.Get(Role.Button, "Details")));
            case "Windows flyout":
                return (Skinned(() => Win.Flyout(Win.Button("Sound"), static () => Text("Flyout content"), Side.Bottom)), static w => w.Click(w.Get(Role.Button, "Sound")));
            case "Windows progress bar":
                return (Skinned(static () => Win.ProgressBar(static () => null)), static _ => { });
            case "Adwaita switch":
                return (Skinned(() => Adw.Switch(Signal(false), "Wi-Fi")), static w => w.Click(w.Get(Role.Switch, "Wi-Fi")));
            case "Adwaita expander row":
                return (Skinned(() => Adw.BoxedList(Adw.ExpanderRow("Details", static () => [Div().H(80).Child(Text("Hidden detail"))])).W(300)), static w => w.Click(w.Get(Role.Button, "Details")));
            case "Adwaita alert dialog":
                {
                    var open = Signal(false);
                    return (Skinned(() => Adw.AlertDialog(open, "Replace it?", "A file of that name exists.", [new AdwResponse("Cancel")])), _ => open.Value = true);
                }
            case "Adwaita progress bar":
                return (Skinned(static () => Adw.ProgressBar(static () => null)), static _ => { });
            case "drawer":
                {
                    var drawer = new Drawer();
                    Node handle = default;
                    return (new TestWindow(() => Div().SizeFull().Child(drawer.Portal(() => drawer.Viewport(Div()).Child(
                        drawer.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).H(300).Transition(StyleProps.Transform, 300).Child(handle = Div().H(40))))))),
                        w =>
                        {
                            drawer.Show();
                            w.Draw();
                        });
                }
            case "wheel" or "page key" or "scroll bar" or "reveal":
                {
                    Node view = default, last = default;
                    return (new TestWindow(() => view = Div().SizeFull().FlexCol().OverflowYScroll().Focusable().Children(
                        Div().H(3000).FlexNone(), last = Div().H(50).FlexNone())),
                        w => _ = name switch
                        {
                            "wheel" => Notched(w, view),
                            "scroll bar" => Paged(w, view),
                            "page key" => Keyed(w, view),
                            _ => Revealed(w, last),
                        });
                }
            default: throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }
    }

    static TestWindow Notched(TestWindow w, Node view)
    {
        var box = view.WindowBounds().Box;
        w.Hover(view).Window.Dispatch(new ScrollWheelEvent(new Point(box.X + 50, box.Y + 50), new Point(0, -3), Precise: false));
        return w.Draw();
    }

    static TestWindow Paged(TestWindow w, Node view)
    {
        var box = view.WindowBounds().Box;
        return w.Wheel(view, 1).Click(new Point(box.Right - 4, box.Bottom - 20));
    }

    static TestWindow Keyed(TestWindow w, Node view)
    {
        view.Focus();
        return w.Draw().Key(Key.PageDown);
    }

    static TestWindow Revealed(TestWindow w, Node node)
    {
        node.ScrollIntoView(animate: true);
        return w.Draw();
    }

    static Dictionary<Node, Bounds> Boxes(TestWindow w)
    {
        var boxes = new Dictionary<Node, Bounds>();
        void Add(Node n)
        {
            boxes[n] = n.WindowBounds().Box;
            for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
            {
                Add(c);
            }
        }

        Add(w.Window.Root);
        return boxes;
    }

    /// <summary>How far any node is, two frames after the act, from where it is a second later.</summary>
    static float Travels(string scene, bool reduce)
    {
        Preferences.ReduceMotion = reduce;
        var (w, act) = Scene(scene);
        using (w)
        {
            w.Advance(Second);
            act(w);
            w.Advance(Frame).Advance(Frame);
            var early = Boxes(w);
            w.Advance(Frame * 7);
            var later = Boxes(w);
            float far = Farthest(early, later);
            w.Advance(Second);
            return MathF.Max(far, Farthest(early, Boxes(w)));
        }
    }

    static float Farthest(Dictionary<Node, Bounds> from, Dictionary<Node, Bounds> to) => from
        .Where(p => to.ContainsKey(p.Key))
        .Select(p => MathF.Max(MathF.Abs(p.Value.X - to[p.Key].X) + MathF.Abs(p.Value.Y - to[p.Key].Y), MathF.Abs(p.Value.Right - to[p.Key].Right) + MathF.Abs(p.Value.Bottom - to[p.Key].Bottom)))
        .DefaultIfEmpty().Max();

    [Theory]
    [InlineData("switch")]
    [InlineData("disclosure")]
    [InlineData("popover")]
    [InlineData("progress bar")]
    [InlineData("Windows switch")]
    [InlineData("Windows expander")]
    [InlineData("Windows flyout")]
    [InlineData("Windows progress bar")]
    [InlineData("Adwaita switch")]
    [InlineData("Adwaita expander row")]
    [InlineData("Adwaita alert dialog")]
    [InlineData("Adwaita progress bar")]
    [InlineData("drawer")]
    [InlineData("wheel")]
    [InlineData("page key")]
    [InlineData("scroll bar")]
    [InlineData("reveal")]
    public void With_less_motion_everything_is_in_its_place_at_once(string scene) => TestWindow.Run(() =>
    {
        Travels(scene, reduce: false).Should().BeGreaterThan(0.5f, "it moves when nobody asks for less");
        Travels(scene, reduce: true).Should().BeLessThan(0.01f);
    });

    [Fact]
    public void With_less_motion_a_progress_bar_without_a_value_fades_in_place() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        Node bar = default;
        using var w = Skinned(() => bar = Mac.ProgressBar(static () => null));
        var track = bar.FirstChild;
        var sweep = track.FirstChild;
        while (sweep.IsAlive && sweep.Style.Hidden)
        {
            sweep = sweep.NextSibling;
        }

        sweep = sweep.FirstChild.IsAlive ? sweep.FirstChild : sweep;
        sweep.WindowBounds().Box.Width.Should().Be(track.WindowBounds().Box.Width);
        var seen = new HashSet<float>();
        for (int i = 0; i < 10; i++)
        {
            seen.Add(sweep.Store.EffectsRef(sweep.Id).Opacity);
            w.Advance(TimeSpan.FromMilliseconds(100));
        }

        seen.Should().HaveCountGreaterThan(5);
        seen.Should().OnlyContain(static o => o >= 0.29f && o <= 1);
    });

    [Fact]
    public void With_less_motion_a_view_still_follows_a_finger_and_coasts() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        Node view = default;
        using var w = new TestWindow(() => view = Div().SizeFull().OverflowYScroll().DragScroll().Child(Div().H(5000).FlexNone())) { PointerKind = PointerKind.Touch };
        w.Press(new Point(100, 400));
        for (int i = 1; i <= 5; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(10)).Hover(new Point(100, 400 - 20 * i));
        }

        w.Release();
        view.ScrollOffset.Y.Should().Be(100);
        w.Advance(Second);
        view.ScrollOffset.Y.Should().BeGreaterThan(200);
    });

    [Fact]
    public void Bindings_and_state_styles_follow_what_the_person_asks_for() => TestWindow.Run(() =>
    {
        Node text = default, hovered = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(
            text = Text("Larger").TextSize(() => Preferences.TextSizeOf(10)).FixedTextSize(),
            hovered = Div().Size(50).Hover(static s => s.Bg(Preferences.IncreaseContrast ? Rgba.Black : Rgba.White).Opacity(Preferences.ReduceTransparency ? 1 : 0.5f))));
        w.Hover(hovered);
        (text.Style.FontSize, hovered.Style.Background).Should().Be((10, Rgba.White));
        Preferences.TextScale = 1.5f;
        Preferences.IncreaseContrast = true;
        w.Draw();
        (text.Style.FontSize, hovered.Style.Background).Should().Be((15, Rgba.Black));
    });

    [Fact]
    public void What_the_app_set_stays_until_the_OS_changes_that_setting() => TestWindow.Run(() =>
    {
        int reads = 0;
        Reactive.Effect(() =>
        {
            _ = (Preferences.ReduceMotion, Preferences.IncreaseContrast, Preferences.ReduceTransparency, Preferences.TextScale);
            reads++;
        });
        Preferences.ReduceMotion = true;
        Preferences.Hear(new SystemPreferences { IncreaseContrast = true, ReduceTransparency = true, TextScale = 1.25f });
        (Preferences.ReduceMotion, Preferences.IncreaseContrast, Preferences.ReduceTransparency, Preferences.TextScale).Should().Be((true, true, true, 1.25f));
        reads.Should().Be(3, "what the OS says arrives at once");
        Preferences.Hear(new SystemPreferences { ReduceMotion = true });
        Preferences.Hear(SystemPreferences.None);
        (Preferences.ReduceMotion, Preferences.IncreaseContrast, Preferences.ReduceTransparency, Preferences.TextScale).Should().Be((false, false, false, 1));
        FluentActions.Invoking(static () => Preferences.TextScale = 0).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(static () => Preferences.TextScale = float.NaN).Should().Throw<ArgumentOutOfRangeException>();
    });

    [Fact]
    public void The_OS_settings_are_read_and_their_change_is_heard() => TestWindow.Run(() =>
    {
        if (!OperatingSystem.IsMacOS())
        {
            Platform.Preferences.Should().Be(Platform.Preferences);
            Platform.Preferences.TextScale.Should().BeInRange(0.5f, 3);
            return;
        }

        Platform.Preferences.TextScale.Should().Be(1, "macOS has no text size for every app");
        int heard = 0;
        Action changed = () => heard++;
        Platform.PreferencesChanged += changed;
        SystemDisplay.Post();
        Platform.PreferencesChanged -= changed;
        SystemDisplay.Post();
        heard.Should().Be(1);
    });

    [Fact]
    public void Windows_tells_a_hidden_window_when_a_setting_changes_and_a_registry_key_is_watched()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw Xunit.Sdk.SkipException.ForSkip("Windows's own messages and registry");
        }

        int told = 0;
        WinSettings.Listen(() => Interlocked.Increment(ref told));
        try
        {
            WinSettings.Post();
            told.Should().Be(1);
        }
        finally { WinSettings.Stop(); }

        string path = @"Software\Iodine.CSUI.Tests\" + Guid.NewGuid().ToString("N");
        WinSettings.RegistryWatch.Of(path, static () => { }).Should().BeNull("there is no such key yet");
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
        try
        {
            using var changed = new SemaphoreSlim(0);
            using var watch = WinSettings.RegistryWatch.Of(path, () => changed.Release());
            foreach (int percent in new[] { 125, 150 })
            {
                key.SetValue("TextScaleFactor", percent);
                changed.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).Should().BeTrue("each change is heard, not only the first");
            }

            using var came = new SemaphoreSlim(0);
            using var above = WinSettings.RegistryWatch.Of(path, () => came.Release(), WinSettings.RegistryWatch.Keys);
            using var inside = key.CreateSubKey("Accessibility");
            came.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).Should().BeTrue("a key that wasn't there is heard as it comes");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Iodine.CSUI.Tests"); }
    }

    [Theory]
    [InlineData(null, 1), InlineData(100, 1), InlineData(125, 1.25f), InlineData(225, 2.25f), InlineData(0, 1), InlineData(900, 1)]
    public void Windows_keeps_the_text_size_as_a_percentage_and_nothing_until_it_changes(int? percent, float scale) =>
        SystemDisplay.OfPercent(percent).Should().Be(scale);

    [Theory]
    [InlineData(14, 0.82f), InlineData(15, 0.88f), InlineData(16, 0.94f), InlineData(17, 1), InlineData(19, 1.12f), InlineData(21, 1.24f)]
    [InlineData(23, 1.35f), InlineData(28, 1.65f), InlineData(33, 1.94f), InlineData(40, 2.35f), InlineData(47, 2.76f), InlineData(53, 3.12f)]
    public void Body_text_is_as_large_as_an_iPhone_draws_its_own_at_each_of_its_twelve_text_sizes(double body, float scale)
    {
        SystemDisplay.OfBody(body).Should().BeApproximately(scale, 0.006f);
        TextStyle.Scaled(17, SystemDisplay.OfBody(body) - 1).Should().BeApproximately((float)body, 0.001f);
    }

    [Theory]
    [InlineData(0), InlineData(-17), InlineData(double.NaN), InlineData(double.PositiveInfinity)]
    public void A_body_size_that_isnt_one_leaves_text_at_its_usual_size(double body) =>
        SystemDisplay.OfBody(body).Should().Be(1);

    [Fact]
    public void Windows_keeps_the_accents_seven_shades_from_the_lightest_as_red_green_blue_and_a_byte_it_doesnt_use()
    {
        byte[] palette =
        [
            0x99, 0xEB, 0xFF, 0x00, 0x4C, 0xC2, 0xFF, 0x00, 0x00, 0x91, 0xF8, 0x00, 0x00, 0x78, 0xD4, 0x00,
            0x00, 0x67, 0xC0, 0x00, 0x00, 0x3E, 0x92, 0x00, 0x00, 0x1A, 0x68, 0x00, 0xF7, 0x63, 0x0C, 0x00,
        ];
        SystemAccent.OfPalette(palette).Should().Be(new AccentShades(Rgba.Hex(0x99EBFF), Rgba.Hex(0x4CC2FF), Rgba.Hex(0x0091F8),
            Rgba.Hex(0x0078D4), Rgba.Hex(0x0067C0), Rgba.Hex(0x003E92), Rgba.Hex(0x001A68)));
        SystemAccent.OfPalette(palette.AsSpan(0, 27)).Should().BeNull();
        SystemAccent.OfPalette([]).Should().BeNull();
    }

    [Fact]
    public void The_accents_shades_are_there_with_the_accent_on_Windows_and_nowhere_else() => TestWindow.Run(() =>
    {
        if (OperatingSystem.IsWindows() && Platform.AccentShades is { } shades)
        {
            Platform.AccentColor.Should().Be(shades.Accent);
        }
        else
        {
            Platform.AccentShades.Should().BeNull();
        }
    });

    public static TheoryData<string, double, SystemPreferences> Desktops => new()
    {
        { "org.freedesktop.appearance reduced-motion", 1, new SystemPreferences { ReduceMotion = true } },
        { "org.freedesktop.appearance reduced-motion", 0, SystemPreferences.None },
        { "org.gnome.desktop.interface enable-animations", 0, new SystemPreferences { ReduceMotion = true } },
        { "org.gnome.desktop.interface enable-animations", 1, SystemPreferences.None },
        { "org.kde.kdeglobals.KDE AnimationDurationFactor", 0, new SystemPreferences { ReduceMotion = true } },
        { "org.kde.kdeglobals.KDE AnimationDurationFactor", 0.5, SystemPreferences.None },
        { "org.freedesktop.appearance contrast", 1, new SystemPreferences { IncreaseContrast = true } },
        { "org.gnome.desktop.a11y.interface high-contrast", 1, new SystemPreferences { IncreaseContrast = true } },
        { "org.gnome.desktop.interface text-scaling-factor", 1.25, new SystemPreferences { TextScale = 1.25f } },
        { "org.gnome.desktop.interface text-scaling-factor", 0, SystemPreferences.None },
    };

    [Theory, MemberData(nameof(Desktops))]
    public void A_Linux_desktop_says_it_in_the_shared_settings_or_its_own(string setting, double value, SystemPreferences means) =>
        LinuxSettings.Understand(new Dictionary<string, double> { [setting] = value }).Should().Be(means);
}
