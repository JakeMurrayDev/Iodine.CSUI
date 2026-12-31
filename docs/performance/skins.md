Skins · .NET 10.0.9

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove 20 headless buttons, plainly styled (two frames) | 17.356 | 640 B | for comparison |
| build and remove 20 Mac push buttons (two frames) | 28.333 | 1760 B | each: a node, its title, three theme bindings, state styles |
| Space flips a headless check box | 0.273 | 0 B | for comparison |
| Space flips a headless switch | 0.309 | 0 B | for comparison |
| Space flips a Mac check box | 0.653 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Mac switch | 0.692 | 0 B | track's color and knob's move start, frame |
| a Mac switch flipped and its knob moved (11 frames) | 4.632 | 0 B | the knob's layer moved in place each frame |
| arrow key through a headless radio group of 3 | 1.017 | 0 B | for comparison |
| arrow key through a Mac segmented control of 3 | 1.312 | 0 B | value set, two segments restyled, focus moved, frame |
| arrow key steps a headless slider | 3.918 | 0 B | for comparison |
| arrow key steps a Mac slider | 3.992 | 0 B | value set, knob moved by a translation, indicator laid out, frame |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.436 | 0 B | the sweep's layer moved in place; the spinner turns every 7.5 frames |
| arrow key moves a headless list box of 1,000, plainly styled | 0.959 | 0 B | for comparison |
| arrow key moves a Mac list of 1,000 | 1.308 | 0 B | selection and focus moved, two rows restyled, frame |
| a Mac popover built on open, closed with Escape and removed (four frames) | 20.489 | 512 B | positioner, popup, arrow and content built, focus in and back |
| a Mac alert built on show, answered with Return and removed (four frames) | 33.568 | 864 B | backdrop, viewport, popup and two Mac buttons built, focus in and back |
| a headless select of 5 pressed open and closed with Escape (four frames) | 20.511 | 0 B | for comparison; its options are built as the trigger first takes focus, and kept |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 20.095 | 0 B | the menu placed over the button by the chosen title, focus in and back |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 17.432 | 864 B | for comparison |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 35.195 | 2000 B | menu surface, rows and shortcut glyphs built, focus in and back |
| arrow key moves a headless menu's highlight | 0.969 | 0 B | for comparison |
| arrow key moves a Mac menu's highlight | 1.414 | 0 B | focus moved, two rows restyled in the accent color, frame |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 27.226 | 1768 B | placed at the pointer, holding the window while open |
| a letter typed into a headless autocomplete of 8, or erased | 5.993 | 12 B | for comparison |
| a letter typed into a Mac combo box of 8, or erased | 8.919 | 12 B | one string for the text, the list opened, frame |
| build and remove 20 Windows buttons (two frames) | 32.978 | 7680 B | each: a node, its title, its theme bindings, state styles |
| Space flips a Windows check box | 0.493 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Windows toggle switch | 3.732 | 0 B | track restyled, its knob's move started, its word changed, frame |
| a Windows toggle switch flipped and its knob moved (11 frames) | 6.321 | 0 B | the knob's layer moved in place each frame |
| arrow key through a Windows selector bar of 3 | 1.331 | 0 B | value set, two items' lines shown and hidden, focus moved, frame |
| arrow key steps a Windows slider | 3.746 | 0 B | value set, thumb moved by a translation, indicator laid out, frame |
| a frame of a sweeping Windows progress bar, with a ring turning | 0.376 | 0 B | the sweep's and the ring's layers moved in place |
| arrow key moves a Windows list view of 1,000 | 1.085 | 0 B | selection and focus moved, two rows restyled, their lines shown and hidden, frame |
| a Windows flyout built on open, closed with Escape and removed (four frames) | 15.895 | 424 B | positioner, popup and content built, focus in and back |
| a Windows content dialog built on show, answered with Enter and removed (four frames) | 27.063 | 1544 B | backdrop, viewport, popup and two buttons built, focus in and back |
| a Windows combo box of 5 pressed open and closed with Escape (four frames) | 15.558 | 0 B | the list placed over the box by the chosen item, focus in and back |
| a Windows menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 24.111 | 2488 B | menu surface, rows and shortcuts built, focus in and back |
| arrow key moves a Windows menu's highlight | 1.023 | 0 B | focus moved, two rows restyled, frame |
| a letter typed into a Windows editable combo box of 8, or erased | 6.126 | 12 B | one string for the text, the list opened, frame |
| build and remove 20 Linux buttons (two frames) | 35.000 | 4160 B | each: a node, its title, its theme bindings, state styles, its fade |
| the pointer moved from one Linux button to another, and their fades drawn (14 frames) | 4.311 | 0 B | two buttons restyled, their backgrounds mixed each frame |
| a Linux button pressed and let go, and its fades drawn (28 frames) | 4.679 | 0 B | restyled twice, its background mixed each frame |
| Space flips a Linux check button | 0.616 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Linux switch | 0.568 | 0 B | track restyled, its fade and its knob's move started, frame |
| a Linux switch flipped and its knob moved (11 frames) | 3.184 | 0 B | the knob's layer moved in place and the track's color mixed each frame |
| arrow key through a Linux toggle group of 3 | 4.461 | 0 B | value set, two toggles restyled, the lines beside them faded, focus moved, frame |
| arrow key steps a Linux scale | 3.884 | 0 B | value set, knob moved by a translation, indicator laid out, frame |
| a frame of a Linux progress bar moving to and fro, with a spinner turning | 0.350 | 0 B | the block's and the spinner's layers moved in place |
| arrow key moves a Linux list view of 1,000 | 0.892 | 0 B | selection and focus moved, two rows restyled, frame |
| a Linux popover built on open, closed with Escape and removed (four frames) | 13.700 | 496 B | positioner, popup, arrow and content built, focus in and back |
| a Linux alert dialog built on show, answered with Enter and removed (four frames) | 25.679 | 1032 B | backdrop, viewport, popup and two buttons built, focus in and back |
| a Linux drop-down of 5 pressed open and closed with Escape (four frames) | 18.263 | 0 B | the list placed under the button, focus in and back |
| a Linux menu of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 28.605 | 1800 B | menu surface, arrow, rows and shortcuts built, focus in and back |
| arrow key moves a Linux menu's highlight | 1.245 | 0 B | focus moved, two rows restyled, frame |
| a letter typed into a Linux suggestion entry of 8, or erased | 6.512 | 12 B | one string for the text, the list opened, frame |

