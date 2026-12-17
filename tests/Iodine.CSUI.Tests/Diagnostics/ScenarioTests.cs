using System.Text.Json;
using Iodine.CSUI.Bridge;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class ScenarioTests
{
    const string Secret = "private-data-6274";

    static TestWindow Open() => new(() => Div().SizeFull().OnClick(_ => { }).Label(Secret));

    [Fact]
    public void A_failing_step_is_reported_before_the_original_exception_and_replays_only_its_prefix()
    {
        bool fail = true;
        int after = 0;
        var error = new InvalidOperationException("Iodine: " + Secret);
        var scenario = new TestScenario("save") { IncludeAccessibility = true }
            .Step("idle", w => w.Draw())
            .Step("press", w => w.Press(new Point(24, 16)))
            .Step("release", w =>
            {
                w.Release();
                if (fail) { throw error; }
            })
            .Step("later", _ => after++);
        string json = "";
        FluentActions.Invoking(() => scenario.Run(Open, value => json = value))
            .Should().ThrowExactly<InvalidOperationException>().Which.Should().BeSameAs(error);
        json.Should().NotContain(Secret);
        using var doc = JsonDocument.Parse(json);
        var steps = doc.RootElement.GetProperty("steps");
        steps.GetArrayLength().Should().Be(3);
        steps[0].GetProperty("frame").ValueKind.Should().Be(JsonValueKind.Null);
        steps[0].GetProperty("attempts").GetInt32().Should().Be(1);
        var down = steps[1].GetProperty("events").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "down");
        down.GetProperty("x").GetSingle().Should().Be(24);
        down.GetProperty("target").GetRawText().Should().Be(steps[1].GetProperty("focus").GetRawText());
        steps[2].GetProperty("failed").GetBoolean().Should().BeTrue();
        fail = false;
        scenario.Replay(Open, json, value => json = value);
        using var replay = JsonDocument.Parse(json);
        replay.RootElement.GetProperty("steps")[2].GetProperty("failed").GetBoolean().Should().BeFalse();
        after.Should().Be(0);
    }

    [Fact]
    public void Replay_refuses_different_actions_or_viewport_before_dispatch()
    {
        int calls = 0;
        var scenario = new TestScenario("task").Step("first", _ => calls++);
        string json = "";
        scenario.Run(Open, value => json = value);
        FluentActions.Invoking(() => scenario.Replay(Open, json.Replace("first", "wrong"), _ => { }))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => scenario.Replay(() => new TestWindow(() => Div(), new Size(100, 80)), json, _ => { }))
            .Should().Throw<ArgumentException>();
        calls.Should().Be(1);
    }

    [Fact]
    public void Recording_bounds_each_steps_events_and_leaves_accessibility_off_by_default()
    {
        new TestScenario("moves").Step("drag", w =>
        {
            for (int i = 0; i < 40; i++) { w.Hover(new Point(i, 10)); }
        }).Step("idle", w => w.Draw()).Run(Open, json =>
        {
            using var doc = JsonDocument.Parse(json);
            var steps = doc.RootElement.GetProperty("steps");
            steps[0].GetProperty("events").GetArrayLength().Should().Be(32);
            steps[0].GetProperty("droppedEvents").GetInt32().Should().Be(8);
            steps[0].GetProperty("access").ValueKind.Should().Be(JsonValueKind.Null);
            steps[1].GetProperty("events").GetArrayLength().Should().Be(0);
            steps[1].GetProperty("droppedEvents").GetInt32().Should().Be(0);
        });
    }

    [Fact]
    public void Bridge_reports_focus_restoration_and_then_removal_on_the_manual_clock()
    {
        new TestScenario("bridge") { IncludeAccessibility = true }
            .Step("open", w => w.Key(Key.K, ModifierKeys.Primary))
            .Step("escape", w => w.Key(Key.Escape))
            .Step("settle", w => w.Advance(TimeSpan.FromSeconds(1d / 60)))
            .Run(() =>
            {
                var app = new BridgeApp();
                var w = new TestWindow(app.Build, new Size(1200, 760), 1);
                w.Window.Keymap = BridgeApp.Keys;
                return w;
            }, json =>
            {
                using var doc = JsonDocument.Parse(json);
                var steps = doc.RootElement.GetProperty("steps");
                steps[0].GetProperty("access").GetProperty("focusRole").GetString().Should().Be("SearchBox");
                steps[1].GetProperty("access").GetProperty("focusRole").GetString().Should().Be("Button");
                steps[2].GetProperty("access").GetProperty("removed").GetInt32().Should().BeGreaterThan(0);
                steps[2].GetProperty("timeMs").GetDouble().Should().BeApproximately(16.67, 0.1);
            });
    }
}
