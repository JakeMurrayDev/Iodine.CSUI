using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The Linux skin in the pixels it draws, held to what was measured of libadwaita 1.9.1's own controls.</summary>
public sealed class AdwPictureTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly TimeSpan Settled = TimeSpan.FromSeconds(1);

    void Draw(ThemeMode mode, Func<Node> build, Action<TestWindow> test)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            Adw.UseThemes(AdwAccent.Blue);
            Themes.Mode = mode;
            using var w = new TestWindow(() => Adw.Root(Div().SizeFull().FlexCol().ItemsStart().P(16).Child(build())), new Size(240, 200), 2);
            test(w);
        });
    }

    /// <summary>How far apart two colors are where they differ the most, in levels of 255.</summary>
    static float Apart(Rgba a, Rgba b) => 255 * MathF.Max(MathF.Abs(a.R - b.R), MathF.Max(MathF.Abs(a.G - b.G), MathF.Abs(a.B - b.B)));

    /// <summary>The size of what is drawn in a box in a color nearer to <paramref name="mark"/> than to <paramref name="ground"/>.</summary>
    static (float Width, float Height) Extent(Picture picture, Bounds box, Rgba mark, Rgba ground)
    {
        const float Step = 0.5f;
        float left = float.MaxValue, top = float.MaxValue, right = 0, bottom = 0;
        for (float y = box.Y + Step / 2; y < box.Bottom; y += Step)
        {
            for (float x = box.X + Step / 2; x < box.Right; x += Step)
            {
                var color = picture.ColorAt(new Point(x, y));
                if (Apart(color, mark) < Apart(color, ground))
                {
                    (left, right) = (MathF.Min(left, x - Step / 2), MathF.Max(right, x + Step / 2));
                    (top, bottom) = (MathF.Min(top, y - Step / 2), MathF.Max(bottom, y + Step / 2));
                }
            }
        }

        return (right - left, bottom - top);
    }

    static Bounds Inside(Bounds box, float by) => new(box.X + by, box.Y + by, box.Width - 2 * by, box.Height - 2 * by);

    [Fact]
    public void A_radio_buttons_dot_is_8_pixels_across_and_a_mixed_check_buttons_dash_12_by_4() => Draw(ThemeMode.Light,
        static () => Div().FlexCol().Children(
            Adw.RadioButtons(Signal(1), [(1, "One"), (2, "Two")]),
            Adw.CheckButton("All", Signal(false), indeterminate: static () => true)),
        static w =>
        {
            var picture = w.Picture();
            var (dotWidth, dotHeight) = Extent(picture, Inside(w.Get(Role.RadioButton, "One").Bounds, 4), Rgba.White, Themes.App.Accent);
            (dotWidth, dotHeight).Should().Be((8, 8));
            var (dashWidth, dashHeight) = Extent(picture, Inside(w.Get(Role.CheckBox, "All").Bounds, 3), Rgba.White, Themes.App.Accent);
            (dashWidth, dashHeight).Should().Be((12, 4));
        });

    [Fact]
    public void A_scale_is_34_pixels_high_and_its_trough_4() => Draw(ThemeMode.Light,
        static () => Div().FlexCol().Label("Around").Role(Role.Group).Child(Adw.Scale(Signal(40.0), label: "Volume").W(200)),
        static w =>
        {
            var around = w.Get(Role.Group, "Around").Bounds;
            around.Height.Should().Be(34);
            var picture = w.Picture();
            Rgba page = Themes.App.Background, trough = Accents.Mix(page, Themes.App.Text, AdwColors.Trough(Themes.App).A);
            Extent(picture, new Bounds(around.X + 20, around.Y, 20, 34), Themes.App.Accent, page).Height.Should().Be(4, "it is filled up to the knob");
            Extent(picture, new Bounds(around.X + 150, around.Y, 20, 34), trough, page).Height.Should().Be(4, "and empty after it");
        });

    static readonly Dictionary<string, Func<Func<bool>, Node>> s_faded = new()
    {
        ["suggested button"] = static off => Adw.Button("Save", AdwButtonStyle.Suggested, off, SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M2 2 L14 2 L14 14 L2 14 Z' fill='currentColor'/></svg>")),
        ["standard button"] = static off => Adw.Button("Cancel", disabled: off),
        ["destructive button"] = static off => Adw.Button("Delete", AdwButtonStyle.Destructive, off),
        ["checked check button"] = static off => Adw.CheckButton("Sync", Signal(true), disabled: off),
        ["mixed check button"] = static off => Adw.CheckButton("Sync", Signal(false), static () => true, off),
        ["check button"] = static off => Adw.CheckButton("Sync", Signal(false), disabled: off),
        ["radio buttons"] = static off => Adw.RadioButtons(Signal(1), [(1, "One"), (2, "Two")], disabled: off),
        ["switch that is on"] = static off => Adw.Switch(Signal(true), "Wi-Fi", off),
        ["switch that is off"] = static off => Adw.Switch(Signal(false), "Wi-Fi", off),
        ["switch row"] = static off => Adw.SwitchRow("Night light", Signal(true), "After sunset", off).W(200),
        ["scale"] = static off => Adw.Scale(Signal(40.0), label: "Volume", disabled: off),
        ["scale with marks"] = static off => Adw.Scale(Signal(2.0), 0, 4, marks: 5, label: "Steps", disabled: off),
    };

    public static TheoryData<string, ThemeMode> Faded()
    {
        var data = new TheoryData<string, ThemeMode>();
        foreach (string name in s_faded.Keys)
        {
            data.Add(name, ThemeMode.Light);
            data.Add(name, ThemeMode.Dark);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Faded))]
    public void A_disabled_control_fades_as_one_picture_so_its_fill_doesnt_show_through_what_lies_on_it(string control, ThemeMode mode)
    {
        const float Within = 20;
        var off = Signal(false);
        Draw(mode, () => s_faded[control](() => off.Value), w =>
        {
            w.Advance(Settled);
            var usable = w.Picture();
            off.Value = true;
            w.Advance(Settled);
            var disabled = w.Picture();
            var page = Themes.App.Background;
            float worst = 0;
            Point where = default;
            for (float y = 0.25f; y < 200; y += 0.5f)
            {
                for (float x = 0.25f; x < 240; x += 0.5f)
                {
                    float apart = Apart(disabled.ColorAt(new Point(x, y)), Accents.Mix(page, usable.ColorAt(new Point(x, y)), 0.5f));
                    if (apart > worst)
                    {
                        (worst, where) = (apart, new Point(x, y));
                    }
                }
            }

            worst.Should().BeLessThan(Within, $"at {where} the {control} is half way from the page to what it is while it can be used");
        });
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, -1)]
    public void The_focus_ring_of_a_lists_first_and_last_rows_goes_round_the_cards_corners(int row, int inward)
    {
        Node card = default;
        Draw(ThemeMode.Light, () => card = Adw.BoxedList(Adw.EntryRow("First", Signal("a")), Adw.EntryRow("Second", Signal("b")), Adw.EntryRow("Third", Signal("c"))).W(200), w =>
        {
            var box = card.WindowBounds().Box;
            w.Click(w.QueryAll(Role.TextField)[row]).Advance(Settled);
            var picture = w.Picture();
            float edge = inward > 0 ? box.Y : box.Bottom, along = 12 - 11 * MathF.Sqrt(0.5f);
            var ring = picture.ColorAt(new Point(box.X + 100, edge + inward));
            Apart(ring, picture.ColorAt(new Point(box.X + 100, edge + 5 * inward))).Should().BeGreaterThan(40, "the ring shows along the row's edge");
            Apart(picture.ColorAt(new Point(box.X + along, edge + along * inward)), ring).Should().BeLessThan(20, "and at its corner before the text");
            Apart(picture.ColorAt(new Point(box.Right - along, edge + along * inward)), ring).Should().BeLessThan(20, "and at the one after it");
        });
    }
}
