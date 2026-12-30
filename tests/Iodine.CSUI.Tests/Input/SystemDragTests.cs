using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a window answers when iOS lifts, drags and drops over its nodes.</summary>
public class SystemDragTests
{
    sealed record Card(string Name);

    static Node Box(float x, float y, float width = 100, float height = 40) => Div().Absolute().Left(x).Top(y).W(width).H(height);

    static TestWindow Pad(Func<Node> view)
    {
        var w = new TestWindow(view);
        w.Host.TakesHolds = true;
        return w;
    }

    static IWindowContent Asked(TestWindow w) => w.Window;

    static Node Source(float x, float y, string name) =>
        Box(x, y).Draggable(() => new Card(name)).DragOut((Card c) => c.Name.Length > 0 ? DragData.Text(c.Name) : null);

    static void Press(TestWindow w, float x, float y, PointerKind by = PointerKind.Touch) =>
        w.Window.Dispatch(new MouseDownEvent(new Point(x, y), MouseButton.Left, Pointer: by) { PointerId = by == PointerKind.Touch ? (byte)1 : (byte)0 });

    static void Move(TestWindow w, float x, float y, PointerKind by = PointerKind.Touch) =>
        w.Window.Dispatch(new MouseMoveEvent(new Point(x, y), Pointer: by) { PointerId = by == PointerKind.Touch ? (byte)1 : (byte)0 });

    [Fact]
    public void A_node_whose_drag_can_leave_is_lifted_with_its_payload_its_data_and_where_it_is()
    {
        using var w = Pad(() => Div().SizeFull().Child(Source(10, 20, "Ada").Rounded(6).Child(Div().W(20).H(20).OnClick(_ => { }))));

        var item = Asked(w).DragAt(new Point(15, 25))!;
        item.Payload.Should().Be(new Card("Ada"));
        item.Data.PlainText.Should().Be("Ada");
        (item.Region, item.Radius).Should().Be((new Bounds(10, 20, 100, 40), 6f));
        Asked(w).PlaceOf(item.Node, out var now, out _).Should().BeTrue();
        now.Should().Be(item.Region);
        Asked(w).DragAt(new Point(300, 300)).Should().BeNull();
    }

    [Fact]
    public void Nothing_is_lifted_where_there_is_no_data_or_the_node_is_disabled_or_drags_only_in_the_app()
    {
        using var w = Pad(() => Div().SizeFull().Children(
            Source(0, 0, ""),
            Source(0, 50, "Off").Disabled(),
            Box(0, 100).Draggable(() => new Card("Here"))));

        Asked(w).DragAt(new Point(5, 5)).Should().BeNull();
        Asked(w).DragAt(new Point(5, 55)).Should().BeNull();
        Asked(w).DragAt(new Point(5, 105)).Should().BeNull();
    }

    [Fact]
    public void A_hold_inside_a_node_that_drags_goes_to_what_is_held()
    {
        using var w = Pad(() => Div().SizeFull().Child(
            Source(0, 0, "Card").W(400).H(200).Children(
                Box(0, 0).OnLongPress(_ => true),
                TextField("Some text").Absolute().Left(0).Top(50).W(100).H(30),
                Box(0, 100).OnPan(_ => true))));

        Asked(w).DragAt(new Point(5, 5)).Should().BeNull("the button inside is held for itself");
        Asked(w).DragAt(new Point(5, 60)).Should().BeNull("a hold in a field selects its text");
        Asked(w).DragAt(new Point(5, 110)).Should().NotBeNull("a finger that holds still pans nothing");
        Press(w, 5, 110, PointerKind.Mouse);
        Asked(w).DragAt(new Point(5, 110)).Should().BeNull("a mouse drags a slider as soon as it moves");
        Asked(w).DragAt(new Point(200, 150)).Should().NotBeNull();
    }

    [Fact]
    public void A_finger_that_scrolls_lifts_nothing()
    {
        using var w = Pad(() => Div().SizeFull().Child(Div().W(200).H(100).OverflowYScroll().FlexCol().Children(
            Div().H(80).FlexNone().Draggable(() => new Card("Row")).DragOut((Card c) => DragData.Text(c.Name)), Div().H(500).FlexNone())));

        Press(w, 10, 50);
        Asked(w).DragAt(new Point(10, 50)).Should().NotBeNull();
        Move(w, 10, 20);
        w.Draw();
        Asked(w).DragAt(new Point(10, 20)).Should().BeNull();
    }

