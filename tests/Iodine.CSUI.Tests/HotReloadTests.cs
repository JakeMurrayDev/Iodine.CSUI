using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Hot reload: once new code is in, each window builds its tree again from its root function. These call the rebuild
/// for the test's own thread: the runtime's handler posts to every UI thread, which here would reach other tests.
/// </summary>
public class HotReloadTests
{
    sealed record Bump;

    [Fact]
    public void The_runtime_finds_the_handler_where_it_looks()
    {
        // The runtime reads this attribute off each loaded assembly after an update, and calls the handler's static
        // UpdateApplication(Type[]?), public or not.
        var named = typeof(UI).Assembly.GetCustomAttributes(typeof(System.Reflection.Metadata.MetadataUpdateHandlerAttribute), false)
            .Cast<System.Reflection.Metadata.MetadataUpdateHandlerAttribute>().Select(a => a.HandlerType);
        var handler = named.Should().ContainSingle().Which;
        handler.Should().Be(typeof(HotReload));
        var update = handler.GetMethod("UpdateApplication", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            [typeof(Type[])]);
        update.Should().NotBeNull();
    }

    [Fact]
    public void A_rebuild_runs_the_root_function_again_keeping_the_apps_signals_and_freeing_the_old_tree() => TestWindow.Run(() =>
    {
        var count = Signal(3);                     // the app's model: outside the root function
        string label = "Count";                    // what "the code" says; changed below as an edit would
        int builds = 0, bumps = 0;
        Signal<int> local = null!;
        using var w = new TestWindow(() =>
        {
            builds++;
            local = Signal(0);                     // made inside: starts again
            Keymap.Default.Bind("secondary-b", new Bump());
            return Div().SizeFull().KeyContext("Page").OnAction<Bump>(_ => bumps++).Children(
                Text(() => $"{label} {count.Value}"),
                Div().W(80).H(30).OnClick(_ => { count.Value++; local.Value++; }).Child(Text("Add")));
        });
        int bindings = Keymap.Default.Bindings.Count;
        w.Click(w.Get(Role.Button, "Add"));
        local.Peek().Should().Be(1);
        w.Tab();
        w.Window.Focused.IsAlive.Should().BeTrue();
        var nodes = UI.LiveCounts.Nodes;
        var graph = Reactive.LiveCounts;
        w.Tree.All.Should().Contain(n => n.Name == "Count 4");

        HotReload.Reaches(UiStore.Current, Dispatcher.Current).Should().BeTrue();
        label = "Total";
        HotReload.PostRebuild(UiStore.Current, Dispatcher.Current);
        builds.Should().Be(1);                   // not yet: it runs on the window's thread, at the next pass
        w.Dispatcher.RunDue();
        w.Draw();
        builds.Should().Be(2);
        w.Tree.All.Should().Contain(n => n.Name == "Total 4");   // the app's signal kept its value
        local.Peek().Should().Be(0);                            // the root's own started again
        w.Window.Focused.IsAlive.Should().BeFalse();
        UI.LiveCounts.Nodes.Should().Be(nodes);                 // the old tree freed, the new one as big
        Reactive.LiveCounts.Should().Be(graph);
        Keymap.Default.Bindings.Count.Should().Be(bindings);    // the root's key binding made again, not twice
        w.Window.AccessMissed().Should().BeEmpty();

        w.Click(w.Get(Role.Button, "Add"));
        w.Tree.All.Should().Contain(n => n.Name == "Total 5");
        w.Tab().Key("secondary-b");
        bumps.Should().Be(1);                                   // the action reaches the new tree's handler once
    });

    [Fact]
    public void A_key_binding_made_in_a_component_goes_with_it_and_one_made_outside_stays() => TestWindow.Run(() =>
    {
        var keymap = new Keymap().Bind("secondary-o", new Bump());
        var shown = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Show(() => shown.Value, () =>
        {
            keymap.Bind("secondary-p", new Bump());
            return Text("Panel");
        })));
        keymap.Bindings.Count.Should().Be(2);
        shown.Value = false;
        w.Draw();
        keymap.Bindings.Should().ContainSingle();
        shown.Value = true;
        w.Draw();
        keymap.Bindings.Count.Should().Be(2);
        w.Dispose();
        keymap.Bindings.Should().ContainSingle();
    });
}
