using System.Text;
using System.Text.Json;

namespace Iodine.CSUI;

/// <summary>Represents a problem in a keymap file: where it is and what it is.</summary>
/// <param name="Line">The line the problem is on, from 1; 0 when the file could not be read or watched.</param>
/// <param name="Column">The column the problem starts at, in characters from 1; 0 when the file could not be read or watched.</param>
/// <param name="Message">What is wrong.</param>
public readonly record struct KeymapError(int Line, int Column, string Message)
{
    /// <inheritdoc />
    /// <remarks>The error reads <c>line:column: message</c>.</remarks>
    public override string ToString() => $"{Line}:{Column}: {Message}";
}

public sealed partial class Keymap
{
    sealed class Named(int type, Func<object>? none, Func<string, object>? text, Func<double, object>? number, Func<bool, object>? flag)
    {
        public readonly int Type = type;
        public readonly Func<object>? None = none;
        public readonly Func<string, object>? Text = text;
        public readonly Func<double, object>? Number = number;
        public readonly Func<bool, object>? Flag = flag;
    }

    static readonly Dictionary<string, Named> s_named = new(StringComparer.Ordinal)
    {
        ["edit::Cut"] = new(TypeKey<Edit.Cut>.Id, static () => new Edit.Cut(), null, null, null),
        ["edit::Copy"] = new(TypeKey<Edit.Copy>.Id, static () => new Edit.Copy(), null, null, null),
        ["edit::Paste"] = new(TypeKey<Edit.Paste>.Id, static () => new Edit.Paste(), null, null, null),
        ["edit::SelectAll"] = new(TypeKey<Edit.SelectAll>.Id, static () => new Edit.SelectAll(), null, null, null),
        ["edit::Undo"] = new(TypeKey<Edit.Undo>.Id, static () => new Edit.Undo(), null, null, null),
        ["edit::Redo"] = new(TypeKey<Edit.Redo>.Id, static () => new Edit.Redo(), null, null, null),
        ["edit::Delete"] = new(TypeKey<Edit.Delete>.Id, static () => new Edit.Delete(), null, null, null),
    };

    /// <summary>Lets keymap files name an action that takes nothing: <c>Keymap.Register("file::Save", () =&gt; new Save())</c>.</summary>
    /// <remarks>Names are app-wide; registering a name again replaces what it made.</remarks>
    /// <typeparam name="T">The type of the action, by which its handlers are found.</typeparam>
    /// <param name="name">The name a keymap file uses, such as <c>file::Save</c>.</param>
    /// <param name="make">The function that makes the action.</param>
    public static void Register<T>(string name, Func<T> make) where T : class => Name(name, new(TypeKey<T>.Id, make, null, null, null));

    /// <summary>Lets keymap files name an action that takes a string: <c>"ctrl-1": ["pane::Open", "left"]</c>.</summary>
    /// <remarks>Names are app-wide; registering a name again replaces what it made.</remarks>
    /// <typeparam name="T">The type of the action, by which its handlers are found.</typeparam>
    /// <param name="name">The name a keymap file uses, such as <c>pane::Open</c>.</param>
    /// <param name="make">The function that makes the action from the file's string.</param>
    public static void Register<T>(string name, Func<string, T> make) where T : class => Name(name, new(TypeKey<T>.Id, null, make, null, null));

    /// <summary>Lets keymap files name an action that takes a number: <c>"ctrl-g": ["editor::GoToLine", 1]</c>.</summary>
    /// <remarks>Names are app-wide; registering a name again replaces what it made.</remarks>
    /// <typeparam name="T">The type of the action, by which its handlers are found.</typeparam>
    /// <param name="name">The name a keymap file uses, such as <c>editor::GoToLine</c>.</param>
    /// <param name="make">The function that makes the action from the file's number.</param>
    public static void Register<T>(string name, Func<double, T> make) where T : class => Name(name, new(TypeKey<T>.Id, null, null, make, null));

    /// <summary>Lets keymap files name an action that takes <see langword="true"/> or <see langword="false"/>.</summary>
    /// <remarks>Names are app-wide; registering a name again replaces what it made.</remarks>
    /// <typeparam name="T">The type of the action, by which its handlers are found.</typeparam>
    /// <param name="name">The name a keymap file uses.</param>
    /// <param name="make">The function that makes the action from the file's <see langword="true"/> or <see langword="false"/>.</param>
    public static void Register<T>(string name, Func<bool, T> make) where T : class => Name(name, new(TypeKey<T>.Id, null, null, null, make));

