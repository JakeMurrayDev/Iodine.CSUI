using System.Runtime.ExceptionServices;

using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The textures that a blur and glass are made in, one set for each size of what they read: how many there are while a
/// sheet slides in or grows, and when they go. The first runs left a set behind at each size, 178 MB for one slide.
/// </summary>
[Collection(AllocationBudgets.Name)]
public class ScratchTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Frames = 40;

    sealed class Sheet : IDisposable
    {
        readonly Signal<float> _top = Signal(874f), _height = Signal(600f);
        readonly Signal<bool> _shown = Signal(true);
        readonly Signal<int> _tick = Signal(0);
        readonly SignalWindow _window;

        public readonly HeadlessHost Host;
        public long Most;

        public Sheet(GpuContext gpu, bool glass)
        {
            Host = new HeadlessHost(gpu, TextSystem.CreateDefault(), new Size(402, 874), 2);
            _window = SignalWindow.Mount(Host, () => Div().SizeFull().Bg(Rgba.White).Children(
                Div().Absolute().Left(0).Top(300).W(200).H(300).Bg(Rgba.Hex(0x2563EB)),
                Div().Absolute().Left(0).Top(0).W(10).H(10).Bg(Rgba.Black).Transform(() => Transform.Translate(_tick.Value % 5, 0)),
                Div().Absolute().SizeFull().Show(() => _shown.Value, () => Panel(glass))));
            Draw();
        }

        public long Held => Host.Renderer.ScratchHeld.Bytes;

        Node Panel(bool glass)
        {
            var panel = Div().Absolute().Left(0).Top(0).W(402).H(() => _height.Value).Rounded(38)
                .Transform(() => Transform.Translate(0, _top.Value));
            return glass ? panel.Glass() : panel.BackdropBlur(20);
        }

        public void Draw()
        {
            _tick.Value++;
            _window.Draw();
            Most = Math.Max(Most, Held);
        }

        public void Place(float top, float height)
        {
            _top.Value = top;
            _height.Value = height;
            Draw();
        }

        public void Move(bool grows, float to = 600)
        {
            Most = 0;
            for (int i = 0; i <= Frames; i++)
            {
                float left = 1 - i / (float)Frames, done = 1 - left * left * left;
                Place(874 - to * done, grows ? to * done : to);
            }
        }

        public void Show(bool shown)
        {
            _shown.Value = shown;
            Draw();
        }

        public void Dispose()
        {
            _window.Dispose();
            Host.Dispose();
        }
    }

    void With(bool glass, Action<Sheet> check)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                using var sheet = new Sheet(gpu.Gpu, glass);
                check(sheet);
            }
            catch (Exception e)
            {
                error = ExceptionDispatchInfo.Capture(e);
            }
        });
        t.Start();
        t.Join();
        error?.Throw();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_sheet_that_slides_in_or_grows_holds_little_more_than_one_at_rest(bool glass, bool grows) => With(glass, sheet =>
    {
        sheet.Move(grows);
        long most = sheet.Most;
        for (int i = 0; i < 5; i++)
        {
            sheet.Draw();
        }

        long rest = sheet.Held;
        rest.Should().BeGreaterThan(0);
        most.Should().BeLessThan((grows ? 4 : 2) * rest, "each size it passes has textures of its own, let go a few frames later");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Once_nothing_is_blurred_its_textures_go(bool glass) => With(glass, sheet =>
    {
        sheet.Move(grows: false);
        sheet.Show(false);
        for (int i = 0; i < 5; i++)
        {
            sheet.Draw();
        }

        sheet.Held.Should().Be(0, "frames without a blur count too");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_quiet_app_lets_go_of_what_its_last_frame_did_without_and_one_short_of_memory_of_all(bool glass) => With(glass, sheet =>
    {
        sheet.Move(grows: true);
        sheet.Draw();
        long shown = sheet.Held;
        TrimExcess();
        long kept = sheet.Held;
        kept.Should().BeInRange(1, shown, "the sheet is still on screen, and the next frame blurs again");

        sheet.Show(false);
        sheet.Held.Should().BeGreaterThan(0);
        TrimExcess();
        sheet.Held.Should().Be(0);

        sheet.Show(true);
        sheet.Held.Should().Be(kept);
        long driver = GpuBytes.DeviceAllocated();
        IdleTrim.OnMemoryLow();
        sheet.Held.Should().Be(0);
        if (driver >= 0)
        {
            GpuBytes.DeviceAllocated().Should().BeLessThan(driver, "the device frees them at once, not with the next frame");
        }

        sheet.Draw();
        sheet.Held.Should().Be(kept);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Textures_made_again_at_other_sizes_allocate_nothing(bool glass) => With(glass, sheet =>
    {
        Allocation.WarmUp(_ =>
        {
            sheet.Move(grows: true, to: 800);
            sheet.Move(grows: false);
            sheet.Show(false);
            for (int i = 0; i < 5; i++)
            {
                sheet.Place(870, 4);
            }

            sheet.Show(true);
        }, 1);
        sheet.Held.Should().BeLessThan(sheet.Most / 10);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        sheet.Move(grows: true, to: 700);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        bytes.Should().Be(0, "a frame of an animation allocates nothing, whatever sizes it passes");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Textures_made_again_show_what_a_first_frame_shows(bool glass)
    {
        byte[] first = [], after = [];
        With(glass, sheet =>
        {
            sheet.Place(500, 300);
            first = sheet.Host.ReadPixels();
        });
        With(glass, sheet =>
        {
            sheet.Move(grows: true);
            sheet.Move(grows: false);
            IdleTrim.OnMemoryLow();
            sheet.Move(grows: true, to: 700);
            for (int i = 0; i < 4 * Frames; i++)
            {
                sheet.Draw();
            }

            sheet.Place(500, 300);
            after = sheet.Host.ReadPixels();
        });
        int apart = 0;
        for (int y = 600; y < 1748; y++)
        {
            for (int x = 0; x < 804; x++)
            {
                int i = 4 * (y * 804 + x);
                apart = Math.Max(apart, Math.Abs(first[i] - after[i]));
            }
        }

        apart.Should().Be(0);
    }

    [Theory]
    [InlineData(100, 100f, 800, 128)]
    [InlineData(300, 300f, 800, 320)]
    [InlineData(1100, 1100f, 4000, 1152)]
    [InlineData(1206, 1458f, 1206, 1206)]
    [InlineData(700, 1206f, 1206, 1206)]
    [InlineData(600, 1206f, 1206, 640)]
    [InlineData(1, 1206f, 1206, 32)]
    [InlineData(20, 20f, 20, 20)]
    public void A_side_is_one_of_a_few_sizes_and_no_smaller_than_it_must_be(int needed, float most, int target, int side) =>
        SceneRenderer.Side(needed, most, target).Should().Be(side);

    [Fact]
    public void Every_side_holds_what_is_needed_inside_the_target()
    {
        for (int most = 1; most < 3000; most += 7)
        {
            var sizes = new HashSet<int>();
            for (int needed = 1; needed <= most; needed++)
            {
                int side = SceneRenderer.Side(needed, most, 2000);
                if (needed <= 2000)
                {
                    side.Should().BeInRange(needed, 2000);
                    sizes.Add(side);
                }
            }

            sizes.Count.Should().BeLessThan(9, $"what slides in is {most} px long");
        }
    }
}