    [Fact]
    public void The_window_leaves_the_hold_and_the_drag_of_such_a_node_to_the_system() => TestWindow.Run(() =>
    {
        int outer = 0;
        Node own = default;
        using var w = Pad(() => Div().SizeFull().OnLongPress(_ => { outer++; return true; }).Children(
            Source(0, 0, "System"),
            own = Box(0, 100).Draggable(() => new Card("Own"))));

        Press(w, 5, 5, PointerKind.Mouse);
        Move(w, 60, 60, PointerKind.Mouse);
        w.Window.IsDragging.Should().BeFalse();
        w.Window.Dispatch(new MouseUpEvent(new Point(60, 60), MouseButton.Left));

        Press(w, 5, 5);
        w.Advance(TimeSpan.FromSeconds(1));
        outer.Should().Be(0, "the node held is the system's to lift, and what is around it hears nothing");
        w.Window.Dispatch(new MouseUpEvent(new Point(5, 5), MouseButton.Left, Pointer: PointerKind.Touch) { PointerId = 1 });

        Press(w, 5, 105, PointerKind.Mouse);
        Move(w, 60, 160, PointerKind.Mouse);
        w.Window.IsDragging.Should().BeTrue("a drag that stays in the app is the app's own");
    });

    [Fact]
    public void Where_the_system_has_no_such_drags_the_window_drags_the_node_itself()
    {
        using var w = new TestWindow(() => Div().SizeFull().Child(Source(0, 0, "Card")));

        Press(w, 5, 5, PointerKind.Mouse);
        Move(w, 60, 60, PointerKind.Mouse);
        w.Window.IsDragging.Should().BeTrue();
    }

    [Fact]
    public void A_drag_of_the_apps_shows_where_it_would_drop_and_gives_the_payload_itself()
    {
        var dropped = new List<(Card, Point)>();
        Node target = default;
        using var w = Pad(() => Div().SizeFull().Children(
            Source(0, 0, "Ada"),
            target = Box(200, 0).DragOver(static s => s.Opacity(0.5f)).OnDrop<Card>((c, at) => dropped.Add((c, at)), c => c.Name == "Ada")));

        var item = Asked(w).DragAt(new Point(5, 5))!;
        Asked(w).DragOver(new Point(210, 10), [item], false, false).Should().BeTrue();
        target.States().HasFlag(NodeStates.DragOver).Should().BeTrue();
        w.Window.DropTarget.Should().Be(target);
        Asked(w).DragOver(new Point(150, 100), [item], false, false).Should().BeFalse();
        target.States().HasFlag(NodeStates.DragOver).Should().BeFalse();

        Asked(w).DragOver(new Point(210, 10), [item], false, false);
        Asked(w).DropOwn(new Point(210, 10), item).Should().BeTrue();
        Asked(w).DragLeft();
        dropped.Should().Equal((new Card("Ada"), new Point(210, 10)));
        target.States().HasFlag(NodeStates.DragOver).Should().BeFalse();
    }

    [Fact]
    public void A_drag_of_the_apps_goes_to_a_node_that_takes_text_from_anywhere_as_its_text()
    {
        var texts = new List<string>();
        using var w = Pad(() => Div().SizeFull().Children(Source(0, 0, "Ada"), Box(200, 0).OnDrop<DroppedText>((t, _) => texts.Add(t.Text))));

        var item = Asked(w).DragAt(new Point(5, 5))!;
        Asked(w).DragOver(new Point(210, 10), [item], false, false).Should().BeTrue();
        Asked(w).DropOwn(new Point(210, 10), item).Should().BeFalse();
        Asked(w).TakerAt(new Point(210, 10), file: true).Should().BeNull();
        Asked(w).TakerAt(new Point(210, 10), file: false)!(item.Data.PlainText!);
        texts.Should().Equal("Ada");
    }

