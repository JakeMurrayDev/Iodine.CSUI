# Drawing: layers, clips, images, paths and scrolling

**Layers.** Every primitive names a layer: an entry in a table the GPU reads, holding a 2D transform and an opacity, both already combined with the layers around it. Layer 0 is the window itself. A node with an opacity or a transform draws itself and everything it holds through a layer of its own:

```csharp
Div().Opacity(0.5f)                                  // fixed
Div().Opacity(() => fade.Value)                      // bound: a change rewrites one table entry
Div().Transform(Transform.Rotate(15).Then(Transform.Scale(1.1f)))   // about its centre unless .About(x, y)
Div().Transform(() => Transform.Translate(drag.Value.X, 0))
```

- **Opacity fades in place.** Each primitive's alpha is multiplied by its layer's opacity in the shader, so a change rewrites one entry in the layer table (and those of the layers inside it) and uploads that table: nothing is walked, laid out, sorted or re-recorded, however much the node holds. A bound opacity keeps its layer even at 1, so the first change takes this path too.
- **Transforms are visual only.** They change where a node is drawn and hit, not its layout. Text and paths keep the coverage rasterized at their size and are scaled by the GPU.
- **Transforms move in place.** The first change after a node is drawn repaints once and gives the node a *live* layer. From then on a change rewrites that layer and the layers and clips inside it, in the tables the GPU reads, and the hitboxes drawn in it: nothing is walked, laid out, sorted or re-recorded. Moving things changes what overlaps, which decides draw order, so a live layer is ordered as a block: everything in it draws above what came before it, and everything after draws above it, wherever it moves. Inside, it is ordered and culled in its own space, so moving it in place draws the same pixels a repaint where it now lies would (the tests compare both, on the GPU too). Its content is not culled by the window, since it may move into view, and boxes in it that clip do so exactly, through clips in its space. Hover is worked out again on the next frame, as when content moves under a still pointer.

**Clipping.** A box that clips (`OverflowHidden`, a scroll view) gives what it holds a rectangular content mask, as before. When it has rounded corners, or sits under a turned layer, it also pushes a clip: a rounded rectangle in its layer's space that every primitive inside is tested against in the fragment shader, through its chain of parent clips. The edge is antialiased and exact under any transform. An image whose corners are rounded (`.RoundedFull()` for an avatar) is clipped the same way.

**Overlays.** `.Overlay(priority, snapToWindow)` draws a node after everything else in its window, outside its ancestors' clips, transforms and opacity, where layout put it (moved, never resized, to stay in the window if asked). Menus, popovers and tooltips are overlays. Higher priorities draw above lower ones, and equal ones keep tree order.

**Backdrop blur.** `.BackdropBlur(radius)`, or `.BackdropBlur(() => …)` bound, blurs what is drawn under a node inside its rounded box, as frosted glass does and as CSS's `backdrop-filter: blur()` does. The node's own background, translucent, tints the blur, and its children draw over it, sharp:

```csharp
Div().Rounded(16).P(16).BackdropBlur(20).Bg(Rgba.White.WithAlpha(0.25f)).Child(Text("Frosted"))
```

- **What it blurs.** Everything drawn before the node where it lies, the window's content under an overlay included, and nothing drawn after it. The radius is a Gaussian's standard deviation, in logical pixels, and the blur is within two levels of 255 of a true Gaussian at every radius the tests try, from 1 to 70 px.
- **How it is drawn.** The backdrop takes its draw order from everything within three radii of its box, where the blur reads from. At that point the renderer ends its pass and copies the region under the backdrop out of the target. It shrinks the copy by a box filter in steps of 2 or 4, until the blur is at most 6 texels wide, then blurs it with a Gaussian across and then down, sampling two texels at once. Then it goes on drawing. The backdrop's shape samples the small blur where it draws, filtering scaling it back up, through its layer's transform, clips and opacity.
- **Moving.** A backdrop under a live layer, or over content that moves, is blurred again every frame from where it is drawn, with no repaint. Scratch textures are kept by size, a region grown to a multiple of 32 px so a moving panel reuses them, and let go once 120 frames have drawn without them.
- **Where it works.** On a window on screen, whose surface allows copying from it from the first frame that has a backdrop, and on an offscreen host. A host that draws nothing ignores it.

