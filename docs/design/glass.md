# Glass and native views

A node can be made of glass, as Apple's Liquid Glass is, and a node can show one of the system's own views: a map, a web page, a video. The two belong together, because the system's own glass is such a view, and only it can show what another one shows.

![The same shapes over the same picture, drawn by the framework on the left and by iOS on the right, in light and dark](../assets/iphone-glass.png)

```csharp
Div().H(64).Rounded(32).Glass().Children(…);                                     // a bar
Div().Size(44).Rounded(22).Glass(Glass.Regular with { Interactive = true });     // a button
Div().Glass(t => Glass.Regular with { Tint = t.Accent });                        // the main button
Div().FlexRow().Gap(8).GlassGroup().Children(…);                                 // pieces that flow together
NativeView(map.Handle).Flex1().Rounded(20);                                      // a UIView or an NSView
```

## Who draws the glass

`Glass.Drawing` says: `Rendered` is the framework, `Native` is the system where it has glass (iOS, iPadOS and macOS 26), and `Automatic`, the default, is the framework except over a hosted view.

- **Why the framework by default.** Its glass looks the same on every platform and on older systems, takes part in the frame like any other drawing, needs no second surface, and is tested to the pixel. Side by side the two are hard to tell apart.
- **Why not over a hosted view.** The framework can't read what the system's views show. Its glass over a map would bend the page under the map. The system's bends the map.
- **It is decided as the window paints,** by whether a hosted view drawn earlier reaches under the node. A press doesn't change it.
- **Where the system has no glass,** `Native` is the framework's too, so a skin can ask for it without looking at the version. That is so on iOS 15 to 25, where hosted views work as on 26. Over one, glass then shows what the window drew under the view, not the view: put a tint or a background on a bar that lies over a map there.

## The framework's own

