using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI.Bench;

/// <summary>
/// Windows's clipboard as another app reads it, past SDL: each format by its number or registered name. What the person
/// had there is kept while the check runs and put back after it. It asks <see cref="PlatformWindow"/>'s clipboard code
/// through a hidden window that draws nothing, so it runs without a GPU, as on CI.
/// </summary>
static unsafe partial class WinClipboardCheck
{
    const uint CF_UNICODETEXT = 13;

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);
    [LibraryImport("user32.dll")]
    private static partial uint EnumClipboardFormats(uint after);
    [LibraryImport("user32.dll")]
    private static partial IntPtr GetClipboardData(uint format);
    [LibraryImport("user32.dll")]
    private static partial IntPtr SetClipboardData(uint format, IntPtr memory);
    [LibraryImport("user32.dll")]
    private static partial int OpenClipboard(IntPtr window);
    [LibraryImport("user32.dll")]
    private static partial int EmptyClipboard();
    [LibraryImport("user32.dll")]
    private static partial int CloseClipboard();
    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(IntPtr memory);
    [LibraryImport("kernel32.dll")]
    private static partial void* GlobalLock(IntPtr memory);
    [LibraryImport("kernel32.dll")]
    private static partial int GlobalUnlock(IntPtr memory);

    /// <summary>The formats held in plain memory: not bitmaps, palettes, metafiles or an app's own drawing, which are handles of other kinds.</summary>
    static bool InMemory(uint format) => format is not (2 or 3 or 9 or 14) and not (>= 0x80 and <= 0x8E) and not (>= 0x200 and <= 0x3FF);

    /// <summary>The window's clipboard without the window.</summary>
    sealed class Clipboard : IClipboard
    {
        public string? GetText() => SDL_GetClipboardText();
        public void SetText(string text) => SDL_SetClipboardText(text);
        public void Set(params ReadOnlySpan<ClipboardItem> items) => ClipboardData.Set(items);
        public byte[]? Get(string mimeType) => ClipboardData.Get(mimeType);
        public IReadOnlyList<string> Formats => ClipboardData.Formats();
    }

    public static void Run(Action<int> pump, Action<string, bool, string> check)
    {
        Platform.Start();
        var owner = SDL_CreateWindow("Iodine clipboard check"u8, 100, 100, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        uint html = RegisterClipboardFormat("HTML Format"), png = RegisterClipboardFormat("PNG");
        IClipboard clipboard = new Clipboard();
        var saved = ReadAll();
        try
        {
            const string markup = "<p><b>Una tarjeta</b> – café 😀</p>";
            byte[] card = [1, 2, 0, 3], image = [0x89, 0x50, 0x4E, 0x47, 5, 6, 7, 8];
            clipboard.Set(ClipboardItem.Html(markup), ClipboardItem.Text("Una tarjeta\ncafé"), ClipboardItem.Png(image), new ClipboardItem("application/x-iodine-card", card));
            pump(5);
            var held = ReadAll();
            string page = held.TryGetValue(html, out var bytes) ? Encoding.UTF8.GetString(bytes) : "";
            check("HTML reaches other apps as HTML Format, its offsets counted in bytes",
                bytes != null && Between(bytes, "StartFragment:", "EndFragment:") == markup && Between(bytes, "StartHTML:", "EndHTML:").StartsWith("<html>", StringComparison.Ordinal),
                page.ReplaceLineEndings(" "));
            string text = held.TryGetValue(CF_UNICODETEXT, out var utf16) ? Encoding.Unicode.GetString(utf16).TrimEnd('\0') : "";
            check("text set beside HTML, and after it, is the text other apps get", text == "Una tarjeta\r\ncafé", text.ReplaceLineEndings("⏎"));
            check("a PNG set beside them reaches other apps", held.TryGetValue(png, out var p) && p.AsSpan().StartsWith(image), "");
            var formats = clipboard.Formats;
            check("the window reads back each kind it set, by MIME type",
                clipboard.Get("text/html") is { } h && Encoding.UTF8.GetString(h) == markup
                && clipboard.GetText()?.ReplaceLineEndings("\n") == "Una tarjeta\ncafé"
                && clipboard.Get("application/x-iodine-card") is { } c && c.AsSpan().SequenceEqual(card)
                && clipboard.Get("image/png") is { } i && i.AsSpan().StartsWith(image)
                && formats.Count(static f => f == "text/html") == 1 && formats.Contains("application/x-iodine-card"),
                $"{string.Join(", ", formats)}; html \"{Encoding.UTF8.GetString(clipboard.Get("text/html") ?? [])}\"");

            clipboard.SetText("plain again");
            pump(5);
            check("text set alone replaces every kind",
                clipboard.GetText() == "plain again" && clipboard.Get("text/html") == null && !ReadAll().ContainsKey(html), "");

            const string theirs = "Version:1.0\r\nStartHTML:0000000105\r\nEndHTML:0000000136\r\nStartFragment:0000000113\r\nEndFragment:0000000129\r\n";
            WriteAll(new() { [html] = Encoding.UTF8.GetBytes(theirs + "<html>  <i>elsewhere</i></html>  \0") });
            pump(5);
            check("another app's HTML is read as its fragment, and listed",
                clipboard.Get("text/html") is { } from && Encoding.UTF8.GetString(from) == "<i>elsewhere</i>" && clipboard.Formats.Contains("text/html"),
                Encoding.UTF8.GetString(clipboard.Get("text/html") ?? []));
        }
        finally
        {
            WriteAll(saved);
            SDL_DestroyWindow(owner);
        }
    }

    static string Between(byte[] data, string from, string to)
    {
        string all = Encoding.Latin1.GetString(data);
        int At(string name) => int.Parse(all.AsSpan(all.IndexOf(name, StringComparison.Ordinal) + name.Length, 10));
        return Encoding.UTF8.GetString(data.AsSpan(At(from)..At(to)));
    }

    static void Open()
    {
        for (int i = 0; OpenClipboard(0) == 0; i++)
        {
            if (i == 50)
            {
                throw new InvalidOperationException("Iodine: Another app keeps the clipboard open.");
            }

            Thread.Sleep(10);
        }
    }

    static Dictionary<uint, byte[]> ReadAll()
    {
        var all = new Dictionary<uint, byte[]>();
        Open();
        for (uint format = EnumClipboardFormats(0); format != 0; format = EnumClipboardFormats(format))
        {
            if (InMemory(format) && GetClipboardData(format) is var memory and not 0 && GlobalLock(memory) is var block && block != null)
            {
                all[format] = new ReadOnlySpan<byte>(block, (int)GlobalSize(memory)).ToArray();
                _ = GlobalUnlock(memory);
            }
        }

        _ = CloseClipboard();
        return all;
    }

    static void WriteAll(Dictionary<uint, byte[]> all)
    {
        Open();
        _ = EmptyClipboard();
        foreach (var (format, data) in all)
        {
            var memory = GlobalAlloc(2, (nuint)data.Length);
            data.CopyTo(new Span<byte>(GlobalLock(memory), data.Length));
            _ = GlobalUnlock(memory);
            _ = SetClipboardData(format, memory);
        }

        _ = CloseClipboard();
    }
}
