# Time: timers, animation and async work

**The dispatcher.** Each UI thread has a `Dispatcher` (`Dispatcher.Current`). It holds that thread's timers, the work other threads post to it, and the time animations read. The platform loop runs what is due on every pass and sleeps until the next timer, so a timer costs nothing until it fires.
- **Timers.** `UI.After(delay, action)` and `UI.Every(period, action)` return a `TimerHandle`, and are cancelled when the owner they were made in is disposed: a component's timers end with it. The owner lets go of a timer once it has run for the last time or is cancelled, so one that lives as long as its window keeps none of the timers it is done with. An exception in one goes to the error boundary around where it was made. A repeating timer keeps its phase. One that falls behind, through a long frame or a sleeping laptop, runs once and then on its next tick in step, not once for every tick it missed.
- **Tickers.** `UI.Ticker(action)` is a timer made once and started, stopped and started again as often as needed: `Start(delay, period)`, `Stop()`, `IsRunning`. Starting it again moves its next tick rather than adding one, and allocates nothing, where `UI.After` makes a handle per call. It ticks under the owner it was made in, so an exception goes to the boundary around it, and it stops for good with that owner. A held stepper button is one: started on each press, stopped on each release.
- **Posting.** `dispatcher.Post(action)` and `InvokeAsync(fn)` are safe from any thread and wake the loop. Work posted, and timers made, while due work runs wait for the next pass, so a callback that schedules itself cannot keep the loop in one pass. An exception from posted work or a timer that no boundary takes goes to `Diagnostics.UnhandledError`, then on out of the pass if no handler takes it.
- **Shutting down.** `dispatcher.Shutdown()` says the thread will run no more passes: work still waiting is dropped, an `InvokeAsync` still waiting is cancelled, and later posts are ignored. A test window calls it when its thread ends. A dispatcher whose thread has ended cancels an `InvokeAsync` without it, so a task awaiting a closed UI ends instead of waiting for ever.
- **Await.** The platform thread's `SynchronizationContext` is its dispatcher's, so code after an `await` in an event handler runs back on the UI thread.
- **Batching.** A timer or a posted action that sets several signals runs their effects once, as an event handler does.
- **Tests run on manual time.** `UseManualTime()` stops the clock and `AdvanceTime(span)` moves it on, running each timer at the time it falls due, so timer and animation tests run the same way every time.
- **Bookkeeping.** Timers are records in reused slots, ordered by a heap. Cancelling one leaves its heap entry to be skipped. A timer cancelled and made again on every keystroke, as the caret's blink is, would pile entries up, so the heap is rebuilt from the live timers once stale entries pass 32 and outnumber them.

**Animated values.** An `Animated<T>` is a value that moves to a new target over time instead of jumping. Reading `.Value` in a binding subscribes to it like a signal, so the binding follows each frame of the motion.
- **Curves.** `AnimateTo(target, duration, easing)` moves along an `Easing` curve. Most are a CSS `cubic-bezier`: `Linear`, `Ease`, `EaseIn`, `EaseOut`, `EaseInOut`, or your own, overshoot included. `Easing.Steps(count, position)` is CSS's `steps()`: the value holds for equal shares of the time and jumps between them, at the end of each share (`JumpEnd`, the default), at the start, at both or at neither, with `StepStart` and `StepEnd` for one step. It is a field of the same record struct, not a second type, so an easing still compares and stores without boxing.
- **Springs.** `SpringTo(target, spring)` moves like a spring, with presets (`Default`, `Gentle`, `Wobbly`, `Stiff`) or your own stiffness, damping and mass. It integrates in steps of at most 1/240 s and moves at most 1/15 s after a stall, so it never leaps.
- **Following a target.** `UI.Tween(() => …, duration)` and `UI.Spring(() => …)` make a value that follows a computation: when what the computation reads changes, the value moves to the new result. Make it once where the component is built, then read it in bindings: `var bg = Tween(() => hovered.Value ? hot : cold, 120 ms); … .Bg(() => bg.Value)`.
- **Retargeting.** A new target mid-motion starts from where the value is. A curve starts over from there, and a spring keeps its speed.
- **Types.** It animates `float`, `double`, `Point`, `Size`, `Bounds` and `Rgba`, as up to four floats, with no boxing. Colours move with premultiplied alpha, so a fade in from transparent stays the colour it fades to and does not pass through grey.
- **Per-frame callbacks.** `UI.EveryFrame(dt => …)` runs at the start of every frame until disposed or until its owner is. An exception in one goes to the error boundary around where it was made.

