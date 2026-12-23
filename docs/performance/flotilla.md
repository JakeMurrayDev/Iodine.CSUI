# Flotilla against its limits

[Flotilla](../../samples/Iodine.CSUI.Flotilla) is a community chat made to find the framework's limits: many people in many channels, custom emoji, stickers, calls, and more arriving each second than anyone can read. [Channel 16](../running.md#channel-16) is a chat already, and [Fathom](fathom.md) has the long lists. This one is about what changes while nobody touches it, and about pictures.

The limits below were written on 2026-12-23, before any of Flotilla's code. None is moved afterwards: one that is missed says so.

## What it runs against

A server of its own, in a process of its own, over a WebSocket on this machine. It makes everything up from a seed, so two runs get the same.

- **The world:** 100 communities, 2,000 channels, 100,000 members in the largest community, and 1,000,000 messages in its busiest channel.
- **The storm:** 1,000 events a second: people coming and going, typing, speaking and reacting, and messages, 20 of them a second in the channel that is open.
- **The media:** a third of the messages have custom emoji within their sentences, half of those animated. One in twenty has a picture, a GIF or an animated sticker.
- **The call:** nine people's pictures of 640 × 360, each 30 times a second.

## The limits

| what | limit |
|---|---:|
| start of the process to the first messages on screen | 400 ms |
| choosing a channel not seen before to its messages, 95th percentile | 100 ms |
| choosing one seen before to its messages, 95th percentile | 25 ms |
| the UI thread's own work in a frame as the channel scrolls in the storm, 99th percentile | 4 ms |
| refreshes missed there because of that work, over 60 s | 0 |
| an event leaving the server to the frame that shows it, in the storm, 95th percentile | 25 ms |
| a key pressed to the frame that shows its letter, in the storm, 95th percentile | 17 ms |
| allocated on the UI thread as the channel scrolls with no events | 0 B |
| allocated on the UI thread for each event of the storm | 512 B |
| pictures of the call never shown, of those sent | 1 % |
| the processor in the call | 25 % of a core |
| memory after 50 channels with their media | 290 MB |
| memory over an hour's worth of the storm | flat |
| CPU at rest for 60 s with no events | 0 % |

- **290 MB** is what Discord's CTO showed for an early build of its own client on GPUI, with two accounts signed in. What that build was doing wasn't said, so it is a mark to aim at and not a comparison.
- **Missed because of that work** means a frame that came late and in which the UI thread itself worked for longer than a refresh. The others are counted and given too, without a limit: see below.

## Why Fathom missed refreshes

Fathom went without four or five refreshes in a minute, and where the wait went wasn't known: that was thought to take Apple's Instruments, which needs Xcode. Two things that come with macOS answer it.

- **Metal's own log** (`MTL_HUD_ENABLED=1 MTL_HUD_LOG_ENABLED=1`) gives the time between the pictures the display showed. The misses are real: 16.67 ms where 8.33 were due.
- **Timing each step of the loop** puts the wait in one place. Of a late frame's 15.4 ms, 14.5 went on asking Metal for the next drawable, and 0.8 on the app and drawing. All three drawables were still with the system, though Fathom had finished its frames.
- **The rate follows the machine, not the app.** The same program missed 50 refreshes in one run of 20 s, and none in another run of 20 s that evening.
- **A bare window misses too.** One in Swift that only clears itself and presents went without a refresh twice in 24 s, and twice in 20 s beside Fathom, which missed none in that time.

So a late frame is counted as the app's only where the app was at work. Why the system holds the drawables longer now and then is still not known.
