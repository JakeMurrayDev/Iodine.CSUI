# Wide colour and light above white

sRGB is a small set of colours. An iPhone's screen, an iPad's and a Mac's show stronger reds, greens and oranges, Display P3's, and light several times as bright as the white of a page. A window shows both once the app asks. One that doesn't ask is drawn as it always was: the same pixels, in the same memory.

```csharp
new WindowOptions { Title = "Photos", ColorRange = ColorRange.High };      // or window.ColorRange = …, at any time
Div().Bg(Rgba.P3(1, 0.2f, 0.1f));                                         // a red sRGB doesn't have
Div().Bg(Rgba.White.Brighten(3));                                         // three times the light of the page's white
Image("beach.heic", ColorRange.High);                                     // a photo with all its colours and its light
Text(() => $"{node.ScreenColors().Headroom:0.0} × white");                // what the screen has room for now, a signal
```

## A window's range

`Standard` is sRGB. `Wide` adds Display P3's colours, and `High` light above white as well. The app says which, for a window, and may change it while the window is open: an app of photos asks for good, another for as long as it shows something that needs it.

- **What it costs is memory:** 8 bytes a pixel in place of 4, in each of the three surfaces a window has. That is 38 → 76 MB on an iPhone 17 Pro and 90 → 179 MB for a 3456 × 2160 window on a Mac. The time to draw is the same within the noise ([below](#what-it-costs)).
- **It is taken only where it shows.** On a screen with sRGB's colours and no room above white, a window that asked keeps 8 bits. Moved to a better screen it changes over at the next frame, and back again.
- **Each window asks for itself** and goes by its own screen. One on no screen, as an iPad's is while it waits for a scene or once the system took its own away, keeps what it had and reads the screen anew with its next frame.
- **What a screen shows** is `PlatformWindow.ScreenColors`, and `node.ScreenColors()` as a signal: whether Display P3 shows, how many times as bright as white the screen can go now, and how many at best.

## What a colour is

`Rgba` is still four floats, in *extended* sRGB: its curve goes on past 1, and is mirrored below 0. Display P3's red is (1.093, −0.227, −0.150). White and everything sRGB has keep their numbers.

- **So nothing else had to change.** Mixing, opacity groups, blurs and gradients work on the numbers they always did, and a page with sRGB's colours looks the same in every range: at most 1 level of 255 differs, 2 through ten frosted panels, from the finer steps.
- **Where a colour is kept in 32 bits,** a gradient's stop, a shadow, a border with four sides, it stays that small. One beyond sRGB is packed as Display P3 with 7 bits of alpha, and one brighter than white with coarser steps, up to 8.35 times white.
- **`Brighten` multiplies light,** not the numbers, so 2 is twice the light, and the hue stays.

## Brighter than the screen can go

How far a screen can go changes: a phone's has room above white while its brightness is low, and little in the sun. The framework reads it at each frame and draws what is too bright as bright as it can be.

- **Colours are dimmed, not cut off.** Cut off a channel at a time, a bright orange turns yellow. Dimmed, all channels alike and in linear light, it stays orange. On an 8-bit screen the same is done for sRGB's channels.
- **Photos keep their detail.** What a photo has below half the room is as it is. From there its light is drawn closer together, so its brightest pixel gets all the room there is and the clouds beside the sun don't become one white patch. A photo that fits isn't touched.
- **The interface stays where it is.** White is 1, whatever is brighter beside it.
- **In a window that didn't ask,** a colour is cut off to sRGB before its alpha, so half of something four times as bright as white shows as half of white.

## Asking the screen for light

macOS and iOS make room above white for a layer that asks (`wantsExtendedDynamicRangeContent`), and it costs power whatever the layer holds. So a window asks only while something in its last frame is brighter than white, its background among it, and stops at the first frame without. Brighter means by 2 % or more: Display P3's plain blue comes out a rounding above 1. Wide colour doesn't need it: a layer of 16-bit floats shows Display P3 without.

- **Saving power wins.** In Low Power Mode, on a hot device, and where iOS 26 says an app should hold back (`hdrHeadroomUsageLimit`), there is no room above white: `Headroom` is 1, and what is brighter is drawn as white is.
- **Whether to ask is worked out at every pass of the loop, drawn or not.** The system says that the headroom is 1 until a layer asks for more, so nothing changes in what it says once Low Power Mode is off again, and a window that is still has nothing to draw. The window hears of power and heat from their notifications, and of iOS 26's limit as a change of the window's trait.
- **The room comes slowly,** over a second or so, and iOS says nothing as it does. The window looks 60 times a second for 2 seconds after it starts or stops asking, then twice a second while something bright shows and the window is seen. It draws again only if what it shows would look different. With nothing bright in it, it looks at nothing between frames.
- **`Headroom` may say 1 until something bright shows,** as many screens make room only then. `MostHeadroom` is the one to ask whether it is worth it to load a photo's light.

## Photos

`Image(path, range)`, `ImageData.Decode(bytes, range)`, `ImageData.LoadAsync(path, range)` and `PickedMedia.LoadImage(maxSide, range)` keep the colours a file has. Without a range they decode to sRGB, as before.

- **Colours.** On macOS and iOS the system decodes, whatever the format and the profile. Elsewhere, PNG and JPEG files keep theirs through a profile of the matrix and curve kind.
- **Without a range** the framework reads the formats it knows itself, the same on every platform, and on macOS and iOS leaves the others to the system: HEIC, WebP, TIFF.
- **Upright,** by every way in, with a range and without. A phone held upright writes its photos on their side with a note in the file that says so (Exif's orientation, in a JPEG or a PNG). The system's decoder follows it, and the framework does for the files it reads. A photo turned so takes its size again in memory while it is decoded.
- **Light, with `High`,** on macOS and iOS: a photo with a gain map, as phones take, and one in PQ or HLG. The gain map needs iOS 17 or macOS 14; before, such a photo is its ordinary self.
- **Memory.** An opaque wide image takes 4 bytes a pixel, as an ordinary one does: 10 bits a channel over −0.75 to 2.5, in steps finer than 8 bits'. One with transparency takes 8. An image that turns out to hold nothing beyond sRGB is kept as an ordinary one. One over 8,192 pixels a side is made smaller as it is read, a strip at a time, so it is never whole in memory in more than 8 bits.
- **`ImageData.Pixels` is always 8-bit sRGB,** made when first asked for. What leaves the app is made from it: shared pictures, notifications, a tray's icon.
- **Animated images** are always in sRGB, and so are an `ImageStream`'s frames.
- **Made in code:** `ImageData.FromColors(width, height, colors)`.

## Glass and the system's views

The framework's glass bends and tints within sRGB, whatever lies under it. A strong red under it is sRGB's red, and light above white is white. The system's own glass and hosted views show what they always do, and the layer over them has the window's colours.

## What it costs

`bench color`, on an M5 Pro. The same scenes drawn into 8 bits and into 16-bit floats:

| Scene | 8 bits | 16-bit floats | Pixels that differ | By at most |
|---|---:|---:|---:|---:|
| Table, 3456 × 2160 | 0.300 ms | 0.295 ms | 0.13 % | 1 of 255 |
| Gallery, 3456 × 2160 | 0.241 ms | 0.243 ms | 0.22 % | 1 |
| A phone's page, 1206 × 2622 | 0.217 ms | 0.197 ms | 5.66 % | 1 |
| The same with ten frosted panels | 2.367 ms | 2.472 ms | 20 % | 2 |
| The same with ten pieces of glass | 2.397 ms | 2.295 ms | 17 % | 1 |

The time differs by less than two runs do. Changing a window's range takes 4 to 9 ms once, for [the pipelines](architecture.md) of the new one with the corners the window shows; changing back takes none. Images and glyphs stay on the GPU.

A photo that fills such a window, with its smaller versions, drawn by a small Metal program made to choose between them:

| Texture | Time | Memory |
|---|---:|---:|
| 8-bit sRGB, as ordinary images have | 0.357 ms | 41 MB |
| 10 bits, as wide ones have | 0.343 ms | 41 MB |
| 16-bit floats, as wide ones with transparency have | 0.433 ms | 81 MB |

## Windows and Linux

A window there shows sRGB's colours, whatever it asks for, and `ScreenColors` says so. Stronger colours and photos are drawn as the nearest sRGB has. What the wgpu in use (0.19.4) could present, and what is missing:

- **Direct3D 12** takes a surface of 16-bit floats and never sets its colour space. DXGI then takes it as scRGB: *linear* light, where 1 is 80 nits rather than the desktop's white.
- **Vulkan,** which draws on both by default, offers that surface only where the driver lists it with `EXTENDED_SRGB_LINEAR`. It is linear too.
- **Missing: one more pass.** The window's encoded colours would be drawn into a texture of their own, then turned to linear light times the desktop's white level. SDL gives the level and the room above it (`SDL_PROP_WINDOW_SDR_WHITE_LEVEL_FLOAT`, `SDL_PROP_WINDOW_HDR_HEADROOM_FLOAT`) and says when they change. That is 8 bytes a pixel more, and a full-window pass a frame.
- **Not built, as nobody could look at it.** With the level wrong by a little, the whole interface is too bright or too dark. It takes a PC with an HDR screen, once with HDR on in Settings and once off.

> **Decisions**
> - *Kept: 16-bit floats in extended sRGB.* *Rejected: 8-bit Display P3.* Every existing colour would be converted and blend differently, steps would be coarser than today's, and there is no light above white. *Rejected: 10 bits,* with 2 bits of alpha: no see-through window, and no layer over the system's views. *Not possible: Apple's XR formats,* half the size, which wgpu doesn't have.
> - *Kept: the app chooses, a window at a time.* *Rejected: a window that changes by itself when a wide photo comes.* Most photos on an iPhone are Display P3, so an app that never asked would pay double for showing one.
> - *Kept: `Rgba` with numbers outside 0 to 1.* *Rejected: a second colour type,* or a colour space beside the four floats. Every style, theme and animation takes an `Rgba`, and each would need the other as well.
> - *Kept: brightness measured in the screen's own primaries.* Measured in sRGB's, Display P3's plain red is 9 % too bright, and would be dimmed on the screens that have it.
> - *Kept: too bright a colour is dimmed in the vertex shader* for most boxes and all glyphs. Borders, shadows, gradients and photos do it at each pixel. The shaders of a window that didn't ask have none of it but a clamp, which graphics cards do as part of another instruction.
> - *Kept: photos in 10 bits with a scale.* *Rejected: 8-bit Display P3, converted at each pixel:* slower, with coarser steps, and without light above white.
> - *Kept: photos keep their colours only when asked.* In a window of sRGB's colours they would be work for nothing.
> - *Not used: `contentsHeadroom`* (iOS and macOS 26), which tells the system how bright a layer gets, to save power. It couldn't be tried without a screen that shows it.
> - *Guarded: wgpu asks for `wantsExtendedDynamicRangeContent` on every layer it sets up,* which Apple's headers have from iOS 16. An unknown method ends the app, so on iOS 15 the framework first gives the layer's class the two methods, if it hasn't got them.

What doesn't work yet is in [limitations](../limitations.md).