**What nobody sees.** A hidden node, or one in something hidden, asks for no repaint: moving, fading or recolouring it draws no frame, and showing it lays it out and paints it as it was last set. A change to its text or size still does, since layout looks at the whole tree.
- **Resting.** Drawing nothing isn't sleeping: a callback or a timer that goes on still wakes the thread. `node.IsShowing()` says, as a signal, whether any of a node shows, so what moves it can stop while it is hidden, scrolled away or out of the window: `Effect(() => { if (dial.IsShowing()) { frames.Resume(); } else { frames.Pause(); } })`. A binding on it runs only when the answer changes, not each time the node moves.
- **The skins' own.** The Mac and Linux skins' spinners, the Windows skin's progress ring and all three progress bars' sweeps rest this way, so one that is hidden leaves its window asleep. Before, a hidden spinner drew 8 frames a second and a hidden sweep every frame.

**Tasks.** `UI.Spawn(async ctx => …)` and `window.Spawn(…)` run asynchronous work on the UI thread, with `ctx.Background(…)` for the parts that belong on another. A task is cancelled when its owner goes.
- **What an owner keeps.** Only tasks under way. A finished one is let go of, unless background work it started and didn't wait for still runs: that is cancelled with the owner too, as is a task it spawned with `ctx.Spawn`.
- **Progress.** `ctx.Progress<T>(told)` gives an `IProgress<T>` that background work reports to from any thread, and runs `told` on the UI thread with the newest value, at most once a pass. Posting each report instead fills the queue: a log read at a million lines a second would post a million actions. It is .NET's interface, so the code that reports needs no reference to the framework.
  - *The last value is always told*, and those it overtook are dropped. Values aren't compared, since a default comparer can box, so an equal one is told again.
  - *Nothing is told after the end:* not once the task is cancelled, its load overtaken or its owner gone, even for a value already on its way.
  - *It runs as a timer's action does*, inside the owner and with nothing tracked. An error goes to the boundary, and the work goes on.
  - *No value is torn or boxed.* There are three places for one: the reporting threads write to one, the UI thread reads another, and each swaps its own with the newest in one step. The threads that report share a lock. The UI thread never takes it, as it would then wait for a thread of low priority that isn't running.
  - *The last report can come after the code that follows the `await`,* where the work was over before it was awaited. What counts belongs in the work's result.
  - *It costs* 240 bytes to make for an `int`, and nothing for a report or for telling one. `System.Progress<T>` makes 56 bytes for each report, and tells every one.

**Frames.** A window moves every running animation at the start of `Draw`, in one batch, then draws if anything changed. While any still moves, it asks the host for another frame; once all stop, it goes back to drawing only on change, and the loop sleeps. A colour animation reaches the screen through the restyle path: each frame rewrites the quads whose colour moved, with nothing walked, laid out or sorted. The form example's button eases to its hover colour this way.

