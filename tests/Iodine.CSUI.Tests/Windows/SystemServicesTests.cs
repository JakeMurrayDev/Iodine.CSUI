using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What the system lends an app, as far as it can be had without its screens: files kept for the next start, pictures read by
/// the system's decoders, what a share sheet is given, and power. On a Mac the same Objective-C code runs as on an iPhone.
/// </summary>
public sealed class SystemServicesTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("iodine-services-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A picture whose left half is red and whose right half is half transparent blue.</summary>
    string Picture(string name, int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            bool left = i % width < width / 2;
            rgba[i * 4] = left ? (byte)255 : (byte)0;
            rgba[i * 4 + 2] = left ? (byte)0 : (byte)255;
            rgba[i * 4 + 3] = left ? (byte)255 : (byte)128;
        }

        string path = Path.Combine(_folder, name);
        Png.Write(path, width, height, rgba);
        return path;
    }

    static (byte R, byte G, byte B, byte A) At(ImageData image, int x, int y)
    {
        var p = image.Pixels.Span.Slice((y * image.Width + x) * 4, 4);
        return (p[0], p[1], p[2], p[3]);
    }

    [Fact]
    public void A_kept_file_is_found_again()
    {
        string path = Write("Notes.txt", "hello"), kept = PickedFiles.Keep(path);
        File.ReadAllText(PickedFiles.Find(kept)!).Should().Be("hello");
        if (!OperatingSystem.IsMacOS())
        {
            kept.Should().Be(path);
        }

        File.Delete(path);
        PickedFiles.Find(kept).Should().BeNull();
        PickedFiles.LetGo(path);
    }

    [Fact]
    public void A_kept_file_is_found_where_it_was_moved()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        string path = Write("Before.txt", "moved"), kept = PickedFiles.Keep(path);
        string moved = Path.Combine(_folder, "Elsewhere", "After.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(path, moved);
        string found = PickedFiles.Find(kept)!;
        Path.GetFileName(found).Should().Be("After.txt");
        File.ReadAllText(found).Should().Be("moved");
        PickedFiles.LetGo(found);
    }

    [Fact]
    public void A_file_in_a_chosen_folder_is_kept_by_the_folder()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        string inside = Write(Path.Combine("Album", "2026", "One.txt"), "one"), album = Path.Combine(_folder, "Album");
        int held = PickedFiles.Held;
        var pool = ObjC.PoolPush();
        PickedFiles.Hold(PickedFiles.Url(album)).Should().Be(album);
        PickedFiles.Hold(PickedFiles.Url(album));
        ObjC.PoolPop(pool);
        PickedFiles.Held.Should().Be(held + 1, "the leave is taken once");

        string kept = PickedFiles.Keep(inside);
        kept.Should().EndWith(":" + Path.Combine("2026", "One.txt"), "iOS gives no leave for the file, only for the folder");
        PickedFiles.LetGo(album);
        PickedFiles.Held.Should().Be(held);
        string found = PickedFiles.Find(kept)!;
        File.ReadAllText(found).Should().Be("one");
        PickedFiles.Held.Should().Be(held + 1);
        PickedFiles.LetGo(Path.GetDirectoryName(Path.GetDirectoryName(found))!);
        PickedFiles.Held.Should().Be(held);
    }

    [Fact]
    public void A_document_another_app_opens_is_read_by_the_very_url_that_came_with_it()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        string path = Write("Report.txt", "from Files");
        var place = new SceneBook<PlatformWindow>.Place("A", isExternal: false);
        var pool = ObjC.PoolPush();
        var url = PickedFiles.Url(path);
        UIKitScenes.Open(place, url);

        place.Opens.Should().Equal(path);
        PickedFiles.HeldAs(path).Should().Be(url, "the leave to read it is that URL's, and no URL made from it has it");
        PickedFiles.LetGo(path);
        ObjC.PoolPop(pool);
    }

    [Theory]
    [InlineData(null), InlineData(""), InlineData("bookmark:"), InlineData("bookmark:not base64:"), InlineData("bookmark:AAAA:"), InlineData("/nowhere/at all")]
    public void What_was_never_kept_is_not_found(string? kept) => PickedFiles.Find(kept).Should().BeNull();

    [Fact]
    public void A_file_that_is_not_there_cannot_be_kept()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        FluentActions.Invoking(() => PickedFiles.Keep(Path.Combine(_folder, "none"))).Should().ThrowExactly<IOException>().WithMessage("Iodine: *");
    }

    [Fact]
    public void A_file_is_fetched_before_it_is_handed_over()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        int blocks = NativeBlock.Alive;
        DocumentSheet.Fetch(Write("Here.txt", "here"));
        DocumentSheet.Fetch(_folder);
        FluentActions.Invoking(() => DocumentSheet.Fetch(Path.Combine(_folder, "none", "at all"))).Should().NotThrow<NullReferenceException>();
        NativeBlock.Alive.Should().Be(blocks);
    }

    [Fact]
    public void Filters_become_the_types_a_phone_offers()
    {
        DocumentSheet.TypesOf([]).Should().Equal("public.data");
        DocumentSheet.TypesOf([new("Images", "png;jpg"), new("Photos", "JPG; heic")]).Should().Equal("png", "jpg", "heic");
        DocumentSheet.TypesOf([new("Images", "png"), new("Any", "*")]).Should().Equal("public.data");
    }

    [Fact]
    public void A_file_to_save_is_offered_a_name()
    {
        DocumentSheet.NameFor([], null).Should().Be("Untitled");
        DocumentSheet.NameFor([new("Text", "txt;md")], null).Should().Be("Untitled.txt");
        DocumentSheet.NameFor([new("Text", "txt")], Path.Combine(_folder, "Board.md")).Should().Be("Board.md");
        DocumentSheet.NameFor([new("Text", "txt")], _folder).Should().Be("Untitled.txt");
    }

    [Fact]
    public async Task A_photo_comes_as_large_as_asked()
    {
        var photo = new PickedMedia(Picture("Wide.png", 400, 200));
        (photo.IsVideo, photo.Name).Should().Be((false, "Wide.png"));
        var small = await photo.LoadImage(100, cancel: TestContext.Current.CancellationToken);
        (small.Width, small.Height).Should().Be((100, 50));
        At(small, 10, 25).Should().Be((255, 0, 0, 255));
        var half = At(small, 90, 25);
        half.A.Should().BeCloseTo(128, 1);
        half.B.Should().BeCloseTo(128, 1, "the colours are multiplied by alpha, as the framework's are");

        var whole = await photo.LoadImage(cancel: TestContext.Current.CancellationToken);
        (whole.Width, whole.Height).Should().Be((400, 200), "it is never enlarged");
        await FluentActions.Awaiting(() => photo.LoadImage(0)).Should().ThrowExactlyAsync<ArgumentOutOfRangeException>();
    }

    /// <summary>A JPEG of 32 by 16 pixels, red at the left and blue at the right, that says it was taken with the camera turned a quarter.</summary>
    const string Turned =
        "/9j/4AAQSkZJRgABAQAASABIAAD/4QBYRXhpZgAATU0AKgAAAAgAAgESAAMAAAABAAYAAIdpAAQAAAABAAAAJgAAAAAAA6ABAAMAAAABAAEAAKACAAQAAAABAAAAIKADAAQAAAABAAAA" +
        "EAAAAAD/7QA4UGhvdG9zaG9wIDMuMAA4QklNBAQAAAAAAAA4QklNBCUAAAAAABDUHYzZjwCyBOmACZjs+EJ+/8AAEQgAEAAgAwEiAAIRAQMRAf/EAB8AAAEFAQEBAQEBAAAAAAAAAAAB" +
        "AgMEBQYHCAkKC//EALUQAAIBAwMCBAMFBQQEAAABfQECAwAEEQUSITFBBhNRYQcicRQygZGhCCNCscEVUtHwJDNicoIJChYXGBkaJSYnKCkqNDU2Nzg5OkNERUZHSElKU1RVVldYWVpj" +
        "ZGVmZ2hpanN0dXZ3eHl6g4SFhoeIiYqSk5SVlpeYmZqio6Slpqeoqaqys7S1tre4ubrCw8TFxsfIycrS09TV1tfY2drh4uPk5ebn6Onq8fLz9PX29/j5+v/EAB8BAAMBAQEBAQEBAQEA" +
        "AAAAAAABAgMEBQYHCAkKC//EALURAAIBAgQEAwQHBQQEAAECdwABAgMRBAUhMQYSQVEHYXETIjKBCBRCkaGxwQkjM1LwFWJy0QoWJDThJfEXGBkaJicoKSo1Njc4OTpDREVGR0hJSlNU" +
        "VVZXWFlaY2RlZmdoaWpzdHV2d3h5eoKDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uLj5OXm5+jp6vLz9PX29/j5+v/bAEMABgYGBgYG" +
        "CgYGCg4KCgoOEg4ODg4SFxISEhISFxwXFxcXFxccHBwcHBwcHCIiIiIiIicnJycnLCwsLCwsLCwsLP/bAEMBBwcHCwoLEwoKEy4fGh8uLi4uLi4uLi4uLi4uLi4uLi4uLi4uLi4uLi4u" +
        "Li4uLi4uLi4uLi4uLi4uLi4uLi4uLv/dAAQAAv/aAAwDAQACEQMRAD8A86ooor44/pE4Ciiiv7CP5WP/2Q==";

    [Fact]
    public async Task A_photo_taken_sideways_stands_upright()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        string path = Path.Combine(_folder, "Turned.jpg");
        File.WriteAllBytes(path, Convert.FromBase64String(Turned));
        var image = await new PickedMedia(path).LoadImage(cancel: TestContext.Current.CancellationToken);
        (image.Width, image.Height).Should().Be((16, 32));
        var (top, bottom) = (At(image, 8, 4), At(image, 8, 28));
        (top.R > 200 && top.B < 60).Should().BeTrue($"{top} is red");
        (bottom.B > 200 && bottom.R < 60).Should().BeTrue($"{bottom} is blue");
    }

    [Fact]
    public async Task A_photo_is_saved_beside_others_of_its_name()
    {
        var photo = new PickedMedia(Picture("Sea.png", 8, 8));
        string album = Path.Combine(_folder, "Album");
        var cancel = TestContext.Current.CancellationToken;
        (await photo.Save(album, cancel)).Should().Be(Path.Combine(album, "Sea.png"));
        (await photo.Save(album, cancel)).Should().Be(Path.Combine(album, "Sea 2.png"));
        Directory.GetFiles(album).Should().HaveCount(2);
    }

    [Fact]
    public async Task What_the_photo_picker_hands_over_is_loaded_when_asked()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var cancel = TestContext.Current.CancellationToken;
        var photo = Provided(Picture("Provided.png", 300, 600));
        photo.IsVideo.Should().BeFalse();
        var image = await photo.LoadImage(200, cancel: cancel);
        (image.Width, image.Height).Should().Be((100, 200));
        At(image, 10, 100).Should().Be((255, 0, 0, 255));
        string saved = await photo.Save(Path.Combine(_folder, "Saved"), cancel);
        new FileInfo(saved).Length.Should().BeGreaterThan(100);

        await FluentActions.Awaiting(() => photo.LoadImage(200, cancel: new CancellationToken(canceled: true))).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => Provided(Write("Broken.png", "not a picture")).LoadImage(200, cancel: cancel)).Should().ThrowExactlyAsync<InvalidDataException>();
    }

    static PickedMedia Provided(string path)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var provider = ObjC.Send(ObjC.Send(ObjC.Class("NSItemProvider"), "alloc"), ObjC.Selector("initWithContentsOfURL:"), PickedFiles.Url(path));
            var media = new PickedMedia(provider);
            ObjC.Release(provider);
            return media;
        }
        finally { ObjC.PoolPop(pool); }
    }

    [Fact]
    public void A_desktop_offers_the_formats_it_can_show()
    {
        MediaPicker.FilterFor(MediaKinds.Images).Pattern.Split(';').Should().Contain(["png", "jpg"]).And.NotContain("mp4");
        MediaPicker.FilterFor(MediaKinds.Videos).Pattern.Split(';').Should().Contain("mp4").And.NotContain("png");
        MediaPicker.FilterFor(MediaKinds.All).Pattern.Split(';').Should().Contain(["png", "mp4"]);
        FluentActions.Invoking(() => { _ = MediaPicker.Pick(0); }).Should().ThrowExactly<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => { _ = MediaPicker.Pick(limit: -1); }).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Colours_taken_apart_from_their_alpha_come_back()
    {
        byte[] straight = [200, 100, 50, 255, 200, 100, 50, 128, 9, 9, 9, 0];
        var image = ImageData.FromRgba(3, 1, straight, premultiplied: false);
        var back = image.Straight();
        back[..4].Should().Equal(straight[..4]);
        back[4].Should().BeCloseTo(200, 1);
        back[5].Should().BeCloseTo(100, 1);
        back[8..].Should().Equal([0, 0, 0, 0], "nothing is left of a colour nobody sees");
    }

    [Fact]
    public void What_is_shared_is_checked_first()
    {
        ShareSheet.IsSupported.Should().Be(OperatingSystem.IsMacOS());
        FluentActions.Invoking(() => ShareItem.Link(new Uri("page", UriKind.Relative))).Should().ThrowExactly<ArgumentException>();
        FluentActions.Invoking(() => ShareItem.File(Path.Combine(_folder, "none"))).Should().ThrowExactly<FileNotFoundException>();
        FluentActions.Invoking(() => { _ = ShareSheet.Show([]); }).Should().ThrowExactly<ArgumentException>();
        if (!ShareSheet.IsSupported)
        {
            FluentActions.Invoking(() => { _ = ShareSheet.Show([ShareItem.Text("hi")]); }).Should().ThrowExactly<PlatformNotSupportedException>().WithMessage("Iodine: *");
        }
    }

    [Fact]
    public void A_share_sheet_is_given_the_systems_own_kinds()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        ObjC.LoadAppKit().Should().BeTrue();
        var pool = ObjC.PoolPush();
        try
        {
            var items = ShareSheet.ToNative([ShareItem.Text("Hello"), ShareItem.Link(new Uri("https://example.com/a?b=c")), ShareItem.File(Write("A.txt", "a")),
                ShareItem.Image(ImageData.FromRgba(4, 2, new byte[32], premultiplied: true))], "NSImage");
            IntPtr Item(int i) => ObjC.SendInt(items, ObjC.Selector("objectAtIndex:"), i);
            ObjC.GetInt(items, ObjC.Selector("count")).Should().Be(4);
            ObjC.String(Item(0)).Should().Be("Hello");
            ObjC.String(ObjC.Send(Item(1), "absoluteString")).Should().Be("https://example.com/a?b=c");
            ObjC.GetBool(Item(2), ObjC.Selector("isFileURL")).Should().Be(1);
            ObjC.ClassName(Item(3)).Should().Be("NSImage");
            FluentActions.Invoking(() => ShareSheet.ToNative([default], "NSImage")).Should().ThrowExactly<ArgumentException>();
        }
        finally { ObjC.PoolPop(pool); }
    }

    [Fact]
    public void A_Mac_share_menu_that_is_dismissed_answers()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            var (target, picker) = MacSharePicker.Make([ShareItem.Text("Hello")], out _);
            int open = MacSharePicker.Open;
            ObjC.Send(target, ObjC.Selector("sharingServicePicker:didChooseSharingService:"), picker, 0);
            MacSharePicker.Open.Should().Be(open - 1);
            ObjC.Send(target, ObjC.Selector("sharingServicePicker:didChooseSharingService:"), picker, 0);
            MacSharePicker.Open.Should().Be(open - 1, "it answers once");
        }
        finally { ObjC.PoolPop(pool); }
    }

    static readonly List<string> s_called = [];

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Called(IntPtr block)
    {
        try { s_called.Add(NativeBlock.Target<string>(block)); }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [Fact]
    public unsafe void A_block_lives_as_long_as_its_last_copy()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var pool = ObjC.PoolPush();
        try
        {
            int alive = NativeBlock.Alive;
            IntPtr operation;
            using (var block = new NativeBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&Called, "first"))
            {
                operation = ObjC.Send(ObjC.Send(ObjC.Class("NSBlockOperation"), ObjC.Selector("blockOperationWithBlock:"), block.Pointer), "retain");
            }

            NativeBlock.Alive.Should().Be(alive + 1);
            ObjC.Send(operation, "start");
            NativeCallback.Rethrow();
            s_called.Should().Equal("first");
            ObjC.Release(operation);
        }
        finally { ObjC.PoolPop(pool); }
    }

    [Fact]
    public void Power_is_scarce_in_low_power_mode_and_when_hot()
    {
        new PowerState(false, HeatLevel.Fair).IsScarce.Should().BeFalse();
        new PowerState(true, HeatLevel.Normal).IsScarce.Should().BeTrue();
        new PowerState(false, HeatLevel.Serious).IsScarce.Should().BeTrue();
        SystemPower.HeatOf(0).Should().Be(HeatLevel.Normal);
        SystemPower.HeatOf(3).Should().Be(HeatLevel.Critical);
        SystemPower.HeatOf(9).Should().Be(HeatLevel.Critical);
        SystemPower.HeatOf(-1).Should().Be(HeatLevel.Normal);
    }

    [Fact]
    public void Power_is_followed_and_told_once() => TestWindow.Run(() =>
    {
        int told = 0;
        void Heard() => told++;
        SystemPower.Pretend = new PowerState(false, HeatLevel.Normal);
        try
        {
            Platform.PowerChanged += Heard;
            SystemPower.Tell();
            told = 0;
            SystemPower.Pretend = new PowerState(true, HeatLevel.Fair);
            SystemPower.Tell();
            SystemPower.Tell();
            told.Should().Be(1);
            Platform.Power.Should().Be(new PowerState(true, HeatLevel.Fair));

            Node label = default;
            using var w = new TestWindow(() => Div().Child(label = Text(() => Power.IsScarce ? "less" : "all")));
            string? Shown() => label.Store.GetText(label);
            Shown().Should().Be("all", "a test's window doesn't follow the system");
            Power.Hear(Platform.Power);
            w.Draw();
            (Shown(), Power.LowPower, Power.Heat).Should().Be(("less", true, HeatLevel.Fair));
            Power.Set(default);
            Power.Hear(Platform.Power);
            w.Draw();
            Shown().Should().Be("all", "what the app set stays until the system says something new");
        }
        finally
        {
            Platform.PowerChanged -= Heard;
            SystemPower.Pretend = null;
            SystemPower.Tell();
        }
    });
}