    static void Name(string name, Named named)
    {
        lock (s_named)
        {
            s_named[name] = named;
        }
    }

    static Named? Find(string name)
    {
        lock (s_named)
        {
            return s_named.GetValueOrDefault(name);
        }
    }

    int _loads;

    /// <summary>Binds what a keymap file says, in place of what the last file loaded into this keymap said.</summary>
    /// <remarks>
    /// <para>Bindings made in code stay, so a file layers over the defaults: its bindings count as newer than those
    /// made before it loads. The file is a JSON array of sections:</para>
    /// <code>[ { "context": "Editor &amp;&amp; mode == insert", "bindings": { "secondary-s": "file::Save",
    ///   "ctrl-g": ["editor::GoToLine", 1], "secondary-z": null } } ]</code>
    /// <para>A section without a context applies everywhere. <c>null</c> takes the keys away where the section
    /// applies, so they go on to the nodes' own key handlers. Comments and trailing commas are allowed. Actions are
    /// named as <see cref="Register{T}(string, Func{T})"/> and its overloads named them.</para>
    /// <para>A section or binding with a mistake is left out and the rest still apply; a section whose context is not a
    /// valid expression is left out whole. A file that is not JSON at all changes nothing, so saving one half edited
    /// keeps the keys working.</para>
    /// </remarks>
    /// <param name="json">The file's text.</param>
    /// <returns>What was wrong, each with its line and column; empty when nothing was.</returns>
    public IReadOnlyList<KeymapError> Load(string json)
    {
        var errors = new List<KeymapError>();
        var loaded = new List<KeyBinding>();
        var bytes = Encoding.UTF8.GetBytes(json);
        int source = ++_loads;
        try
        {
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            ReadFile(ref reader, bytes, source, loaded, errors);
        }
        catch (JsonException e)
        {
            errors.Add(new((int)(e.LineNumber ?? 0) + 1, (int)(e.BytePositionInLine ?? 0) + 1, "not valid JSON: " + FirstSentence(e.Message)));
            return errors;
        }
        _bindings.RemoveAll(static b => b.Source != 0);
        _bindings.AddRange(loaded);
        Changed();
        return errors;
    }

    /// <summary>
    /// Loads the keymap file at <paramref name="path"/> now, as <see cref="Load"/> does, and again whenever it changes.
    /// </summary>
    /// <remarks>
    /// Reloads run on this thread's dispatcher once the file has gone 100 ms without a change, so the burst of writes
    /// an editor makes when saving (write, or write elsewhere and rename) loads once. When the system reports trouble
    /// watching, such as more changes than it could follow, the file loads again and the trouble is reported with
    /// what that load found.
    /// </remarks>
    /// <param name="path">The path of the keymap file.</param>
    /// <param name="loaded">
    /// A function told what each load found wrong (empty when nothing was), or <see langword="null"/>. A file that
    /// can't be read, and trouble watching it, are each reported as one error at line 0.
    /// </param>
    /// <returns>An object to dispose to stop watching.</returns>
    public IDisposable Watch(string path, Action<IReadOnlyList<KeymapError>>? loaded = null) =>
        new FileWatch(this, Path.GetFullPath(path), loaded, listen: true);

    internal sealed class FileWatch : IDisposable
    {
        internal static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(100);

        readonly Keymap _keymap;
        readonly string _path;
        readonly Action<IReadOnlyList<KeymapError>>? _loaded;
        readonly Dispatcher _dispatcher;
        readonly FileSystemWatcher? _watcher;
        readonly Action _arm, _settle;
        Exception? _trouble;
        int _posted;
        volatile bool _stopped;
        long _lastHeard;
        TimerHandle _timer;

        internal FileWatch(Keymap keymap, string path, Action<IReadOnlyList<KeymapError>>? loaded, bool listen)
        {
            _keymap = keymap;
            _path = path;
            _loaded = loaded;
            _dispatcher = Dispatcher.Current;
            _arm = Arm;
            _settle = Settle;
            Reload(null);
            if (!listen)
            {
                return;
            }

            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
            };
            _watcher.Changed += (_, _) => Heard();
            _watcher.Created += (_, _) => Heard();
            _watcher.Renamed += (_, _) => Heard();
            _watcher.Error += (_, e) => Heard(e.GetException());
            _watcher.EnableRaisingEvents = true;
        }