    [Fact]
    public void What_another_app_drags_goes_to_the_node_it_was_dropped_on_however_late_it_arrives()
    {
        var files = new List<string>();
        var moved = new Signal<float>(0);
        Node inner = default;
        using var w = Pad(() => Div().SizeFull().Child(
            Div().Absolute().Top(0).Bind(moved, static (n, x) => n.Left(x)).W(300).H(300).OnDrop<DroppedFile>((f, _) => files.Add("outer " + f.Path)).Child(
                inner = Box(0, 0).DragOver(static s => s.Opacity(0.5f)).OnDrop<DroppedFile>((f, _) => files.Add("inner " + f.Path), f => f.Path.EndsWith(".png", StringComparison.Ordinal)))));

        Asked(w).DragOver(new Point(10, 10), [], files: false, texts: true).Should().BeFalse();
        Asked(w).DragOver(new Point(10, 10), [], files: true, texts: false).Should().BeTrue();
        inner.States().HasFlag(NodeStates.DragOver).Should().BeTrue();

        var takes = Asked(w).TakerAt(new Point(10, 10), file: true)!;
        moved.Value = 600;
        w.Draw();
        takes("/a.png");
        takes("/a.txt");
        files.Should().Equal("inner /a.png", "outer /a.txt");
    }

    [Fact]
    public void Once_the_system_has_the_press_the_button_coming_up_clicks_nothing()
    {
        int clicks = 0;
        using var w = Pad(() => Div().SizeFull().Child(Source(0, 0, "Card").OnClick(_ => clicks++)));

        Press(w, 5, 5, PointerKind.Mouse);
        Asked(w).PressTaken();
        w.Window.Dispatch(new MouseUpEvent(new Point(5, 5), MouseButton.Left));
        clicks.Should().Be(0);
        Press(w, 5, 5, PointerKind.Mouse);
        w.Window.Dispatch(new MouseUpEvent(new Point(5, 5), MouseButton.Left));
        clicks.Should().Be(1);
    }

    [Fact]
    public void An_error_in_a_payload_goes_to_the_boundary_around_the_node_and_nothing_is_lifted()
    {
        using var w = Pad(() => Div().SizeFull().ErrorBoundary(
            () => Box(0, 0).Draggable<Card>(() => throw new InvalidOperationException("broken")).DragOut((Card c) => DragData.Text(c.Name)),
            (error, _) => Text(error.Message)));

        Asked(w).DragAt(new Point(5, 5)).Should().BeNull();
        w.Draw();
        w.GetByText("broken").Should().NotBeNull();
    }

    [Fact]
    public void A_drag_held_over_the_window_allocates_nothing()
    {
        using var w = Pad(() => Div().SizeFull().Children(Source(0, 0, "Ada"), Box(200, 0).OnDrop<Card>((_, _) => { })));
        SystemDragItem[] own = [Asked(w).DragAt(new Point(5, 5))!];
        void Hover(int from)
        {
            for (int i = 0; i < 50; i++)
            {
                Asked(w).DragOver(new Point(from + i * 2, 10), own, false, false);
            }
        }

        Hover(180);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Hover(180);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(" . ")]
    public void A_promised_file_needs_a_name(string name) =>
        FluentActions.Invoking(() => DragData.Promise(name, _ => { })).Should().ThrowExactly<ArgumentException>();

