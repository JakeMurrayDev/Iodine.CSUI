# Audit 5 · What an iPhone app needs

**The foundation is what an app can't add from outside: when to draw, what the system covers, whose finger it is, and whether anyone is looking.** Those four are built, and so are text editing and VoiceOver, which are one design. Everything the system shows in its own sheet, and everything that needs an entitlement, stays with the app.

[How it works](../../design/ios.md) · [The sample](../../../samples/Iodine.CSUI.Phone) · [Running it](../../running.md#phone) · [Limitations](../../limitations.md)

| Scope | Evidence |
| --- | --- |
| Baseline | `4df699a` with the first iPhone proof on top, 29 December 2026 |
| Tools | Xcode 27.3, the iOS 27.3 SDK, .NET SDK 11.0.100 with the iOS workload 27.3.11109, SDL 3.5.0 as ppy.SDL3-CS 2026.1002.1 ships it. The foundation was then built on 2026.1217.0 |
| Tried on | The iOS 27.3 simulators of iPhone 18 Pro, iPhone 17, iPhone 17e, iPhone Duo and iPad mini. No real device: [what only one can settle](#what-only-a-real-iphone-can-settle) |
| Method | The framework's code and SDL's UIKit source for what works today, Apple's documentation and the SDK's headers for what iOS asks, and small runs in the simulator where the two left doubt |

Each capability has a place. **The framework** has it if every app needs it and an app can't add it itself. **An optional package** has it if many apps want it and it brings weight or a permission with it. **The app** has it if .NET's own iOS bindings already reach it: an iPhone project can call any UIKit class beside Iodine.

## 1. The foundation

Without these an app is wrong on every iPhone, or can't be shipped.

| Capability | Before | What it took | Why it is underneath |
| --- | --- | --- | --- |
| **Sleeping when idle** | An idle app took 8 % of a processor core: SDL's wait looks for events a thousand times a second | Sleep in the system's own run loop. No change to `Platform.Run` | The loop is the framework's. An app can't fix its battery cost from outside |
| **Frames with the display** | Frames began when the last was done, and waited for a surface on the main thread. A second display link, SDL's, never stopped | A display link of the window's own scene, running only while frames follow one another | It decides how old the input in a frame is, and whether a 120 Hz screen may slow down |
| **Active, inactive, background** | Drawing stopped as soon as Control Center came down, and nothing told the app | `Platform.AppState` and its event. Drawing goes on while inactive. The GPU is idle before the system is told the app is ready to sleep | iOS fails GPU work from the background, and the app has about 5 seconds to save |
| **Memory warnings** | Not heard | `Platform.MemoryLow`; the framework gives back what it can make again | An app over its limit is ended without another word |
| **Links and documents** | Lost | `Platform.Opened`, which has the window each is for and keeps what the app was started with until someone listens. Web links that arrive while it runs, which that SDL dropped, are heard too: a newer one passes them on | At a cold start they are given once, before the app has built anything |
| **Safe area** | Content went under the camera and the home bar | `PlatformWindow.Insets` and `SafeArea()` on a node. The root keeps clear by itself; a screen that draws to the edges says so | Every popup, drawer and toast has to know it. On an iPhone Duo it is uneven: 84 points at the right and none at the top |
| **On-screen keyboard** | SDL pushed the whole window up, top bar and all | The keyboard's height as an inset, frame by frame as it slides. What has focus scrolls into view | Its curve isn't documented, so it has to be read from UIKit on each frame |
| **More than one finger** | The first finger was a mouse. A touch that iOS took back was a click | Each finger has a number and its own press, every view scrolls under one, and two pinch. A touch taken back is cancelled | Presses, scrolling and pinching have to agree on whose finger is whose |
| **Settings** | Dark mode only | Text size, reduced motion, contrast and transparency, live | They go through the preferences every component already reads |
| **Hardware keyboard shortcuts** | Ctrl, as on Windows | ⌘, as on a Mac | An iPad with a keyboard is common, and iPhones take one too. ⌘Z also undid in SDL's hidden field, and typed 64 spaces into the app's |
| **Status bar** | Dark text on a dark app | Light or dark by the window's background | SDL owns the view controller, so an app can't set it |
| **Starting** | Half a second of black between the launch screen and the first frame | The views under the drawing have the window's background | An empty Metal layer is black, and it is SDL's |
| **Libraries in a package** | Built by hand, named in the sample | A package with wgpu as an xcframework, its privacy manifest, and the keys iOS asks of every app | An iPhone project should be a few lines |

What iOS refuses without, all in place: a scene manifest (an app built with the 27 SDK doesn't start without one), a launch screen, libraries wrapped as frameworks with a minimum version, and a privacy manifest for each of them. `CADisableMinimumFrameDurationOnPhone` isn't required, but without it an iPhone never goes above 60 Hz.

**Built since**, in December 2026:

| Capability | Before | What it took | Where, or why it is underneath |
| --- | --- | --- | --- |
| **[Text editing](../../design/ios.md#text)** | Typing through a hidden field of SDL's that never saw our text. Chinese, Japanese and Korean showed nothing until a word was chosen, and with a hardware keyboard a correction was added after the word. No handles, loupe, edit menu or autofill | A view of ours that implements `UITextInput`, with `UITextInteraction` on it. `Traits` says what a field holds | The text and where it is drawn are the framework's |
| **[VoiceOver, Voice Control, Switch Control](../../design/ios.md#voiceover-voice-control-and-switch-control)** | Nothing: the whole screen was one silent picture | AccessKit's iOS adapter, with its methods put on SDL's view by us so that native views can be named beside the drawing | Text is read and edited through the `UITextInput` view, so the two are one design |
| **[Paste without a question](../../design/ios.md#pasting)** | Reading the clipboard from code makes iOS ask the user | The edit menu's Paste, and `PasteButton`, which has a `UIPasteControl` over a node | Only a control of iOS's own is trusted, and it has to follow the layout |
| **Touch feedback** | None | UIKit's three generators, prepared as the finger comes down. The framework's controls play by themselves, under a finger only | Framework |
| **Share sheet, file and photo pickers** | `Dialogs` said files can't be chosen | `UIActivityViewController`, `UIDocumentPickerViewController` and `PHPickerViewController`, with the leave to a picked file held until the app ends | Framework: 16 KB in an app that uses none of it, and nothing more linked |
| **The fold and the corners** | The window followed a Duo as it opened; nothing knew where the fold is | More insets. Popups stay on one side of the fold. Tried on a closed Duo only | Framework |
| **Heat and Low Power Mode** | The system lowered the frame rate itself, and the display link followed | Signals, on macOS too. The framework no longer asks for 120 Hz then; blur and shadows are left to the app | Framework |
| **[Native views inside a screen](../../design/glass.md)** | Not possible | A node that shows a `UIView`, in the same frame as what is drawn around it. A second Metal layer over it, only while something is drawn there | Framework, on macOS too: for maps, web pages, video and ads |
| **[Liquid Glass](../../design/glass.md)** | None | Drawn by the framework on every platform, and Apple's own behind the same node, which is the only glass that shows a hosted view | Framework |
| **[Wide colour and HDR](../../design/colour.md)** | sRGB, tagged as such | A layer of 16-bit floats in extended sRGB, for a window that asks; Display P3 colours, light above white, and photos that keep both. How much brighter the screen can go now is a signal | Framework, on macOS too. Windows and Linux [lack a pass](../../design/colour.md#windows-and-linux) |
| **Trackpad and mouse** | Clicks and hover. Scrolling had no phases or coasting, and the pointer kept one shape | [Two pan recognizers with scroll types and a pointer interaction](../../design/ios.md#a-trackpad-and-a-mouse). A trackpad scrolls with the fling and spring a finger has, and a node gives the pointer a shape or is highlighted, lifted or grown by it | Framework |
| **Pencil** | SDL's one sample a frame, with position and hover | [Pressure, lean, roll, hover and the samples between frames](../../design/text-input.md#pens) on every pointer event, for tablets on a desktop too, and the double tap and squeeze with what the person chose for them | Framework |
| **Drags between apps** | Inside the app only | [The system's own drags](../../design/ios.md#drags-between-apps) behind `DragOut` and `OnDrop`, with several items and files written only once they are wanted | Framework |
| **Long-press menus** | Only those the app draws | [`NativeContextMenu`](../../design/ios.md#long-press-menus), from the menu bar's items, on macOS and Windows as well | Framework |
| **[Moving between screens](../../design/screens.md)** | Nothing: an app showed one page in place of another | A path the app owns and a stack that follows it, with UIKit's swipe back, springs and shade, measured from its own. The keys, the mouse's back button and VoiceOver's scrub go back too | Framework: it takes part in the contest over a finger, and in focus |
| **Several windows on an iPad** | One, which resized | A window of SDL's in a scene each, opened by the app or by the person, and `Platform.WindowRequested`. SDL's rule of one window for each display is met with stand-in displays | Framework |
| **Restoring windows** | Left to the app | The system reopens an iPad app's windows. `RestoreKey` says what each showed | Framework. What was on the screen inside a window stays with the app |
| **A window on another display** | The system mirrored the device | `WindowOptions.ExternalDisplay`. Not tried with a display | Framework |
| **[An iPhone's look](../../design/skins.md#the-iphone-and-ipad-skin-iodinecsuiskinsios)** | Components without one | A skin measured from UIKit: buttons, switches, fields, wheels, dates, menus and alerts, then [what a screen is made of](../../design/skins.md#screens-lists-bars-tabs-sheets): lists with swipes and editing, bars, tabs, sheets and pull to refresh, on the framework's glass. A wheel among the headless components, and a pen that presses as a finger | Its own package, as for the Mac and Windows |

[How touch feedback, files, the fold and power work](../../design/ios.md#touch-feedback), and what was decided.

## 2. What comes next

In the order to build them.

| Capability | Today | What it needs | Where |
| --- | --- | --- | --- |
| **A split view on an iPad** | Lists, tabs with a sidebar, and one stack of screens | Columns for the sidebar, the list and what it opens, which become one stack in a narrow window: a path cut in three, and screens that go from one stack to another alive | Framework, then the skin |
| **Iodine inside a UIKit or SwiftUI app** | Not possible: SDL starts the app | A view that draws without SDL. .NET has no supported way to start from a Swift app's `main` yet | Later, once .NET has |

## 3. What stays with the app

| Capability | How an app does it |
| --- | --- |
| Notifications, local and pushed | `UNUserNotificationCenter`. SDL's local ones already work through `Notifications`; pushes need a certificate and a server |
| Restoring where the user was | Save on `AppState.Background`, read at start. On an iPad `PlatformWindow.RestoreKey` says which window is which |
| Work in the background | `beginBackgroundTask` and `BGTaskScheduler`, begun before the app goes to the background |
| Camera, location, contacts, purchases | Their own frameworks, each with a sentence in `Info.plist` saying why |
| Universal links and shared groups | An entitlement and a file on the app's website. The link then arrives in `Platform.Opened` |
| Widgets, Live Activities, the Dynamic Island | SwiftUI in an extension, which Apple requires. They share data with the app through a group |
| Which orientations, iPad or not, icons, the store page | `Info.plist` and App Store Connect. iOS 27 treats orientations as a wish, and resizes iPhone apps in iPhone Mirroring and on iPads |

## What decided the design

- **The app's `Main` still runs the loop.** UIKit could own it, with our `Main` returning after it opens a window. Then `using var window` would close the window at once, and iPhone apps would be written unlike all others. Sleeping in the system's run loop from inside ours gives the same rest: with a clock that ticks once a second, 0.5 % of a core under Native AOT and 1 % on the ordinary runtime, against 8 % before.
- **The keyboard is followed, not predicted.** iOS tells the keyboard's last frame, a length and a curve with the number 7, which no document explains. A hidden view tied to `keyboardLayoutGuide` is moved by UIKit itself, so reading where it is drawn gives the keyboard's place on each frame, whatever the curve, also in a rotation.
- **Inactive isn't background.** SDL calls resigning active "will enter background" and marks the window minimized. Stopping there would freeze the app under Control Center, a call or the app switcher.
- **SDL stays, for now.** It gives the scene, the Metal layer, touches, the pencil, and hardware keyboards, and most gaps closed from our side in a few lines. The text view is the first part that replaced a piece of it.

## What only a real iPhone can settle

- **120 Hz.** The simulator shows 60. Whether the display link gets the full rate after a touch, and lets the screen slow down when nothing moves.
- **Battery and heat**: the cost of an hour of scrolling, and of an hour idle.
- **Memory**: how much an app may take before iOS ends it, and whether the warning comes in time.
- **Speed of the GPU and launch time.** The simulator runs on the Mac's own.
- **Touch as it feels**: slop, the length of a long press, palms, and how a flung list coasts.
- **Pencil, haptics, dictation** and a real input method, which the simulator hasn't or only pretends to have. Of the Pencil: whether strokes keep up with the tip, how far the predicted samples are off, and the squeeze.
- **A real trackpad and pointer**: whether a list coasts and stops under it as the system's do.
- **Drags by hand**, to and from Files and other apps, with several fingers, and how a long press, a drag and scrolling share a finger.
- **Glass and native views in motion**: whether they stay in step at 120 Hz, what a second full-screen layer costs a phone's battery, and Apple's glass where it leans with the phone, which a simulator can't.
- **Light above white.** The simulators have none, so it was read back rather than seen: how it looks, how fast the room for it comes and goes, how it follows the screen's brightness, and what it costs the battery. Screenshots are in sRGB, so Display P3's colours want a look too. And whether an iPhone's own photos bring their light: the simulators leave out every gain map.
- **Signing and the App Store's own checks**, which run on an upload.
- **iPhone Duo's panels.** Its simulator draws the inner screen at a size larger than the panel Apple lists.
