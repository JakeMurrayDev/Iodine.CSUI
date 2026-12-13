using System.Text;
using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The clipboard by MIME type: several kinds of one thing at once, and rich text copied as HTML for other apps.</summary>
public class ClipboardTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly Modifiers P = ModifierKeys.Primary;

    static string Html(IClipboard clipboard) => Encoding.UTF8.GetString(clipboard.Get("text/html") ?? []);

    static SignalWindow Rich(string text, FormatRun[] runs, out Node area, out LocalClipboard clipboard)
    {
        Node made = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().Child(made = RichTextArea(rows: 6).W(400)));
        made.Formatting.SetText(text, runs);
        made.Focus();
        window.Draw();
        window.Clipboard = clipboard = new LocalClipboard();
        area = made;
        return window;
    }

    [Fact]
    public void A_local_clipboard_keeps_every_kind_set_together_and_text_alone_replaces_them()
    {
        IClipboard clipboard = new LocalClipboard();
        clipboard.Set(ClipboardItem.Text("hi"), ClipboardItem.Html("<b>hi</b>"), new ClipboardItem("application/x-card", new byte[] { 7, 8 }));
        clipboard.GetText().Should().Be("hi");
        Html(clipboard).Should().Be("<b>hi</b>");
        clipboard.Get("application/x-card").Should().Equal(7, 8);
        clipboard.Get("TEXT/HTML").Should().NotBeNull();
        clipboard.Get("text/plain").Should().Equal(Encoding.UTF8.GetBytes("hi"));
        clipboard.Formats.Should().Equal(ClipboardItem.TextType, "text/html", "application/x-card");
        clipboard.Get("image/png").Should().BeNull();

        clipboard.SetText("plain");
        clipboard.Formats.Should().Equal(ClipboardItem.TextType);
        clipboard.Get("text/html").Should().BeNull();
    }

    [Fact]
    public void A_clipboard_that_keeps_only_text_takes_the_text_of_what_is_set_and_gives_it_back()
    {
        IClipboard clipboard = new TextOnly();
        clipboard.Formats.Should().BeEmpty();
        clipboard.Set(ClipboardItem.Html("<b>x</b>"), ClipboardItem.Text("x"));
        clipboard.GetText().Should().Be("x");
        clipboard.Get("text/plain;charset=utf-8").Should().Equal(Encoding.UTF8.GetBytes("x"));
        clipboard.Get("text/html").Should().BeNull();
        clipboard.Formats.Should().Equal(ClipboardItem.TextType);
    }

    [Fact]
    public void Files_are_a_uri_list_of_file_urls()
    {
        string path = Path.Combine(Path.GetTempPath(), "a card.txt");
        var item = ClipboardItem.Files(path);
        item.MimeType.Should().Be("text/uri-list");
        item.GetString().Should().Be(new Uri(path).AbsoluteUri + "\r\n");
        item.GetString().Should().Contain("a%20card.txt");
    }

    [Fact]
    public void Rich_text_copied_puts_html_with_its_formats_beside_the_text()
    {
        var window = Rich("Bold and red\nplain", [
            new FormatRun(0, 4, new TextFormat(FormatFlags.Bold | FormatFlags.Underline)),
            new FormatRun(9, 3, new TextFormat(FormatFlags.Italic, Size: 20, Color: Rgba.Hex(0xC0392B), Family: FontFamily.Named("Georgia"))),
        ], out var area, out var clipboard);
        area.Select(0, 18);
        window.Dispatch(new KeyDownEvent(Key.C, P)).Should().BeTrue();
        clipboard.GetText().Should().Be("Bold and red\nplain");
        Html(clipboard).Should().Be(
            "<meta charset=\"utf-8\"><p><span style=\"font-weight:bold;text-decoration:underline;\">Bold</span> and " +
            "<span style=\"font-style:italic;font-size:20px;color:#c0392b;font-family:&quot;Georgia&quot;;\">red</span></p><p>plain</p>");
        window.Dispose();
    }

    [Fact]
    public void Copied_html_keeps_spaces_and_empty_paragraphs_and_escapes_markup()
    {
        var window = Rich("a  <b> & \"c\"\n\n  d", [], out var area, out var clipboard);
        area.Select(0, 18);
        window.Dispatch(new KeyDownEvent(Key.C, P)).Should().BeTrue();
        Html(clipboard).Should().Be("<meta charset=\"utf-8\"><p>a &nbsp;&lt;b&gt; &amp; &quot;c&quot;</p><p><br></p><p>&nbsp;&nbsp;d</p>");
        window.Dispose();
    }

    [Fact]
    public void A_plain_text_field_copies_text_alone()
    {
        Node field = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().Child(field = TextField(Signal("hello"))));
        field.Focus();
        window.Draw();
        var clipboard = new LocalClipboard();
        window.Clipboard = clipboard;
        field.Select(0, 5);
        window.Dispatch(new KeyDownEvent(Key.C, P)).Should().BeTrue();
        ((IClipboard)clipboard).Formats.Should().Equal(ClipboardItem.TextType);
        clipboard.GetText().Should().Be("hello");
        window.Dispose();
    }

    [Fact]
    public void The_test_host_keeps_what_the_app_set_and_text_a_test_sets_stands_for_another_app() => TestWindow.Run(() =>
    {
        Node area = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(area = RichTextArea(rows: 4).W(300)));
        area.Formatting.SetText("bold", [new FormatRun(0, 4, new TextFormat(FormatFlags.Bold))]);
        w.Click(area).Key("secondary-a").Key("secondary-c");
        w.Host.ClipboardText.Should().Be("bold");
        w.Host.ClipboardItems.Select(static i => i.MimeType).Should().Equal(ClipboardItem.TextType, "text/html");
        w.Host.ClipboardText = "from elsewhere";
        w.Host.ClipboardItems.Should().BeEmpty();
        ((IClipboard)w.Host).Formats.Should().Equal(ClipboardItem.TextType);
    });

    sealed class TextOnly : IClipboard
    {
        string? _text;

        public string? GetText() => _text;

        public void SetText(string text) => _text = text;
    }
}
