# Fathom against its limits

[Fathom](../../samples/Iodine.CSUI.Fathom) is a Git client made to find the framework's limits. The limits below were agreed before it was built, and none was moved afterwards. Eight of the eleven hold. [Three don't](#still-missed): a few refreshes in each minute of scrolling, in the history and in a diff, and memory as the limit was worded. Launch and the hour of use were [missed at first](#missed-at-first) and hold after changes to the framework and the app.

Fathom · Native AOT · .NET 10 · Apple M5 Pro (Metal), 18 cores, 24 GB · macOS 27.2.1, 120 Hz · git 2.54.0 · 2026-12-23

The repository is one Fathom makes (`--make DIR`): 300,002 commits on branches that merge, whose newest commit changes a file by 180,001 lines.

## The limits

<!-- table: limits -->
| what | limit | measured | |
|---|---:|---:|---|
| start of the process to the first commits on screen | 300 ms | 198 ms | held |
| start of the process to the whole history listed | 3 s | 1.67 s | held |
| choosing a commit to the first lines of its 180,001-line diff | 250 ms | 73 ms | held |
| refreshes missed as the history scrolls for 60 s, of 7,200 | 0 | 4 | **missed** |
| refreshes missed as the diff scrolls for 60 s, of 7,200 | 0 | 5 | **missed** |
| allocated on the UI thread over both | 0 B | 0 B | held |
| an input to the frame that shows it, 95th percentile | 17 ms | 16.4 ms | held |
| memory for each commit, above the empty app | 150 B | 367 B | **missed** |
| memory for each commit, above the same window with 2,002 commits | 150 B | 137 B | held |
| memory over an hour of use | flat | flat | held |
| CPU at rest for 60 s while the folder is watched | 0 % | 0.0 % | held |
<!-- /table -->

- **Launch and history** are the median of ten launches, from 194 to 205 ms and from 1.64 to 1.72 s, after one that isn't counted: macOS checks a new executable the first time it runs, which took 650 ms here. They run from the start the OS gives the process to the moment the frame is handed to the display.
- **Scrolling** turns the wheel at every frame, slowly and up to 600 points a frame, down and up again. Four seconds at the start aren't counted, in which what is reused grows to its size.
- **Choosing a commit** is the median of five; the slowest took 96 ms.
- **Inputs** come from another thread every 30 to 70 ms, a turn of the wheel or an arrow key in turn, each of which changes what shows, while the diff beside them moves at every frame. The median is 12.6 ms and the slowest of 1,046 took 19.3.
- **Memory** is what `footprint` gives after 15 s, the median of five windows: 43 MB with no repository, 112 with 2,002 commits, 153 with 300,002. The limit was worded against the empty app; the line against a small repository was added with this report, to show what the commits themselves take.

`--measure` gives these in one run, and stops if the display is asleep: a sleeping display takes a frame when it likes, and the first long run counted 473 missed for that reason alone. The machine was about 90 % idle while the history and the diff scrolled.

## Still missed

- **Four and five refreshes a minute.** Each late frame came one refresh late, after 15.5 to 16.8 ms, and Fathom's own thread had worked for 1.3 to 2.3 ms of that, no more than for any other frame. The minute measured before it gave five and five, the longest wait 29 ms. The framework's [own benchmark](../design/performance.md#app-metrics) of 1,000 rows, run right after, missed nine in a minute, so it isn't the length of the list or the diff. The rest of the wait is for the system's next surface to draw on, and a bare window without the framework misses some too: [how that was found](flotilla.md#why-fathom-missed-refreshes).
- **On a busy machine it is far worse.** With another program's browser tests running on most of the cores, the same minute missed 115 refreshes in the history and 200 in the diff.
- **367 bytes a commit above the empty app.** Of the 110 MB, 69 are there with 2,002 commits already: the window with its lists and its diff, and the fonts and buffers they draw with. The commits add 41.

## An hour of use

`--soak 60`, offscreen, with one window open all along. Each round chooses six commits, scrolls, searches, leaves a diff of 20,000 lines half read, edits a file, stages it, takes it back, stages and commits it there, and opens and closes a second window. Objects are those still live after a full collection.

<!-- table: soak -->
| minutes | rounds | commits | MB of objects | MB resident | UI nodes | graph nodes |
|---:|---:|---:|---:|---:|---:|---:|
| 0.2 | 10 | 20,012 | 6.0 | 79 | 3,082 | 5,912 |
| 10.3 | 447 | 20,449 | 6.1 | 82 | 3,142 | 6,044 |
| 20.3 | 853 | 20,855 | 6.3 | 78 | 3,142 | 6,043 |
| 30.3 | 1,293 | 21,295 | 6.3 | 82 | 3,142 | 6,043 |
| 40.3 | 1,666 | 21,668 | 6.3 | 83 | 3,142 | 6,044 |
| 50.3 | 2,090 | 22,092 | 6.4 | 82 | 3,142 | 6,044 |
| 60.0 | 2,510 | 22,512 | 6.4 | 85 | 3,142 | 6,043 |
<!-- /table -->

The 0.4 MB of growth comes to 160 bytes for each of the 2,500 commits made meanwhile, which the window lists.

## Missed at first

- **Launch: 450 to 480 ms.** Git walked all of the history to give its newest commits in order. The first frame now asks for the newest 1,000 as git finds them, which it does at once, and the ordered list replaces them. The repository is read while macOS loads what windows are made of, and the folder is watched from a background thread.
- **Memory: 390 MB for a small repository, where the empty app took 62.** One emoji in a commit's subject made the font library read the whole of Apple's emoji font into memory. Fonts are mapped now, and the two take 112 and 43. That was most of what each commit seemed to cost, though not all of it.
- **An hour of use: the first soak grew by 8.7 MB in ten minutes.** A window kept a record of each task and timer it had finished until it closed. Looking for that turned up a worse one: a list hidden while its items were still arriving made 135 rows a frame without end. The framework's own soak looks at memory with no window open, so neither showed there.

## Beside other apps

From outside, each opening the same repository: the time until a window is on screen, then memory and CPU with nobody touching it, over all of an app's processes. They were started as a user's profile would be on its first day, without extensions or telemetry.

<!-- table: apps -->
| | window on screen | memory at rest | CPU at rest | size of the app |
|---|---:|---:|---:|---:|
| **Fathom** | 208 ms | 155 MB | 0.0 % | 20 MB |
| **Zed** 1.33.0 | 283 ms | 223 MB | 0.4 % | 201 MB |
| **VS Code** 1.147.0 | 348 ms | 860 MB | 0.5 to 4.6 % | 1,686 MB |
| **GitHub Desktop** 4.0.2-beta1 | 796 ms | 196 MB | 1.0 % | 671 MB |
<!-- /table -->

- **These are different jobs.** Zed and VS Code are editors that can do far more, and GitHub Desktop pushes, pulls and merges, which Fathom doesn't.
- **A window on screen may still be empty.** Only Fathom's is known to show its commits in its first frame. The others weren't looked into, so this isn't a race to the same point.
- **The median of five launches** after one that isn't counted; memory and CPU are one reading over 20 s, 15 s after the last launch, or 8 s for Fathom and 30 for VS Code, which was still settling at 15.
- **Missed refreshes weren't compared.**
- Zed ran as a second copy beside one that was open already, with `ZED_STATELESS=1`, which keeps its state in memory.

## Defects found

Each has a test.

| in the framework | test |
|---|---|
| Slow scrolling did nothing near the end of a list of 1.4 million rows, where a float holds every fourth pixel | `LongListTests.The_last_of_a_million_rows_scroll_by_what_the_trackpad_says` |
| Typing in a field whose row had scrolled away brought back an empty list | `LongListTests.Typing_in_a_field_far_above_brings_its_own_row_back` |
| An offset above the top left the view half filled | `LongListTests.An_offset_above_the_top_shows_the_top_with_the_view_filled` |
| A hidden list given more items made rows until each had one | `VirtualListTests.A_hidden_list_given_more_items_makes_no_rows_until_it_shows` |
| A window kept a record of every finished task | `AsyncTests.A_window_keeps_nothing_of_the_tasks_that_have_finished` |
| An owner kept a record of every timer that had run or was cancelled | `AsyncTests.An_owner_keeps_nothing_of_the_timers_that_have_run_or_were_cancelled` |
| A hidden spinner drew eight frames a second at rest, and a hidden progress bar every frame | `MacSkinTests.What_turns_or_sweeps_rests_while_it_doesnt_show`, `DrawingTests.What_is_hidden_changes_without_drawing_a_frame` |
| Font files were read whole | `SystemFontTests.A_font_file_is_mapped_into_memory_not_read` |
| `Mac.List` and `Mac.Table` made every row | `MacSkinTests.A_long_list_makes_rows_for_what_shows_and_selects_and_moves_as_a_short_one_does` |
| An alert couldn't say what is so as it opens, and a toolbar button had no action of its own | `MacSkinTests.An_alerts_message_says_what_is_so_as_it_opens`, `A_toolbars_button_is_pressed_by_the_pointer_and_by_Space_and_its_arrows_move_between_buttons` |

| in Fathom | test |
|---|---|
| Looking at a repository could run its filters, its submodules' settings and its hooks | `FathomGitTests.Looking_at_a_repository_runs_nothing_it_names`, `Looking_at_a_submodule_that_moved_runs_nothing_it_names`, `Looking_at_a_repository_runs_none_of_its_hooks` |
| A file both staged and not said "Stage Hunk" on its staged diff | `FathomTests.A_hunk_is_staged_and_unstaged_by_its_button` |
| The history made an object for each row it reused | `FathomTests.Scrolling_allocates_nothing` |
| What changed on disk between reading a folder and watching it was missed | `FathomTests.The_first_frame_lists_the_newest_commits_and_what_came_since_follows` |

## What this doesn't show

One machine, one display and one skin, on macOS. Fathom's tests run on Windows and Linux too, but nothing here was timed there. The repository is a made one: real ones have more branches, longer subjects and larger folders.
