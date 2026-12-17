using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// Windows's "HTML Format": a header of byte offsets in ASCII, then a page in UTF-8 whose fragment, between two
/// comments, is what was copied.
/// </summary>
internal static class HtmlFormat
{
    const string Before = "<html>\r\n<body>\r\n<!--StartFragment-->", After = "<!--EndFragment-->\r\n</body>\r\n</html>";

    /// <summary>Puts HTML in UTF-8 in the format, all of it as the fragment.</summary>
    public static byte[] Wrap(ReadOnlySpan<byte> html)
    {
        int start = Header(0, 0, 0, 0).Length, fragment = start + Before.Length, fragmentEnd = fragment + html.Length, end = fragmentEnd + After.Length;
        var data = new byte[end];
        Encoding.ASCII.GetBytes(Header(start, end, fragment, fragmentEnd), data);
        Encoding.ASCII.GetBytes(Before, data.AsSpan(start));
        html.CopyTo(data.AsSpan(fragment));
        Encoding.ASCII.GetBytes(After, data.AsSpan(fragmentEnd));
        return data;
    }

    static string Header(int start, int end, int fragment, int fragmentEnd) =>
        $"Version:0.9\r\nStartHTML:{start:D10}\r\nEndHTML:{end:D10}\r\nStartFragment:{fragment:D10}\r\nEndFragment:{fragmentEnd:D10}\r\n";

    /// <summary>Gets the fragment in UTF-8, or <see langword="null"/> if the header doesn't say where one is.</summary>
    public static byte[]? Unwrap(ReadOnlySpan<byte> data) =>
        Offset(data, "StartFragment:"u8) is { } from && Offset(data, "EndFragment:"u8) is { } to && from < to && to <= data.Length
            ? data[from..to].ToArray()
            : null;

    static int? Offset(ReadOnlySpan<byte> data, ReadOnlySpan<byte> name)
    {
        int at = data.IndexOf(name);
        return at >= 0 && Utf8Parser.TryParse(data[(at + name.Length)..], out int value, out _) && value >= 0 ? value : null;
    }
}

/// <summary>What SDL leaves out of Windows's clipboard: HTML, under the name "HTML Format" that other apps look for.</summary>
internal static unsafe partial class WinClipboard
{
    const uint GMEM_MOVEABLE = 2;

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormat(string name);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetClipboardData(uint format, IntPtr memory);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetClipboardData(uint format);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalFree(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    private static partial void* GlobalLock(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr memory);

    static uint s_html;

    static uint Html => s_html != 0 ? s_html : s_html = RegisterClipboardFormat("HTML Format");

    public static bool HasHtml => IsClipboardFormatAvailable(Html);

    /// <summary>
    /// Adds HTML, given in <see cref="HtmlFormat"/>, to the clipboard this thread has open. Windows owns the memory once it
    /// takes it.
    /// </summary>
    public static bool AddHtml(ReadOnlySpan<byte> data)
    {
        var memory = GlobalAlloc(GMEM_MOVEABLE, (nuint)data.Length + 1);
        if (memory == 0)
        {
            return false;
        }

        var block = new Span<byte>(GlobalLock(memory), data.Length + 1);
        data.CopyTo(block);
        block[^1] = 0;
        GlobalUnlock(memory);
        if (SetClipboardData(Html, memory) != 0)
        {
            return true;
        }

        GlobalFree(memory);
        return false;
    }

    /// <summary>Gets the HTML on the clipboard, this app's or another's, in UTF-8; <see langword="null"/> if there is none.</summary>
    public static byte[]? GetHtml()
    {
        if (!HasHtml || !Open())
        {
            return null;
        }

        try
        {
            var memory = GetClipboardData(Html);
            var block = memory != 0 ? GlobalLock(memory) : null;
            if (block == null)
            {
                return null;
            }

            try { return HtmlFormat.Unwrap(new ReadOnlySpan<byte>(block, checked((int)GlobalSize(memory)))); }
            finally { GlobalUnlock(memory); }
        }
        finally { CloseClipboard(); }
    }

    /// <summary>Opens the clipboard, trying again a few times while another app has it open, as SDL does.</summary>
    static bool Open()
    {
        for (int i = 0; i < 3; i++)
        {
            if (OpenClipboard(0))
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return false;
    }
}