The iPhone skin, from the quietest of five runs of them on 30 December 2026, a busier day than the rows above:

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove 20 iPhone buttons (two frames) | 62.722 | 10240 B | each: a node, its title, its theme and text size bindings, state styles |
| an iPhone button pressed and let go (two frames) | 0.722 | 0 B | fill and title restyled, twice |
| an iPhone switch flipped and its knob moved (11 frames) | 5.147 | 0 B | the knob moved and the track's color mixed each frame |
| arrow key through an iPhone segmented control of 3, its thumb moved (11 frames) | 15.153 | 0 B | the thumb moved each frame |
| arrow key steps an iPhone slider | 6.784 | 0 B | track, knob and value, frame |
| an iPhone wheel turned by a row (21 frames) | 27.574 | 0 B | nine rows moved, turned and faded each frame |
| build and remove an iPhone calendar (two frames) | 139.644 | 48856 B | 42 days, each a button that says its date |
| an iPhone pull-down of 5 built on open, closed with Escape and removed (four frames) | 25.005 | 2968 B | glass surface and rows built, focus in and back |
| an iPhone alert built on show, answered with Return and removed (four frames) | 29.437 | 1256 B | backdrop, glass panel and two buttons built, focus in and back |
| arrow key moves an iPhone menu's highlight | 0.859 | 0 B | focus moved, two rows restyled, frame |
