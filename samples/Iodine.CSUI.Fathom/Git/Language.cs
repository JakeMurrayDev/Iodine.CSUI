using System.Collections.Frozen;

namespace Iodine.CSUI.Fathom;

/// <summary>What a run of code is, for its color.</summary>
enum CodeKind : byte
{
    Plain,
    Keyword,
    Type,
    String,
    Number,
    Comment,
    Mark,
}

/// <summary>What the lexer was in the middle of when a line began.</summary>
enum LexState : byte
{
    Code,
    BlockComment,
    LongString,
}

/// <summary>A run of characters of one kind.</summary>
readonly record struct CodeRun(int Start, int Length, CodeKind Kind);

/// <summary>
/// Enough of a language to color it a line at a time: its keywords, comments and strings. It is told what it was in the
/// middle of where the line began, which a diff works out as it is read.
/// </summary>
sealed class Language
{
    static readonly Language s_plain = new("", [], [], null, "", null);

    static readonly Language s_c = new(
        "abstract as async await base bool break byte case catch char class const continue decimal default delegate do double else enum event explicit extern false final finally fixed float for foreach func fun get goto if implicit import in init int interface internal is let lock long match mod mut namespace new null nullptr object operator out override package params private protected public pub readonly record ref required return sbyte sealed self set short sizeof stackalloc static string struct super switch template this throw true try type typedef typeof uint ulong unsafe ushort using val var virtual void volatile when where while with yield function export extends implements undefined impl trait use crate defer go chan map range select nil guard",
        ["cs", "c", "h", "cc", "cpp", "hpp", "m", "mm", "java", "js", "jsx", "ts", "tsx", "go", "rs", "swift", "kt", "scala", "wgsl", "glsl", "metal", "css", "scss", "dart", "json", "jsonc"],
        ["//"], "/*", "*/", "\"\"\"");

    static readonly Language s_hash = new(
        "and as assert async await break case class continue def del do done elif else esac except export false fi finally for from function global if import in is lambda local None nonlocal not null or pass raise return then True False true try while with yield begin end module require unless until nil self",
        ["py", "rb", "sh", "bash", "zsh", "yml", "yaml", "toml", "pl", "r", "mk", "cmake", "dockerfile", "gitignore", "editorconfig", "ini", "conf"],
        ["#"], null, "", "\"\"\"");

    static readonly Language s_markup = new("", ["html", "htm", "xml", "csproj", "props", "targets", "svg", "xaml", "plist", "slnx", "resx"], [], "<!--", "-->", null);

    static readonly FrozenDictionary<string, Language> s_byExtension = new[] { s_c, s_hash, s_markup }
        .SelectMany(static l => l._extensions.Select(e => KeyValuePair.Create(e, l))).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> _keywords;
    readonly string[] _extensions, _line;
    readonly string? _open, _long;
    readonly string _close;

    Language(string keywords, string[] extensions, string[] line, string? open, string close, string? @long)
    {
        _keywords = keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
        (_extensions, _line, _open, _close, _long) = (extensions, line, open, close, @long);
    }

    public static Language Of(string path)
    {
        string name = path[(path.LastIndexOf('/') + 1)..];
        return s_byExtension.TryGetValue(name[(name.LastIndexOf('.') + 1)..], out var language) ? language : s_plain;
    }

    /// <summary>Whether a comment or a string can go on over several lines.</summary>
    public bool Spans => _open is not null || _long is not null;

    /// <summary>Works out what the lexer is in the middle of after a line.</summary>
    public LexState Skip(ReadOnlySpan<char> line, LexState state)
    {
        // most lines hold nothing that could change it
        if (state == LexState.Code && !((_open is not null && line.Contains(_open, StringComparison.Ordinal)) || (_long is not null && line.Contains(_long, StringComparison.Ordinal))))
        {
            return state;
        }

        return Runs(line, state, [], out _);
    }