    [Theory]
    [InlineData("Report.txt", "Report.txt")]
    [InlineData(".gitignore", ".gitignore")]
    [InlineData("draft~1.txt", "draft~1.txt")]
    [InlineData("Übersicht 1.0 – 航海.pdf", "Übersicht 1.0 – 航海.pdf")]
    [InlineData("Q3: what next?.pdf", "Q3_ what next_.pdf")]
    [InlineData("C:notes.txt", "C_notes.txt")]
    [InlineData("C:\\Windows\\notes.txt", "C__Windows_notes.txt")]
    [InlineData("notes.txt:stream", "notes.txt_stream")]
    [InlineData("notes.txt::$DATA", "notes.txt__$DATA")]
    [InlineData("/etc/hosts", "_etc_hosts")]
    [InlineData("../../notes.txt", ".._.._notes.txt")]
    [InlineData("..\\..\\notes.txt", ".._.._notes.txt")]
    [InlineData("\\\\server\\share\\a.txt", "__server_share_a.txt")]
    [InlineData("\\\\.\\NUL", "__._NUL")]
    [InlineData("a*b\"c<d>e|f.txt", "a_b_c_d_e_f.txt")]
    [InlineData("a\0b\nc\u007Fd\u0085e.txt", "a_b_c_d_e.txt")]
    [InlineData("notes.txt. .", "notes.txt")]
    [InlineData("notes.txt ", "notes.txt")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("NUL.tar.gz", "_NUL.tar.gz")]
    [InlineData("Aux .txt", "_Aux .txt")]
    [InlineData("NUL. .", "_NUL")]
    [InlineData("COM1.log", "_COM1.log")]
    [InlineData("lpt9", "_lpt9")]
    [InlineData("COM\u00B9.log", "_COM\u00B9.log")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("COM10.log", "COM10.log")]
    [InlineData("Console.txt", "Console.txt")]
    public void Any_name_becomes_that_of_a_file_in_a_folder_of_its_own_on_every_platform(string name, string becomes)
    {
        string? written = null;
        var data = DragData.Promise(name, path => File.WriteAllText(written = path, "Sold: 4"));
        data.PromisedFile.Should().Be(becomes);

        var kept = data.Kept().FilePaths!.Single();
        kept.Should().Be(written);
        var folder = Path.GetDirectoryName(kept)!;
        Path.GetFileName(Path.GetDirectoryName(folder)).Should().Be("Iodine drags");
        Directory.GetFiles(folder).Should().Equal(Path.Join(folder, becomes));
        File.ReadAllText(kept).Should().Be("Sold: 4");
        Directory.Delete(folder, recursive: true);
    }

    [Theory]
    [InlineData("..", "_")]
    [InlineData("...", "_")]
    [InlineData("", "_")]
    [InlineData("C:notes.txt", "C_notes.txt")]
    public void A_dropped_file_has_a_place_of_its_own_whatever_the_other_app_calls_it(string name, string becomes)
    {
        var path = DragData.NewFile(name, DragData.Drops);
        Path.GetFileName(path).Should().Be(becomes);
        var folder = Path.GetDirectoryName(path)!;
        Path.GetFileName(Path.GetDirectoryName(folder)).Should().Be("Iodine drops");
        Directory.Delete(folder);
    }

