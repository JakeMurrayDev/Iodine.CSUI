using Iodine.CSUI.Typography;
using Silk.NET.WebGPU;

namespace Iodine.CSUI.Tests;

public class CrossPlatformReadinessTests
{
    [Theory]
    [InlineData(2.0f, 2.0f, 2.0f, 1.0f, 2.0f)]
    [InlineData(1.0f, 1.25f, 1.25f, 0.8f, 1.0f)]
    [InlineData(1.0f, 1.5f, 1.5f, 2.0f / 3.0f, 1.0f)]
    [InlineData(1.0f, 2.0f, 2.0f, 0.5f, 1.0f)]
    [InlineData(1.25f, 1.25f, 1.25f, 1.0f, 1.25f)]
    [InlineData(1.5f, 1.5f, 1.5f, 1.0f, 1.5f)]
    [InlineData(0f, 1.5f, 1.5f, 2.0f / 3.0f, 1.0f)]
    [InlineData(-2f, 0f, 1.0f, 1.0f, 1.0f)]
    [InlineData(float.NaN, float.PositiveInfinity, 1.0f, 1.0f, 1.0f)]
    [InlineData(2.0f, float.NaN, 2.0f, 1.0f, 2.0f)]
    public void Window_scale_handles_macOS_Windows_Wayland_X11_and_non_finite_values(
        float density, float displayScale, float expectedScale, float expectedToLogical, float expectedDensity)
    {
        var (scale, toLogical, effectiveDensity) = PlatformWindow.ComputeWindowScale(density, displayScale);

        scale.Should().BeApproximately(expectedScale, 0.0001f);
        toLogical.Should().BeApproximately(expectedToLogical, 0.0001f);
        effectiveDensity.Should().BeApproximately(expectedDensity, 0.0001f);
    }

    [Fact]
    public void Linux_access_window_bounds_scale_by_pixel_density_for_Wayland_and_X11()
    {
        var (x11Outer, x11Inner) = PlatformWindow.ScaleAccessBounds(100, 50, 800, 600, 30, 2, 2, 2, 1.0f);
        x11Outer.Should().Be(new Bounds(98, 20, 804, 632));
        x11Inner.Should().Be(new Bounds(100, 50, 800, 600));

        var (wlOuter, wlInner) = PlatformWindow.ScaleAccessBounds(100, 50, 800, 600, 30, 2, 2, 2, 1.5f);
        wlOuter.Should().Be(new Bounds(147, 30, 1206, 948));
        wlInner.Should().Be(new Bounds(150, 75, 1200, 900));

        var (nanOuter, nanInner) = PlatformWindow.ScaleAccessBounds(10, 20, 100, 80, 0, 0, 0, 0, float.NaN);
        nanOuter.Should().Be(new Bounds(10, 20, 100, 80));
        nanInner.Should().Be(new Bounds(10, 20, 100, 80));
    }

    [Fact]
    public void Surface_handle_validation_accepts_complete_handles_and_rejects_missing_ones()
    {
        PlatformWindow.ValidateSurfaceHandles(isWindows: true, hwnd: (IntPtr)0x1234, 0, 0, 0, 0);
        PlatformWindow.ValidateSurfaceHandles(isWindows: false, 0, waylandSurface: (IntPtr)0x10, waylandDisplay: (IntPtr)0x20, 0, 0);
        PlatformWindow.ValidateSurfaceHandles(isWindows: false, 0, 0, 0, x11Display: (IntPtr)0x30, x11Window: 42);

        Action missingHwnd = () => PlatformWindow.ValidateSurfaceHandles(isWindows: true, 0, 0, 0, 0, 0);
        missingHwnd.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *Win32 HWND*");

        Action missingWlDisplay = () => PlatformWindow.ValidateSurfaceHandles(isWindows: false, 0, waylandSurface: (IntPtr)0x10, waylandDisplay: 0, 0, 0);
        missingWlDisplay.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *wl_display*");

        Action missingX11 = () => PlatformWindow.ValidateSurfaceHandles(isWindows: false, 0, 0, 0, x11Display: 0, x11Window: 0);
        missingX11.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *Wayland or X11*");

        Action missingX11Window = () => PlatformWindow.ValidateSurfaceHandles(isWindows: false, 0, 0, 0, x11Display: (IntPtr)0x30, x11Window: 0);
        missingX11Window.Should().Throw<InvalidOperationException>().WithMessage("Iodine: *Wayland or X11*");
    }

    [Fact]
    public void Surface_format_selection_prefers_BGRA8_then_RGBA8_for_Linux_and_software_Vulkan()
    {
        PlatformWindow.SelectSurfaceFormat([TextureFormat.Rgba8Unorm, TextureFormat.Bgra8Unorm]).Should().Be(TextureFormat.Bgra8Unorm);
        PlatformWindow.SelectSurfaceFormat([TextureFormat.Rgba8UnormSrgb, TextureFormat.Rgba8Unorm]).Should().Be(TextureFormat.Rgba8Unorm);
        PlatformWindow.SelectSurfaceFormat([TextureFormat.Bgra8UnormSrgb]).Should().Be(TextureFormat.Bgra8UnormSrgb);
        PlatformWindow.SelectSurfaceFormat([]).Should().Be(TextureFormat.Bgra8Unorm);
    }

    [Fact]
    public void Listed_fonts_skip_empty_directories_resolve_otf_and_fall_back_on_minimal_systems()
    {
        var source = TextSystem.CreateDefault().PrimaryFontPath;
        File.Exists(source).Should().BeTrue();
        string tempDir = Path.Combine(Path.GetTempPath(), "iodine-font-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string otfPath = Path.Combine(tempDir, "CustomUi-Regular.otf");
            File.Copy(source, otfPath);

            using var listed = new ListedFonts(new FontListing
            {
                Directories = ["", "   ", tempDir],
                Interface = [new("NonExistentInterface.ttf")],
            });

            var named = listed.Find("CustomUi", 400, italic: false);
            named.Should().NotBeNull();
            named!.Value.Path.Should().Be(otfPath);

            var systemUi = listed.Find("system-ui", 400, italic: false);
            systemUi.Should().NotBeNull();
            systemUi!.Value.Path.Should().Be(otfPath);

            listed.Find("../CustomUi", 400, italic: false).Should().BeNull();
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Linux_portal_preferences_clamp_text_scale_and_honor_appearance_portal()
    {
        var prefs = LinuxSettings.Understand(new Dictionary<string, double>
        {
            ["org.freedesktop.appearance reduced-motion"] = 1,
            ["org.freedesktop.appearance contrast"] = 1,
            ["org.gnome.desktop.interface text-scaling-factor"] = 1.5,
        });
        prefs.ReduceMotion.Should().BeTrue();
        prefs.IncreaseContrast.Should().BeTrue();
        prefs.TextScale.Should().Be(1.5f);

        var clamped = LinuxSettings.Understand(new Dictionary<string, double>
        {
            ["org.gnome.desktop.interface text-scaling-factor"] = 9.0,
        });
        clamped.TextScale.Should().Be(1.0f);
    }
}
