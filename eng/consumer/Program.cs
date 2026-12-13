// An app that knows Iodine.CSUI only through its packages: it checks that the four native libraries a published
// app needs sit beside it and load, then builds a window's tree headless, shapes its text, clicks it and reads the
// result back through the accessibility tree.
using System.Runtime.InteropServices;
using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

int failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
    if (!ok)
    {
        failures++;
    }
}

string dir = AppContext.BaseDirectory;
string[] files = Directory.GetFiles(dir).Select(Path.GetFileName).OfType<string>().ToArray();
foreach (var (name, stem) in new[] { ("SDL3", "SDL3"), ("wgpu", "wgpu_native"), ("HarfBuzz", "HarfBuzzSharp"), ("AccessKit", "accesskit") })
{
    string? file = files.FirstOrDefault(f => f.Contains(stem, StringComparison.OrdinalIgnoreCase)
        && (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".so", StringComparison.Ordinal) || f.EndsWith(".dylib", StringComparison.Ordinal)));
    Check(file is not null, $"{name} is beside the app ({file ?? "missing"})");
    if (file is not null)
    {
        Check(NativeLibrary.TryLoad(Path.Combine(dir, file), out _), $"{name} loads");
    }
}

string shown = TestWindow.Run(() =>
{
    var count = Signal(0);
    using var w = new TestWindow(() => Div().P(8).Child(Div().OnClick(_ => count.Value++).Child(Text(() => $"Clicked {count.Value}"))));
    w.Click(w.GetByText("Clicked 0"));
    return w.GetByText("Clicked 1").Name;
});
Check(shown == "Clicked 1", $"a headless window shapes, clicks and reads back \"{shown}\"");

try
{
    using var gpu = GpuContext.CreateHeadless();
    Console.WriteLine("info  a GPU adapter is here");
}
catch (Exception e)
{
    Console.WriteLine("info  no GPU adapter here: " + e.Message);
}

Console.WriteLine(failures == 0 ? "consumer smoke passed" : $"consumer smoke failed: {failures} check(s)");
return failures == 0 ? 0 : 1;
