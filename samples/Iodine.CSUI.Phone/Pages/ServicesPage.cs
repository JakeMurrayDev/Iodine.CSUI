using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>What the system lends an app: feedback the hand feels, files, photos, the share sheet, power, and the screen's fold and corners.</summary>
/// <remarks>
/// The argument <c>press=</c> with a button's name, such as <c>press="Open a file"</c>, presses it a moment after the start.
/// What comes of each is shown on the page and written to the console.
/// </remarks>
static class ServicesPage
{
    static readonly Signal<string> s_last = Signal("Nothing yet");
    static readonly Signal<IReadOnlyList<Thumbnail>> s_photos = Signal<IReadOnlyList<Thumbnail>>([]);
    static readonly Signal<bool> s_open = Signal(false);
    static readonly string s_settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "last-file.txt");

    static bool s_pressed;

    sealed record Thumbnail(string Name, ImageData Image);

    public static Node Build()
    {
        var ticks = Signal(0);
        var clock = Dispatcher.Current.Every(TimeSpan.FromSeconds(1), () => ticks.Value++);
        Platform.AppStateChanged += StateChanged;
        OnCleanup(() =>
        {
            clock.Cancel();
            Platform.AppStateChanged -= StateChanged;
        });
        var toggle = new Switch(s_open);
        var smooth = new Slider(40);
        var steps = new Slider(2) { Max = 5 };
        return Div().SizeFull().FlexCol().Children(
            Div().FlexNone().Px(20).Py(8).FlexCol().Gap(4).Role(Role.Group).Label("Result").Children(
                Text(static () => s_last.Value).SemiBold(),
                Text(t => t.Append("Drawing for ").Append(ticks.Value).Append(" s, ").Append(Platform.AppState.ToString())).TextSize(13).TabularNums(),
                Text(static () => $"Low Power Mode {(Power.LowPower ? "on" : "off")}, heat {Power.Heat}").TextSize(13)),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Gap(12).Px(20).Children(
                Heading("Feedback"),
                Row(Feel("Selection", Haptic.Selection), Feel("Light", Haptic.LightImpact), Feel("Medium", Haptic.MediumImpact), Feel("Heavy", Haptic.HeavyImpact),
                    Feel("Soft", Haptic.SoftImpact), Feel("Rigid", Haptic.RigidImpact), Feel("Success", Haptic.Success), Feel("Warning", Haptic.Warning), Feel("Error", Haptic.Error)),
                Div().FlexRow().ItemsCenter().Gap(12).Children(
                    toggle.Root(Div().Label("A switch").W(64).H(28).Rounded(14).P(2).FlexNone().Bg(static t => s_open.Value ? t.Accent : t.Border))
                        .Child(toggle.Thumb(Div().Size(24).Rounded(12).Bg(Rgba.White).Transform(static () => Transform.Translate(s_open.Value ? 36 : 0, 0)))),
                    Text("A switch")),
                Track(smooth, "A slider, felt at its ends"),
                Track(steps, "Five steps, each felt"),
                Div().H(56).FlexNone().Rounded(12).FlexRow().ItemsCenter().JustifyCenter().Bg(static t => t.Surface).Border(1).BorderColor(static t => t.Border)
                    .OnLongPress(static _ => { Say("Held"); return true; }).Child(Text("Hold here")),
                Heading("Files"),
                Row(Button("Open a file", static _ => OpenFile(many: false)), Button("Open pictures", static _ => OpenFile(many: true)), Button("Open a folder", static _ => OpenFolder()),
                    Button("Save a file", static _ => SaveFile()), Button("Last file", static _ => LastFile())),
                Heading("Share"),
                Row(Button("Share a text", static n => Share(n, ShareItem.Text("From the Phone sample"))),
                    Button("Share a link", static n => Share(n, ShareItem.Link(new Uri("https://example.com")))),
                    Button("Share a file", static n => Share(n, ShareItem.File(Written()))),
                    Button("Share a picture", static n => Share(n, ShareItem.Image(Picture())))),
                Heading("Photos"),
                Row(Button("Pick a photo", static _ => PickPhotos(MediaKinds.Images, 1)), Button("Pick up to five", static _ => PickPhotos(MediaKinds.All, 5))),
                Div().FlexRow().FlexWrap().Gap(8).FlexNone().For(s_photos, static p => Image(p.Image).Size(96).Rounded(8).Label(p.Name)),
                Heading("Edges"),
                Edges()));
    }

    static Node Heading(string text) => Text(text).TextSize(20).SemiBold().Heading(2).FlexNone();

    static Node Row(params Node[] buttons) => Div().FlexRow().FlexWrap().Gap(8).FlexNone().Children(buttons);

    static Node Feel(string name, Haptic haptic) => Button(name, _ =>
    {
        Haptics.Play(haptic);
        Say(name);
        return Task.CompletedTask;
    });

    static Node Button(string name, Func<Node, Task> press)
    {
        Node button = default;
        button = Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(44).Px(14).Rounded(12).Border(1).BorderColor(static t => t.Border)
            .Bg(static t => t.Surface).Active(static s => s.Opacity(0.6f)).OnClick(_ => Press()).Child(Text(name));
        if (!s_pressed && Foundation.NSProcessInfo.ProcessInfo.Arguments.Contains("press=" + name))
        {
            s_pressed = true;
            Dispatcher.Current.After(TimeSpan.FromSeconds(1.5), Press);
        }

        return button;

        async void Press()
        {
            try { await press(button); }
            catch (Exception e) when (e is IOException or InvalidDataException or PlatformNotSupportedException or UnauthorizedAccessException)
            {
                Say(e.Message);
            }
        }
    }

    static Node Track(Slider slider, string label) => Div().FlexCol().Gap(4).FlexNone().Children(
        Text(label).TextSize(13),
        slider.Control(Div().H(44).FlexRow().ItemsCenter()).Child(slider.Track(Div().Relative().Flex1().H(6).Rounded(3).Bg(static t => t.Border)).Children(
            slider.Indicator(Div().Absolute().Top(0).H(6).Rounded(3).Bg(static t => t.Accent)),
            slider.Thumb(Div().Label(label).Top(-11).Size(28).Rounded(14).Bg(Rgba.White).Border(1).BorderColor(static t => t.Border).ShadowLg()))));

    static Node Edges()
    {
        var node = Div().FlexCol().Gap(4).FlexNone().Pb(24);
        return node.Child(Text(() =>
        {
            var insets = node.WindowBounds().Insets;
            return $"Safe area {Words(insets.SafeArea)}\nRows clear corners with {Words(insets.RowCorners)}\nColumns with {Words(insets.ColumnCorners)}\n"
                + (insets.Fold is { } f ? $"The fold is at {f.X:0}, {f.Y:0}, {f.Width:0} by {f.Height:0}" : "No fold");
        }).TextSize(13));

        static string Words(Edges e) => $"top {e.Top:0.#}, right {e.Right:0.#}, bottom {e.Bottom:0.#}, left {e.Left:0.#}";
    }

    static void StateChanged() => Console.WriteLine("Iodine: the app is " + Platform.AppState);

    static void Say(string words)
    {
        s_last.Value = words;
        Console.WriteLine("Iodine: " + words);
    }

    static async Task OpenFile(bool many)
    {
        FileFilter[] filters = many ? [new("Pictures", "png;jpg;jpeg;heic")] : [];
        if (await Dialogs.OpenFile(filters, many: many) is not { } paths)
        {
            Say("No file was chosen");
            return;
        }

        await File.WriteAllTextAsync(s_settings, PickedFiles.Keep(paths[0]));
        Say(string.Join(", ", paths.Select(static p => $"{Path.GetFileName(p)} ({new FileInfo(p).Length} bytes)")));
    }

    static async Task OpenFolder()
    {
        if (await Dialogs.OpenFolder() is not [var folder])
        {
            Say("No folder was chosen");
            return;
        }

        await File.WriteAllTextAsync(s_settings, PickedFiles.Keep(folder));
        Say($"{Path.GetFileName(folder)} has {Directory.GetFileSystemEntries(folder).Length} things in it");
    }

    static async Task SaveFile()
    {
        if (await Dialogs.SaveFile([new("Text", "txt")], "Greeting.txt") is not { } path)
        {
            Say("Nothing was saved");
            return;
        }

        await File.WriteAllTextAsync(path, "Hello from the Phone sample\n");
        await File.WriteAllTextAsync(s_settings, PickedFiles.Keep(path));
        Say($"{Path.GetFileName(path)} has {new FileInfo(path).Length} bytes");
    }

    static async Task LastFile()
    {
        string? path = File.Exists(s_settings) ? PickedFiles.Find(await File.ReadAllTextAsync(s_settings)) : null;
        Say(path is null ? "There is no last file" : $"The last one is {Path.GetFileName(path)}, {(Directory.Exists(path) ? "a folder" : new FileInfo(path).Length + " bytes")}");
    }

    static async Task Share(Node button, ShareItem item)
    {
        var result = await button.Share(item);
        Say(result.Completed ? "Shared with " + result.Service : "Not shared");
    }

    static string Written()
    {
        string path = Path.Combine(Path.GetTempPath(), "Greeting.txt");
        File.WriteAllText(path, "Hello from the Phone sample\n");
        return path;
    }

    static ImageData Picture()
    {
        const int side = 256;
        var rgba = new byte[side * side * 4];
        for (int i = 0; i < side * side; i++)
        {
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)(i % side), (byte)(i / side), 200, 255);
        }

        return ImageData.FromRgba(side, side, rgba, premultiplied: true);
    }

    static async Task PickPhotos(MediaKinds kinds, int limit)
    {
        if (await MediaPicker.Pick(kinds, limit) is not { } picked)
        {
            Say("No photo was chosen");
            return;
        }

        var shown = new List<Thumbnail>();
        foreach (var photo in picked)
        {
            shown.Add(new(photo.Name, await photo.LoadImage(maxSide: 288)));
            s_photos.Value = [.. shown];
        }

        Say($"{shown.Count} chosen: " + string.Join(", ", shown.Select(static p => $"{p.Name} {p.Image.Width}×{p.Image.Height}")));
    }
}
