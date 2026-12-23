using System.Diagnostics;
using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>What git said when it failed.</summary>
sealed class GitException(string message) : Exception(message);

/// <summary>
/// Runs git in one repository. Every call blocks its thread until git is done, so callers are on a background thread;
/// cancelling ends the process.
/// </summary>
/// <remarks>
/// A repository can come from anyone, and its settings can name programs for git to run. Looking at one must run none of
/// them, so reading turns off every setting that could: see <see cref="Quiet"/>. Staging and committing run the
/// repository's filters and hooks, as git does when the user types the command.
/// </remarks>
sealed class GitProcess(string directory)
{
    static readonly Lazy<string> s_git = new(static () => Find(Environment.GetEnvironmentVariable("PATH")) ?? throw new GitException("git isn't installed, or isn't on the PATH"));

    static readonly (string Key, string Value)[] s_always = [("core.quotePath", "false"), ("color.ui", "false"), ("log.showSignature", "false"), ("core.fsmonitor", "false"), ("diff.submodule", "short")];

    /// <summary>
    /// What reading turns off besides: hooks that are files of the repository, and the writing of the index that a diff
    /// otherwise ends with when a file's time changed and its text didn't, which has a hook of its own.
    /// </summary>
    static readonly (string Key, string Value)[] s_reading = [("core.hooksPath", OperatingSystem.IsWindows() ? "NUL" : "/dev/null"), ("diff.autoRefreshIndex", "false")];

    /// <summary>Commands that look at commits and names only and write nothing, never at the files of the working copy, so that no filter or hook can run.</summary>
    static readonly string[] s_harmless = ["rev-parse", "symbolic-ref", "for-each-ref", "log"];

    static readonly UTF8Encoding s_strict = new(false, throwOnInvalidBytes: true);

