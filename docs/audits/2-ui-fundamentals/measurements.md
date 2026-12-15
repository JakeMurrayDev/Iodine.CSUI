# Measurements, TinyFFR and allocation profiles

[Audit 2](README.md) · [Authoring](authoring.md) · [Capabilities](capabilities.md) · **Measurements** · [Hosts](hosts.md) · [Visual suite](visual-suite.md)

**Conditions.** Apple M5 Pro, 24 GB, macOS 27.2.1, Release. JIT is .NET 10.0.9; AOT is the same probes published with Native AOT. GPU work goes through `HeadlessHost`, which draws offscreen on Metal and waits for the GPU. Times are median / 95th percentile / worst. One machine, one display scale, no vsync: these say where time goes, not whether an app feels smooth. Commands are in [eng/audit-2](../../../eng/audit-2/README.md).

## The two earlier observations

### 1. Repeated avatar loads: confirmed

100 images over ten 64×64 BMP files, from mount until all are drawn. 25 samples, JIT.

| Path | Time, ms | Managed allocation | Queued uploads |
|---|---|---|---|
| One decoded image, shown 100 times | 1.82 / 1.87 / 1.88 | 0.08 MB | 1 |
| A consumer's shared loader | 3.53 / 3.71 / 3.71 | 0.79 MB | 10 |
| `UI.Image(path)` | 5.66 / 7.31 / 7.32 | 5.79 MB | 100 |
| `ImageData.LoadAsync` each | 5.79 / 7.40 / 7.41 | 5.81 MB | 100 |
| Headless `Avatar` | 5.86 / 7.67 / 7.72 | 6.10 MB | 100 |

All use one atlas page and one draw of it. A queued upload is a copy into that page, not a draw call; GPU transfers weren't counted separately, because `FrameStats.UploadedBytes` leaves textures out. The existing benchmark starts from decoded images, so it shows none of this.

The shared loader is [73 lines of consumer code](../../../eng/audit-2/Harbor/SharedImages.cs). `image.shared.consumer` shows that one caller's cancel leaves the others, a failure is retried, and a changed file loads again. Recycled rows are covered by `people.image.delayed`.

**Since [item 8](README.md) was built** (16 December 2026, JIT, the same program, on a machine busy with other work, so the times are upper bounds):

| Path | Time, ms | Managed allocation | Queued uploads |
|---|---|---|---|
| A consumer's shared loader | 6.05 / 12.40 / 43.56 | 0.23 MB | 10 |
| `UI.Image(path)` | 3.22 / 3.53 / 3.65 | 0.19 MB | 10 |
| `ImageData.LoadAsync` each | 3.76 / 4.19 / 7.53 | 0.22 MB | 10 |
| Headless `Avatar` | 3.36 / 7.47 / 8.44 | 0.51 MB | 10 |

**Eviction.** 24 images of 2,048 px, one shown a frame: pages hold at 256 MB and 12 images, the budget. Showing an evicted one again takes 18 ms, because its smaller levels are built again.

### 2. First placement of a large image: confirmed, and on the UI thread

A decoded still, drawn once into fresh pages.

| Size | First frame, JIT | …of which paint | Allocated in `Draw` | First frame, AOT (median) |
|---|---|---|---|---|
| 64² | 1.6 | – | 50 KB | – |
| 256² | 1.6 | 0.003 | 50 KB | – |
| 257² | 2.0 | 0.35 | 136 KB | – |
| 512² | 2.6 | 0.88 | 392 KB | – |
| 1920×1080 | 8.7 / 9.2 / 9.3 | 6.3 | 2.8 MB | 7.4 |
| 3840×2160 | 32.2 / 35.1 / 35.5 | 25.1 | 10.9 MB | 26.3 |