**Hit testing follows what is on top.** The pointer goes to the topmost hitbox under it (the last one painted) and to those of its ancestors under it, so a sibling or an overlay drawn over a node keeps the pointer from it. Hitboxes under a transform hold its inverse and are tested in their layer's space. Hover is settled the same way after each repaint.

**Positions go through transforms.** One place works out where a node is drawn, `UiStore.PlaceOf`: it walks down from the root as paint does, through scroll offsets, sticky boxes, overlays and the transforms, and gives the node's box, the matrix from there to the window and the part of the window it can show in. A scale about a node's centre, a turn and any nesting of them come out as drawn.
- **Events.** A pointer event holds two positions: `Position` in the window, and `LocalPosition` in the node whose handler hears it, from the corner of its border box before any transform. Three quarters along a slider is three quarters of its laid-out width, however it is scaled or turned. It is set for each handler as the event climbs, so it costs nothing where no handler listens.
- **Conversions.** `node.ToLocal(point)` and `node.ToWindow(point)` do the same for any node: a slider asks its track, from a handler on its thumb. Through a transform that nothing shows through (a scale of 0) a point stays where it is.
- **Boxes.** `WindowBounds()` is the upright box around the node as drawn, so a popup opens beside a scaled or turned trigger, and follows a transform that animates, in the same frame. `WindowPosition` is where the node's corner is drawn. Library code can't read it ([`BannedSymbols.Shared.txt`](../../src/BannedSymbols.Shared.txt)): subtracting it from a pointer's position is the mistake `LocalPosition` replaces.
- **What stays in window units.** A wheel's delta, and how far a drawer or a toast is swiped: both are overlays, outside their ancestors' transforms.

**Gradients.** `.Bg(Gradient.Linear(135, a, b))` and `Gradient.Radial(center, stops)` take two to four stops. A gradient is a plain value of 48 bytes: its stops are held inline, so a style holds it as it holds a colour and styles with equal gradients are shared. Stop colours are kept at 8 bits a channel, as the screen shows them: a colour from `Rgba.Hex` comes back exactly, any other to the nearest 1/255. Stops blend in premultiplied alpha, so a stop fading to transparent keeps its hue, and the shader adds a little noise so slow gradients do not band.

**Borders.** A border has a width and a colour on each side: `BorderT(2)`, `BorderBColor(c)` and so on. `BorderColor` sets every side and takes away a colour given to one before it, so the last call wins, as everywhere. Two sides of different colours meet on the line from the box's outer corner to its inner one. The border is drawn over the box's own background, as CSS draws it, so a translucent one shows that background and not what is behind the box. A border of one colour takes nothing extra; one whose sides differ names an entry in the scene's table of sides, rewritten in place when a side changes colour.

**Shadows.** `.Shadow(a, b, …)` takes up to four, the first drawn on top; `Shadows` in the theme or a design system can hold them as one `BoxShadows` value.
- **Outside and inside.** A shadow lies under its box, and one with `Inset: true` inside its border, over the background and under what the box holds.
- **Corners.** A shadow's round corners grow with its spread, and an inset one's shrink, so a shadow spread into a ring keeps an even width. A square corner stays square.
- **Size.** The style keeps them packed, in 12 bytes each: colours at 8 bits a channel, offsets, blur and spread as half floats. A box with one shadow draws one primitive, as before.

