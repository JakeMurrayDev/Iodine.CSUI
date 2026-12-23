using System.Diagnostics;
using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>What git said when it failed.</summary>
sealed class GitException(string message) : Exception(message);

/// <summary>
/// Runs git in one repository. Every call blocks its thread until git is done, so callers are on a background thread;
/// cancelling ends the process.
/// </summary>
sealed class GitProcess(string directory)
{
    /// <summary>The folder git runs in.</summary>
    public string Directory { get; } = directory;

    /// <summary>
    /// Runs git and hands over what it writes as it comes. A repository's own settings can name programs for git to run, so
    /// the ones a viewer doesn't need are turned off; and git takes no lock of its own just to be read.
    /// </summary>
    public int Read(ReadOnlySpan<string> args, ReadBytes read, CancellationToken cancel = default, Action<Stream>? input = null, bool mayFail = false)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = Directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["LC_ALL"] = "C";
        foreach (string setting in (ReadOnlySpan<string>)["core.fsmonitor=false", "core.quotePath=false", "color.ui=false", "log.showSignature=false"])
        {
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add(setting);
        }

        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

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

        return process.ExitCode;
    }

    /// <summary>Runs git and returns everything it writes.</summary>
    public byte[] Bytes(ReadOnlySpan<string> args, CancellationToken cancel = default, Action<Stream>? input = null, bool mayFail = false)
    {
        var all = new MemoryStream();
        Read(args, all.Write, cancel, input, mayFail);
        return all.ToArray();
    }

    /// <summary>Runs git and returns everything it writes, as text without the space around it.</summary>
    public string Text(ReadOnlySpan<string> args, CancellationToken cancel = default, bool mayFail = false) =>
        Encoding.UTF8.GetString(Bytes(args, cancel, mayFail: mayFail)).Trim();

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