Drawing it again takes about 1.6 ms at every size. The cliff starts at 257 px, where an image gets its own page and a chain of half-size levels. They are built in [`PlaceLarge`](../../../src/Iodine.CSUI.Core/Images.cs#L369), during paint, with one float per channel.

A 1080p photo misses a 120 Hz frame (8.3 ms). A 4K photo misses one frame at 60 Hz and three at 120 Hz.

| Option | 4K cost on the UI thread | Fidelity | Memory | Portability |
|---|---|---|---|---|
| Now | 25 ms | reference | 10.9 MB of levels until uploaded | everywhere |
| Build levels in `LoadAsync`, off the thread | about 0, plus 3.4 ms to upload | same | same, earlier | needs a worker; on a single thread it moves the stall |
| Integer averages instead of floats | 8.4 ms (control) | gamma-space rounding; not compared by eye | same | everywhere |
| Decode at the size shown | about 0 | sharp at that size, blurred if it grows | smallest | everywhere; needs the size first |
| Build levels on the GPU | not measured | depends on the filter | none on the CPU | a new render or compute pass |

**Since [item 9](README.md) was built** (the same day and conditions), an image decoded from a file's bytes has its levels when it is first drawn:

| Size | First frame, median | …of which paint | Upload and encode | Waiting for the GPU | Allocated in `Draw` |
|---|---|---|---|---|---|
| 1920×1080, from its pixels | 11.8 | 7.2 | 1.7 | 2.6 | 2.8 MB |
| 1920×1080, decoded | 4.4 | 0.01 | 1.8 | 2.6 | 51 KB |
| 3840×2160, from its pixels | 37.3 | 27.9 | 5.2 | 3.8 | 10.9 MB |
| 3840×2160, decoded | 9.5 | 0.02 | 5.5 | 3.9 | 51 KB |

A 4K photo now holds the UI thread for about 5.5 ms, the upload, which fits a 120 Hz frame. The whole first frame with the wait for the GPU, which a window doesn't sit out, is still over 8.3 ms.

**Recommendation.** Build levels in `LoadAsync`, from an option on by default. It is the smallest change, and every loader gets it. Keep the paint path for images made by `FromRgba`.

## What allocates today

The steady-frame gates pass: about 60 scenarios in [`AllocationTests`](../../../tests/Iodine.CSUI.Tests/Performance/AllocationTests.cs). What is left, by phase:

| Operation | Owner | Thread | Managed bytes | Phase |
|---|---|---|---|---|
| Pointer, keys, typing, scrolling, bound styles, theme switch (10,000 states) | framework | UI | 0 | steady |
| Crossing a breakpoint with `GridCols(int)` | framework | UI | 344 | steady, **no gate** |
| A dragged grid track | framework | UI | 37–373 KB a frame, kept | steady, **no gate** |
| Both, since [item 15](README.md) was built | framework | UI | 0 | steady, gated |
| `dispatcher.Post(static cb, state)` | framework | caller | 0 | steady |
| `dispatcher.Post(() => captured)` | app closure | caller | 96 (AOT 80) | app code |
| `dispatcher.InvokeAsync` | framework and .NET task | caller | 224 (AOT 208) | async |
| Load one 64² image | framework, .NET file I/O | UI, then pool | about 58 KB | loading |
| First draw of a 4K image | framework | UI | 10.9 MB | loading |
| 5,000 boxes appear, warm | app's array and nodes | UI | 80 KB | construction |
| The same, first time after an idle trim | framework stores growing back | UI | 2.4 MB, 2.2 ms against 2.1 | recovery |
| `ReadPixels`, 1080p | framework | UI | 8.3 MB | offscreen only |

Retained: the node store kept 931 KB after the burst and 88 KB after a trim. Native and GPU memory weren't totalled. Image pages are, by their 256 MB budget.

## TinyFFR, technique by technique

From [the article](https://benbowen.blog/post/advanced-csharp-used-to-make-tinyffr), which was read in full.

| Technique | Verdict | Why |
|---|---|---|
| Zero-GC as a design goal | **Already covered**, with a narrower promise | Steady interaction frames allocate 0 B, by test. A renderer can promise "no GC pauses, ever". A UI framework runs an app's callbacks and can't |
| Pooled lists, maps and sets instead of `List` and `Dictionary` | **Reject** as a rule | CSUI's stores are arrays that grow and are kept, and 0 B once warm. `ArrayPool` was slower in the one place tried: 90.6 against 65.3 µs |
| Pooled string-keyed map over spans | **Measure now**, for grid tracks only | `GridTracks.Intern` builds a string per lookup. A span-keyed lookup brought it from 344 B to 0, and was built: `GridTrackLists` |
| Slab allocator with delayed release, for uploads in flight | **Host-specific**, defer | It answers uploads that outlive a call. `QueueWriteTexture` copies before it returns, so no CSUI buffer does. Look again if a host needs its own staging memory |
| Spans in and out of the API | **Already covered** | `GridTracks.Of(params ReadOnlySpan)`, `ImageData.Decode(ReadOnlySpan<byte>)` |
| Pooled parallel loops | **Defer** | No frame work is wide enough. Image levels are the one candidate, and moving them off the thread comes first |
| Cooperative thread pool, awaitables that can be polled | **Host-specific** | The dispatcher already lets a host drive (`RunDue`, `WakeHook`: `host.embedded.wake`). A host without workers needs loading split into budgeted steps; nothing today offers that |
| Nodes sorted by depth, work done ahead | **Already covered** for drawing; **reject** for layout | Retained order keys and dirty sets skip unchanged work. Flattening the tree would make mutation dearer |
| Sorting changes for locality | **Defer** | No measurement points at cache misses. Dirty sets are small |
| Function pointers in place of delegates for easing | **Reject** | An easing runs a few times a frame. The author notes a copying cost |
| Cubic Bézier by Newton steps, then bisection | **Already covered** | [`Easing.Evaluate`](../../../src/Iodine.CSUI.Core/Dispatcher.cs#L588) does the same: up to 8 Newton steps, then 30 bisections, to 1e-6, where the article uses 20 and 1e-5. No fused or estimated arithmetic, and no frame shows the cost |
| Caching decoded textures | **Measure now**: done above | The one large gap. Sharing loads saves 5 MB and 2 ms per 100 avatars |
| Remembering the last lookup in a map walk | **Already covered** | Glyph tiles keep 1,024 recent entries ([history](../../archive/optimizations.md)) |
| Bit tricks on enums | **Reject** | No cost to remove |

What carries over is the habit: decide the guarantee, then measure. The custom collections don't.

## Two workloads, three ways

Each implementation ran the same contract, including seeded random replays: 1,000 trees of nested storage and 500 runs of posts.

### Temporary layout storage

Contract: nested runs don't disturb each other; a run survives growth inside it; an exception gives everything back; seeded replays match; a window of any size lays out.

| Implementation | Contract | JIT µs a pass | Bytes a pass | AOT µs |
|---|---|---|---|---|
| **Growing stack (now)** | holds, 5 of 5 | 65.3 / 70.4 / 93.8 | 0 | 61.5 |
| `ArrayPool` | holds | 90.6 / 116.5 / 131.1 | 0 (14 KB warm) | 102.4 |
| A new array each time | holds | 131.2 / 177.9 / 225.0 | 3.4 MB | 115.2 |
| Fixed native arena, 4,096 items | **fails** the last: it throws at 4,097 | 67.3 / 70.6 / 87.2 | 0 | 63.9 |

### Posts from other threads

Contract: each thread's posts run in order, once; work posted by work waits for the next pass; seeded replays match; a burst while the window is busy is kept whole.

| Implementation | Contract | 1 thread, ns a post | 4 threads | AOT, 1 / 4 threads |
|---|---|---|---|---|
| **`Dispatcher` (now)** | holds, 4 of 4 | 5.8 / 58.6 | 122.9 | 75.5 / 124.1 |
| `Channel` | holds | 113.5 / 115.8 | **50.9** | 111.5 / 101.9 |
| Ring, 1,024 slots | **fails** the last: posts past 1,024 are refused | 85.1 / 93.6 | 147.3 | 94.9 / 151.3 |

All allocate about 0 B a post. `Channel` is faster when four threads post at once, by 72 ns, which is 7 µs for a hundred posts in a frame.

**Not covered.** Neither alternative was put into the framework, since that would change product code. So the consumer scenarios weren't run against them, and shutdown and late completion weren't stressed: `TimingTests` covers an `InvokeAsync` answer reaching its caller and cancelled timers, and the rest is source reading. AOT binary size was measured for the current code alone (6.3 MB for the probe app).

## Should CSUI offer execution profiles?

**No.** Keep one implementation, internal.

| Profile | What the evidence says |
|---|---|
| Standard | `ArrayPool` and `Channel` satisfy the contracts and are slower or equal in all but one case |
| Optimized | This is the current code. It allocates 0 B on gated operations with no setting to choose |
| Real-time | Bounded storage was no faster (67.3 against 65.3 µs) and fails at its limit. In UI the limit is a window with more rows than someone guessed |

On exhaustion: growth is the right answer, reported rather than refused. A dropped post is lost input. A refused layout is a blank window.

A choice between them would cost a tested configuration for each option on every platform, and buy nothing measured here. What an app does need is to know when an operation allocated. `AllocationTests` does that for the framework; a public `TestWindow` assertion would do it for apps (P2).

**What would change this:** a host that forbids managed allocation in a frame, with a workload where the growing stack shows up. Share allocation tooling across Iodine projects only when a second one has such a gate.

## The allocation analyzer experiment

[A prototype](../../../eng/audit-2/Allocations.Analyzer) with two rules, tried on [`GridTracks.Intern`](../../../src/Iodine.CSUI.Core/Grid.cs#L286) as it ships. 19 small cases pass: nine offending, ten clean.

The offending line and the messages:

```csharp
[AllocationFree]
static GridTracks Intern(ReadOnlySpan<GridTrack> tracks, …)
{
    var key = new StringBuilder(tracks.Length * 12).Append(…);   // Grid.cs:293
```

```text
Grid.cs:293 AUDIT001 Iodine: 'Intern' is marked [AllocationFree] but allocates a StringBuilder
Grid.cs:314 AUDIT001 Iodine: 'Intern' is marked [AllocationFree] but allocates an array
and 19 calls with no promise (AUDIT002)
```

Corrected: hash the span, compare the stored tracks, and allocate only for a new entry, stated with `[MayAllocate("a track list seen for the first time")]` ([TrackTable.cs](../../../eng/audit-2/Allocations/TrackTable.cs)). The analyzer is silent on it.

| Runtime budget, after a second of warm-up | Bytes | Budget |
|---|---|---|
| `GridCols(int)`, now | 344 | 0, over |
| `GridCols` with kept tracks | 0 | 0 |
| Corrected lookup | 0 | 0 |
| A control that allocates on purpose | 36 | 0, over |

**Verdict: don't ship it now.** The runtime budget found the problem. The analyzer found the lines, but also wanted 19 calls in a 30-line method marked, nearly all to .NET's own methods. Spread over a hot path, that is the annotation burden the brief warns about. It also can't see growth inside a collection, a pool miss, or an async method that suspends. A .NET analyzer for this would need a maintained list of what the runtime's own methods allocate.

### Proposed enforcement

All are scenarios in the existing allocation tests, so there is no new tool and no new annotation.

| Operation | Budget | Analyzer | Runtime check | Failure says | Left uncertain |
|---|---|---|---|---|---|
| **Crossing a breakpoint with `GridCols(int)`** (the first to add; built as `layout grid columns`) | 0 B after both sides were seen | would name Grid.cs:293, 314 | `AllocationTests`, 1,000 crossings, least of three takes | `GridCols crossing, JIT: 344 B a crossing, budget 0` | AOT is a local run |
| A grid track dragged (built as `layout grid dragged`) | 0 B a frame; bytes kept don't grow | no: growth | the same, plus kept bytes after 10,000 widths | workload, bytes a frame, bytes kept | – |
| 100 avatars over ten files | 10 decodes, at most 1 MB | no: async | process-wide, to the last completion | decodes and bytes against the budget | file system |
| A 4K image's first paint | at most 64 KB in `Draw` | would flag the level arrays | one mount, GPU runner | bytes and paint time | time isn't gated |
| `Post(static, state)` | 0 B, 4 threads | names captures at the call | exists; add four threads | thread and bytes | contention is timing |
| Steady frames | 0 B | – | exists | exists | app callbacks |

CI would print one line for each: workload, runtime, budget, bytes seen. The command to reproduce is the test's own name. Raising a budget is a reviewed edit to the test, as it is today.
