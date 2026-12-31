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
    public void Bridge_reports_focus_restoration_with_removal_and_the_manual_clock()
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
                steps[1].GetProperty("access").GetProperty("removed").GetInt32().Should().BeGreaterThan(0, "what fades isn't heard");
                steps[2].GetProperty("timeMs").GetDouble().Should().BeApproximately(16.67, 0.1);
            });
    }

    [Fact]
    public void A_selected_box_distinguishes_layout_from_clipping_and_bounds_the_ancestor_path()
    {
        Node target = default;
        new TestScenario("resize") { IncludeAccessibility = true }
            .WatchNode("field", () => target, 1, () => 42)
            .WatchNode("missing", () => default)
            .Step("narrow", w => w.Resize(new Size(160, 100)))
            .Run(() => new TestWindow(() => Div().SizeFull().Child(Div().WFull().H(44).OverflowHidden().FlexCol()
                .Child(target = Div().W(220).H(32).FlexNone().Label(Secret)))), json =>
            {
                using var doc = JsonDocument.Parse(json);
                var nodes = doc.RootElement.GetProperty("steps")[0].GetProperty("nodes");
                var box = nodes[0].GetProperty("path")[0];
                box.GetProperty("box").GetProperty("width").GetSingle().Should().Be(220);
                box.GetProperty("clip").GetProperty("width").GetSingle().Should().Be(160);
                box.GetProperty("width").GetProperty("kind").GetString().Should().Be("Px");
                nodes[0].GetProperty("path")[1].GetProperty("clipsContent").GetBoolean().Should().BeTrue();
                nodes[0].GetProperty("moreAncestors").GetBoolean().Should().BeTrue();
                nodes[0].GetProperty("itemKey").GetInt32().Should().Be(42);
                nodes[1].GetProperty("path").GetArrayLength().Should().Be(0);
                json.Should().NotContain(Secret);
            });
    }

    [Fact]
    public void Allocation_counts_exclude_inspection_and_surviving_records_are_compared_after_disposal()
    {
        Node target = default;
        var scenario = new TestScenario("bytes").WatchNode("button", () => target, 0)
            .Step("warm", w => w.Draw())
            .Step("idle", _ => { })
            .Step("allocate", _ => GC.KeepAlive(new byte[512]));
        scenario.Run(() => new TestWindow(() => target = Div().SizeFull()), json =>
        {
            using var doc = JsonDocument.Parse(json);
            var steps = doc.RootElement.GetProperty("steps");
            steps[1].GetProperty("allocatedBytes").GetInt64().Should().Be(0);
            steps[2].GetProperty("allocatedBytes").GetInt64().Should().BeGreaterThanOrEqualTo(512);
            doc.RootElement.GetProperty("afterClose").GetProperty("nodes").GetInt32()
                .Should().Be(doc.RootElement.GetProperty("beforeOpen").GetProperty("nodes").GetInt32());
        });
    }

    [Fact]
    public void Inspection_failures_do_not_replace_an_action_failure()
    {
        var scenario = new TestScenario("fail")
            .WatchNode("broken", () => throw new InvalidOperationException("Iodine: " + Secret))
            .Step("assert", _ => throw new ArgumentException("Iodine: First."));
        string json = "";
        FluentActions.Invoking(() => scenario.Run(Open, value => json = value))
            .Should().ThrowExactly<ArgumentException>();
        json.Should().Contain("\"observationFailed\":true").And.NotContain(Secret);
    }

    [Fact]
    public void Drawing_another_window_does_not_publish_stale_frame_statistics()
    {
        new TestScenario("two-windows") { IncludeFrames = true }
            .Step("open-second", _ =>
            {
                using var second = Open();
                second.Window.InvalidatePaint();
                second.Draw();
            })
            .Run(Open, json =>
            {
                using var doc = JsonDocument.Parse(json);
                var step = doc.RootElement.GetProperty("steps")[0];
                step.GetProperty("attempts").GetInt32().Should().BeGreaterThan(0);
                step.GetProperty("drawn").GetInt32().Should().Be(0);
                step.GetProperty("frames").GetArrayLength().Should().Be(0);
                step.GetProperty("frame").ValueKind.Should().Be(JsonValueKind.Null);
            });
    }

    [Fact]
    public void A_report_attributes_repaint_to_the_window_and_counts_overwritten_attempts_per_step()
    {
        Node root = default;
        new TestScenario("repaint") { IncludeFrames = true }
            .WatchNode("root", () => root)
            .Step("skip", w =>
            {
                for (int i = 0; i < 20; i++) { w.Draw(); }
            })
            .Step("repaint", w =>
            {
                w.Window.Root.InvalidatePaint();
                w.Draw();
            })
            .Step("no-op", _ => { })
            .Run(() => new TestWindow(() => root = Div().SizeFull()), json =>
            {
                using var doc = JsonDocument.Parse(json);
                var steps = doc.RootElement.GetProperty("steps");
                steps[0].GetProperty("frames").GetArrayLength().Should().Be(16);
                steps[0].GetProperty("droppedFrames").GetInt32().Should().Be(4);
                steps[0].GetProperty("frames")[0].GetProperty("sequence").GetInt32().Should().Be(5);
                var paint = steps[1].GetProperty("frames")[0];
                paint.GetProperty("outcome").GetString().Should().Be("Repainted");
                paint.GetProperty("sources")[0].GetProperty("node").GetRawText().Should().Be(
                    steps[1].GetProperty("nodes")[0].GetProperty("path")[0].GetProperty("handle").GetRawText());
                steps[1].GetProperty("droppedFrames").GetInt32().Should().Be(0);
                steps[2].GetProperty("frames").GetArrayLength().Should().Be(0);
            });
    }
}
