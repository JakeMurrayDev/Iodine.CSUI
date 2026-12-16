using System.Diagnostics;
using System.Runtime.CompilerServices;

using AwesomeAssertions;

using Xunit;

namespace Iodine.CSUI.Tests;

public sealed class ImageLoadTests : IDisposable
{
    readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("iodine-images-");

    public void Dispose() => _folder.Delete(recursive: true);

    string File(string name, int side, byte shade = 200)
    {
        string path = Path.Combine(_folder.FullName, name);
        var pixels = new byte[side * side * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(shade + i / 4 % 7);
            pixels[i + 1] = shade;
            pixels[i + 2] = (byte)(i / (side * 4));
            pixels[i + 3] = 255;
        }

        Png.Write(path, side, side, pixels);
        return path;
    }

    static CancellationToken Ended => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_hundred_loads_of_ten_files_decode_ten_images()
    {
        var files = Enumerable.Range(0, 10).Select(i => File(i + ".png", 64, (byte)(i * 20))).ToArray();

        var images = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => ImageData.LoadAsync(files[i % 10], Ended)));

        images.Distinct(ReferenceEqualityComparer.Instance).Should().HaveCount(10);
        (await ImageData.LoadAsync(files[3], Ended)).Should().BeSameAs(images[3], "it is still in use");
        GC.KeepAlive(images);
    }

    [Fact]
    public async Task Giving_up_on_a_load_leaves_it_to_the_others_waiting_for_it()
    {
        string file = File("large.png", 900);
        using var leaves = new CancellationTokenSource();
        var first = ImageData.LoadAsync(file, leaves.Token);
        var second = ImageData.LoadAsync(file, Ended);
        await leaves.CancelAsync();

        (await second).Width.Should().Be(900);
        await Task.WhenAny(first);
        (first.IsCanceled || first.IsCompletedSuccessfully).Should().BeTrue();
        (await ImageData.LoadAsync(file, Ended)).Width.Should().Be(900);
    }

    [Fact]
    public async Task A_load_everyone_gave_up_on_can_be_asked_for_again()
    {
        string file = File("large.png", 900);
        for (int i = 0; i < 20; i++)
        {
            using var leaves = new CancellationTokenSource();
            var load = ImageData.LoadAsync(file, leaves.Token);
            await leaves.CancelAsync();
            await Task.WhenAny(load);
        }

        (await ImageData.LoadAsync(file, Ended)).Width.Should().Be(900);
    }

    [Fact]
    public async Task A_file_that_changed_is_read_again_and_a_failure_is_not_kept()
    {
        string file = File("face.png", 32);
        var before = await ImageData.LoadAsync(file, Ended);
        File("face.png", 48);
        (await ImageData.LoadAsync(file, Ended)).Width.Should().Be(48);
        before.Width.Should().Be(32);

        string late = Path.Combine(_folder.FullName, "late.png");
        await FluentActions.Awaiting(() => ImageData.LoadAsync(late, Ended)).Should().ThrowAsync<FileNotFoundException>();
        File("late.png", 16);
        (await ImageData.LoadAsync(late, Ended)).Width.Should().Be(16);
    }

    [Fact]
    public async Task Images_nothing_uses_are_forgotten()
    {
        for (int round = 0; round < 8; round++)
        {
            await LoadAndDrop(round);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        ImageLoads.Remembered.Should().BeLessThan(300, "400 files were loaded and none is in use");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    async Task LoadAndDrop(int round)
    {
        for (int i = 0; i < 50; i++)
        {
            await ImageData.LoadAsync(File($"{round}-{i}.png", 2), Ended);
        }
    }

    [Fact]
    public void Loading_never_opens_the_file_on_the_caller_s_thread()
    {
        if (OperatingSystem.IsWindows())
        {
            throw Xunit.Sdk.SkipException.ForSkip("A file that blocks while it opens is made with mkfifo");
        }

        string pipe = Path.Combine(_folder.FullName, "slow.png");
        using (var make = Process.Start("mkfifo", pipe))
        {
            make.WaitForExit();
        }

        Task<ImageData>? load = null;
        var caller = new Thread(() => load = ImageData.LoadAsync(pipe)) { IsBackground = true };
        caller.Start();
        bool returned = caller.Join(TimeSpan.FromSeconds(10));
        using (var write = new FileStream(pipe, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            write.Write(System.IO.File.ReadAllBytes(File("source.png", 8)));
        }

        returned.Should().BeTrue();
        load.Should().NotBeNull();
    }

    [Fact]
    public void An_image_decoded_or_made_from_pixels_is_ready_to_place()
    {
        var decoded = ImageData.Load(File("photo.png", 1500));
        var made = ImageData.FromRgba(decoded.Width, decoded.Height, decoded.Pixels.ToArray(), premultiplied: true);
        var pages = new ImagePages();
        pages.Place(ImageData.Load(File("other.png", 300)));

        long before = GC.GetAllocatedBytesForCurrentThread();
        var slot = pages.Place(decoded);
        long placed = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        var other = pages.Place(made);
        long placedMade = GC.GetAllocatedBytesForCurrentThread() - before;

        placed.Should().BeLessThan(64 << 10, "its smaller versions were made as it was decoded");
        placedMade.Should().BeLessThan(64 << 10, "its smaller versions were made with it");
        var a = Page(pages, slot).Uploads;
        var b = Page(pages, other).Uploads;
        a.Should().HaveCount(11).And.HaveSameCount(b);
        for (int i = 0; i < a.Count; i++)
        {
            (a[i].Level, a[i].W, a[i].H).Should().Be((b[i].Level, b[i].W, b[i].H));
            a[i].Pixels.AsSpan().SequenceEqual(b[i].Pixels).Should().BeTrue();
        }
    }

    static ImagePages.Page Page(ImagePages pages, ImageSlot slot) =>
        Enumerable.Range(0, pages.PageCount).Select(pages.PageAt).Single(p => p.Id == slot.Page);
}
