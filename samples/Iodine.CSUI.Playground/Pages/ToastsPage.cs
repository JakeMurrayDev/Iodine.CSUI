using Iodine.CSUI;
using Iodine.Headless.CSUI;

using Parts = Iodine.Headless.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ToastsPage
{
    public static Node Build(PlaygroundApp app)
    {
        var toasts = Parts.Toast.Manager!;
        var title = Signal("Saved");
        var description = Signal("Your changes are in the cloud.");
        var type = Signal("success");
        var timeout = Signal(5.0);
        var high = Signal(false);
        var withAction = Signal(true);
        var latency = Signal(1500.0);
        var fail = Signal(false);
        string? last = null;
        int count = 0;

        ToastOptions Options(int n = 0) => new()
        {
            Title = title.Peek().Length == 0 ? null : n == 0 ? title.Peek() : $"{title.Peek()} {n}",
            Description = description.Peek().Length == 0 ? null : description.Peek(),
            Type = type.Peek(),
            Timeout = timeout.Peek() == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(timeout.Peek()),
            Priority = high.Peek() ? ToastPriority.High : ToastPriority.Low,
            Action = withAction.Peek() ? new ToastAction("Undo", () => toasts.Add(new ToastOptions { Title = "Undone", Type = "info" })) : null,
        };

        async void Promise()
        {
            int n = ++count;
            try
            {
                string file = await toasts.Promise(Export(n, (int)latency.Peek(), fail.Peek()), new ToastPromiseOptions<string>
                {
                    Loading = new ToastOptions { Title = "Exporting…", Description = $"Board {n}", Type = "loading" },
                    Success = path => new ToastOptions { Title = "Exported", Description = path, Type = "success" },
                    Error = e => new ToastOptions { Title = "Export failed", Description = e.Message, Type = "error" },
                });
                _ = file;
            }
            catch (InvalidOperationException) { }
        }

        return Kit.Page("Toasts",
            "Short messages that stack in the corner and close by themselves. Their time waits while the pointer is " +
            "on the stack, while focus from the keyboard is in it, and while the window isn't active. F6 takes focus " +
            "to the stack; Tab walks it; Escape closes the toast focus is in. Swipe one down or right to close it.",
            Kit.Section("Make a toast", null,
                Kit.Split(
                    Div().FlexCol().Gap(10).Children(
                        Kit.Labelled("Title", Kit.Field(TextField(title)).W(320)),
                        Kit.Labelled("Description", Kit.Field(TextField(description)).W(420)),
                        Kit.Labelled("Type", Kit.Segmented(type, ("info", "Info"), ("success", "Success"), ("warning", "Warning"), ("error", "Error"))),
                        Kit.Row(
                            Kit.Primary("Add", () => last = toasts.Add(Options())),
                            Kit.Button("Add five", () => { for (int i = 1; i <= 5; i++) { last = toasts.Add(Options(i)); } }),
                            Kit.Button("Update the last", () =>
                            {
                                if (last != null)
                                {
                                    toasts.Update(last, new ToastOptions { Description = $"Updated at {DateTime.Now:HH:mm:ss}" });
                                }
                            }),
                            Kit.Button("Close the last", () => { if (last != null) { toasts.Close(last); } }),
                            Kit.Button("Close all", () => toasts.Close()))),
                    Kit.Column(
                        Kit.Slider("Timeout (s; 0 stays)", timeout, 0, 15),
                        Kit.Switch("High priority (interrupts)", high),
                        Kit.Switch("With an Undo action", withAction)))),
            Kit.Section("For a task",
                "A toast that shows while a task runs, then its result or its error, in place.",
                Kit.Split(
                    Kit.Row(Kit.Primary("Export", Promise)),
                    Kit.Column(Kit.Slider("Takes (ms)", latency, 200, 6000, 100), Kit.Switch("Fails", fail)))),
            Kit.Section("The stack now", "Three show at a time; older ones wait behind, inert, until there is room.",
                Kit.Note("No toasts. Add some above.").Hidden(() => toasts.List.Count > 0),
                Div().FlexCol().Gap(4).For<Toast>(() => toasts.List, t =>
                    Text(() => $"{t.Index}. {t.Title ?? "(no title)"} · {t.Type} · {t.Status}{(t.Limited ? " · waiting" : "")}{(t.Behind ? " · behind" : "")}")
                        .TextSm().FontMono())));
    }

    static async Task<string> Export(int n, int ms, bool fail)
    {
        await Task.Delay(ms);
        if (fail)
        {
            throw new InvalidOperationException("The disk was full (pretend).");
        }

        return $"Board {n}.txt is in Documents";
    }
}
