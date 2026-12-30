Skins · .NET 10.0.15

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove 20 headless buttons, plainly styled (two frames) | 22.022 | 640 B | for comparison |
| build and remove 20 Mac push buttons (two frames) | 32.156 | 2080 B | each: a node, its title, three theme bindings, state styles |
| Space flips a headless check box | 0.237 | 0 B | for comparison |
| Space flips a headless switch | 0.278 | 0 B | for comparison |
| Space flips a Mac check box | 0.582 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Mac switch | 0.872 | 0 B | track's color and knob's move start, frame |
| a Mac switch flipped and its knob moved (11 frames) | 4.037 | 0 B | the knob's layer moved in place each frame |
| arrow key through a headless radio group of 3 | 0.867 | 0 B | for comparison |
| arrow key through a Mac segmented control of 3 | 1.167 | 0 B | value set, two segments restyled, focus moved, frame |
| arrow key steps a headless slider | 2.887 | 0 B | for comparison |
| arrow key steps a Mac slider | 3.047 | 0 B | value set, knob moved by a translation, indicator laid out, frame |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.381 | 0 B | the sweep's layer moved in place; the spinner turns every 7.5 frames |
| arrow key moves a headless list box of 1,000, plainly styled | 0.926 | 0 B | for comparison |
| arrow key moves a Mac list of 1,000 | 1.172 | 0 B | selection and focus moved, two rows restyled, frame |
| a Mac popover built on open, closed with Escape and removed (four frames) | 24.321 | 344 B | positioner, popup, arrow and content built, focus in and back |
| a Mac alert built on show, answered with Return and removed (four frames) | 23.679 | 784 B | backdrop, viewport, popup and two Mac buttons built, focus in and back |
| a headless select of 5 pressed open and closed with Escape (four frames) | 22.011 | 0 B | for comparison; its options are built as the trigger first takes focus, and kept |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 19.205 | 0 B | the menu placed over the button by the chosen title, focus in and back |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 19.205 | 832 B | for comparison |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 31.905 | 1744 B | menu surface, rows and shortcut glyphs built, focus in and back |
| arrow key moves a headless menu's highlight | 0.899 | 0 B | for comparison |
| arrow key moves a Mac menu's highlight | 1.245 | 0 B | focus moved, two rows restyled in the accent color, frame |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 24.900 | 1544 B | placed at the pointer, holding the window while open |
| a letter typed into a headless autocomplete of 8, or erased | 6.317 | 12 B | for comparison |
| a letter typed into a Mac combo box of 8, or erased | 10.268 | 12 B | one string for the text, the list opened, frame |
| build and remove 20 Windows buttons (two frames) | 36.989 | 6400 B | each: a node, its title, its theme bindings, state styles |
| Space flips a Windows check box | 0.885 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Windows toggle switch | 6.082 | 0 B | track restyled, its knob's move started, its word changed, frame |
| a Windows toggle switch flipped and its knob moved (11 frames) | 7.732 | 0 B | the knob's layer moved in place each frame |
| arrow key through a Windows selector bar of 3 | 2.087 | 0 B | value set, two items' lines shown and hidden, focus moved, frame |
| arrow key steps a Windows slider | 6.291 | 0 B | value set, thumb moved by a translation, indicator laid out, frame |
| a frame of a sweeping Windows progress bar, with a ring turning | 0.687 | 0 B | the sweep's and the ring's layers moved in place |
| arrow key moves a Windows list view of 1,000 | 2.165 | 0 B | selection and focus moved, two rows restyled, their lines shown and hidden, frame |
| a Windows flyout built on open, closed with Escape and removed (four frames) | 19.189 | 344 B | positioner, popup and content built, focus in and back |
| a Windows content dialog built on show, answered with Enter and removed (four frames) | 54.595 | 1288 B | backdrop, viewport, popup and two buttons built, focus in and back |
| a Windows combo box of 5 pressed open and closed with Escape (four frames) | 28.795 | 0 B | the list placed over the box by the chosen item, focus in and back |
| a Windows menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 40.353 | 2168 B | menu surface, rows and shortcuts built, focus in and back |
| arrow key moves a Windows menu's highlight | 1.980 | 0 B | focus moved, two rows restyled, frame |
| a letter typed into a Windows editable combo box of 8, or erased | 11.353 | 12 B | one string for the text, the list opened, frame |

The iPhone skin, from the quietest of five runs of them on 30 December 2026, a busier day than the rows above:

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove 20 iPhone buttons (two frames) | 54.056 | 9280 B | each: a node, its title, its theme and text size bindings, state styles |
| an iPhone button pressed and let go (two frames) | 1.355 | 0 B | fill and title restyled, twice |
| an iPhone switch flipped and its knob moved (11 frames) | 9.158 | 0 B | the knob moved and the track's color mixed each frame |
| arrow key through an iPhone segmented control of 3, its thumb moved (11 frames) | 21.668 | 0 B | the thumb moved each frame |
| arrow key steps an iPhone slider | 15.927 | 0 B | track, knob and value, frame |
| an iPhone wheel turned by a row (21 frames) | 58.279 | 0 B | nine rows moved, turned and faded each frame |
| build and remove an iPhone calendar (two frames) | 156.578 | 39640 B | 42 days, each a button that says its date |
| an iPhone pull-down of 5 built on open, closed with Escape and removed (four frames) | 39.032 | 2616 B | glass surface and rows built, focus in and back |
| an iPhone alert built on show, answered with Return and removed (four frames) | 52.379 | 1144 B | backdrop, glass panel and two buttons built, focus in and back |
| arrow key moves an iPhone menu's highlight | 1.816 | 0 B | focus moved, two rows restyled, frame |
