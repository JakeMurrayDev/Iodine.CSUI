namespace Iodine.CSUI.Policy.Tests;

/// <summary>
/// A workflow step that pipes a command's output fails when the command does. GitHub's default shell on Linux and macOS
/// runs without <c>pipefail</c>, so a failed check piped into <c>tee</c> would pass; naming bash turns it on.
/// </summary>
public sealed class WorkflowPolicyTests
{
    [Fact]
    public void A_step_that_pipes_into_tee_fails_when_the_command_before_it_does()
    {
        var violations = new Violations();
        int piped = 0;
        foreach (string path in Directory.EnumerateFiles(Path.Combine(Repository.Root, ".github", "workflows"), "*.yml"))
        {
            string[] lines = File.ReadAllLines(path);
            bool everywhere = string.Join('\n', lines).Contains("\ndefaults:\n  run:\n    shell: bash\n", StringComparison.Ordinal);
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("| tee ", StringComparison.Ordinal))
                {
                    continue;
                }

                piped++;
                if (!everywhere && !Step(lines, i).Any(l => l.Trim() is "shell: bash" or "set -o pipefail"))
                {
                    violations.Add(Repository.Relative(path) + ":" + (i + 1), "pipes into tee without shell: bash, so the step passes when the command fails.");
                }
            }
        }

        piped.Should().BeGreaterThan(0, "CI keeps the logs of its tests this way");
        violations.AssertNone("Workflow pipes");
    }

    static IEnumerable<string> Step(string[] lines, int at)
    {
        const string Start = "      - ";
        int first = Array.FindLastIndex(lines, at, l => l.StartsWith(Start, StringComparison.Ordinal));
        int next = Array.FindIndex(lines, at + 1, l => l.StartsWith(Start, StringComparison.Ordinal));
        return lines[first..(next < 0 ? lines.Length : next)];
    }
}
