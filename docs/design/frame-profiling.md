# Frame profiling

Start a bounded recording on the window's UI thread. The window can have one recording at a time. Stop by disposing the profile on the same thread or closing the window. Earlier samples remain readable.

```csharp
using var profile = window.StartFrameProfile(capacity: 120);
button.InvalidatePaint();
window.Draw();
var frame = profile[profile.Count - 1];
foreach (var source in profile.Sources(profile.Count - 1))
{
    if (source.Matches(button))
    {
        Console.WriteLine($"{frame.Outcome} {source.Reason} {source.Requests}");
    }
}
```

The recording allocates storage at startup. It keeps 1 to 4,096 recent draw attempts, including skips. Index zero is the oldest retained attempt. Sequence numbers start at one. Check `DroppedFrames` before drawing conclusions about earlier activity. Read the returned source span before the next draw can overwrite it.

Each attempt keeps up to eight distinct combinations of node slot, generation, reason and active reactive listener. Repeats increment the request count. Extra observations increment `DroppedSources`, while their reason bits are still included. Handles are scoped to this recording and its UI thread. The collector holds no application values or per-node references. If a request predates recording, the window may still be dirty with no identified source.

## Reading the evidence

- A normal color change can take the `Restyled` path. A node's `InvalidatePaint` can force a repaint before a binding runs. A missing quad, an incompatible layer or outline, or text that cannot be recolored can instead force a fallback during restyling. The corresponding fallback flag comes from that branch.
- `Reasons` combines observations from the interval and the frame decision. It is not an exclusive list of causes. `Sources` identifies observed paint, box and layout invalidations and fallback sites. Unattached nodes and window-wide decisions may lack a source. A background write has a dedicated reason. Other box changes can be grouped. A nonzero computation identifies the active tracking context when the invalidation occurred. It does not describe every computation or prove a particular signal caused the frame.
- Layout passes count root flex computations, including retries. Paint passes include atlas retries. Elapsed wall time covers frame processing through the host call, excluding prior input dispatch and later platform accessibility and invariant checks. Skipped and failed attempts have no current frame statistics. GPU encoding and host waits describe CPU-side work. GPU completion and compositor display time require separate evidence.
- Recording is disabled until requested. With no active profiles, layout has no observer installed. Capture uses preallocated value storage. Format or persist copies outside the interaction path.
