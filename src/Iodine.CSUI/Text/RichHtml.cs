using System.Buffers;
using System.Globalization;
using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// Rich text as HTML for other apps: each run a <c>span</c> styled with what its format changes, each paragraph a
/// <c>p</c>, so word processors, mail and browsers paste it with its formatting. Spaces HTML would collapse are
/// written as non-breaking ones, and an empty paragraph holds a line break so it keeps its height.
/// </summary>
internal static class RichHtml
{
    /// <summary>The HTML in UTF-8, written into a pooled buffer and encoded once.</summary>
    public static byte[] Write(string text, ReadOnlySpan<FormatRun> runs)
    {
        var html = new Writer(text.Length + text.Length / 2 + 64);
        try
        {
            Write(ref html, text, runs);
            var bytes = new byte[Encoding.UTF8.GetByteCount(html.Written)];
            Encoding.UTF8.GetBytes(html.Written, bytes);
            return bytes;
        }
        finally
        {
            html.Dispose();
        }
    }

    static void Write(ref Writer html, string text, ReadOnlySpan<FormatRun> runs)
    {
        html.Append("<meta charset=\"utf-8\"><p>");
        bool empty = true;
        char before = '\n';
        foreach (var run in runs)
        {
            bool styled = run.Format != default, open = false;
            foreach (char c in text.AsSpan(run.Start, run.Length))
            {
                if (c == '\n')
                {
                    if (open)
                    {
                        html.Append("</span>");
                        open = false;
                    }

                    html.Append(empty ? "<br></p><p>" : "</p><p>");
                    empty = true;
                    before = c;
                    continue;
                }

                if (c == '\r')
                {
                    continue;
                }

                if (styled && !open)
                {
                    html.Append("<span style=\"");
                    Style(ref html, run.Format);
                    html.Append("\">");
                    open = true;
                }

                Escape(ref html, c, before);
                empty = false;
                before = c;
            }

            if (open)
            {
                html.Append("</span>");
            }
        }

        html.Append(empty ? "<br></p>" : "</p>");
    }

    static void Style(ref Writer html, TextFormat format)
    {
        if (format.Has(FormatFlags.Bold))
        {
            html.Append("font-weight:bold;");
        }

        if (format.Has(FormatFlags.Italic))
        {
            html.Append("font-style:italic;");
        }

        bool under = format.Has(FormatFlags.Underline), through = format.Has(FormatFlags.Strikethrough);
        if (under || through)
        {
            html.Append("text-decoration:");
            html.Append(under ? (through ? "underline line-through;" : "underline;") : "line-through;");
        }

        if (format.Size > 0)
        {
            html.Append("font-size:");
            html.Append(format.Size, "0.##");
            html.Append("px;");
        }

        if (format.Color is { } c)
        {
            html.Append("color:#");
            html.Append(Byte(c.R), "x2");
            html.Append(Byte(c.G), "x2");
            html.Append(Byte(c.B), "x2");
            if (c.A < 1)
            {
                html.Append(Byte(c.A), "x2");
            }

            html.Append(';');
        }

        if (format.Family is { } family)
        {
            html.Append("font-family:");
            Family(ref html, family.Name);
            html.Append(';');
        }
    }

    static int Byte(float v) => (int)MathF.Round(Math.Clamp(v, 0, 1) * 255);

    static void Family(ref Writer html, string name)
    {
        if (name is "system-ui" or "monospace" or "serif")
        {
            html.Append(name);
            return;
        }

        html.Append("&quot;");
        foreach (char c in name)
        {
            Escape(ref html, c, 'x');
        }

        html.Append("&quot;");
    }

    static void Escape(ref Writer html, char c, char before)
    {
        switch (c)
        {
            case '<': html.Append("&lt;"); break;
            case '>': html.Append("&gt;"); break;
            case '&': html.Append("&amp;"); break;
            case '"': html.Append("&quot;"); break;
            case '\t': html.Append("&emsp;"); break;
            case ' ' when before is ' ' or '\t' or '\n': html.Append("&nbsp;"); break;
            default: html.Append(c); break;
        }
    }

    /// <summary>Characters written into a buffer rented from the shared pool, which grows by renting a larger one.</summary>
    struct Writer(int capacity)
    {
        char[] _buffer = ArrayPool<char>.Shared.Rent(capacity);
        int _length;

        public readonly ReadOnlySpan<char> Written => _buffer.AsSpan(0, _length);

        public void Append(char c)
        {
            if (_length == _buffer.Length)
            {
                Grow(1);
            }

            _buffer[_length++] = c;
        }

        public void Append(string s)
        {
            if (_length + s.Length > _buffer.Length)
            {
                Grow(s.Length);
            }

            s.CopyTo(_buffer.AsSpan(_length));
            _length += s.Length;
        }

        public void Append<T>(T value, string format) where T : ISpanFormattable
        {
            int written;
            while (!value.TryFormat(_buffer.AsSpan(_length), out written, format, CultureInfo.InvariantCulture))
            {
                Grow(32);
            }

            _length += written;
        }

        void Grow(int more)
        {
            var larger = ArrayPool<char>.Shared.Rent(Math.Max(_buffer.Length * 2, _length + more));
            Written.CopyTo(larger);
            ArrayPool<char>.Shared.Return(_buffer);
            _buffer = larger;
        }

        public void Dispose()
        {
            ArrayPool<char>.Shared.Return(_buffer);
            _buffer = [];
        }
    }
}
