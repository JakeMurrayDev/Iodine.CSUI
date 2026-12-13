namespace Iodine.CSUI.Policy.Tests;

internal static class Repository
{
    static readonly string[] CodeRoots = ["src", "tests", "bench"];

    public static string Root { get; } = FindRoot();

    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    public static IEnumerable<string> CodeFiles() =>
        CodeRoots
            .Select(r => Path.Combine(Root, r))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => !IsBuildOutput(f));

    public static IEnumerable<string> BuildFiles() =>
        Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)
                || f.EndsWith(".props", StringComparison.Ordinal)
                || f.EndsWith(".targets", StringComparison.Ordinal))
            .Where(f => !IsBuildOutput(f) && !IsOutside(f));

    public static IEnumerable<string> Projects(string relativeDirectory) =>
        Directory.EnumerateFiles(Path.Combine(Root, relativeDirectory), "*.csproj", SearchOption.AllDirectories)
            .Where(f => !IsBuildOutput(f));

    static bool IsBuildOutput(string path)
    {
        string relative = Relative(path);
        return relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal);
    }

    static bool IsOutside(string path)
    {
        string relative = Relative(path);
        return relative.StartsWith('.')
            || relative.StartsWith("external/", StringComparison.Ordinal)
            || relative.StartsWith("out/", StringComparison.Ordinal)
            || IsTemplateContent(relative);
    }

    public static bool IsTemplateContent(string relative) =>
        relative.StartsWith("templates/", StringComparison.Ordinal) && relative.Contains("/content/", StringComparison.Ordinal);

    public static string TemplateContent(string template) => Path.Combine(Root, "templates", "Iodine.CSUI.Templates", "content", template);

    static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Iodine.CSUI.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Iodine: no `Iodine.CSUI.slnx` above " + AppContext.BaseDirectory);
    }
}