    [Fact]
    public void What_was_written_for_other_apps_goes_once_it_is_old_and_nothing_else_does()
    {
        var root = Directory.CreateTempSubdirectory("iodine-drags-test-").FullName;
        try
        {
            var (old, now) = (DateTime.UtcNow.AddDays(-8), DateTime.UtcNow);
            string Folder(string name, DateTime made, DateTime written)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, "drags", name)).FullName;
                var file = Path.Combine(folder, "Report.txt");
                File.WriteAllText(file, "Sold: 4");
                File.SetLastWriteTimeUtc(file, written);
                Directory.SetLastWriteTimeUtc(folder, made);
                return folder;
            }

            static string Id() => Guid.NewGuid().ToString("N");
            var gone = Folder(Id(), old, old);
            string[] stay = [Folder(Id(), now, now), Folder(Id(), old, now), Folder("Holiday", old, old), Folder(Guid.NewGuid().ToString(), old, old)];
            var package = Folder(Id(), old, old);
            var inside = Path.Combine(Directory.CreateDirectory(Path.Combine(package, "Report.txt.d", "Contents")).FullName, "text");
            File.WriteAllText(inside, "Sold: 5");
            Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(inside)!, old);
            Directory.SetLastWriteTimeUtc(Path.Combine(package, "Report.txt.d"), old);
            Directory.SetLastWriteTimeUtc(package, old);
            var elsewhere = Directory.CreateDirectory(Path.Combine(root, "photos")).FullName;
            File.WriteAllText(Path.Combine(elsewhere, "a.png"), "a");
            Directory.SetLastWriteTimeUtc(elsewhere, old);
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "drags", Id()), elsewhere);
                Directory.CreateSymbolicLink(Path.Combine(root, "linked"), Path.Combine(root, "drags"));
                DragData.Clear(Path.Combine(root, "linked"), now.AddDays(-7));
                Directory.Exists(gone).Should().BeTrue("the folder of folders is a link");
            }

            DragData.Clear(Path.Combine(root, "drags"), now.AddDays(-7));
            Directory.Exists(gone).Should().BeFalse();
            stay.Should().OnlyContain(static f => File.Exists(Path.Combine(f, "Report.txt")));
            File.Exists(inside).Should().BeTrue("something in it was written to since");
            File.Exists(Path.Combine(elsewhere, "a.png")).Should().BeTrue();
            DragData.Clear(Path.Combine(root, "none"), now);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A drag and its items as UIKit gives them, which a Mac's AppKit has no class for.</summary>
    static unsafe class Stand
    {
        static readonly Dictionary<IntPtr, IntPtr> s_first = [], s_second = [];

        /// <summary>An item with a provider, and what this app put on it.</summary>
        public static IntPtr Item(IntPtr provider, IntPtr local) => Make("IodineTestDragItem", "itemProvider", "localObject", provider, local);

        /// <summary>A session with items, and the same drag as this app began it.</summary>
        public static IntPtr Session(IntPtr items, IntPtr own) => Make("IodineTestDragSession", "items", "localDragSession", items, own);

        static IntPtr Make(string name, string first, string second, IntPtr a, IntPtr b)
        {
            var cls = ObjC.DefineClass("NSObject", name, c =>
            {
                ObjC.AddMethod(c, first, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&First, "@@:");
                ObjC.AddMethod(c, second, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&Second, "@@:");
            });
            var made = ObjC.Send(ObjC.Send(ObjC.Send(cls, "alloc"), "init"), "autorelease");
            (s_first[made], s_second[made]) = (a, b);
            return made;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        static IntPtr First(IntPtr self, IntPtr cmd) => s_first[self];

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        static IntPtr Second(IntPtr self, IntPtr cmd) => s_second[self];
    }

    [Fact]
    public void A_drag_that_more_is_tapped_into_is_looked_into_again()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSItemProvider is Apple's");
        }

        var pool = ObjC.PoolPush();
        try
        {
            var items = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            void Tap(IntPtr item) => ObjC.Send(items, ObjC.Selector("addObject:"), item);
            Tap(Stand.Item(UIKitDrag.Providers(DragData.Text("Hello")).Single(), 0));

            var cargo = new UIKitDrag.Cargo();
            var others = Stand.Session(items, 0);
            cargo.See(others);
            (cargo.Own.Count, cargo.Files, cargo.Texts).Should().Be((0, false, true));
            Tap(Stand.Item(UIKitDrag.Providers(DragData.Promise("Report.pdf", _ => { })).Single(), 0));
            cargo.See(others);
            (cargo.Own.Count, cargo.Files, cargo.Texts).Should().Be((0, true, true));

            var card = new SystemDragItem(1, 0, new Card("Ada"), DragData.Text("Ada"), default, 0);
            Tap(Stand.Item(0, NativeBlock.Holding(card)));
            cargo.See(Stand.Session(items, Stand.Session(items, 0)));
            cargo.Own.Should().Equal([card]);
            cargo.Forget();
            cargo.Own.Should().BeEmpty();
        }
        finally { ObjC.PoolPop(pool); }
    }

    [Fact]
    public void What_a_lift_gave_goes_with_the_systems_item_and_no_other_object_is_taken_for_it()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("blocks are Apple's");
        }

        var item = ObjC.Send(ObjC.Send(ObjC.Class("NSMutableArray"), "alloc"), "init");
        var payload = Give(item);
        GC.Collect();
        payload.IsAlive.Should().BeTrue();
        ObjC.Release(item);
        for (int i = 0; i < 20 && payload.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        payload.IsAlive.Should().BeFalse("UIKit let go of the item, and says nothing of a lift that came to nothing");

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Give(IntPtr item)
        {
            var pool = ObjC.PoolPush();
            var given = new Card("Ada");
            var held = NativeBlock.Holding(given);
            ObjC.Send(item, ObjC.Selector("addObject:"), held);
            NativeBlock.HeldBy<Card>(held).Should().BeSameAs(given);
            NativeBlock.HeldBy<string>(held).Should().BeNull();
            foreach (var other in (IntPtr[])[0, item, ObjC.SendInt(ObjC.Class("NSNumber"), ObjC.Selector("numberWithInteger:"), 1), ObjC.NSString("a"), ObjC.Class("NSObject")])
            {
                NativeBlock.HeldBy<Card>(other).Should().BeNull();
            }

            ObjC.PoolPop(pool);
            return new WeakReference(given);
        }
    }

    [Fact]
    public void A_promised_file_is_written_once_it_is_wanted_and_carried_as_a_file()
    {
        int written = 0;
        var data = DragData.Promise("Report.txt", path => { written++; File.WriteAllText(path, "Sold: 4"); });
        (data.PromisedFile, data.FilePaths, data.PlainText, written).Should().Be(("Report.txt", null, null, 0));

        var kept = data.Kept();
        written.Should().Be(1);
        Path.GetFileName(kept.FilePaths!.Single()).Should().Be("Report.txt");
        File.ReadAllText(kept.FilePaths![0]).Should().Be("Sold: 4");

        data.Kept().FilePaths.Should().Equal(kept.FilePaths, "each time the drag leaves the window it carries the same file");
        written.Should().Be(1);
        Directory.Delete(Path.GetDirectoryName(kept.FilePaths![0])!, recursive: true);
        File.Exists(data.Kept().FilePaths!.Single()).Should().BeTrue("one that is gone is written again");
        Directory.Delete(Path.GetDirectoryName(data.Kept().FilePaths![0])!, recursive: true);
    }

    [Fact]
    public void Item_providers_carry_files_text_and_a_promised_file()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSItemProvider is Apple's");
        }

        var pool = ObjC.PoolPush();
        try
        {
            var folder = DragData.NewFolder(DragData.Drops);
            var (a, b) = (Path.Combine(folder, "a.txt"), Path.Combine(folder, "b.png"));
            File.WriteAllText(a, "a");
            File.WriteAllText(b, "b");
            var files = UIKitDrag.Providers(DragData.Files(a, b));
            files.Should().HaveCount(2);
            files.ConvertAll(Name).Should().Equal("a", "b");
            files.ConvertAll(UIKitDrag.KindOf).Should().AllBeEquivalentTo(UIKitDrag.Kind.File);

            var text = UIKitDrag.Providers(DragData.Text("Hello")).Single();
            UIKitDrag.KindOf(text).Should().Be(UIKitDrag.Kind.Text);

            var promised = UIKitDrag.Providers(DragData.Promise("Report.pdf", _ => { })).Single();
            Name(promised).Should().Be("Report");
            Types(promised).Should().Be("com.adobe.pdf");
            UIKitDrag.KindOf(promised).Should().Be(UIKitDrag.Kind.File);
            Directory.Delete(folder, recursive: true);
        }
        finally { ObjC.PoolPop(pool); }

        static string Name(IntPtr provider) => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(provider, "suggestedName"), "UTF8String"))!;
        static string Types(IntPtr provider) =>
            Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(ObjC.Send(provider, "registeredTypeIdentifiers"), "firstObject"), "UTF8String"))!;
    }

    [Fact]
    public async Task What_an_item_provider_carries_arrives_as_text_or_as_a_file_that_is_the_apps_to_keep()
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSItemProvider is Apple's");
        }

        var folder = DragData.NewFolder(DragData.Drops);
        var kept = Path.Combine(folder, "a.txt");
        File.WriteAllText(kept, "a");

        (await Fetched(DragData.Text("Hello"))).Should().Be("Hello");
        var copy = await Fetched(DragData.Files(kept));
        (Path.GetFileName(copy), File.ReadAllText(copy)).Should().Be(("a.txt", "a"));
        copy.Should().NotBe(kept);
        var promised = await Fetched(DragData.Promise("Report.txt", static path => File.WriteAllText(path, "Sold: 4")));
        (Path.GetFileName(promised), File.ReadAllText(promised)).Should().Be(("Report.txt", "Sold: 4"));

        var odd = Path.Join(folder, "C:notes.txt");
        File.WriteAllText(odd, "odd");
        var safe = await Fetched(DragData.Files(odd));
        (Path.GetFileName(safe), File.ReadAllText(safe)).Should().Be(("C_notes.txt", "odd"), "the name is another app's word");

        foreach (var path in (string[])[kept, copy, promised, safe])
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }

        static Task<string> Fetched(DragData data)
        {
            var came = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pool = ObjC.PoolPush();
            try
            {
                var provider = UIKitDrag.Providers(data).Single();
                UIKitDrag.Fetch(provider, UIKitDrag.KindOf(provider), came.SetResult);
            }
            finally { ObjC.PoolPop(pool); }

            return came.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
    }
}
