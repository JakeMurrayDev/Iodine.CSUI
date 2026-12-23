using System.Globalization;
using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// Makes a repository to try the app on, the same one for the same seed: many commits by a few people, with branches that
/// part and merge, a file of 120,000 lines changed in half of them, and a working copy with changes of every kind.
/// </summary>
static class TestRepository
{
    static readonly string[] s_people = ["Ana Reyes", "Bo Lind", "Cy Tan", "Dee Okoro", "Émile Roux", "Fumiko 渡辺", "Gus Hale"];
    static readonly string[] s_verbs = ["Fix", "Add", "Drop", "Keep", "Move", "Read", "Write", "Measure", "Split", "Rename", "Cache"];
    static readonly string[] s_things = ["the row cache", "node layout", "text shaping", "scroll anchors", "the frame timer", "window placement", "menu keys", "clip masks", "path fills", "signal batches", "the atlas", "focus rings", "drop targets"];
    static readonly string[] s_ends = ["", "", "", " on resize", " under load", " for right-to-left text", " when the list is empty", " (again)", " without allocating", " 🎯"];

    static readonly string[] s_areas = ["Layout", "Text", "Scene", "Input", "Popups", "Shell", "Styling"];

    const int Files = 400;

    /// <summary>Makes the repository in a folder that must be empty or absent.</summary>
    public static void Make(string directory, int commits, int seed = 1, int bigLines = 120_000, CancellationToken cancel = default)
    {
        if (System.IO.Directory.Exists(directory) && System.IO.Directory.EnumerateFileSystemEntries(directory).Any())
        {
            throw new GitException(directory + " isn't empty");
        }

        System.IO.Directory.CreateDirectory(directory);
        var git = new GitProcess(directory);
        git.Text(["init", "-q", "-b", "main"], cancel);
        git.Text(["config", "user.name", "Fathom Tester"], cancel);
        git.Text(["config", "user.email", "tester@example.invalid"], cancel);
        git.Text(["config", "commit.gpgsign", "false"], cancel);
        git.Text(["config", "gc.auto", "0"], cancel);
        git.Bytes(["fast-import", "--quiet", "--force"], cancel, to =>
        {
            var buffered = new BufferedStream(to, 1 << 16);
            Write(buffered, commits, new Random(seed), bigLines);
            buffered.Flush();
        });
        git.Text(["reset", "-q", "--hard"], cancel);
        git.Text(["commit-graph", "write", "--reachable"], cancel, mayFail: true);
        Change(directory, git, cancel);
    }

    static void Write(Stream to, int commits, Random random, int bigLines)
    {
        for (int f = 0; f < Files; f++)
        {
            for (int version = 0; version < 6; version++)
            {
                Line(to, "blob");
                Line(to, Mark(f, version));
                Data(to, Code(f, version));
            }
        }

        var heads = new List<int> { 0 };
        long time = 1_400_000_000;
        int step = Math.Max(1, (int)((1_760_000_000 - time) / (commits + 1L)));
        for (int i = 1; i <= commits; i++)
        {
            int lane = heads.Count == 1 || random.Next(2) == 0 ? 0 : random.Next(1, heads.Count);
            int merge = 0;
            if (lane == 0 && heads.Count > 1 && random.Next(10) < 3)
            {
                int which = random.Next(1, heads.Count);
                merge = heads[which];
                heads.RemoveAt(which);
            }

            time += random.Next(step * 2);
            string subject = merge > 0
                ? $"Merge branch 'topic-{merge.ToString(CultureInfo.InvariantCulture)}'"
                : s_verbs[random.Next(s_verbs.Length)] + " " + s_things[random.Next(s_things.Length)] + s_ends[random.Next(s_ends.Length)];
            Commit(to, i, s_people[random.Next(s_people.Length)], time, subject, random.Next(4) == 0 && merge == 0);
            if (heads[lane] > 0)
            {
                Line(to, "from :" + Text(heads[lane]));
            }

            if (merge > 0)
            {
                Line(to, "merge :" + Text(merge));
            }

            int file = random.Next(Files);
            Line(to, $"M 100644 {Mark(file, random.Next(6))[5..]} {PathOf(file)}");
            if (lane == 0 && heads[0] > 0 && heads.Count < 9 && random.Next(100) < 12)
            {
                heads.Add(i);
            }

            heads[lane] = i;
        }

        foreach (bool changed in (ReadOnlySpan<bool>)[false, true])
        {
            time += 3600;
            Commit(to, ++commits, s_people[0], time, changed ? "Change every other line of a very long file" : "Add a very long file", body: true);
            Line(to, "from :" + Text(heads[0]));
            Line(to, "M 100644 inline src/Generated/Big.cs");
            Data(to, Big(bigLines, changed));
            heads[0] = commits;
        }

        Reset(to, "refs/heads/main", heads[0]);
        for (int h = 1; h < heads.Count; h++)
        {
            Reset(to, "refs/heads/topic/" + s_things[h % s_things.Length].Replace(' ', '-') + "-" + Text(h), heads[h]);
        }

        for (int tag = 1; tag <= Math.Min(20, commits / 50); tag++)
        {
            Reset(to, "refs/tags/v0." + Text(tag), tag * (commits / 21) + 1);
        }

        Reset(to, "refs/remotes/origin/main", Math.Max(1, commits - 2));
    }