**Images.** `UI.Image(imageData)`, `UI.Image(path)` (opened, read and decoded on the thread pool, shown when ready; a file that cannot be read or decoded leaves the box empty and says why through `Diagnostics.Message`) or `UI.Image(() => current)`. An image's natural size (at `pixelScale` image pixels per logical pixel) sizes its box unless the style does, and narrowed it keeps its shape. `ImageFit` places it: `Contain`, `Cover`, `Fill`, `None`, `ScaleDown`.
- **Decoding.** StbImageSharp (PNG, JPEG, BMP, GIF, TGA, PSD, HDR), premultiplied once. A side larger than 8,192 px is halved until it fits.
- **Colour.** Everything is drawn in sRGB, and an image in another colour space is converted to sRGB as it is decoded. The framework reads the colour space itself, because stb_image does not expose it:
  - a PNG's `iCCP` profile, else its `sRGB` chunk, else its `gAMA` and `cHRM` chunks;
  - a JPEG's ICC profile, put back together from its `APP2` chunks in order.

  A profile of the matrix and curve kind (Display P3, Adobe RGB, ProPhoto, a camera's or a scanner's, and grey ones) is applied: each channel through its curve, into linear light, through one 3×3 matrix to linear sRGB, and through an 8,192-entry table back to sRGB. The matrix takes the source primaries to XYZ, adapted to D50 as profiles store them, and from there to sRGB. A profile that would change nothing (sRGB's own, or gamma 1/2.2 alone) is skipped. A profile made of lookup tables, a Lab connection space or CMYK is not read, and the pixels are taken as sRGB. On macOS the window's Metal layer is tagged sRGB, so the system converts what is drawn to the display's own colours. Untagged, a P3 display would show every colour more saturated than it is.
- **Animated GIFs.** A GIF of more than one image decodes every frame, each composed as it shows, into `ImageData.Animation`: frames, delays (10 ms or less counts as 100 ms, as in browsers) and plays (its loop count, or once if it has none). The image is its first frame, so `UI.Image`, `UI.Image(path)` and a canvas all play it. Its clock starts the first time a window draws it, and keeps time while the image is not drawn.
  - **Playing costs no repaint.** After each repaint the window notes which of the images it drew are animated, then wakes on a timer when the next of their frames is due and presents the kept scene again. An image culled away, or in a window that is not drawing, is not in the scene, so it costs nothing.
  - **On the GPU.** If its frames take at most `ImagePages.ResidentAnimationBytes` (32 MB) together and number at most 256, each frame is a layer of one texture, uploaded once, and a new frame only binds another layer. A larger one keeps one frame there and uploads the next as it comes.
- **Pages.** Images up to 256 px share 1,024 px pages, packed on shelves, so a hundred avatars from ten images draw in one call. Larger ones get a page each with a mipmap chain made on the CPU. An animated image gets a page of its own, without mipmaps. An image is uploaded once, when first drawn.
- **Mipmaps are made as the image is decoded**, so off the UI thread for everything loaded, and kept with its pixels: a third more memory, and a page let go and drawn again needs nothing rebuilt. They used to be made by the first draw, which held a frame up for 25 ms with a 4K photo. Images made by `FromRgba` still get them at their first draw.
- **One load a file** (`ImageLoads`). `ImageData.LoadAsync`, and so `UI.Image(path)` and `Avatar`, give everyone asking for a file the same image while it loads and while anything still holds it. The key is the full path with the file's time and length, so a changed file is read again. Each caller cancels for itself, and the load stops when the last one has. Failures aren't kept.
- **Eviction.** Pages hold up to `ImagePages.Budget` (256 MB). Past it, at the end of a frame, the images drawn longest ago are let go, never one drawn that frame.

**Paths and SVG.** `VectorPath` is an immutable outline: lines, quadratic and cubic Béziers, and arcs (made into cubics). Build one with `PathBuilder` (with rectangles, rounded rectangles, ellipses and circles) or parse SVG path data. A path is drawn by rasterizing its coverage into the text system's atlas, the same rasterizer and atlas glyphs use, then drawing it as a tinted sprite.
- **Caching.** Coverage is kept per path, transform (2×2 part and quarter-pixel offset), stroke and fill rule. Paths are equal by content, so a canvas that builds the same path on every paint finds it cached.
- **Strokes** are turned into outlines first: a quad per segment, a wedge or disc per join (miter, round, bevel), a cap per open end (butt, round, square). All are wound the same way, so the non-zero rule unions them.
- **Large paths** are cut into pieces of at most 256 px a side, each its own tile and sprite. Each piece is filled from the whole outline: a line crossing a piece's side is split where it crosses, so its slope inside stays true.
- **A full atlas is emptied.** When a glyph or a path no longer fits, the atlas is emptied and its generation moves on. A window whose kept scene drew from an older generation repaints, and one that emptied it while painting paints again at once. Whatever is still on screen is rasterized again as it is drawn. A renderer clears its atlas texture and uploads from the first tile.
- **SVG.** `SvgDocument.Parse(markup)` reads `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, `g` and `text`, with fills, strokes, opacities, fill rules, `transform` and `style` attributes, and `currentColor`. `UI.Svg(doc)` fits it in its box (`xMidYMid meet`), and `currentColor` is the node's text colour, so an icon follows `.TextColor(…)`. The XML reader is the framework's own small one: elements, attributes and the text inside `text`, with comments, processing instructions and a DOCTYPE skipped, and no DTD read. The BCL's `XmlReader` would have added 3.6 MB to the AOT executable.
  - **Gradients.** Linear and radial gradients fill and stroke (`url(#id)`, with a fallback colour), defined anywhere in the document: stops, `objectBoundingBox` and `userSpaceOnUse` units, `gradientTransform`, `spreadMethod`, focal points and `href` templates. The GPU works out the colour at each pixel. The sprite of a path's coverage names a gradient in the scene's gradient table, which maps device pixels back into the gradient's space, and the stops sit in a table of their own with no limit on how many. The coverage is the same whatever paints it, so one tile serves every colour and gradient a shape is drawn with. Box backgrounds use the same tables, still with up to four stops each.
  - **Clips and masks.** `clip-path` (with `clipPathUnits` and `clip-rule`) and `mask` (luminance, with its region and units) on shapes and groups, defined anywhere. They multiply a shape's coverage when it is rasterized, on the CPU, so a cached shape still draws as one sprite and costs nothing more a frame. A group's clip or mask applies to each shape in it, which differs from clipping the group drawn whole only where its shapes overlap at the clip's antialiased edge.
  - **Text.** `text` and `tspan`, with `x`, `y`, `dx` and `dy` (the first of each list), `font-family` (the first the system has, else serif, as browsers draw it), `font-size`, `font-weight`, `font-style` and `text-anchor`. White space collapses as CSS collapses it, or stays with `xml:space="preserve"`. Text needs fonts, so a document shapes it the first time a window draws it, with that window's text system (or at `LayOutText`). Each run's glyph outlines then become a shape, so transforms, gradients, clips and masks apply as they do to any path.
- **Canvas.** `UI.Canvas(c => …)` draws paths, rectangles and images in its box whenever the window repaints. `UI.Canvas(() => data, (c, data) => …)` redraws when what it reads changes.

**Scrolling.**
- **Scrollbars.** Scroll views draw overlay thumbs inside their border. A thumb shows while the view scrolls, stays for `ScrollbarLinger` (900 ms), then fades over 250 ms. The fade restyles the thumb's quad in the kept scene, and one timer wakes the loop when it is due to start. Drag a thumb to scroll in proportion, or press the track to page. `Scrollbars` and `ScrollbarColor` on the window set them.
- **Wheel and trackpad.** A trackpad sends pixel-precise deltas many times a gesture, with the system's momentum included, and they move the view at once. A mouse wheel's notches are not precise: the view eases through each over 120 ms, and notches that come quickly add to the target. `ScrollWheelEvent.Precise` says which a delta is.
- **Drag and fling.** `.DragScroll()` lets a press and drag on a scroll view's content scroll it, as on a touch screen. Let go while moving (speed taken over the last 80 ms) and it coasts, its speed falling by e every 0.325 s, until slow or at an end. A press stops a coasting view; a drag is never a click. With other nodes that want the drag inside it or around it, [one of them has it](text-input.md#keyboard-focus-text-fields-and-text-areas): a strip that scrolls sideways takes the drags that go sideways, and the page the rest.
- **Into view.** `node.ScrollIntoView(ScrollAlign.Nearest | Start | Center | End, animate)` scrolls every scroll view around the node, after the next layout, so a node just added can be scrolled to. Tab does it for the node it focuses.
- **Keys.** A key no node takes scrolls the innermost scroll view holding focus (the focused node, if it is one) that can move that way, gliding as a wheel notch does: the arrows by 40 px, Page Up and Page Down by seven eighths of the view, Space and Shift+Space likewise, and Home and End to the ends. A view already at its end that way leaves the key to the view around it. A text field keeps its keys, Space included, and a key with a modifier is left to the app.
- **State as a signal.** `view.ScrollState()` reads a scroll view's offset (clamped to its content, as it shows), its content's size and its own as a signal: a binding that reads it runs again when the view scrolls, and after a layout that resizes the view or its content, in the same frame, as `BoundsIn` does. `ByUser` says whether input moved it last (the wheel, a drag or fling, keys, its scrollbars, Tab bringing a node into view) or code did (`ScrollOffset`, `ScrollIntoView`). An offset that code sets on a view still to be laid out, such as one it has just given a height, is told after that layout, with the size it goes with.
- **Elastic ends.** Where the platform's conventions say so (`PlatformConventions.ElasticScroll`, on for macOS and iOS), a trackpad scrolled past a view's end stretches it, each pixel further pulling it less, as AppKit's rubber band does. Pushed back, the view lets go of the stretch before it scrolls on. Once nothing pulls it for 80 ms, or the momentum after the fingers lift arrives, it springs back. Momentum that reaches an end bounces the view out and back at the momentum's speed, and the rest of that momentum is spent, as AppKit stops it. The stretch moves what the view holds as it paints, a repaint like any precise scroll, and lays nothing out.
- **Scrollbars of its own.** `.Scrollbars(false)` keeps the window's overlay bars off a view that draws its own, a scroll area's ([the headless primitives](components.md)).

**What it costs**, measured by `bench drawing` on one thread after warm-up (Apple M5 Pro, .NET 10). Frames run on a host with no GPU, except the last two:

| operation | median µs | allocated |
|---|---:|---:|
| rasterize a 48 px star path (cache miss) | 2.9 | 0 B |
| stroke a 48 px circle, 4 px wide (cache miss) | 21.7–21.9 | 0 B |
| draw a cached path (lookup and one sprite) | 0.072–0.073 | 0 B |
| parse the same path again and draw it (cached: equal by content) | 0.56 | 760 B |
| parse a one-path SVG icon | 0.82–0.84 | 2,608 B |
| draw a 48 px icon with a radial gradient (cache miss) | 2.6–3.4 | 0 B |
| draw a 48 px icon clipped by a circle and masked by a gradient, with a label (cache miss) | 17.5–18.2 | 0 B |
| parse an SVG icon with a label and lay out its text | 7.3–7.6 | 23 KB |
| place an image already in a page | 0.003 | 0 B |
| decode a 256 px PNG | 1,452 | 1.08 MB |
| decode the same PNG in Display P3 (converted to sRGB) | 1,496–1,505 | 1.08 MB |
| convert 1 MP from Display P3 to sRGB, four pixels at a time (as decoding does) | 2,203–2,211 | 0 B |
| convert 1 MP from Display P3 to sRGB, a pixel at a time | 10,329–10,365 | 0 B |
| decode a 128 px animated GIF of 12 frames | 1,310–1,323 | 886 KB |
| frame: 1 of 100 cards fades (its layer rewritten) | 0.066 | 0 B |
| frame: all 100 cards fade together | 4.0 | 0 B |
| frame: the same window painted from scratch (a fade without layers) | 210 | 0 B |
| frame: 20 boxes turn (their layers moved in place) | 1.3–1.4 | 0 B |
| frame: a card of 100 nodes turns (its layer moved in place) | 0.15–0.16 | 0 B |
| frame: the same card painted afresh each turn | 12.4–13.8 | 0 B |
| frame: 100 clipping cards painted, square (a mask only) | 13.3–14.0 | 0 B |
| frame: 100 clipping cards painted, rounded (a clip layer each) | 14.7–14.9 | 0 B |
| frame: 100 SVG icons with a radial gradient painted | 12.4–12.7 | 0 B |
| frame: 100 SVG icons clipped, masked and labelled painted | 17.7–18.5 | 0 B |
| frame: a list scrolls 30 px (precise: a repaint) | 5.3–5.7 | 0 B |
| frames: one scroll, then 4 frames of its scrollbar fading (restyles) | 6.1 | 0 B |
| GPU frame: 100 round avatars from 10 images, repainted | 1,770–2,154 (GPU 1.53 ms) | 0 B |
| GPU frame: 100 SVG icons, repainted | 1,685–1,715 (GPU 1.53 ms) | 0 B |
| GPU frame: 100 SVG icons with a radial gradient, repainted | 1,705 (GPU 1.53 ms) | 0 B |
| GPU frame: 20 GIFs of 128 px step a frame, every frame kept as a layer | 1,617–1,618 (GPU 1.52 ms) | 0 B |
| GPU frame: the same, each frame uploaded | 1,785–1,802 (GPU 1.53 ms) | 0 B |
| GPU frame: a 480×270 GIF steps a frame, every frame kept as a layer | 1,600–1,605 (GPU 1.52 ms) | 0 B |
| GPU frame: the same, each frame uploaded | 1,736–1,741 (GPU 1.52 ms) | 0 B |
| GPU frame: 300 cards, repainted | 1,773–1,788 (back to back: 0.11 ms) | 0 B |
| GPU frame: the same under a frosted panel (blur 20 px) | 2,052–2,058 (back to back: 0.18 ms) | 0 B |
| GPU frame: the same under 5 frosted panels, overlapping | 3,475–3,491 (back to back: 0.55–0.56 ms) | 0 B |

A fading card costs 0.07 µs a frame where repainting the window costs about 200 µs; a turning card of 100 nodes costs 0.15 µs where painting it afresh costs about 13 µs, and 20 turning boxes went from 7.2 µs (a repaint each frame) to 1.3. Under Native AOT the turns take 1.8 and 0.18 µs. A rounded clip costs about 10–20 ns a card more than a square one. The avatars and the icons each take one draw call, with or without gradients. Their frame time is the GPU's (clearing and drawing 2,560 × 1,600 px, waited for), not the CPU's. Under AOT a clipped, masked and labelled icon misses in 19–20 µs, and the frames of 100 icons take 15.1 (gradients) and 19.7 µs (clipped, masked and labelled).

A frame that waits for the GPU takes one of two times that follow the GPU's clock, not its work, so the backdrop rows also give the time a frame takes when 100 are sent back to back and waited for once: a frosted panel adds 0.07 ms of GPU work at 2,560 × 1,600 px, and five overlapping ones add 0.44 ms, the same under JIT and Native AOT. Neither allocates.

> **SVG gradients, clips and masks: how each was chosen.** Each was built at least two ways, timed under the JIT and Native AOT, and the one that allocated least, then ran fastest, kept.
> - **Gradients.**
>   - *Kept: the colour worked out on the GPU from a gradient table.* A 48 px icon with a radial gradient misses the cache in 2.5–2.7 µs and allocates nothing, as a plain icon does. A frame of 100 takes 11.2–12.0 µs. Its coverage takes 1 byte a pixel in the 2,048 px mono atlas and serves every colour.
>   - *Rejected: the gradient baked into a colour tile on the CPU.* A miss took 19.6–20.8 µs and allocated 13 KB, a frame 16.0–16.2 µs. It takes 4 bytes a pixel in the 1,024 px colour atlas, and a tile per colour. The GPU's time was the same, 1.52–1.53 ms.
>   - WebGPU gives a shader stage 8 storage buffers by default, and the stop table would have been the ninth. Sprites, colour sprites and images now share one buffer, in regions each drawn from its own instance offset.
> - **Clips and masks, multiplied into the shape's coverage on the CPU.** The GPU still draws one sprite, and a cached shape costs what any path does. A clip in the renderer would need arbitrary paths as clips there and would cost every frame.
>   - *Kept: a mask kept as luminance times alpha, one float a pixel.* Source-over is linear in each premultiplied channel and luminance is their weighted sum, so that is all composing a mask's shapes needs. Its gradients' stops go in a 256-entry table, within half a step of 8-bit coverage, and a linear gradient's position steps along each row. A miss for an icon clipped by a circle and masked by a gradient went from 44 to 17.5–18.2 µs. A solid mask's share fell from 15.6 to 3.2 µs, a gradient mask's from 32 to 6.7.
>   - *Rejected: a mask composited in four floats a pixel, its gradient's colour worked out at each pixel:* the 44 µs above.
>   - *Kept: a rectangle around the whole tile covers it without being rasterized.* Mostly a mask's region.
> - **The parser's state.** Parsing a one-path icon allocates 2,608 B, against 2,160 B before gradients. The state copied for each element names gradients by their url and carries only colours (3,216 B while it carried whole paints), and the collections for gradients, clips, masks and text are made only when a document has them.

> **Colour profiles and animated GIFs: how each was chosen.**
> - **Converting colour.** Both ways allocate nothing and give the same bytes (a test checks every channel of 1,001 random pixels).
>   - *Kept: four pixels at a time in 128-bit vectors.* The curves are looked up a lane at a time, and the matrix and clamps work on four pixels at once. A megapixel converts in 2.2 ms (2.25 under Native AOT), so a 256 px PNG in Display P3 decodes in 1.50 ms against 1.45 ms for one that needs nothing.
>   - *Rejected: a pixel at a time*, 10.3 ms a megapixel (9.9 under Native AOT).
> - **Where conversion happens: once, as the image is decoded.** The pixels are in sRGB from then on, so pages, mipmaps and shaders need nothing new. Converting in the shader would cost every pixel of every frame, and would need a profile per page.
> - **A GIF's next frame.** Both ways allocate nothing a frame and repaint nothing: a timer wakes the window, which presents its kept scene again. The window's frame is mostly the GPU's 1.52 ms.
>   - *Kept, while the frames fit a budget: every frame a layer of one texture,* and a new frame only binds another layer. Twenty 128 px GIFs step a frame in 1.62 ms, and a 480×270 GIF in 1.60 ms, under the JIT and Native AOT alike.
>   - *Kept, past the budget: one layer, the next frame uploaded into it.* It costs 130–180 µs more a step (1.79–1.81 and 1.73–1.74 ms) and holds one frame on the GPU, not all of them. Past 32 MB of frames, memory matters more than that time. A GIF of more than 256 frames is uploaded too, because WebGPU only promises 256 layers.
>   - *Not built: each frame placed as an image of its own, the sprite's texture coordinates moved.* The scene would need editing in place for every frame, and a subtree replayed from the last scene would move the sprite, so the window would have to follow it.

> **Backdrop blur: how it was chosen.** Three ways were built, timed on a GPU frame of 300 cards under one frosted panel and under five overlapping ones (blur 20 px, at 2,560 × 1,600 px, frames sent back to back), under the JIT and Native AOT. None allocates on the CPU, so the GPU's time decided. The page alone takes 0.11–0.12 ms.
> - *Kept: the region shrunk by a box filter in steps of 2 or 4, then a separable Gaussian, a blur for each backdrop.* 0.17–0.19 ms with one panel, 0.55–0.58 with five. Within 1–2 levels of a true Gaussian from radius 1 to 70.
> - *Rejected: a dual Kawase filter*, halving the region five times and doubling it back, each step sampling between texels. 0.21–0.23 ms with one panel, 1.02–1.04 with five; it was 1.18 until the backdrop's shape took the last doubling itself. Each pass costs about 17 µs with five panels whatever its size, and a radius of 20 px takes nine; probed with the level count forced, every level added two passes' worth. Its shape also differs from a Gaussian, by up to 12 levels at a radius of 3.
> - *Rejected: one blur for every backdrop in a frame*, made where the first is drawn. With five panels it took 0.31 ms (Gaussian) and 0.39–0.40 (Kawase), but a backdrop drawn later doesn't see what was drawn after the first: a frosted popover over a frosted toolbar would blur the page without the toolbar.
> - *Changed after measuring: the shrink in steps of at most 4.* Shrinking by 16 in one pass, 64 samples in a loop for each of 2,600 pixels, made the Gaussian slower than Kawase (0.30 ms with one panel). Splitting it took it to 0.18.
> - *Changed after measuring: an empty primitive list skips its sort.* A sixth kind of primitive made every window mount allocate 1,048 B more, the count array the counting sort grew for an empty list. Skipping the sort when a list is empty took that away, and the same for the image, colour-sprite and shadow lists of windows that draw none: a window's first frame now allocates 4 KB less than before backdrops.
> - *Changed after testing: no shrinking for a blur 6 px wide or less.* At radius 1 shrinking by 2 and scaling back up spread the blur by twice what was asked.
> - *Changed after testing: the backdrop's draw order from everything within three radii of its box.* Taken from its box alone, a box drawn before it just outside it could take a higher order, and its colour didn't reach the blur's edge.
> - *Not built: one pass end for backdrops that don't reach each other.* Ending the pass costs about 0.024 ms and the copy 0.013 ms; the blur is the rest. Panels side by side, a sidebar beside a toolbar, reach each other within three radii anyway.