        internal void Heard(Exception? trouble = null)
        {
            if (trouble != null)
            {
                Volatile.Write(ref _trouble, trouble);
            }

            if (Interlocked.Exchange(ref _posted, 1) == 0)
            {
                _dispatcher.Post(_arm);
            }
        }

        void Arm()
        {
            Volatile.Write(ref _posted, 0);
            if (_stopped)
            {
                return;
            }

            _lastHeard = _dispatcher.Now;
            if (!_timer.IsActive)
            {
                _timer = _dispatcher.After(Quiet, _settle);
            }
        }

        void Settle()
        {
            if (_stopped)
            {
                return;
            }

            long quietAt = _lastHeard + Dispatcher.Ticks(Quiet);
            if (_dispatcher.Now < quietAt)
            {
                _timer = _dispatcher.Schedule(quietAt, 0, _settle);
                return;
            }

            Reload(Interlocked.Exchange(ref _trouble, null));
        }

        void Reload(Exception? trouble)
        {
            var errors = new List<KeymapError>();
            if (trouble != null)
            {
                errors.Add(new KeymapError(0, 0, "could not watch the file: " + trouble.Message));
            }

            string text;
            try { text = File.ReadAllText(_path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                errors.Add(new KeymapError(0, 0, "could not read the file: " + e.Message));
                _loaded?.Invoke(errors);
                return;
            }

            errors.AddRange(_keymap.Load(text));
            _loaded?.Invoke(errors);
        }

        public void Dispose()
        {
            _stopped = true;
            _watcher?.Dispose();
            if (_dispatcher.CheckAccess())
            {
                _timer.Cancel();
            }
        }
    }