    static void Commit(Stream to, int mark, string who, long time, string subject, bool body)
    {
        string stamp = $"{who} <{(char)('a' + Array.IndexOf(s_people, who))}@example.invalid> {time.ToString(CultureInfo.InvariantCulture)} +0100";
        Line(to, "commit refs/heads/main");
        Line(to, "mark :" + Text(mark));
        Line(to, "author " + stamp);
        Line(to, "committer " + stamp);
        Data(to, body ? subject + "\n\nWhat was wrong shows only with many rows. The test that would have\ncaught it is in this commit.\n" : subject + "\n");
    }

    static void Reset(Stream to, string name, int mark)
    {
        Line(to, "reset " + name);
        Line(to, "from :" + Text(mark));
        Line(to, "");
    }

    static string PathOf(int file) => $"src/{s_areas[file % s_areas.Length]}/{s_things[file % s_things.Length].Split(' ')[^1]}{Text(file)}.cs";

    // commits count from 1, so files' marks start well past the most there could be
    static string Mark(int file, int version) => "mark :" + Text(1_000_000_000 + file * 10 + version);

    static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);

    static string Code(int file, int version)
    {
        var s = new StringBuilder();
        s.Append("using System;\n\nnamespace Generated;\n\n/// <summary>Type ").Append(file).Append(", as version ").Append(version).Append(" has it.</summary>\npublic sealed class Type").Append(file).Append("\n{\n");
        for (int m = 0; m < 12; m++)
        {
            int n = (m * 7 + version * (m % 3)) % 40;
            s.Append("    // Adds ").Append(n).Append(" to what it is given.\n    public int Method").Append(m).Append("(int value) => value + ").Append(n).Append(";\n\n");
            if (m % 4 == version % 4)
            {
                s.Append("    public string Name").Append(m).Append(" => \"method ").Append(m).Append("\";\n\n");
            }
        }

        return s.Append("}\n").ToString();
    }

    static string Big(int lines, bool changed)
    {
        var s = new StringBuilder(lines * 48);
        for (int i = 0; i < lines; i++)
        {
            s.Append("    int Value").Append(i).Append(" = ").Append(changed && i % 2 == 1 ? i * 3 : i).Append("; // row ").Append(i).Append('\n');
        }

        return s.ToString();
    }

    /// <summary>Leaves the working copy with a file changed in several places, one staged, one new, one deleted and one renamed.</summary>
    static void Change(string directory, GitProcess git, CancellationToken cancel)
    {
        string[] files = [.. System.IO.Directory.EnumerateFiles(Path.Combine(directory, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(static f => !f.EndsWith("Big.cs", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        if (files.Length < 4)
        {
            return;
        }

        string changed = File.ReadAllText(files[0]);
        File.WriteAllText(files[0], changed.Replace("Method1(int value)", "Method1(int value, int times = 1)").Replace("Method10(int value) => value", "Method10(int value) => 2 * value").Replace("using System;\n", "using System;\nusing System.Text;\n"));
        File.WriteAllText(files[1], File.ReadAllText(files[1]).Replace("Method5(", "Fifth("));
        git.Text(["add", "--", files[1]], cancel);
        File.Delete(files[2]);
        git.Text(["mv", "--", files[3], files[3].Replace(".cs", "Renamed.cs", StringComparison.Ordinal)], cancel);
        File.WriteAllText(Path.Combine(directory, "NOTES.md"), "# Notes\n\nA file git doesn't know of yet.\n");
    }

    static void Line(Stream to, string line)
    {
        to.Write(Encoding.UTF8.GetBytes(line));
        to.WriteByte((byte)'\n');
    }

    static void Data(Stream to, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        Line(to, "data " + Text(bytes.Length));
        to.Write(bytes);
        to.WriteByte((byte)'\n');
    }
}