A lens rather than a blur with a border. The shader in `GlassShader` works everything out from how far a pixel is from the outline. A group whose pieces may flow together is drawn as one rectangle. A piece no other reaches is drawn in three parts, [which costs a phone much less](#on-a-phone).

- **The rim** shows what lies further in, as the side of a quarter circle does seen from above: up to 60 points further, over a rim of at most 20. Red bends a little less and blue a little more.
- **The middle** of regular glass is half what is there and half a wide blur of it, kept within a narrow range of tones: near white in a light theme, held under the middle in a dark one. What is darker than its surroundings goes in a light theme and what is lighter in a dark one, so writing under glass doesn't mix with writing on it. Clear glass shows what is under it nearly as it is.
- **Large glass** takes on the colours far around it, is blurred more, and has a deeper shadow. All three grow with the shorter side, from 64 points to 160.
- **Light** runs along the top and the bottom of the edge, a line a point wide and a sheen a few points deep.
- **A tint** covers by its alpha, deeper over the dark and lighter over the light, as coloured glass is.
- **Groups.** The distances of a group's pieces are joined smoothly, by more the more squarely two outlines face each other, so two circles in a row grow a neck and a row's top edge stays straight. They reach for each other from the group's spacing on and touch at half of it. The whole group lies under everything it holds.
- **What it reads.** Like a [backdrop blur](drawing.md), glass ends the render pass, copies the region under it and blurs that, all the blurs of one such break in one compute pass. Pieces drawn one after another with nothing between them share one copy where that takes no more pixels than one each.
- **Clips, layers, opacity and transforms** apply as to any drawing. A piece under a live layer is drawn again from where it is, without a repaint.
- **Settings.** With less transparency it is a plain surface. With more contrast it is a stronger one with a border. Both follow a change at once.

**A press.** `Interactive` glass swells, lights up under the finger and leans towards it as the finger leaves. What the node holds moves with it. The swelling is about 800 square points whatever the size: a round button of 44 points grows by a third, a bar hardly at all. With less motion it only lights up.

## Native views

`UI.NativeView(handle)` is a node like any other. The app makes the view with whatever bindings it has and gives its handle; `NativeViews.Supported` is false on Windows and Linux, where the call throws `PlatformNotSupportedException`.

### What lies over what

The system's views can't be drawn into our Metal layer, so what lies over one needs a layer above it. A window's views are, from the back:

1. SDL's Metal view, with everything that isn't over a hosted view
2. the hosted views and the system's glass
3. a see-through Metal layer with what is drawn over them
4. more of 2 and 3, only where a hosted view lies over something of 3
5. the system's paste buttons
6. the view that edits text for UIKit

- **Levels.** While the window paints, the scene notes a level for every primitive: the one of whatever it overlaps, and one more for a hosted view. A primitive that lies over no hosted view stays in the window's own surface, whatever its place in the tree. Levels whose views lie over nothing drawn in the level below are then joined, so a bar with ten pieces of the system's glass needs one layer.
- **A layer exists only while something is drawn on it.** A map with nothing over it has none, and a window without hosted views has neither layers nor the view that holds them.
- **Each hosted view has three of ours around it:** the box it is clipped to, a rounded clip, and its own box with its corners, opacity and transform. A [continuous corner](drawing.md) is Core Animation's own there. Only what changed is sent to UIKit.

### In the same frame

Our drawing and the views have to move together, or a map slides against the page it lies on. Core Animation shows everything changed in one transaction at once, and a Metal layer takes part with `presentsWithTransaction`. The app must then present the drawable itself, on the main thread, once the GPU's work is scheduled.

wgpu 0.19 hands the drawable to a command buffer instead, which presents it from another thread. So `StepPresenter` gives the layer a subclass that notes each drawable, and the drawable one whose `present` only says that it was asked for. Then it presents the drawables itself, in the transaction that moves the views.

- **It falls back.** If the system ever presents another way, waiting for it ends after 50 ms, and after three such frames in a row everything goes on without it: a hosted view may then be a frame off while it moves. Each drawable is waited for by itself, as one of a frame that was given up on may still come during the next. One that does come, however late, was slow and not presented another way, so the three are counted anew.
- **A new size waits for its frame.** The layers over the views have no view of their own, so Core Animation slides them to a size they are given outside of the transaction. They are given it with the frame drawn for it.
- **A frame that can't be shown gives everything back.** wgpu ends the process when it is asked for a second drawable of a surface, or to present one it doesn't have.
- **Only windows with hosted views do this.** The others present as before. Frames come one at a time, whatever number of windows there is, so one window's step is over before another's begins.
- **A window nobody sees draws no frame,** so a view whose node is gone leaves it at once: a video in it would go on playing. One that is new there waits until the window is seen.

### Whose touch, whose keys

- **A view takes a pointer** where nothing of the window's that takes pointers lies above it. A finger at the edge of a [stack of screens](screens.md) with one to go back to is the stack's.
- **A view that does nothing with a touch leaves it to the window,** so a page scrolls from a hosted label or a plain video. It counts as doing something if it, or a view around it up to the node, has a gesture recognizer or a method for touches.
- **What a view leaves of a touch ends there.** UIKit passes it up to SDL's view, and the page moved 7 points before a map's recognizer had made up its mind.
- **A press on a view is told to what listens to the whole window** (`OnWindowPointer`), so a popup closes when a map beside it is pressed. Its window becomes the one in use, as by any press. A gesture recognizer around all the views hears it first, and fails at once so nothing waits for it. The window is told that the pointer came up in the same moment: a control of AppKit's keeps that to itself.
- **The keyboard has one owner.** SDL reports every key, whatever has the keyboard, so typing into a web page also worked the focused button behind it. A key goes to the hosted view alone while that has the keyboard, except shortcuts with ⌘, which are the window's too, as a menu's are. So is the text SDL makes of the first key, before the window has heard of it and stops it. Focus in the window takes the keyboard back, and what took text there, as a list does for its type-ahead, takes it again once no hosted view has the keyboard.
- **Each window has an owner of its own,** and the keys go to the window in front. A field that has the keyboard in one window doesn't lose it to a field in another.
- **On iOS a field of ours and a hosted one hand it to each other.** UIKit's first responder is [the text's view](text-input.md#on-screen-keyboards) or something in a hosted view. The window tells the text's view of its field after each frame, and must not take the keyboard back by that, so our text waits while a hosted view has it. A tap on a field of ours moves it over with the next frame. Until then the hosted field keeps it, or the keyboard on the screen would go down and come up again.

### What a screen reader finds

On iOS, VoiceOver finds the hosted view itself, with all that is in it, and the node that shows it is left out of the tree so that it isn't read twice (`SignalWindow.HearNatives`).

- **The node's `Label` names a view that has no name of its own,** as a switch hasn't.
- **A finger finds the view only where it is uppermost.** The window is asked, as for a touch, so a button drawn over a map is found and not the map.
- **What hides the node hides the view:** `AccessibilityHidden`, or a dialog over it.
- **Out of sight, the node stands for it again.** The view isn't in the window then. VoiceOver's cursor goes to the node, which scrolls into view, and the view takes its place.
- **Hosted views are read after everything the framework draws,** as AccessKit's tree has no place for a view of another's.

On macOS AccessKit answers for the window's whole content, so VoiceOver finds the node and its label there and nothing inside the view.

## The system's own glass

`UIGlassEffect` and `UIGlassContainerEffect` on iOS, `NSGlassEffectView` and its container on macOS, as hosted views the framework makes. They have the node's place, corners, tint and theme. What the node holds is drawn by us on the layer above.

On iOS its corners are continuous ones, whatever the node says, those of a pill too, whose ends are up to a pixel squarer than a circle's at 24 points and 3×. `UICornerConfiguration.capsule` draws the same pixels as a radius of half the height, so the node's radius is all it is given.

- **The view that holds a group needs the theme as well.** It draws the group's pieces, and they stayed light in a dark theme while only they were told.
- **A press is ours on the system's glass too.** UIKit's own interactive glass moves by a spring that nothing outside can read, so what we draw on it would stay behind. The spring here is measured from it, and moves the glass and what is on it as one. A pale light covers the glass while it is pressed, evenly rather than around the finger.

## For a skin

- **Bars, buttons, tabs and menus** are `.Glass(…)` on a node with a height and corners. Leave `Drawing` alone: over a map the same bar becomes the system's by itself.
- **Give the theme `CornerCurve.Continuous`,** so that cards, sheets and rendered glass have the corners of the system's. Its own glass has them whatever a node says.
- **Put pieces that belong together in one `GlassGroup`,** with the gap between them wider than its spacing if they should rest apart. That is also what lets one flow out of another, as a menu does out of its button.
- **Don't put glass on glass.** A button on a glass bar is a plain node, or tinted.
- **A sheet is large glass** and takes on more of what is around it, so it needs no tint of its own.
- **Text on glass** is the theme's text colour. On `Clear` it needs something dark under it.
- **One accent.** `Tint` is for the one main button on a screen.

## What it costs

### On a phone

Scrolling the Phone sample's Glass page on a Galaxy A73 5G (Adreno 642L, 1080 × 2400 at 60 Hz, Native AOT). It has nine pieces or groups of glass on the screen, each over text or a gradient that moves. Six swipes a run, timed by Android's compositor, one run before and three after:

| | before | after |
| --- | ---: | ---: |
| average time between frames | 34.5 ms | 16.1 to 16.2 ms |
| frames within 17 ms | 2 of 131 | 829 of 838, the other nine 33 ms |
| the GPU's time for a frame | 27.7 ms at 550 MHz, its fastest | 11 to 12 ms at 450 MHz |
| how busy the GPU is | 80% at 550 MHz | 71 to 73% at 450 MHz |

The Scroll page, which has no glass, takes 16.2 ms a frame as before, with the GPU 20% busy rather than 26%.

**Where the time went.** Each part was left out in a build made for that, and the GPU's passes were timed. Of the 27.7 ms:

- *About 11 ms were the boxes under the glass.* The page is covered in gradients, and a box with one took no [shortcut](architecture.md): each of its pixels read the box, its layer, its clips, the gradient and its stops.
- *About 9 ms were the glass's own shader.* It is long, and an Adreno pays for a long shader in every pixel, whichever branch the pixel takes. Most pixels of a frame's glass are shadow or the plain middle, which need little of it.
- *4 ms were the blurs and the copies,* and 1 ms ending the render pass and going on with it.

With those shortened, frames still came 28 ms apart, as the thread that draws was busy for 27 ms of each. The blurs were 48 of a frame's 58 render passes, however small, and wgpu makes two command buffers of each. Recording them took 10 ms. Then it stood in the submit for 16, partly for so many buffers and partly for the GPU, which had 17 ms of work at 315 MHz. It misses every other refresh so, waits half the time, looks idle, and is never given a faster clock.

**What each change is worth,** left out alone:

| Left out | Average time between frames | The GPU |
| --- | ---: | --- |
| nothing | 16.3 ms | 70% busy at 450 MHz |
| large boxes in two parts | 19.3 ms | 93% busy at 550 MHz |
| glass in three parts | 16.3 ms | 82 to 85% busy at 550 MHz |
| both | 23.7 ms | 94% busy at 550 MHz |
| a break's blurs in one pass | 28.5 ms | 60% busy at 315 MHz |

### On a Mac

**Drawn off screen** on an M5 Pro, a page of 402 × 874 points at 3×, sent back to back and waited for once. The best of three runs of `bench drawing` a side, taken in turn:

| Over the page | GPU time of a frame, before | after |
| --- | ---: | ---: |
| nothing | 0.117 ms | 0.084 ms |
| one frosted bar (`BackdropBlur`) | 0.177 ms | 0.131 ms |
| one bar of glass | 0.197 ms | 0.136 ms |
| ten frosted pieces | 1.109 ms | 0.487 ms |
| ten pieces of glass | 0.927 ms | 0.386 ms |
| the same ten in one group, all over the screen | 1.453 ms | 1.384 ms |

A group that is drawn as one is drawn over the box around all of it, so one spread over a screen costs more than its pieces apart.

**In the simulator,** before the changes above, content moving at 60 frames a second under the glass. The system draws its own glass in another process, so the GPU time of both is given: the median of six runs on a busy Mac, which lay up to 2.7 times apart, so only the large differences mean something. A GPU with little to do runs slowly, so these are longer than the times above.

| Over the page | the app | the system's compositor |
| --- | ---: | ---: |
| nothing | 0.85 ms | 0.31 ms |
| one bar, frosted | 1.15 ms | 0.33 ms |
| one bar, the framework's glass | 1.16 ms | 0.35 ms |
| one bar, the system's glass | 0.93 ms | 1.02 ms |
| ten pieces, frosted | 2.83 ms | 0.38 ms |
| ten pieces, the framework's glass | 3.34 ms | 0.44 ms |
| ten pieces, the system's glass | 0.79 ms | 2.73 ms |

The system's row has the see-through layer with the pieces' labels in it. A frame with hosted views waits on the main thread for the GPU's work to be scheduled: 0.2 to 2.5 ms in the frames looked at, and 5 to 50 ms in the first one after a page with such views opens, where the wait gives up.

- **Nothing is allocated** by a frame with glass or hosted views, a press included.
- **The first glass takes longer to appear,** as three pipelines are made for it rather than one. On a Mac that is 1 ms, and 140 ms the first time ever, before macOS has the shaders. On Android and Linux pool threads make them side by side, and the phone above starts into its Glass page in 0.62 s, as before.
- **A window with neither costs what it did.** Painting took 0.98 to 1.03 times as long as before at best and 0.93 to 1.06 at the median, in 10 runs a side taken in turn, and `bench run` allocates the same.

> **Decisions**
> - *Kept: the numbers of the shader measured from the system's glass.* The same shapes were put over flat colours, edges and photographs in the simulator, and read back pixel by pixel. Flat colours come out within 3 levels of 255. Over a picture the mean difference is 2.4 levels in light, 4.4 in dark and 2.7 for clear glass. Tints are mostly within 10 levels, and at worst 18 for red on clear glass.
> - *Kept: one shader for a group, over one rectangle,* where its pieces may join. A piece drawn on its own can't join another's outline.
> - *Changed after measuring on a phone: three parts for a piece alone.* Its shadow, its edge with the rim, and its middle are each drawn by a shader with no more in it than that part shows. It holds for one piece, and for a row of like pieces further apart than the group's spacing. A piece that is turned, pressed or stretched unevenly has no plain middle and is drawn by the edge's shader. The test draws 160 random scenes of glass both ways; 9,600 were tried. No pixel may be more than two levels of 255 off, as what lies under the glass may be off by one.
> - *Changed after measuring on a phone: the blurs are compute shaders.* A render pass costs the thread that draws the same however little is in it, and any number of blur steps fit in one compute pass. Five frosted panels on a Mac went from 0.57 to 0.35 ms with it. The Glass page, light, dark, clear, tinted and joined, at three scales, came out as before but for 12,162 of 380 million values that are off by one level, eight of them by two.
> - *Changed after measuring: a Gaussian's weights come with the pass.* They are the same for every pixel, and each pixel used to work them out again.
> - *Rejected: reading a piece's values from the buffer in fewer places, and branches around the costly functions.* Neither made the phone's frames shorter: what counted was how long the shader is.
> - *Kept: the framework's glass as the default.* The other choice was the system's wherever it exists. It would give every such window a second full-size surface and a wait for the GPU each frame, and an app two looks to test, for a difference that is hard to see.
> - *Kept: subclassing the drawable at run time.* wgpu knows `presentsWithTransaction` and has no way to it in its C API. *Rejected: patching wgpu,* as macOS uses the library Silk.NET ships. *Not built: an object that stands in for the drawable,* which would have to answer whatever Metal asks of one.
> - *Kept: one see-through layer over all views of a level.* *Not built: a small layer for each piece of drawing over a view.* It would save memory with one small button over a map, and need a surface and a present for each.
> - *Kept: levels joined after painting.* While painting, a group lifts everything after it. Without joining, a page with two groups of the system's glass had two layers for what fits in one.
> - *Rejected: UIKit's interactive glass.* See above. Its glow follows the finger, and ours on the system's glass doesn't.
> - *Changed after measuring: selectors kept, not looked up.* A frame with hosted views allocated 72 bytes for the name `release`, once for each surface. A test now presents through a real Metal layer and counts.

What doesn't work yet is in [limitations](../limitations.md).
