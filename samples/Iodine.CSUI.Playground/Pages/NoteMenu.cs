using Iodine.CSUI;

namespace Iodine.CSUI.Playground;

/// <summary>The menu of a note: the same items for the Mac's, Windows' and Linux's drawn menus as the system's own would take.</summary>
static class NoteMenu
{
    internal static NativeMenu Of(Signal<bool> pinned, Signal<string> said) => new("Note",
        NativeMenuItem.For("Switch Theme", new CycleTheme()),
        NativeMenuItem.For("Find a Page…", new OpenPalette()),
        NativeMenuItem.Separator(),
        NativeMenuItem.Run("Pinned", () => pinned.Value = !pinned.Value).Checked(() => pinned.Value),
        NativeMenuItem.Of("Go to", static () => new NativeMenu("",
            [.. PlaygroundApp.Pages.Take(4).Select(static (page, i) => NativeMenuItem.For(page.Title, new GoToPage(i + 1)))])),
        NativeMenuItem.Separator(),
        NativeMenuItem.Run("Delete", () => said.Value = "Note › delete").Destructive());
}