**Less motion.** Where the person asks for less motion, `Preferences.ReduceMotion` is true, and the framework's own motion obeys it: a transition of a transform, a size, a spacing or a border's width jumps to its value, while colours, opacity, corners and shadows still fade, and a scroll that would glide (a wheel notch, a key, a press on a scrollbar's track, `ScrollIntoView(animate: true)`) lands on the next frame. The skins' sweeping progress bars fade in and out in place, and so do the Windows skin's progress ring and the Linux skin's spinner. See [What the person asks for](services.md#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes).
- **What stays.** A view follows a finger and coasts after it, and a trackpad's elastic end springs back: the person's own hand moves them. The Mac skin's spinner turns, since it says that work goes on.
- **What is the app's.** `Animated<T>`, `Tween`, `Spring` and `EveryFrame` go on as before. The framework can't know whether a value is a moving panel or a meter, so the app reads the setting where it starts the motion.

**Resources.** `UI.Resource(() => source, (source, ct) => fetchAsync(…))` loads data asynchronously as signals: `Value`, `Latest`, `Loading`, `Error` and `State` (`Unresolved`, `Pending`, `Ready`, `Refreshing`, `Errored`).
- **Reloading.** It loads when made and again whenever the source changes. A `null` source waits.
- **Overtaken loads.** A newer load cancels the one under way through its token, and a load that was overtaken never lands, even if it finishes. A load whose own task is cancelled, by a timeout of its own say, is an error (a `TaskCanceledException`), not a load with no value.
- **Threads.** The result is applied on the UI thread, whatever thread the task finished on.
- **While reloading,** the last value stays. `Refetch()` loads again, and `Mutate(value)` sets the value by hand, for an optimistic update.
- **With a context.** `Resource(() => source, (source, ctx) => …)` gives the load what a spawned task has: `ctx.Background`, `ctx.Delay`, `ctx.Progress` and the token. These go by a test's clock and scheduler, which `Task.Run` and `Task.Delay` don't, so a test of a load waits for nothing real.
  - It is an overload, with a lower priority (`OverloadResolutionPriority`), so a lambda that would compile with either, as `(s, _) => …`, is still given the token. In one that uses the context, a mistake can be reported twice, the second time as something a `CancellationToken` doesn't have. Another name would have avoided that, at the price of two names for one thing.
  - The first value a caller may give is a parameter of overloads of their own now: an optional one isn't allowed beside overloads with more parameters. Code compiles as before, but has to be compiled again.
- **Once the source has rested.** `Resource(() => source, delay, (source, ctx) => …)` loads when the source has gone `delay` without another change, so a held arrow key loads the row it stops at.
  - The wait is part of the load. From the change on, the load before is cancelled and `Loading` is true, so nothing shows the old row's data as the new one's.
  - The load as the resource is made doesn't wait, nor does `Refetch()`, which loads the newest source at once. `Mutate(value)` and a source that becomes `null` end the wait with no load.
  - A change overtaken while it waits moves one timer and allocates nothing. Waiting inside the load works too, but starts a load each time only to cancel it: 1,752 bytes for each with `ctx.Delay`, and 1,672 with a token and `Task.Delay`. That is why the delay is the resource's.
- **Ownership.** Disposing the owner cancels it. What a load with a context makes, such as a timer, goes when the source next changes.
- **Errors.** `Value` read after a load has failed throws that load's exception, so a binding that shows the value goes to the nearest error boundary, as if it had thrown itself. `Error` and `State` never throw, for code that handles the failure where it is, and `Latest` is the last value loaded, whatever the state.
- **Loading boundaries.** `Value` read while `Pending` holds up the nearest `.Suspense(…)` boundary, which shows its fallback until the load is over (see [Loading boundaries](services.md#framework-services-context-error-and-loading-boundaries-state-styles-transitions-focus-rings-actions-drag-and-drop-themes)).

**What it costs**, measured by `bench timing` on one thread after warm-up (Apple M5 Pro, .NET 10). Animation rows advance a 60 Hz frame of manual time per operation:

| operation | median µs | allocated |
|---|---:|---:|
| schedule and cancel a timer | 0.011 | 0 B |
| run 10,000 repeating timers, all due (per timer) | 0.030 | 0 B |
| post from another thread and run here (per post, 10,000 at a time) | 0.007 | 0 B |
| evaluate an easing curve (CSS ease) | 0.006 | 0 B |
| tick 1,000 values moving along a curve (per value) | 0.010 | 0 B |
| tick 1,000 springs (per value, a 60 Hz frame in 1/240 s steps) | 0.013 | 0 B |
| frame: 100 row backgrounds moving (restyle, no layout) | 4.7 | 0 B |
| frame: 100 row widths springing (layout and repaint) | 14.5 | 0 B |
