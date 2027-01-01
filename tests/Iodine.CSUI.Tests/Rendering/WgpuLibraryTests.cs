using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

/// <summary>wgpu is found by .NET's own loader, among the app's packages or beside it, and its functions by their names.</summary>
public class WgpuLibraryTests
{
    [Fact]
    public void The_library_and_its_functions_are_found_and_a_name_it_does_not_have_is_not()
    {
        using var library = new WgpuLibrary();
        library.TryGetProcAddress("wgpuCreateInstance", out nint instance).Should().BeTrue();
        library.TryGetProcAddress("wgpuDevicePoll", out nint poll).Should().BeTrue("wgpu's own functions are in it too");
        library.GetProcAddress("wgpuCreateInstance").Should().Be(instance).And.NotBe(0).And.NotBe(poll);
        library.TryGetProcAddress("wgpuNoSuchFunction", out _).Should().BeFalse();
    }
}
