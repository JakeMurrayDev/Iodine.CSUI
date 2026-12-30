# Screens: a path, a stack that shows it, and going back

A phone shows one screen at a time and remembers how the person got there. The app owns that as a path, and a stack shows the path's last screen, moves between screens, and goes back with a finger. It is behaviour alone: bars, titles and tabs are the app's or a skin's.

```csharp
var path = new ScreenPath<Place>(new Inbox());
var stack = new ScreenStack<Place>(path, screen => screen.Value switch
{
    Inbox => InboxPage(onOpen: id => path.Push(new Message(id))),
    Message m => MessagePage(m.Id),
    _ => throw new UnreachableException(),
})
{ Title = place => place.ToString()! };

return Div().SizeFull().Children(stack.Host(Div().SizeFull()), Bar(stack));
```

- **The path is the app's.** `ScreenPath<T>` holds values of the app's own type, the root first, and never fewer than one. `Push`, `Pop`, `PopTo`, `PopToRoot` and `Set` change it. `Set` is for a link that opens three deep, or for what was open when the app was last ended: `Screens` is an immutable array to save. Reading `Screens`, `Current` or `CanGoBack` subscribes to that part alone.
- **The stack follows it.** It compares the new path with the screens it has. Those that are the same from the root up stay, then any that is equal, and only what is new is built, once it is shown. A push builds one screen and touches no other. A path set three deep builds one too, and the two beneath as the person comes to them. Two equal values are two screens.
- **A covered screen is kept, out of the tree.** Its nodes, signals, scroll position, text and open popups stay as they were. It isn't laid out, drawn, hit, tabbed to or read by a screen reader, and a change to it asks for no frame.
- **Going back** asks first, whatever started it: the path's `OnChange(next, ref details)`, then `OnLeaving` of each screen that would go, the last first. `details.Cancel()` refuses, and a finger's swipe then springs back. `details.Reason` says what it was: `Swipe`, `Keyboard`, `EscapeKey`, `ClosePress` for a back button on the screen or the mouse, or `None` from code.
- **A swipe** follows the finger from anywhere on the screen, as UIKit's does from iOS 26. What takes a sideways drag itself goes first: a slider, a row's own swipe, a list that can still scroll that way. At the list's start the swipe goes through to the stack. In the 20 pixels at the edge the stack goes first. A drag that sets out up or down never becomes a swipe. `Swipe` narrows it to the edge, or turns it off. Two fingers on an iPad's trackpad do the same from anywhere; a mouse doesn't swipe.
- **How a swipe ends** is UIKit's rule: the finger's last direction decides, however far it went. A finger that rests, or went less than 15 pixels, lets the screen come back.
- **Keys and buttons.** ⌘[ goes back on Apple's systems and Alt+Left elsewhere, mirrored where reading starts at the right. Escape does on iOS and Android, where VoiceOver's two-finger scrub is an Escape too; on a desktop Escape closes things, and leaving a page isn't closing. Each is asked after dialogs, menus, fields and the window's own keys. A mouse's back button goes back in the innermost stack under it. `stack.Back(node)` makes a node a back button.
- **Focus goes with the person.** What had it on the screen that leaves is remembered and has it again on the way back. A new screen has it itself, unless it asks for a field, so Tab and VoiceOver go on from its start. Focus outside the stack stays there. The keyboard follows the focus: it goes as a screen starts to leave, and is back as soon as one with a field in use starts to return, also when a swipe is given up.
- **In a hidden tab** a stack goes where its path says at once, and takes no focus.

## The motion

`ScreenMotion` is a record of functions from how far one screen covers the other to where each is: `Front`, `Behind`, `Shade`, `Shadow`, `Corner`, and the springs. `Slide` is UIKit's and the default on iOS and Android. A desktop has a fade of 150 ms: nothing slid under a finger there, and a window's width is a long way to slide. `Fade` takes over where the person asks for less motion; the swipe still follows the finger, which is the person's own motion. The app or a skin replaces any of it with `with { … }`, on the stack or through `SwipeMotion` for the finger alone.

Measured from a `UINavigationController` in the iOS 27.3 simulator of an iPhone 18 Pro, 402 × 874 points, by reading its layers' `presentationLayer` on each frame:

| What | UIKit | Here |
|---|---|---|
| The screen beneath | shifted by 0.3 of the width, in step with the one in front | the same |
| Its shade | black at 0.1 | the same |
| The shadow of the one in front | black at 0.04, radius 12, 3 points up | the same |
| Its corners | the display's, 62 points | the same, from `WindowInsets.CornerRadius` |
| Push and back | a spring of ω 23.2 and ζ 1.04, within 0.45 points for a push and 1.5 for the way back. Removed after 0.49 s | stiffness 538, damping 48.3 |
| After a swipe | a spring of ω 23 and ζ 0.9, starting at 5.2 times the finger's speed | stiffness 506, damping 40.5, the same speed |
| Which way a swipe ends | the sign of the last speed, at each tenth from 0.1 to 0.9 | the same |
| Before a swipe begins | 15 points | the framework's slop of 4, and back again under 15 |
| A back during a push | turns it round where it is | the same |
| A push during a push | ends the first at once | the same |
| Reduce Motion | changes nothing alone; with Prefer Cross-Fade Transitions, 0.5 s of cross-fade | cross-fades for 0.5 s with Reduce Motion alone |

At 40 % of a swipe the shade beside the front screen reads 240 falling to 235 of 255 in both.

## What a bar and tabs are built on

`Front` is the screen on top, `Behind` the one under it while the stack moves, and `Cover` how far the first covers the second, from 0 to 1, in a push, a way back and a swipe alike. `Arriving` and `Leaving` say which is which. A bar binds the transform and opacity of its titles to `Cover`, which moves them with the finger at no layout.

- **A large title that shrinks** needs its page's scroll position. The page's part of a skin notes its scroll view under `Screen.Current`, and the bar reads `node.ScrollState()` of `Front`'s and `Behind`'s, and mixes the two heights by `Cover`.
- **What the back button says** is `Front.Below?.Title`.
- **A stack in each tab** is a path and a stack for each, in nodes hidden while another tab is chosen. Pressing the chosen tab again is `path.PopToRoot()`.

Both are in [ScreenBarTests](../../tests/Iodine.CSUI.Tests/Screens/ScreenBarTests.cs), made from the public API.

The stack fills its node, up to the window's edges if the node does. Pages keep clear of the notch and bars themselves, so a skin's page adds the height of its bar to its own `SafeArea`.

## What it costs

A frame of a swipe or a push moves two layers and changes the opacity of a third. It does no layout and no paint, and allocates nothing (`AllocationTests`, *services screens* and *services screens push*). Starting a motion lays out the screen that comes back into the tree, once. Building a new screen allocates what its page does: 2.5 KB for one of twenty rows of text, pushed and gone back from.

`bench components` has a row for a swipe and one for a push. They haven't been timed on a quiet machine yet, so [the table of costs](components-costs.md) doesn't have them: on the loaded one they were first run on, where every row read about three times too slow, the swipe took 3.4 times what swiping a drawer does.

Ten covered screens, on the 64-bit JIT:

| Each screen | Managed | Native | Ten |
|---|---:|---:|---:|
| 20 rows, 103 nodes | 17 KB | 51 KB | 0.7 MB |
| 60 rows, 303 nodes | 24 KB | 126 KB | 1.5 MB |
| 300 rows, 1,503 nodes | 62 KB | 945 KB | 9.8 MB |

> **Decisions**
> - *Chosen: in the framework, beside popups and presence.* It takes a segment of the node store, a place in the contest over a finger, the trackpad's phases and the window's focus, which a package can't reach. A skin and an app without the headless package both get it.
> - *Chosen: the path is the app's, and the stack compares.* UIKit's stack holds the screens and the app asks it; SwiftUI's `NavigationStack` and Android's Navigation 3 take a list the app owns. A link, a restored session and a test then only write a value. *Rejected: a stack one pushes nodes onto*, as Flutter's `Navigator` began, which can't be saved and where a link has to replay pushes.
> - *Chosen: covered screens leave the tree.* Hidden in the tree they would keep their nodes in every walk of layout, focus and accessibility. Out of it they cost memory alone.
> - *Rejected: letting go of far screens.* Ten ordinary ones hold about 1 MB. Building one again would lose its scroll and its fields, or need a way to save them. A screen of hundreds of rows should use a [virtual list](layout.md), which keeps only those in view.
> - *Chosen: one number for a push, a way back and a swipe.* A bar written for the swipe then works for the rest, and turning round is only another target for the same value.
> - *Chosen: the stack wins in the 20 pixels at the edge, the content elsewhere.* UIKit's edge recognizer reports 40 points, but only takes touches the hardware marks as from the edge, which we don't hear of. 40 would take the start of a slider or a list on most pages.
> - *Chosen: ask at the end of a swipe, not at its start.* The finger can still change its mind, and a question before anything moved would come from a touch that was only a scroll. UIKit asks its delegate at the start; an app there turns the gesture off while a draft is open.
> - *Differs from UIKit: Reduce Motion alone cross-fades.* Prefer Cross-Fade Transitions isn't read yet, and sliding whole screens for a person who asked for less motion is the worse mistake.
> - *Rejected: UIKit's dark strip along the edge.* The layer is in UIKit's tree on iOS 27 and can't be seen in a picture of it. The card's shadow gives the whole of what is seen.
> - *Not built: Android's predictive back*, which shows the screen beneath before the person decides. `Cover` and `SwipeMotion` are what it needs.
