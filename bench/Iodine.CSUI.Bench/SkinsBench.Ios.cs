using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

static partial class SkinsBench
{
    /// <summary>The iPhone skin's controls, each doing what the Mac one and the headless one under it do in the rows before.</summary>
    static void Phone(AddRow add)
    {
        static Node Root(Func<Node> build) => Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Gap(8).P(8).Child(build()));

        TestWindow.Run(() =>
        {
            const int Count = 20;
            var shown = Signal(true);
            using var w = new TestWindow(() => Root(() => Div().Show(() => shown.Value, () =>
            {
                var row = Div().FlexRow().FlexWrap().Gap(8);
                for (int i = 0; i < Count; i++)
                {
                    row.Child(Ios.Button("Button", IosButtonStyle.Filled));
                }

                return row;
            })));
            Action rebuild = () => { shown.Value = false; w.Draw(); shown.Value = true; w.Draw(); };
            add($"build and remove {Count} iPhone buttons (two frames)", Micro.Time(rebuild, 200, warmup: 20),
                "each: a node, its title, its theme and text size bindings, state styles", budget: 60_000);
        });

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Root(static () => Ios.Button("Save", IosButtonStyle.Filled)));
            var save = w.Get(Iodine.CSUI.Role.Button, "Save");
            add("an iPhone button pressed and let go (two frames)", Micro.Time(() => { w.Press(save); w.Release(); }, 4000), "fill and title restyled, twice");
        });
    }
}
