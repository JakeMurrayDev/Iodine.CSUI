using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

/// <summary>Saves what each situation draws, in three treatments of one set of components, to look at.</summary>
public static class Shots
{
    static readonly Tokens[] Looks = [Tokens.Desk, Tokens.DeskNight, Tokens.Deck];

    public static int Save(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var look in Looks)
        {
            foreach (float scale in look == Tokens.Deck ? [2f] : new[] { 1f, 1.25f, 2f })
            {
                Shot(folder, look, "controls", scale, 560, 330, Controls, null);
            }

            foreach (float width in new[] { 320f, 560f })
            {
                var space = new Workspace();
                space.InspectorWidth.Value = width;
                Shot(folder, look, "workspace-" + width, 2, 980, 460, space.Build, null);
            }

            string dir = Kit.Folder();
            string[] files = [.. new (byte, byte, byte)[] { (208, 92, 60), (70, 130, 90), (80, 90, 170) }.Select((c, i) =>
            {
                string path = Path.Combine(dir, i + ".bmp");
                File.WriteAllBytes(path, Kit.Bmp(64, c.Item1, c.Item2, c.Item3));
                return path;
            })];
            foreach (bool grid in new[] { false, true })
            {
                var people = new People { Items = Signal<IReadOnlyList<Berth>>([.. Enumerable.Range(0, 60).Select(i => new Berth(i, "Keeper " + i, "Dock " + i % 4, i % 2 == 0 ? files[i / 2 % 3] : null))]) };
                people.AsGrid.Value = grid;
                ChangeDetails d = default;
                people.Selection.Replace(2, ref d);
                Shot(folder, look, grid ? "people-grid" : "people-list", 2, 620, 400, people.Build, w => Kit.Until(static () => false, () => w.Draw(), 60));
            }

            var booking = new Booking();
            Shot(folder, look, "booking", 2, 420, 460, booking.Build, w =>
            {
                _ = booking.Form.SubmitAsync();
                w.Draw();
                Kit.Until(static () => false, () => w.Draw(), 30);
                booking.Open.Value = true;
                Kit.Until(static () => false, () => w.Draw(), 60);
            });
            var tilted = new Booking { Around = Transform.Scale(1.2f) };
            Shot(folder, look, "booking-scaled", 2, 480, 520, tilted.Build, w =>
            {
                tilted.Open.Value = true;
                Kit.Until(static () => false, () => w.Draw(), 60);
            });
        }

        Console.WriteLine(Path.GetFullPath(folder));
        return 0;
    }

    static Node Controls() => Div().SizeFull().FlexCol().Bg(static t => t.Background).Set(static t => t.Unit, static (n, u) => n.P(u * 4).Gap(u * 3)).Children(
        Div().Flex().ItemsCenter().Set(static t => t.Unit, static (n, u) => n.Gap(u * 2)).Children(
            Recipes.Button("Moor", static () => { }, Tone.Brand), Recipes.Button("Inspect", static () => { }), Recipes.Button("Evict", static () => { }, Tone.Danger),
            Recipes.Button("Small", static () => { }, Tone.Danger, Scale.Small), Recipes.Button("Closed", static () => { }, Tone.Brand, disabled: static () => true)),
        Div().Flex().Set(static t => t.Unit, static (n, u) => n.Gap(u * 3)).Children(new WindPad().Build(),
            Div().PanelBox().Flex1().Children(Text("Tide table").Heading(), Text("High water 06:12, falling").Body(), Text("Updated two minutes ago").Soft())));

    static void Shot(string folder, Tokens look, string name, float scale, float width, float height, Func<Node> app, Action<SignalWindow>? act) =>
        Kit.Gpu(app, (window, host) =>
        {
            act?.Invoke(window);
            window.Draw();
            string at = scale == 2 ? "" : "@" + scale;
            host.SavePng(Path.Combine(folder, $"{name}-{look.Name.Replace(' ', '-').ToLowerInvariant()}{at}.png"));
            return true;
        }, width, height, scale, () => look);
}
