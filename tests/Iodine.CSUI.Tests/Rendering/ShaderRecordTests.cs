using System.Text.RegularExpressions;

using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

public partial class ShaderRecordTests
{
    [GeneratedRegex(@"struct (\w+) \{([^}]*)\}")]
    private static partial Regex Record { get; }

    [GeneratedRegex(@"var<(?:uniform|storage[^>]*)> \w+: (?:array<)?(\w+)")]
    private static partial Regex Held { get; }

    /// <summary>
    /// An Adreno 642L reads a record with a vec3 in it as zeros or as rubbish when it is loaded whole. A gradient's count of
    /// stops was such rubbish, and the loop over them hung the phone until its driver ended the app.
    /// </summary>
    [Fact]
    public void No_record_in_a_buffer_has_a_vec3()
    {
        string[] sources = [Shaders.For(true, true, true, true) + Shaders.WideImage, Shaders.LargeBox, GlassShader.Source, SceneRenderer.BlurSource(SceneRenderer.WideFormat)];
        var held = new HashSet<string>();
        foreach (string source in sources)
        {
            var records = Record.Matches(source).ToDictionary(static m => m.Groups[1].Value, static m => m.Groups[2].Value);
            foreach (Match buffer in Held.Matches(source))
            {
                string name = buffer.Groups[1].Value;
                held.Add(name);
                records[name].Should().NotContain("vec3", "{0} lies in a buffer", name);
            }
        }

        held.Should().BeEquivalentTo("Globals", "Quad", "Shadow", "Sprite", "Layer", "Clip", "Gradient", "Stop", "Params");
    }
}
