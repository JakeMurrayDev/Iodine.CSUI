using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Iodine.CSUI.Tests;

/// <summary>Runs an explicit test in a process of its own, for one that could end the process or needs another setting of the runtime.</summary>
static partial class ChildTest
{
    /// <summary>Runs a test once in a child, and fails with what it said unless it passed.</summary>
    /// <param name="method">The test's full name.</param>
    /// <param name="variable">The environment variable that tells the child which case to run.</param>
    /// <param name="name">The case.</param>
    /// <param name="environment">What else the child finds in its environment.</param>
    public static void Run(string method, string variable, string name, params ReadOnlySpan<(string Name, string Value)> environment)
    {
        string host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host);
        if (Path.GetFileNameWithoutExtension(host) == "dotnet")
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Iodine.CSUI.Tests.dll"));
        }

        foreach (string arg in new[] { "-method", method, "-explicit", "only", "-noColor", "-noLogo" })
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment[variable] = name;
        foreach (var (key, value) in environment)
        {
            start.Environment[key] = value;
        }

        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.UseShellExecute = false;
        using var child = Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        bool ended = child.WaitForExit(TimeSpan.FromMinutes(3));
        if (!ended)
        {
            child.Kill(entireProcessTree: true);
        }

        child.WaitForExit();
        string said = output.Result + errors.Result;
        ended.Should().BeTrue($"the child running {name} ends within three minutes; it said:\n{said}");
        child.ExitCode.Should().Be(0, $"the child running {name} ends cleanly; it said:\n{said}");
        var summary = Summary().Match(said);
        summary.Success.Should().BeTrue($"the child running {name} reports its test; it said:\n{said}");
        summary.Groups["total"].Value.Should().Be("1", $"the child ran its case; it said:\n{said}");
        summary.Groups["failed"].Value.Should().Be("0", $"the case {name} passed; it said:\n{said}");
        summary.Groups["skipped"].Value.Should().Be("0", $"the case {name} ran; it said:\n{said}");
    }

    [GeneratedRegex(@"Total: (?<total>\d+), Errors: (?<errors>\d+), Failed: (?<failed>\d+), Skipped: (?<skipped>\d+)")]
    private static partial Regex Summary();
}
