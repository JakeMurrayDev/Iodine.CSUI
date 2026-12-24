# Flotilla against its limits

[Flotilla](../../samples/Iodine.CSUI.Flotilla) is a community chat made to find the framework's limits: many people in many channels, custom emoji, stickers, calls, and more arriving each second than anyone can read. [Channel 16](../running.md#channel-16) is a chat already, and [Fathom](fathom.md) has the long lists. This one is about what changes while nobody touches it, and about pictures.

The limits below were written on 2026-12-23, before any of Flotilla's code, and none was moved afterwards. Thirteen of the fourteen hold. [One doesn't](#still-missed): after 50 channels it takes about 460 MB where 290 were allowed, and about 285 once it has stopped drawing.

## What it runs against

A server of its own, in a process of its own, over a WebSocket on this machine. It makes everything up from a seed, so two runs get the same.

- **The world:** 100 communities, 2,000 channels, 100,000 members in the largest community, and 1,000,000 messages in its busiest channel.
- **The storm:** 1,000 events a second: people coming and going, typing, speaking and reacting, and messages, 20 of them a second in the channel that is open.
- **The media:** a third of the messages have custom emoji within their sentences, half of those animated. One in twenty has a picture, a GIF or an animated sticker.
- **The call:** nine people's pictures of 640 × 360, each 30 times a second.

## The limits

Flotilla · Native AOT · .NET 10 · Apple M5 Pro (Metal), 18 cores, 24 GB · macOS 27.2.1, 120 Hz · 2026-12-23

<!-- table: limits -->
| what | limit | measured | |
|---|---:|---:|---|
| start of the process to the first messages on screen | 400 ms | 203 ms | held |
| choosing a channel not seen before to its messages, 95th percentile | 100 ms | 29.3 ms | held |
| choosing one seen before to its messages, 95th percentile | 25 ms | 5.8 ms | held |
| the UI thread's own work in a frame as the channel scrolls in the storm, 99th percentile | 4 ms | 1.80 ms | held |
| refreshes missed there because of that work, over 60 s | 0 | 0 | held |
| an event leaving the server to the frame that shows it, in the storm, 95th percentile | 25 ms | 16.1 ms | held |
| a key pressed to the frame that shows its letter, in the storm, 95th percentile | 17 ms | 15.8 ms | held |
| allocated on the UI thread as the channel scrolls with no events | 0 B | 0 B | held |
| allocated on the UI thread for each event of the storm | 512 B | 146 B | held |
| pictures of the call never shown, of those sent | 1 % | 0.29 % | held |
| the processor in the call | 25 % of a core | 16.9 % | held |
| memory after 50 channels with their media | 290 MB | 449 to 475 MB | **missed** |
| memory over an hour's worth of the storm | flat | flat | held |
| CPU at rest for 60 s with no events | 0 % | 0.0 % | held |
<!-- /table -->

- **In a window**, on an unlocked display with the machine about 90 % idle, but for the hours of the storm, which are offscreen. `--measure` gives them.
- **Launch** is the median of five (195 to 218 ms), after one of 648 that isn't counted: macOS checks a new executable the first time it runs, so that is what the first start of a new version takes.
- **Scrolling with no events** goes over 14,100 points whose pictures are all kept. Over 113,100 points it allocated 398 KB, as pictures and pages of messages were let go of and asked for again.
- **At rest** nothing in view moves: 0.01 % and not one frame. With moving emoji in view it is 2.7 %, for 20 frames a second. A message under the pointer shows a few emoji to react with, which can be enough.
- **290 MB** is what Discord's CTO showed for an early build of its own client on GPUI, with two accounts signed in. What that build was doing wasn't said, so it is a mark to aim at and not a comparison.
- **Missed because of that work** means a frame that came late and in which the UI thread itself worked for longer than a refresh. The others are counted and given too, without a limit: see below.

## Still missed

- **Memory.** Right after the 50 channels four runs gave 449, 459, 465 and 475 MB. Ten seconds after the last frame two of them had 278 and 294, on either side of the limit. The difference is the graphics driver's: about 230 MB while the app draws, 74 once it has stopped. The measurement looks three seconds after the last scroll, about when the driver gives it back, which is probably why two earlier runs read 255 and 260. A program without the framework is charged 212 MB while it draws, as below, so an app that keeps drawing has little of the 290 left for itself.
- **Refreshes missed for other reasons** have no limit, and come and go: 38 of 7,174 in the storm's minute, the longest gap 18.6 ms, and none in the minute measured half an hour before. In the call's minute they were 147 and 92. The UI thread was at work for less than a refresh in each. [Why](#why-fathom-missed-refreshes), as far as it is known, is below.

## Memory

`phys_footprint`, which Activity Monitor and `footprint` show, is what the limit is held to: it counts what the graphics driver holds for the app as well.

- **At first it was 1,080 MB.** The framework kept up to 256 MB of pictures on the GPU, and each of them in the app's memory too, whether or not anything still showed them. It now keeps 64 MB beside what is on screen, and holds on to no picture the app has let go of. The app kept the members of every community it had been to (43 MB), and nine cameras' pictures with nobody in a call (17 MB).
- **The driver takes about 170 MB while an app keeps drawing.** A program of a few lines in Swift, without the framework, that copies 20 MB to textures and draws once a frame is charged 212 MB, of which 40 are on the device. It gets the rest back about three seconds after its last frame. Moving emoji keep Flotilla drawing, and then it has all of that; Fathom at rest is charged 14 MB for graphics.
- **Closing the gaps between large objects.** Pictures come and go all the time, and leave gaps in the heap that the next one may not fit. Flotilla asks the collector to close them (`System.GC.ConserveMemory` at 7). Offscreen, that takes 284 MB after 50 channels down to 220. In the storm it makes for 188 collections in 40 s where there were 43, and the UI thread's work a frame stays as it was: 1.83 ms at the 99th percentile against 1.80, with no refresh missed either way.

## Hours of the storm

`--soak 240`, offscreen: the server sends 30,000 events a second, so the 14.4 million of four hours take eight minutes. Each round goes to another channel, scrolls up through it and back and writes a message, and every sixth joins a call and leaves it. Objects are those still live after a full collection, without the pictures kept up to a set size.

<!-- table: soak -->
| minutes | rounds | events | MB of objects without the pictures | MB as the system counts it | UI nodes | graph nodes |
|---:|---:|---:|---:|---:|---:|---:|
| 0.0 | 60 | 0 | 40.2 | 374 | 2,202 | 6,141 |
| 0.7 | 252 | 1,205,229 | 43.7 | 398 | 2,202 | 6,140 |
| 1.4 | 435 | 2,403,158 | 38.3 | 400 | 2,202 | 6,144 |
| 2.0 | 661 | 3,609,492 | 39.1 | 403 | 2,268 | 6,349 |
| 2.7 | 859 | 4,805,063 | 38.3 | 389 | 2,268 | 6,346 |
| 3.4 | 1,044 | 6,002,375 | 38.0 | 403 | 2,268 | 6,353 |
| 4.1 | 1,233 | 7,201,589 | 42.2 | 405 | 2,268 | 6,354 |
| 4.7 | 1,426 | 8,401,525 | 43.7 | 402 | 2,268 | 6,352 |
| 5.4 | 1,617 | 9,600,879 | 41.8 | 401 | 2,268 | 6,360 |
| 6.1 | 1,807 | 10,804,215 | 36.4 | 398 | 2,268 | 6,349 |
| 6.8 | 2,003 | 12,001,824 | 40.9 | 399 | 2,268 | 6,355 |
| 7.4 | 2,197 | 13,209,560 | 41.5 | 393 | 2,268 | 6,346 |
| 8.1 | 2,391 | 14,404,645 | 43.5 | 398 | 2,268 | 6,357 |
<!-- /table -->

The last third of the samples against the first: 0.2 MB more of objects, and 3 MB more in all, where single samples differ by 15. An hour's worth alone gave 13 and 29 MB more in two runs, as the first samples come before the graphics driver has taken all it will; that is why four were run. Hours on the clock, with the timers that run by it, weren't tried.

The 400 MB are more than the limit for memory, which is for 50 channels in a window: here pictures and pages of messages come thirty times as fast as in a storm.

## Missed at first

- **Memory**, by far more than now: see above.
- **The storm for an hour.** The first soak grew by 176 MB in ten minutes' worth. An effect made by a click belongs to nothing that is taken down, and the one that gives a call its portraits held on to the call's nine cameras for as long as the app ran. The call ends it now.
- **Scrolling with no events** allocated: the names of emoji and reactions for a screen reader were put together for each row that came into view.

## Defects found

Each has a test.

| in the framework | test |
|---|---|
| A sentence couldn't have a picture in it | `TextDrawingsTests.Drawings_wrap_with_the_words` |
| A list measured every row again when an item came or went above them | `VirtualListTests.Heights_measured_go_with_the_items_as_others_come_and_go_at_either_end` |
| Nothing took pictures that another thread keeps making, and an animated PNG stood still | `ImageStreamTests.A_frame_from_another_thread_wakes_the_window_once_and_repaints_nothing`, `AnimatedPngTests.Its_frames_go_on_each_other_with_their_delays_and_plays` |
| A still picture could vanish from the screen while another moved beside it, with more pictures than the framework keeps on the GPU | `AnimatedImageTests.An_image_in_view_keeps_its_page_over_budget_while_another_plays_or_another_window_draws` |
| Pictures the app had let go of stayed in memory | `AnimatedImageTests.An_image_nothing_else_has_is_let_go_of_within_the_budget_once_no_window_shows_it` |
| Going from one list to another of a million items read all of it three times over, 44 ms | `EndOfListTests.Going_to_another_very_long_list_does_not_read_all_of_it` |
| An animated picture of a few kilobytes could ask for any amount of memory, as every frame is kept whole | `AnimatedPngTests.A_small_file_that_asks_for_a_great_deal_is_turned_down_before_any_of_it_is_taken`, `Frames_a_GIF_hides_from_a_first_look_count_too` |
| What watches a list's scrolling could have its offset or its length a hundredth of a pixel out, after the list moved itself or counted its rows with no layout to follow; only Windows and Linux showed it, where lines of text aren't whole pixels tall | `EndOfListTests.However_a_list_moves_what_watches_it_is_told_what_the_frame_shows` |
| The contrast check measured wrong over a video, as a frame could come between the pictures it compares | `PictureTests.Contrast_over_a_video_is_that_of_one_of_its_frames` |

`FrameStats.SurfaceWaitMs` is new too: how long a frame waited for the system's next surface, which tells an app's late frame from the system's. No test sees it, as only a window on a display waits.

| in Flotilla | test |
|---|---|
| Going from one community to another could end the app: a row still held a place among the people of the one before | `FlotillaTests.Going_from_community_to_community_shows_each_ones_messages_and_people` |
| A call's pictures stayed in memory after it | `FlotillaTests.A_call_that_is_over_leaves_none_of_its_pictures_behind` |
| The first message of each fifty showed empty until the server had been asked for it again | `FlotillaTests.What_is_written_is_said_with_return_and_a_reaction_goes_on_and_off` |
| A message with more than twelve changes of style lost what came after the twelfth, if that was an emoji | `FlotillaTests.A_message_of_more_stretches_than_a_row_has_shows_all_of_its_words` |
| In a small window the strip's last figures and its buttons were out of sight | `FlotillaTests.The_engines_figures_and_rates_all_show_at_any_width` |
| Any program on the machine, a web page included, could speak to the server in the app's place | `FlotillaTests.Its_server_answers_only_the_app_that_started_it` |
| Text was cut off for a person who asks for it large, and some was too faint | `FlotillaTests.Everything_fits_for_a_person_who_asks_for_large_text`, `Everything_stands_out_in_both_themes` |

## Why Fathom missed refreshes

Fathom went without four or five refreshes in a minute, and where the wait went wasn't known: that was thought to take Apple's Instruments, which needs Xcode. Two things that come with macOS answer it.

- **Metal's own log** (`MTL_HUD_ENABLED=1 MTL_HUD_LOG_ENABLED=1`) gives the time between the pictures the display showed. The misses are real: 16.67 ms where 8.33 were due.
- **Timing each step of the loop** puts the wait in one place. Of a late frame's 15.4 ms, 14.5 went on asking Metal for the next drawable, and 0.8 on the app and drawing. All three drawables were still with the system, though Fathom had finished its frames.
- **The rate follows the machine, not the app.** The same program missed 50 refreshes in one run of 20 s, and none in another run of 20 s that evening.
- **A bare window misses too.** One in Swift that only clears itself and presents went without a refresh twice in 24 s, and twice in 20 s beside Fathom, which missed none in that time.

So a late frame is counted as the app's only where the app was at work. Why the system holds the drawables longer now and then is still not known.

## What this doesn't show

- **Not Discord.** Nothing here was measured against it or against GPUI. The server, the people and what they say are made up, the server is on the same machine, and a real network is slower and less regular.
- **No codecs.** The call's pictures are drawn by the app, so the 25 % holds the drawing of them but no decoding of video, and there is no sound.
- **One machine, one display**, on macOS. Flotilla's tests run on Windows and Linux too, but nothing was timed there.