    /// <summary>Cuts a line into runs of one kind each.</summary>
    /// <param name="line">The line.</param>
    /// <param name="state">What the lexer was in the middle of at its start.</param>
    /// <param name="into">The runs. Where there are more than fit, the last holds the rest of the line.</param>
    /// <param name="count">How many runs were written.</param>
    /// <returns>What the lexer is in the middle of at the line's end.</returns>
    public LexState Runs(ReadOnlySpan<char> line, LexState state, Span<CodeRun> into, out int count)
    {
        count = 0;
        int at = 0;
        while (at < line.Length)
        {
            int start = at;
            var kind = CodeKind.Plain;
            var rest = line[at..];
            if (state != LexState.Code)
            {
                string close = state == LexState.BlockComment ? _close : _long!;
                kind = state == LexState.BlockComment ? CodeKind.Comment : CodeKind.String;
                int end = rest.IndexOf(close, StringComparison.Ordinal);
                at = end < 0 ? line.Length : at + end + close.Length;
                state = end < 0 ? state : LexState.Code;
            }
            else if (StartsComment(rest))
            {
                kind = CodeKind.Comment;
                at = line.Length;
            }
            else if (_open is not null && rest.StartsWith(_open, StringComparison.Ordinal))
            {
                kind = CodeKind.Comment;
                int end = rest[_open.Length..].IndexOf(_close, StringComparison.Ordinal);
                at = end < 0 ? line.Length : at + _open.Length + end + _close.Length;
                state = end < 0 ? LexState.BlockComment : LexState.Code;
            }
            else if (_long is not null && rest.StartsWith(_long, StringComparison.Ordinal))
            {
                kind = CodeKind.String;
                int end = rest[_long.Length..].IndexOf(_long, StringComparison.Ordinal);
                at = end < 0 ? line.Length : at + _long.Length + end + _long.Length;
                state = end < 0 ? LexState.LongString : LexState.Code;
            }
            else if (this != s_plain && (rest[0] is '"' or '\'' or '`') && Quoted(rest) is > 0 and var quoted)
            {
                kind = CodeKind.String;
                at += quoted;
            }
            else if (this != s_plain && char.IsAsciiDigit(rest[0]))
            {
                kind = CodeKind.Number;
                while (at < line.Length && (char.IsAsciiLetterOrDigit(line[at]) || line[at] is '_' or '.'))
                {
                    at++;
                }
            }
            else if (char.IsLetter(rest[0]) || rest[0] is '_' or '@')
            {
                at++;
                while (at < line.Length && (char.IsLetterOrDigit(line[at]) || line[at] == '_'))
                {
                    at++;
                }

                var word = line[start..at];
                kind = _keywords.Contains(word) ? CodeKind.Keyword
                    : _keywords.Set.Count > 0 && char.IsUpper(word[0]) && word.Length > 1 ? CodeKind.Type : CodeKind.Plain;
            }
            else
            {
                at++;
            }

            if (into.Length == 0)
            {
                continue;
            }

            // white space takes the color of what is before it, so that it splits no run
            if (count > 0 && (into[count - 1].Kind == kind || count == into.Length || line[start..at].IsWhiteSpace()))
            {
                into[count - 1] = into[count - 1] with { Length = at - into[count - 1].Start };
            }
            else
            {
                into[count++] = new CodeRun(start, at - start, kind);
            }
        }

        return state;
    }

    bool StartsComment(ReadOnlySpan<char> rest)
    {
        foreach (string mark in _line)
        {
            if (rest.StartsWith(mark, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How long a quoted string is, quotes and all, or 0 for a lone quote, as an apostrophe in text is.</summary>
    static int Quoted(ReadOnlySpan<char> rest)
    {
        for (int i = 1; i < rest.Length; i++)
        {
            if (rest[i] == '\\')
            {
                i++;
            }
            else if (rest[i] == rest[0])
            {
                return i + 1;
            }
        }

        return 0;
    }
}
