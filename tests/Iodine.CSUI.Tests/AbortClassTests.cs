using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Cases that, if they went wrong, would end the process rather than fail a test: the GPU driver's validation
/// aborting on a texture or buffer past the device's limits, a stack overflow in deep recursion, and native code
/// panicking on input it doesn't expect. Each runs in a child process of the test runner, which must end cleanly
/// with the case passed, so a regression reports here, by name, instead of taking the runner down.
/// </summary>
public partial class AbortClassTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const string CaseVariable = "IODINE_CHILD_CASE";

    public static TheoryData<string> CpuCases() => new()
    {
        "deep-tree",
        "long-memo-chain",
        "cyclic-tree-collection",
        "deep-svg",
        "pathological-text",
    };

    public static TheoryData<string> GpuCases() => new()
    {
        "window-past-the-device-limit",
        "frame-past-the-storage-limit",
        "non-finite-geometry",
        "host-disposed-twice",
    };

    [Theory]
    [MemberData(nameof(CpuCases))]
    public void A_case_that_could_end_the_process_ends_cleanly_in_a_child(string name) => RunChild(name);

    [Theory]
    [MemberData(nameof(GpuCases))]
    public void A_GPU_case_that_could_end_the_process_ends_cleanly_in_a_child(string name)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        RunChild(name);
    }

    [Fact(Explicit = true)]
    public void Child()
    {
        string name = Environment.GetEnvironmentVariable(CaseVariable) ?? throw new InvalidOperationException("Iodine: run only as a parent test's child.");
        switch (name)
        {
            case "deep-tree": TestWindow.Run(DeepTree); break;
            case "long-memo-chain": TestWindow.Run(LongMemoChain); break;
            case "cyclic-tree-collection": TestWindow.Run(CyclicTreeCollection); break;
            case "deep-svg": DeepSvg(); break;
            case "pathological-text": TestWindow.Run(PathologicalText); break;
            case "window-past-the-device-limit": TestWindow.Run(() => WindowPastTheDeviceLimit(Gpu())); break;
            case "frame-past-the-storage-limit": FramePastTheStorageLimit(Gpu()); break;
            case "non-finite-geometry": TestWindow.Run(() => NonFiniteGeometry(Gpu())); break;
            case "host-disposed-twice": TestWindow.Run(() => HostDisposedTwice(Gpu())); break;
            default: throw new InvalidOperationException("Iodine: no child case " + name);
        }
    }

    GpuContext Gpu() => gpu.Gpu ?? throw gpu.Missing();

    static void RunChild(string name)
    {
        string host = Environment.ProcessPath!;
        var start = new ProcessStartInfo(host);
        if (Path.GetFileNameWithoutExtension(host) == "dotnet")
        {
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Iodine.CSUI.Tests.dll"));
        }

        foreach (string arg in new[] { "-method", typeof(AbortClassTests).FullName + "." + nameof(Child), "-explicit", "only", "-noColor", "-noLogo" })
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment[CaseVariable] = name;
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

    static void DeepTree()
    {
        const int depth = 3_000;
        var label = Signal("leaf");
        using var w = new TestWindow(() =>
        {
            var leaf = Div().P(1).Child(Text(label));
            for (int i = 0; i < depth; i++)
            {
                leaf = Div().P(0.1f).Child(leaf);
            }

            return Div().SizeFull().Child(leaf);
        });
        w.Draw();
        label.Value = "changed";
        w.Draw();
    }

    static void LongMemoChain()
    {
        const int length = 5_000;
        var source = Signal(1);
        var root = Reactive.Root(o =>
        {
            Func<int> last = () => source.Value;
            for (int i = 0; i < length; i++)
            {
                var previous = last;
                var memo = Memo(() => previous() + 1);
                last = () => memo.Value;
            }

            int seen = 0;
            Reactive.Effect(() => seen = last());
            seen.Should().Be(length + 1);
            source.Value = 10;
            seen.Should().Be(length + 10);
            return o;
        });
        root.Dispose();
    }

    static void CyclicTreeCollection()
    {
        var children = new Dictionary<string, string[]> { ["a"] = ["b", "c"], ["b"] = ["a"], ["c"] = ["c", "a"] };
        var tree = new TreeCollection<string, string>(() => ["a"], s => children[s], s => s);
        foreach (var key in children.Keys)
        {
            tree.Expanded.Add(key);
        }

        var list = new SelectableList<string>(tree) { Role = Role.Tree };
        using var w = new TestWindow(() => list.Root(Div().FlexCol().Label("Tree").Children(
            Enumerable.Range(0, tree.Count).Select(i => list.Row(Div().H(20).Child(Text(tree.KeyAt(i))), tree.KeyAt(i))).ToArray())));
        w.Draw();
        tree.Count.Should().Be(3);
    }

    static void DeepSvg()
    {
        var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">");
        for (int i = 0; i < 20_000; i++)
        {
            svg.Append("<g>");
        }

        svg.Append("<rect width=\"5\" height=\"5\"/>");
        for (int i = 0; i < 20_000; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");
        try
        {
            SvgDocument.Parse(svg.ToString());
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException or System.Xml.XmlException)
        {
        }
    }

    static void PathologicalText()
    {
        var text = new StringBuilder();
        text.Append('a');
        text.Append('́', 20_000);
        text.Append("‮⁦");
        text.Append('‍', 5_000);
        for (int i = 0; i < 2_000; i++)
        {
            text.Append("👩‍👩‍👧‍👦العربية");
        }

        text.Append('\uD800');
        text.Append('￿');
        using var w = new TestWindow(() => Div().SizeFull().Child(Text(text.ToString())));
        w.Draw();
    }

    static void WindowPastTheDeviceLimit(GpuContext device)
    {
        var text = TextSystem.CreateDefault();
        using var host = new HeadlessHost(device, text, new Size(9_000, 9_000), 2f);
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x336699)).Child(Text("past the limit")));
        w.Draw();
        w.Dispose();
    }

    static unsafe void FramePastTheStorageLimit(GpuContext device)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(device, 8, 8);
        using var renderer = new SceneRenderer(device, OffscreenTarget.Format, text) { StorageLimit = 1UL << 20 };
        var scene = new Scene();
        scene.Begin(new Size(8, 8));
        var whole = new Bounds(0, 0, 8, 8);
        for (int i = 0; i < 200_000; i++)
        {
            scene.InsertQuad(new QuadPrim { Bounds = whole, ContentMask = whole, Background = Rgba.Hex(0x00FF00) });
        }

        scene.Finish();
        var stats = renderer.Render(scene, target.Texture, target.View, wait: true);
        stats.Errors.Should().BePositive("a frame past the limit is refused with an error");
    }

    static void NonFiniteGeometry(GpuContext device)
    {
        var text = TextSystem.CreateDefault();
        using var host = new HeadlessHost(device, text, new Size(200, 200), 2f);
        float[] odd = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f, -1e30f, float.Epsilon];
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Children(odd.Select(v =>
            Div().W(v).H(v).Rounded(v).Border(v).P(v).Bg(Rgba.Hex(0xFF0000)).Child(Text("x").TextSize(v))).ToArray()));
        w.Draw();
        w.Dispose();
    }

    static void HostDisposedTwice(GpuContext device)
    {
        var text = TextSystem.CreateDefault();
        var host = new HeadlessHost(device, text, new Size(100, 100), 1f);
        var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(Rgba.Hex(0x00FF00)));
        w.Draw();
        w.Dispose();
        host.Dispose();
        host.Dispose();
    }
}
