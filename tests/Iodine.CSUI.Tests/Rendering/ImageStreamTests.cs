using System.Runtime.ExceptionServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Pictures whose pixels keep changing: written on any thread, drawn by the windows that show them without a repaint.</summary>
public sealed class ImageStreamTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static byte[] Frame(byte r, byte g, byte b, int pixels = 16)
    {
        var frame = new byte[pixels * 4];
        for (int i = 0; i < frame.Length; i += 4)
        {
            (frame[i], frame[i + 1], frame[i + 2], frame[i + 3]) = (r, g, b, 255);
        }

        return frame;
    }

    static void Elsewhere(Action write)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try { write(); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        });
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    static void Show(Func<Node> content, Action<SignalWindow, WindowHostTests.RecordingHost, Dispatcher> test) => TestWindow.Run(() =>
    {
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        using var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(content()));
        window.Draw();
        test(window, host, Dispatcher.Current);
    });

    [Fact]
    public void A_frame_from_another_thread_wakes_the_window_once_and_repaints_nothing()
    {
        var stream = new ImageStream(4, 4);
        Show(() => Image(stream).Size(40), (window, _, dispatcher) =>
        {
            window.IsDirty.Should().BeFalse();
            int version = window.Scene.Version;
            Elsewhere(() =>
            {
                for (byte i = 0; i < 5; i++)
                {
                    stream.Write(Frame(i, 0, 0));
                }
            });
            dispatcher.RunDue().Should().Be(1);
            window.IsDirty.Should().BeTrue();
            window.Draw().Should().BeTrue();
            window.Scene.Version.Should().Be(version);
            window.IsDirty.Should().BeFalse();

            stream.Write(Frame(9, 0, 0));
            dispatcher.RunDue().Should().Be(1);
            window.IsDirty.Should().BeTrue();
        });
    }

    [Fact]
    public void A_stream_out_of_sight_leaves_the_window_asleep()
    {
        var stream = new ImageStream(4, 4);
        var shown = new Signal<bool>(true);
        Show(() => Image(stream).Size(40).Hidden(() => !shown.Value), (window, _, dispatcher) =>
        {
            stream.WatchCount.Should().Be(1);
            shown.Value = false;
            window.Draw();
            stream.WatchCount.Should().Be(0);
            stream.Write(Frame(1, 2, 3));
            dispatcher.RunDue().Should().Be(0);
            window.IsDirty.Should().BeFalse();
            shown.Value = true;
            window.Draw();
            stream.WatchCount.Should().Be(1);
            window.Dispose();
            stream.WatchCount.Should().Be(0);
        });
    }

    [Fact]
    public void A_stream_is_sized_like_an_image()
    {
        var stream = new ImageStream(8, 4);
        Node natural = default, narrow = default;
        Show(() => Div().FlexCol().ItemsStart().Children(natural = Image(stream), narrow = Image(stream).W(4)), (_, _, _) =>
        {
            (natural.Layout.Width, natural.Layout.Height).Should().Be((8, 4));
            (narrow.Layout.Width, narrow.Layout.Height).Should().Be((4, 2));
        });
    }

    [Fact]
    public void Writing_and_showing_frames_allocates_nothing()
    {
        var stream = new ImageStream(64, 64);
        var frame = Frame(1, 2, 3, 64 * 64);
        Show(() => Image(stream).Size(40), (window, _, dispatcher) =>
        {
            for (int i = 0; i < 40; i++)
            {
                Step();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                Step();
            }

            (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);

            void Step()
            {
                stream.Write(frame);
                dispatcher.RunDue();
                window.Draw();
            }
        });
    }

    [Fact]
    public void A_stream_takes_only_whole_frames_of_a_size_a_texture_can_have()
    {
        FluentActions.Invoking(() => new ImageStream(0, 4)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new ImageStream(4, ImageData.MaxSide + 1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new ImageStream(4, 4).Write(new byte[63])).Should().Throw<ArgumentException>().WithMessage("*exactly one frame*");
    }

    [Fact]
    public void The_newest_frame_is_the_one_drawn_and_the_others_count_as_not_shown()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            var stream = new ImageStream(4, 4);
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(40, 40), 1f);
            using var window = SignalWindow.Mount(host, () => Div().SizeFull().Child(Image(stream).Fit(ImageFit.Fill).Size(40)));
            window.Draw();
            Middle(host).Should().Be((255, 255, 255), "a stream is transparent until its first frame");

            stream.Write(Frame(255, 0, 0));
            stream.Write(Frame(0, 255, 0));
            Dispatcher.Current.RunDue();
            window.Draw();
            Middle(host).Should().Be((0, 255, 0));
            (stream.FramesWritten, stream.FramesShown).Should().Be((2, 1));

            stream.Write(Frame(0, 0, 255));
            Dispatcher.Current.RunDue();
            window.Draw();
            Middle(host).Should().Be((0, 0, 255));
            (stream.FramesWritten, stream.FramesShown).Should().Be((3, 2));
        });
    }

    static (int, int, int) Middle(HeadlessHost host)
    {
        var pixels = host.ReadPixels();
        int i = ((20 * 40) + 20) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }
}
