using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Timing;

static class Timers
{
    static Node Clock()
    {
        #region every
        var now = Signal(DateTime.Now);
        // Ends when this component's owner does.
        Every(TimeSpan.FromSeconds(1), () => now.Value = DateTime.Now);
        return Text(t => t.Append(now.Value, "HH:mm:ss"));
        #endregion
    }

    static Node Toast(Signal<string?> message)
    {
        #region after
        Effect(() =>
        {
            if (message.Value is null)
            {
                return;
            }
            // Owned by the effect: a newer message cancels this timer before starting its own.
            After(TimeSpan.FromSeconds(3), () => message.Value = null);
        });

        return Div().Px(12).Py(8).Rounded(8).Bg(t => t.SurfaceRaised)
            .Hidden(() => message.Value is null)
            .Child(Text(() => message.Value ?? ""));
        #endregion
    }

    static void Save() { }

    static void Handles()
    {
        #region timer-handle
        TimerHandle autosave = Every(TimeSpan.FromSeconds(30), Save);
        // …
        if (autosave.IsActive)
        {
            autosave.Cancel();   // cancelling twice, or a stale copy, does nothing
        }
        #endregion
    }

    static void Posting(Signal<string> status)
    {
        #region post
        var ui = Dispatcher.Current;                     // read on the UI thread: its dispatcher

        _ = Task.Run(() =>
        {
            string result = Compute();                   // on a thread-pool thread
            ui.Post(() => status.Value = result);        // runs on the UI thread, and wakes its loop
        });
        #endregion
    }

    static Node Await(Signal<string> status, HttpClient http)
    {
        #region await
        return Text("Check status").OnClick(async _ =>
        {
            status.Value = "Checking…";
            string page = await http.GetStringAsync("https://example.com/status");
            status.Value = page.Trim();                  // back on the UI thread after the await
        });
        #endregion
    }

    static string Compute() => "done";
}

static class Animation
{
    static void Values()
    {
        #region animated
        var x = Animated(0f);
        // Along a curve:
        x.AnimateTo(240, TimeSpan.FromMilliseconds(300), Easing.EaseOut);
        // Or as a spring, from wherever it is now:
        x.SpringTo(0, SpringOptions.Wobbly);
        // Or jump there, stopping any motion:
        x.Set(120);
        #endregion
    }

    static Node Bound()
    {
        #region animated-bind
        var x = Animated(0f);
        return Div().Size(40).RoundedFull().Bg(t => t.Accent)
            .Transform(() => Transform.Translate(x.Value, 0))         // follows every frame of the motion
            .OnClick(_ => x.SpringTo(x.Target == 0 ? 200 : 0));
        #endregion
    }

    #region tween
    static Node Button(string label, Action click)
    {
        var hovered = Signal(false);
        var bg = Tween(
            () => hovered.Value ? Rgba.Hex(0x363B47) : Rgba.Hex(0x2A2E37),
            TimeSpan.FromMilliseconds(120));

        return Div().H(30).Px(12).Flex().ItemsCenter().Rounded(6)
            .Bg(() => bg.Value)                     // each frame of the fade restyles one quad
            .OnHover(h => hovered.Value = h)
            .OnClick(_ => click())
            .Child(Text(label));
    }
    #endregion

    public static Node Use() => Button("Save", () => { });

    static Node Panel(Signal<bool> open)
    {
        #region spring
        var width = Spring(() => open.Value ? 320f : 48f, SpringOptions.Stiff);
        return Div().HFull().OverflowHidden().Bg(t => t.Surface)
            .Bind(() => width.Value, static (n, w) => n.StyleRef.Width = w);   // lays out again each frame
        #endregion
    }

    static void Curves()
    {
        #region easing
        var overshoot = new Easing(0.34f, 1.56f, 0.64f, 1);   // CSS cubic-bezier(0.34, 1.56, 0.64, 1)
        var scale = Animated(1f);
        scale.AnimateTo(1.2f, TimeSpan.FromMilliseconds(250), overshoot);
        #endregion
    }

    static void Steps()
    {
        #region steps
        var frame = Animated(0f);
        frame.AnimateTo(8, TimeSpan.FromMilliseconds(800), Easing.Steps(8));   // 8 frames, 100 ms each
        var tick = Easing.Steps(4, StepPosition.JumpStart);                     // steps(4, jump-start)
        #endregion
    }

    static Node TransitionButton(string label)
    {
        #region transition
        return Div().P(8).Rounded(6).Bg(t => t.Surface).Child(Text(label))
            .Hover(s => s.Bg(t => t.SurfaceRaised).P(10))
            .Active(s => s.Bg(t => t.Border))
            .Transition(StyleProps.Colors, 120)                                   // ms, on CSS's ease
            .Transition(StyleProps.Padding, TimeSpan.FromMilliseconds(200), Easing.EaseOut,
                delay: TimeSpan.FromMilliseconds(50));                            // grows after a pause
        #endregion
    }

    static Node Spinner()
    {
        #region every-frame
        var angle = Signal(0f);
        // Runs at the start of every frame, until its owner goes.
        EveryFrame(dt => angle.Value = (angle.Peek() + (float)dt.TotalSeconds * 360) % 360);
        return Div().Size(24).Border(3).RoundedFull().BorderColor(t => t.Accent)
            .Transform(() => Transform.Rotate(angle.Value));
        #endregion
    }
}

static class Resources
{
    #region resource-model
    public sealed record User(string Id, string Name);
    #endregion

    static async Task<User> LoadUser(string id, CancellationToken cancel)
    {
        await Task.Delay(100, cancel);
        return new User(id, "Ada");
    }

    static Node Profile(Signal<string?> userId)
    {
        #region resource
        var user = Resource(() => userId.Value, (id, cancel) => LoadUser(id, cancel));

        return Div().Gap(4).Children(
            Text(() => user.State switch
            {
                ResourceState.Unresolved => "No one selected",
                ResourceState.Pending => "Loading…",
                ResourceState.Errored => "Could not load: " + user.Error!.Message,
                _ => user.Value!.Name,   // Ready, or Refreshing with the last value
            }),
            Text("Reload").OnClick(_ => user.Refetch()));
        #endregion
    }

    static Node ProfilePane(Signal<string?> userId)
    {
        #region suspense
        var user = Resource(() => userId.Value, (id, cancel) => LoadUser(id, cancel));

        return Div().ErrorBoundary(
            () => Div().Suspense(
                () => Div().Gap(4).Children(
                    Text(() => user.Value?.Name ?? "No one selected"),   // holds up the boundary
                    Text(() => user.State == ResourceState.Refreshing ? "Updating…" : "")),
                () => Spinner()),
            (error, retry) => Text("Could not load: " + error.Message).OnClick(_ => retry()));
        #endregion
    }

    static Node Spinner() => Text("Loading…");

    static void Optimistic(Resource<User> user)
    {
        #region resource-mutate
        user.Mutate(user.Value! with { Name = "Ada Lovelace" });   // show it now; the next load replaces it
        #endregion
    }
}
