using Iodine.CSUI.Rendering;

namespace Iodine.CSUI.Tests;

/// <summary>When the GPU tests skip and when they fail: <c>IODINE_GPU_TESTS=on</c> turns a missing adapter into a failure.</summary>
public class GpuFixtureTests
{
    static GpuContext NoAdapter() => throw new InvalidOperationException("Iodine: no adapter on this machine.");

    [Fact]
    public void Without_an_adapter_the_tests_skip_when_nothing_says_there_is_one()
    {
        using var fixture = new GpuFixture(null, NoAdapter);

        fixture.Gpu.Should().BeNull();
        fixture.Missing().Should().BeOfType<Xunit.Sdk.SkipException>().Which.Message.Should().Contain("no adapter on this machine");
    }

    [Fact]
    public void Without_an_adapter_the_tests_fail_when_IODINE_GPU_TESTS_is_on()
    {
        using var fixture = new GpuFixture("on", NoAdapter);

        fixture.Missing().Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith("Iodine: IODINE_GPU_TESTS=on");
    }

    [Fact]
    public void Turned_off_the_tests_skip_without_asking_for_an_adapter()
    {
        bool asked = false;
        using var fixture = new GpuFixture("OFF", () => { asked = true; return NoAdapter(); });

        asked.Should().BeFalse();
        fixture.Missing().Should().BeOfType<Xunit.Sdk.SkipException>();
    }
}
