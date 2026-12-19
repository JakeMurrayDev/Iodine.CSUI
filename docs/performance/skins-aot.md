Skins · .NET 10.0.15

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove 20 headless buttons, plainly styled (two frames) | 6.856 | 1114 B | for comparison |
| build and remove 20 Mac push buttons (two frames) | 10.322 | 6764 B | each: a node, its title, three theme bindings, state styles |
| Space flips a headless check box | 0.204 | 0 B | for comparison |
| Space flips a headless switch | 0.251 | 0 B | for comparison |
| Space flips a Mac check box | 0.511 | 0 B | box restyled, its mark shown or hidden, frame |
| Space flips a Mac switch | 0.532 | 0 B | track's color and knob's move start, frame |
| a Mac switch flipped and its knob moved (11 frames) | 3.668 | 0 B | the knob's layer moved in place each frame |
| arrow key through a headless radio group of 3 | 0.785 | 0 B | for comparison |
| arrow key through a Mac segmented control of 3 | 1.062 | 0 B | value set, two segments restyled, focus moved, frame |
| arrow key steps a headless slider | 2.657 | 0 B | for comparison |
| arrow key steps a Mac slider | 2.714 | 0 B | value set, knob moved by a translation, indicator laid out, frame |
| a frame of a sweeping Mac progress bar, with a spinner turning | 0.243 | 0 B | the sweep's layer moved in place; the spinner turns every 7.5 frames |
| arrow key moves a headless list box of 1,000, plainly styled | 0.772 | 0 B | for comparison |
| arrow key moves a Mac list of 1,000 | 1.011 | 0 B | selection and focus moved, two rows restyled, frame |
| a Mac popover built on open, closed with Escape and removed (four frames) | 12.063 | 3616 B | positioner, popup, arrow and content built, focus in and back |
| a Mac alert built on show, answered with Return and removed (four frames) | 19.721 | 5152 B | backdrop, viewport, popup and two Mac buttons built, focus in and back |
| a headless select of 5 pressed open and closed with Escape (four frames) | 13.211 | 0 B | for comparison; its options are built as the trigger first takes focus, and kept |
| a Mac pop-up button of 5 pressed open and closed with Escape (four frames) | 14.447 | 0 B | the menu placed over the button by the chosen title, focus in and back |
| a headless menu of 5 built on open, closed with Escape and removed (four frames) | 16.563 | 3968 B | for comparison |
| a Mac pull-down of 5 with shortcuts built on open, closed with Escape and removed (four frames) | 28.026 | 7832 B | menu surface, rows and shortcut glyphs built, focus in and back |
| arrow key moves a headless menu's highlight | 0.777 | 0 B | for comparison |
| arrow key moves a Mac menu's highlight | 1.166 | 0 B | focus moved, two rows restyled in the accent color, frame |
| a Mac context menu of 4 built on a right press, closed with Escape and removed (four frames) | 22.837 | 7000 B | placed at the pointer, holding the window while open |
| a letter typed into a headless autocomplete of 8, or erased | 5.672 | 12 B | for comparison |
| a letter typed into a Mac combo box of 8, or erased | 9.106 | 12 B | one string for the text, the list opened, frame |
