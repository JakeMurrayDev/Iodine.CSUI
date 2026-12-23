using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// The diff of the file chosen, which shows from its first lines while the rest is read. The same file asked for again, as
/// after a change on disk, is read in full first and shown only if it differs, so its place and selection stay.
/// </summary>
sealed class DiffModel
{
    readonly Workspace _workspace;
    readonly Signal<DiffDocument?> _document = Signal<DiffDocument?>(null);
    readonly Signal<int> _read = Signal(0);
    readonly Signal<DiffSource> _source = Signal(DiffSource.Unstaged);
    TaskHandle? _reading;

    public DiffModel(Workspace workspace)
    {
        _workspace = workspace;
        Selection = new LineSelection(() => _read.Value, ShownText) { CopyLine = CopyText };
    }

    /// <summary>The lines chosen, to copy or to stage.</summary>
    public LineSelection Selection { get; }

    public DiffDocument? Document => _document.Value;

    /// <summary>How many lines have been read.</summary>
    public int Read => _read.Value;

    public Signal<bool> Reading { get; } = Signal(false);

    public Signal<FileChange?> File { get; } = Signal<FileChange?>(null);

    /// <summary>What the diff compares. The same file can be in both of the working copy's lists.</summary>
    public DiffSource Source => _source.Value;

    /// <summary>The commit the diff is of, when it is of one.</summary>
    public string? Commit { get; private set; }

    /// <summary>Told when another file's diff replaces the one shown.</summary>
    public event Action? Replaced;

    public void Show(DiffSource source, string? commit, FileChange? file)
    {
        bool same = file is not null && file == File.Peek() && source == _source.Peek() && commit == Commit && _document.Peek() is not null && !Reading.Peek();
        _reading?.Cancel();
        (_source.Value, Commit) = (source, commit);
        if (file is null)
        {
            using var _ = BatchScope();
            File.Value = null;
            Take(null, 0);
            Reading.Value = false;
            return;
        }

        var document = new DiffDocument(file.Path);
        if (!same)
        {
            File.Value = file;
        }

        _reading = _workspace.Run(async ctx =>
        {
            var progress = new Progress(ctx.Dispatcher, read =>
            {
                if (!same && !ctx.CancellationToken.IsCancellationRequested)
                {
                    Take(document, read);
                }
            });
            await ctx.Background(cancel =>
            {
                _workspace.Repository.ReadDiff(
                    source,
                    commit,
                    file,
                    bytes =>
                    {
                        document.Parse(bytes);
                        progress.Report(document.Read);
                    },
                    cancel);
                document.Finish();
            });
            if (!same || !document.SameAs(_document.Peek()!))
            {
                Take(document, document.Read);
            }
        }, same ? null : Reading);
    }

    void Take(DiffDocument? document, int read)
    {
        using var _ = BatchScope();
        if (_document.Peek() != document)
        {
            _document.Value = document;
            Selection.Clear();
            Replaced?.Invoke();
        }

        _read.Value = read;
    }

    /// <summary>The changed lines the selection touches, when all of the diff is read; <see langword="null"/> when there are none.</summary>
    public (int First, int End)? ChosenLines
    {
        get
        {
            if (Selection.IsEmpty || Reading.Value || _document.Value is not { } document)
            {
                return null;
            }

            var (start, end) = (Selection.Start, Selection.End);
            int first = start.Line, last = Math.Min(end.Column == 0 && end.Line > first ? end.Line - 1 : end.Line, _read.Value - 1);
            for (int i = first; i <= last; i++)
            {
                if (document[i].Kind is DiffLineKind.Added or DiffLineKind.Removed)
                {
                    return (first, last + 1);
                }
            }

            return null;
        }
    }

    string ShownText(int line)
    {
        if (_document.Peek() is not { } document)
        {
            return "";
        }

        var text = new CodeText();
        text.Read(document, line);
        return text.Shown.ToString();
    }

    string CopyText(int line, int start, int end)
    {
        var text = new CodeText();
        text.Read(_document.Peek()!, line);
        return text.Real(start, end).ToString();
    }
}

/// <summary>
/// A line as it is drawn: its tabs as spaces, cut into runs by color. A row of the diff keeps one and reads line after line
/// into it.
/// </summary>
sealed class CodeText
{
    /// <summary>The most colors on a line. What comes after has the last one's.</summary>
    public const int MostRuns = 24;

    const int TabWidth = 4;

    readonly CodeRun[] _runs = new CodeRun[MostRuns];
    readonly char[] _real = new char[DiffDocument.MostShown];
    char[] _shown = new char[256];
    int _realLength, _length, _count;

    public ReadOnlySpan<char> Shown => _shown.AsSpan(0, _length);

    public DiffLineKind Kind { get; private set; }

    /// <summary>How many columns a text takes with its tabs as spaces.</summary>
    public static int Columns(ReadOnlySpan<char> text)
    {
        int column = 0;
        foreach (char c in text)
        {
            column += c == '\t' ? TabWidth - (column % TabWidth) : 1;
        }

        return column;
    }

    public void Read(DiffDocument document, int line)
    {
        var at = document[line];
        Kind = at.Kind;
        _realLength = document.Decode(line, _real);
        int columns = Columns(_real.AsSpan(0, _realLength));
        if (columns > _shown.Length)
        {
            _shown = new char[Math.Max(columns, _shown.Length * 2)];
        }

        _length = 0;
        foreach (char c in _real.AsSpan(0, _realLength))
        {
            int width = c == '\t' ? TabWidth - (_length % TabWidth) : 1;
            _shown.AsSpan(_length, width).Fill(c is '\t' or '\r' ? ' ' : c);
            _length += width;
        }

        if (at.Kind is DiffLineKind.Added or DiffLineKind.Removed or DiffLineKind.Context)
        {
            document.Language.Runs(Shown, at.State, _runs, out _count);
        }
        else
        {
            (_runs[0], _count) = (new CodeRun(0, _length, CodeKind.Plain), _length > 0 ? 1 : 0);
        }
    }

    public ReadOnlySpan<char> Run(int i) => i < _count ? Shown.Slice(_runs[i].Start, _runs[i].Length) : default;

    public CodeKind KindOf(int i) => i < _count ? _runs[i].Kind : CodeKind.Plain;

    /// <summary>What part of the line stands for, with its tabs as tabs.</summary>
    public ReadOnlySpan<char> Real(int start, int end) => _real.AsSpan(At(start)..At(end));

    int At(int column)
    {
        int shown = 0;
        for (int i = 0; i < _realLength; i++)
        {
            if (shown >= column)
            {
                return i;
            }

            shown += _real[i] == '\t' ? TabWidth - (shown % TabWidth) : 1;
        }

        return _realLength;
    }
}