    /// <summary>
    /// Finds git by the folders of a PATH, and only there: started by its name alone, one in the folder the app runs in, such
    /// as a repository's own, would come first.
    /// </summary>
    internal static string? Find(string? path)
    {
        string name = OperatingSystem.IsWindows() ? "git.exe" : "git";
        return (path ?? "").Split(Path.PathSeparator)
            .Where(static folder => Path.IsPathFullyQualified(folder))
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// The settings that stop git from running what the repository names while it is only read, or none for a command that
    /// writes. Filters set up in the user's own settings, as Git LFS is, still run.
    /// </summary>
    /// <remarks>
    /// The names are asked for before every command, as the settings can change while the app is open. Without a certain
    /// answer nothing is read: git failing, or a name that isn't UTF-8 and so couldn't be given back to it as it is.
    /// Hooks can be named in settings since git 2.54, and <c>core.hooksPath</c> doesn't stop those.
    /// </remarks>
    (string Key, string Value)[] Quiet(string command, bool writes, CancellationToken cancel)
    {
        if (writes)
        {
            return [];
        }

        if (s_harmless.Contains(command))
        {
            return s_reading;
        }

        var (code, bytes) = Run(["config", "--show-scope", "--includes", "--name-only", "-z", "--get-regexp", @"^(filter|hook)\."], s_reading, cancel, null, mayFail: true);
        const int NoneFound = 1;
        if (code is not (0 or NoneFound))
        {
            throw new GitException("The repository's settings can't be read, so its files aren't either");
        }

        string[] said;
        try
        {
            said = s_strict.GetString(bytes).Split('\0');
        }
        catch (DecoderFallbackException)
        {
            throw new GitException("The repository names a filter or a hook in letters that aren't UTF-8, so its files aren't read");
        }

        var quiet = new List<(string, string)>(s_reading);
        for (int i = 0; i + 1 < said.Length; i += 2)
        {
            int dot = said[i + 1].LastIndexOf('.');
            if (said[i] is "local" or "worktree" && dot > 0)
            {
                string name = said[i + 1][..dot];
                quiet.AddRange(name.StartsWith("hook.", StringComparison.Ordinal)
                    ? [(name + ".enabled", "false")]
                    : [(name + ".clean", ""), (name + ".smudge", ""), (name + ".process", ""), (name + ".required", "false")]);
            }
        }

        return [.. quiet.Distinct()];
    }

    /// <summary>The folder git runs in.</summary>
    public string Directory { get; } = directory;

    /// <summary>Runs git and hands over what it writes as it comes.</summary>
    /// <param name="args">The command and what it is given.</param>
    /// <param name="read">Takes what git writes.</param>
    /// <param name="cancel">Ends git.</param>
    /// <param name="input">Writes what git reads.</param>
    /// <param name="mayFail">Whether ending with something else than 0 is an answer, not a failure.</param>
    /// <param name="writes">Whether this changes the repository because the user said so, with its own filters.</param>
    public int Read(ReadOnlySpan<string> args, ReadBytes read, CancellationToken cancel = default, Action<Stream>? input = null, bool mayFail = false, bool writes = false) =>
        Run(args, Quiet(args[0], writes, cancel), cancel, input, mayFail, read).Code;

    (int Code, byte[] Bytes) Run(ReadOnlySpan<string> args, (string Key, string Value)[] quiet, CancellationToken cancel, Action<Stream>? input, bool mayFail, ReadBytes? read = null)
    {
        var info = new ProcessStartInfo(s_git.Value)
        {
            WorkingDirectory = Directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // git takes no lock just to be read, asks nothing, and fetches nothing it finds missing
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GIT_NO_LAZY_FETCH"] = "1";
        info.Environment["LC_ALL"] = "C";
        // by number, not as arguments, where a name with "=" in it would be read as something else
        int settings = 0;
        foreach (var (key, value) in (ReadOnlySpan<(string, string)>)[.. s_always, .. quiet])
        {
            string number = settings++.ToString(System.Globalization.CultureInfo.InvariantCulture);
            info.Environment["GIT_CONFIG_KEY_" + number] = key;
            info.Environment["GIT_CONFIG_VALUE_" + number] = value;
        }

        info.Environment["GIT_CONFIG_COUNT"] = settings.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        var all = read is null ? new MemoryStream() : null;
        read ??= all!.Write;
        cancel.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new GitException("git didn't start");
        using var stop = cancel.Register(static p => End((Process)p!), process);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var writing = Task.Run(() => Write(process, input), CancellationToken.None);
        byte[] buffer = new byte[64 * 1024];
        var output = process.StandardOutput.BaseStream;
        try
        {
            int n;
            while ((n = output.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                read(buffer.AsSpan(0, n));
            }
        }
        catch
        {
            End(process);
            throw;
        }

        process.WaitForExit();
        writing.Wait(CancellationToken.None);
        cancel.ThrowIfCancellationRequested();
        if (process.ExitCode != 0 && !mayFail)
        {
            string said = errors.GetAwaiter().GetResult().Trim();
            throw new GitException(said.Length > 0 ? said : $"git {args[0]} ended with {process.ExitCode}");
        }

        return (process.ExitCode, all?.ToArray() ?? []);
    }

    /// <summary>Runs git and returns everything it writes.</summary>
    public byte[] Bytes(ReadOnlySpan<string> args, CancellationToken cancel = default, Action<Stream>? input = null, bool mayFail = false, bool writes = false) =>
        Run(args, Quiet(args[0], writes, cancel), cancel, input, mayFail).Bytes;

    /// <summary>Runs git and returns everything it writes, as text without the space around it.</summary>
    public string Text(ReadOnlySpan<string> args, CancellationToken cancel = default, bool mayFail = false, bool writes = false) =>
        Encoding.UTF8.GetString(Bytes(args, cancel, mayFail: mayFail, writes: writes)).Trim();

    static void Write(Process process, Action<Stream>? input)
    {
        try
        {
            input?.Invoke(process.StandardInput.BaseStream);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // git ended without reading it all; what it said is what counts
        }
    }

    static void End(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // it had ended already
        }
    }
}

/// <summary>Takes the next bytes of a stream.</summary>
delegate void ReadBytes(ReadOnlySpan<byte> bytes);
