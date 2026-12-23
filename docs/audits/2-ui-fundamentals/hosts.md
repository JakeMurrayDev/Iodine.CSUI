# Host independence

[Audit 2](README.md) · [Authoring](authoring.md) · [Capabilities](capabilities.md) · [Measurements](measurements.md) · **Hosts** · [Visual suite](visual-suite.md)

**How each claim was checked.** *Run*: on this Mac. *CI*: a hosted runner passed it. *Source*: read, never run. *Upstream*: the dependency's own page. No simulator, emulator or device was used.

## What an app's code assumes

The styling, layout, behaviour and headless APIs assume no file, window, GPU, mouse or worker. Harbor has no platform call in it. The assumptions that do leak are few:

| Public API | Assumes | Smallest change | Cost of waiting |
|---|---|---|---|
| `Avatar.Image(path)`, `UI.Image(path)`, `ImageData.LoadAsync(path)` | A file that `System.IO` can open, and a worker to decode on | An overload that takes an image, or a function that loads one. `Decode(bytes)` already works anywhere | **None**: it adds |
| `IRenderHost` | Nothing, but nobody else can implement it: `Present` is internal | Leave it | **None**: with no outside implementation, changing it breaks nobody |
| `HeadlessHost` | A fixed size for life | A way to resize it | None: it adds |
| `FlexRow` | Rows run left to right whatever the reading direction | Decide whether direction mirrors rows ([they do, since](README.md#decided-rows-mirror-right-to-left)) | **High**: mirroring later moves every right-to-left app's layout |
| `TextStyle.Default` | A dark window | Follow the theme ([built since](authoring.md#3-default-text-is-unreadable-in-a-light-window)) | **High**: it changes how unstyled text looks |
| Event positions | The window's coordinates | Add a local position | Medium: each control written meanwhile repeats the bug |
| `PlatformConventions` | Nothing: presets exist for every desktop, iOS and Android | – | – |

So the host boundary isn't what needs settling before the API does. Three meanings are: **row direction, default text, and what wins**.

## What each subsystem is tied to

| Part | Tied to | Evidence |
|---|---|---|
| `SignalWindow` | `IRenderHost`; an optional `IWindowHost`; `PlatformWindow` for menus, the system theme and accessibility | source, [SignalWindow.cs:187](../../../src/Iodine.CSUI/Windows/SignalWindow.cs#L187) |
| Frame loop | The host. `Draw`, `IsDirty`, `RunDue` and `WakeHook` are public | run, `host.embedded.*` |
| State | One UI a thread; two threads can each run one | run, `host.threads` |
| Text | HarfBuzz; CoreText on macOS; folders of fonts elsewhere. Falls back to DejaVu in `/usr/share/fonts` on anything that isn't macOS or Windows | source, [Fonts.cs:590](../../../src/Iodine.CSUI.Core/Text/Fonts.cs#L590) |
| Renderer | wgpu, which `GpuContext` opens for itself. It can't be given a device or a texture | source, [Renderer.cs:172](../../../src/Iodine.CSUI.Core/Rendering/Renderer.cs#L172) |
| Waiting for the GPU | Blocking: `WaitIdle` and device requests answered on the spot | source |
| Accessibility | AccessKit, attached only to a `PlatformWindow` | source |
| Image loading | `Task.Run` | source, [Images.cs:92](../../../src/Iodine.CSUI.Core/Images.cs#L92) |

Native libraries, as the packages we use ship them and as upstream does:

| Library | macOS | Windows | Linux | Android | iOS | Browser |
|---|---|---|---|---|---|---|
| wgpu (Silk.NET 2.23 package) | yes | yes | yes | **no**; [upstream builds it](https://github.com/gfx-rs/wgpu-native/releases) | **no**; upstream lists an iOS build | **no** |
| SDL3 (ppy.SDL3-CS) | yes | yes | yes | yes | yes | no |
| HarfBuzzSharp | yes | yes | yes | [on NuGet](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Android), not referenced | [on NuGet](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.iOS), not referenced | [on NuGet](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.WebAssembly), not referenced |
| AccessKit | yes | yes | built by CI, not committed; no Arm build | [adapter upstream](https://github.com/AccessKit/accesskit), not in our C library | same | planned upstream |

## Each environment

| Environment | Today | Evidence | First blocker | Real risk |
|---|---|---|---|---|
| **macOS** | Works | Run; CI tests, window lifecycle and GPU | – | VoiceOver never tried by hand |
| **Windows** | Builds; CPU tests and AOT publish pass | CI. GPU tests are off: wgpu crashes on the runner's software adapter | Nobody has opened a window | Menus, UI Automation, DPI changes and drag out are all untried (limits) |
| **Linux** | Builds; tests pass on a software GPU | CI | Nobody has opened a window; the AccessKit library isn't committed | Wayland, portals and fonts untried (limits) |
| **Offscreen** | Draws, takes every input, sleeps when idle | Run, `host.embedded.*` | Can't resize. It reports the cursor and caret [since](#an-engines-loop-as-it-works-today) | Low |
| **Godot** | Possible on desktop through pixels | Run, by simulation: our device, its loop. Godot itself not run | Textures cross through the CPU: 2.7 ms and 8.3 MB a 1080p frame, 6.6 ms and 33 MB at 4K | Sharing a device means exposing wgpu, which the API cut removed on purpose |
| **Android** | No | Source | A wgpu build; a font source | [A configuration change recreates the activity](https://developer.android.com/guide/topics/resources/runtime-changes); [the renderer must let go of the surface before `surfaceDestroyed` returns](https://developer.android.com/reference/android/view/SurfaceHolder.Callback); [edge to edge can't be refused when targeting Android 16](https://developer.android.com/about/versions/16/behavior-changes-16) |
| **iOS** | No | Source | The same two, and AccessKit's adapter | No public member for safe areas, text size, suspension or memory warnings. AOT itself is less of a worry: CSUI publishes with it on desktop, and [.NET lists iOS Arm64 as supported](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) |
| **Browser** | No | Source | No wgpu, SDL or file system; a GPU wait that blocks | [WebGPU isn't in every major browser](https://developer.mozilla.org/en-US/docs/Web/API/WebGPU_API); accessibility would need its own DOM; the payload wasn't estimated |

**Godot to the web is a separate question, and the answer is no:** [Godot 4's C# projects can't be exported to the web](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html), whatever CSUI does. C# on Android and iOS is [experimental there](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/index.html). Whether Godot can take a foreign texture, and from which graphics API, wasn't confirmed.

### An engine's loop, as it works today

Compiled and run in [HostProbes.cs](../../../eng/audit-2/Probes/HostProbes.cs):

```csharp
using var host = new HeadlessHost(gpu, text, new Size(width, height), scale);
using var window = SignalWindow.Mount(host, App);
Dispatcher.Current.WakeHook = wake.Set;          // a post from a worker

window.Dispatch(new MouseDownEvent(at, MouseButton.Left));   // each engine event
Dispatcher.Current.RunDue();
if (window.IsDirty && window.Draw()) { Upload(host.ReadPixels()); }
```

What the loop couldn't learn: the cursor to show, where the caret is for an input method, and a new size. **Built since:** the first two, on the host:

```csharp
host.CursorChanged += ShowPointer;             // a CursorStyle
host.TextInputChanged += PlaceInputMethod;     // the line and caret; null when no field has focus
```

**Proposed, not compiled.** What is left:

```csharp
host.Resize(new Size(width, height), scale);     // keeps the window's nodes
host.ReadPixels(intoMine);                       // no 8 MB a frame
```

## Profiles by host

| Host | What fits | Constraint | How a limit shows |
|---|---|---|---|
| Desktop | The current code | – | allocation tests |
| Offscreen, Godot | The same, driven by the host | The engine owns the clock and frame budget. Image levels on its main thread would show as hitches | Nothing today; a budget report would be new |
| Android, iOS | The same | Image pages need a smaller budget and a trim on a memory warning. `UI.TrimExcess` exists; the image budget is fixed, at 64 MB since Flotilla, and isn't public | Not specified |
| Browser | The same stores; not the loaders | One thread: `Task.Run` can't make decoding disappear | Loading would have to say it runs in steps |

No host needs a named profile. Two need a *setting* that doesn't exist: the image budget. One needs loading in steps.

## Decide now, or wait

| Decision | Now? | Why |
|---|---|---|
| Does `FlexRow` mirror right to left? | **Yes** | Changes meaning later |
| Does default text follow the theme? | Decided: it does | Changes appearance later |
| What wins, a setter or a binding? | **Yes** | Every design system will rely on it |
| Public render host | No | Adding it later breaks nobody |
| Splitting packages by platform | No | No second platform exists |
| Sharing a GPU device or texture | No | Needs a real engine to design against |
| Browser | No | A different renderer, loader and accessibility layer. Nothing in the public API prevents it |

**The evidence that would justify a host:** one real app on it. For Android or iOS, a spike comes first: wgpu-native's own build behind Silk.NET's bindings, drawing one frame on one device.