    void ReadFile(ref Utf8JsonReader reader, byte[] bytes, int source, List<KeyBinding> loaded, List<KeymapError> errors)
    {
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            errors.Add(At(bytes, reader.TokenStartIndex, "a keymap file is an array of sections: [ { \"bindings\": { … } } ]"));
            return;
        }
        var pending = new List<(string Keys, long At, string? Action, long ActionAt, Arg Arg)>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            long sectionAt = reader.TokenStartIndex;
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                errors.Add(At(bytes, sectionAt, "each section is an object with \"bindings\" and maybe \"context\""));
                reader.Skip();
                continue;
            }
            string? context = null;
            long contextAt = sectionAt;
            pending.Clear();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                string property = reader.GetString()!;
                long propertyAt = reader.TokenStartIndex;
                reader.Read();
                if (property == "context")
                {
                    contextAt = reader.TokenStartIndex;
                    if (reader.TokenType == JsonTokenType.String)
                    {
                        context = reader.GetString();
                    }
                    else if (reader.TokenType != JsonTokenType.Null)
                    {
                        errors.Add(At(bytes, contextAt, "\"context\" is a string"));
                    }
                }
                else if (property == "bindings")
                {
                    if (reader.TokenType != JsonTokenType.StartObject)
                    {
                        errors.Add(At(bytes, reader.TokenStartIndex, "\"bindings\" is an object of keys and actions"));
                        reader.Skip();
                        continue;
                    }
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                    {
                        string keys = reader.GetString()!;
                        long keysAt = reader.TokenStartIndex;
                        reader.Read();
                        long actionAt = reader.TokenStartIndex;
                        if (ReadAction(ref reader, bytes, errors, out string? action, out var arg))
                        {
                            pending.Add((keys, keysAt, action, actionAt, arg));
                        }
                    }
                }
                else
                {
                    errors.Add(At(bytes, propertyAt, $"unknown property \"{property}\" (a section has \"context\" and \"bindings\")"));
                    reader.Skip();
                }
            }

            KeyContextExpr? expr = null;
            try { expr = ParseContext(context); }
            catch (FormatException e)
            {
                errors.Add(At(bytes, contextAt, Plain(e.Message)));
                continue;
            }
            foreach (var (keys, keysAt, action, actionAt, arg) in pending)
            {
                Keystroke[] strokes;
                try { strokes = ParseKeys(keys); }
                catch (Exception e) when (e is FormatException or ArgumentException)
                {
                    errors.Add(At(bytes, keysAt, Plain(e.Message)));
                    continue;
                }
                if (action is null)
                {
                    loaded.Add(new KeyBinding(strokes, null, 0, expr, NextOrder(), source));
                    continue;
                }
                var (type, made, problem) = Make(action, arg);
                if (made is null)
                {
                    errors.Add(At(bytes, actionAt, problem!));
                    continue;
                }
                loaded.Add(new KeyBinding(strokes, made, type, expr, NextOrder(), source));
            }
        }
    }

    enum ArgKind : byte { None, Text, Number, Flag }

    readonly record struct Arg(ArgKind Kind, string? Text = null, double Number = 0, bool Flag = false);

    /// <summary>A binding's value: an action's name, <c>[name, argument]</c>, or null. False (with an error) for anything else.</summary>
    static bool ReadAction(ref Utf8JsonReader reader, byte[] bytes, List<KeymapError> errors, out string? action, out Arg arg)
    {
        arg = default;
        action = null;
        switch (reader.TokenType)
        {
            case JsonTokenType.Null: return true;
            case JsonTokenType.String: action = reader.GetString(); return true;
            case JsonTokenType.StartArray:
                long at = reader.TokenStartIndex;
                reader.Read();
                if (reader.TokenType != JsonTokenType.String)
                {
                    errors.Add(At(bytes, at, "an action with an argument is [\"name\", argument]"));
                    if (reader.TokenType != JsonTokenType.EndArray)
                    {
                        SkipToEndOfArray(ref reader);
                    }

                    return false;
                }
                action = reader.GetString();
                reader.Read();
                arg = reader.TokenType switch
                {
                    JsonTokenType.String => new Arg(ArgKind.Text, Text: reader.GetString()),
                    JsonTokenType.Number => new Arg(ArgKind.Number, Number: reader.GetDouble()),
                    JsonTokenType.True => new Arg(ArgKind.Flag, Flag: true),
                    JsonTokenType.False => new Arg(ArgKind.Flag, Flag: false),
                    JsonTokenType.EndArray => default,
                    _ => new Arg((ArgKind)0xFF),
                };
                if (arg.Kind == (ArgKind)0xFF)
                {
                    errors.Add(At(bytes, reader.TokenStartIndex, "an action's argument is a string, a number, true or false"));
                    SkipToEndOfArray(ref reader);
                    return false;
                }
                if (reader.TokenType == JsonTokenType.EndArray)
                {
                    return true;
                }

                reader.Read();
                if (reader.TokenType != JsonTokenType.EndArray)
                {
                    errors.Add(At(bytes, reader.TokenStartIndex, "an action takes one argument at most"));
                    SkipToEndOfArray(ref reader);
                    return false;
                }
                return true;
            default:
                errors.Add(At(bytes, reader.TokenStartIndex, "a binding's action is a name, [\"name\", argument], or null"));
                reader.Skip();
                return false;
        }
    }

    static void SkipToEndOfArray(ref Utf8JsonReader reader)
    {
        int depth = 1;
        if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject)
        {
            depth++;
        }

        while (depth > 0 && reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject)
            {
                depth++;
            }
            else if (reader.TokenType is JsonTokenType.EndArray or JsonTokenType.EndObject)
            {
                depth--;
            }
        }
    }

    static (int Type, object? Made, string? Problem) Make(string name, in Arg arg)
    {
        if (Find(name) is not { } named)
        {
            return (0, null, $"unknown action \"{name}\" (register it with Keymap.Register)");
        }

        switch (arg.Kind)
        {
            case ArgKind.None when named.None != null: return (named.Type, named.None(), null);
            case ArgKind.Text when named.Text != null: return (named.Type, named.Text(arg.Text!), null);
            case ArgKind.Number when named.Number != null: return (named.Type, named.Number(arg.Number), null);
            case ArgKind.Flag when named.Flag != null: return (named.Type, named.Flag(arg.Flag), null);
        }
        string wants = named.None != null ? "no argument" : named.Text != null ? "a string" : named.Number != null ? "a number" : "true or false";
        return (0, null, $"\"{name}\" takes {wants}");
    }

    /// <summary>The line and column (from 1, in characters) of byte <paramref name="index"/>.</summary>
    static KeymapError At(byte[] bytes, long index, string message)
    {
        int line = 1, column = 1;
        for (long i = 0; i < index && i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n') { line++; column = 1; }
            else if ((bytes[i] & 0xC0) != 0x80)
            {
                column++;
            }
        }
        return new KeymapError(line, column, message);
    }

    static string FirstSentence(string message)
    {
        int end = message.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? message[..end] : message.TrimEnd('.');
    }

    static string Plain(string message) => message.StartsWith("Iodine: ", StringComparison.Ordinal) ? message["Iodine: ".Length..] : message;
}
