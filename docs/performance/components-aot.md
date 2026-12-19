Components · .NET 10.0.15

| operation | median µs | allocated per op | note |
|---|---:|---:|---|
| build and remove a group of 100 toggles (two frames) | 64.800 | 109040 B | each toggle: a node, its handlers and a group item |
| arrow key to the next of 100 toggles | 2.042 | 0 B | Tab stop moved, focus moved, frame |
| Enter presses a grouped toggle | 0.441 | 0 B | value set, two toggles restyled, frame |
| Space presses a grouped toggle (on key down) | 0.454 | 0 B |  |
| Space presses a toggle on its own | 0.358 | 0 B | on key up, as a native button |
| build and remove a group of 100 radios (two frames) | 84.333 | 131440 B | each radio: a node, its handlers, a group item and a selector key |
| arrow key to the next of 100 radios, choosing it | 2.415 | 0 B | value set, two radios restyled, Tab stop and focus moved, frame |
| Space checks a check box (on key up) | 0.377 | 0 B |  |
| Enter flips a switch | 0.392 | 0 B |  |
| Space checks one of 100 grouped check boxes | 0.526 | 28 B | a new value array; one box and the parent restyled |
| the parent box checks all 100, then none | 21.379 | 0 B | the value becomes AllValues or empty; every box restyled |
| a progress bar and a meter move | 2.109 | 0 B | two widths, two ranges, two texts from a table, frame |
| a collapsible slides open, then shut (kept panel) | 19.267 | 0 B | measured, held, 18 frames of 1/60 s, auto again |
| an accordion of 20 opens another item | 82.878 | 0 B | one panel slides shut as one slides open; 9 frames |
| arrow key to the next of 20 tabs | 0.843 | 0 B | Tab stop and focus moved, frame; nothing selected |
| arrow and Enter select the next of 20 tabs | 6.351 | 0 B | two frames; two tabs restyled, panels swapped, indicator moved in the frame |
| the same, 20 tabs of three widths | 5.939 | 0 B | the indicator resized too: a second layout pass in the frame |
| arrow key to the next of 20 toolbar buttons | 0.678 | 0 B | Tab stop and focus moved, frame |
| a character typed into an input, or erased | 0.785 | 12 B | asked with the text it would leave (a string), the signal set with it, frame |
| arrow key steps a number field | 1.214 | 0 B | asked, set, formatted into the field in place, committed, frame |
| a digit typed into a number field, or erased | 1.303 | 0 B | edit filtered, the text read as a number, set, frame |
| a held stepper repeats (60 ms) | 2.506 | 0 B | one step and the frames of 60 ms: 4 at 1/60 s |
| a slider's thumb dragged | 2.451 | 0 B | asked, set, thumb translated, indicator resized (a layout), frame |
| arrow key steps a slider | 2.304 | 0 B |  |
| a range slider's thumb dragged, pushing the other | 1.879 | 0 B | two values set in one batch |
| a digit typed into an OTP slot, or deleted | 3.010 | 36 B | filtered, the code set (a string), the slot's text, focus kept, frame |
| arrow key to the next OTP slot | 2.512 | 0 B | focus and the one Tab stop moved, the slot selected, frame |
| the wheel scrolls a view of 200 rows (the window's bars) | 12.358 | 0 B | offset set, bars shown, frame |
| the wheel scrolls a scroll area of 200 rows (its own bars) | 12.945 | 0 B | as above, and the state watched: thumb translated, Scrolling held, frame |
| a scroll area's thumb dragged | 13.732 | 0 B | the view moved in proportion, thumb translated, frame |
| a part opens, animates in, closes and animates out | 3.256 | 824 B | 12 frames of 1/60 s; the part built and removed |
| the pointer moves on a tooltip's trigger | 0.132 | 0 B | the window pointer handler, the rest timer started again, frame |
| a tooltip shown and hidden (kept mounted) | 2.836 | 0 B | placed beside its trigger, states, frames; two frames |
| a tooltip built on show, removed once hidden | 5.732 | 2128 B | its positioner, popup and text built, placed, removed; three frames |
| the pointer crosses the corridor to an open tooltip | 0.210 | 0 B | the safe polygon tested, the intent timer started again, frame |
| a popover pressed open, then closed with Escape (kept mounted) | 3.947 | 0 B | placed, focus moved in and back, Instant on close, frames; two frames |
| a view scrolls under the open popover it holds | 2.004 | 0 B | the trigger's window bounds watched: placed again before paint, frame |
| a popover built on open, removed once closed | 7.995 | 2576 B | its positioner, popup, title and button built, focus in and back; four frames |
| a modal dialog pressed open, then closed with Escape (kept mounted) | 9.708 | 0 B | its modal layer set and cleared, focus in and back; two frames |
| Tab inside a modal dialog | 0.421 | 0 B | the next stop found from the layer's root, frame |
| the pointer moves behind a modal dialog | 0.123 | 0 B | hit test kept to the layer: nothing behind hovered, frame |
| a modal dialog built on open, removed once closed | 11.658 | 3280 B | backdrop, viewport, popup, title and buttons built, focus in and back; three frames |
| a drawer swiped 80 px and let spring back | 11.911 | 0 B | the popup moved with the pointer (Dragging, Instant), the backdrop faded with it, the transition back; 35 frames |
| a drawer swiped between two snap points | 16.667 | 0 B | the nearest point found, the snap change, the transition there; 45 frames |
| arrow key moves a list box of 1000 options, choosing | 0.903 | 0 B | the selection replaced, two options restyled, focus moved, frame |
| Shift and an arrow extend a list box's selection | 0.886 | 0 B | the range from the anchor replaced, two options restyled, frame |
| Home and End across 1000 options | 16.174 | 0 B | focus moved and scrolled into view, frame |
| a letter typed in a list box jumps to an option | 23.942 | 0 B | the prefix search, the selection moved, frame; time advanced past the typeahead |
| Page Down in a virtual list box of 100,000 options | 8.828 | 0 B | a page found by the layout, rows rebound, the selection replaced, frame |
| End and Home across 100,000 options, rows made as they come | 14.158 | 0 B | scrolled to an option with no row yet, rows rebound, frame |
| Right expands a tree row of 20 children, Left collapses it | 26.379 | 7728 B | the rows flattened again, 20 rows made or freed, frame |
| a table of 1000 rows sorted by a column, ascending then descending | 171.067 | 0 B | the descriptor changed, the app's sorted rows reordered by For, frame |
| the arrow keys move up and down a table's column of cells | 22.395 | 0 B | the row selected, its cell in the same column found and focused, frame |
| typeahead: a letter matched in 1,000 labels | 0.093 | 0 B | the prefix search, no frame |
| a menu pressed open, then closed with Escape (kept mounted) | 9.305 | 0 B | its pointer layer set and cleared, focus in and back; two frames |
| the arrow keys move a menu's highlight | 0.977 | 0 B | focus moved, the old and new item restyled, frame |
| the pointer moves between a menu's items | 1.079 | 0 B | the item under it found, focus and highlight moved, frame |
| a submenu opened with Right, closed with Left (kept mounted) | 11.848 | 0 B | placed beside its item, focus in and back; two frames |
| a letter typed in an open menu | 1.939 | 0 B | matched against the collection's text, focus moved; frames |
| the pointer moves along a menubar, switching its menus | 4.844 | 0 B | one menu closed, the next opened and placed at once, frame |
| a context menu opened by a right press, closed with Escape (kept mounted) | 9.644 | 0 B | placed at the pointer, the window held and let go, focus in and back; two frames |
| a menu built on open, removed once closed | 14.474 | 3432 B | its popover and five items built, focus in and back; three frames |
| a select pressed open over its trigger, then closed with Escape (kept mounted) | 24.364 | 0 B | placed with the chosen option on the value, its pointer layer set and cleared, focus in and back; two frames |
| the arrow keys move a select's highlight | 0.816 | 0 B | focus moved, the old and new option restyled, frame |
| the pointer moves between a select's options | 0.860 | 0 B | the option under it found, focus and highlight moved, frame |
| a select pressed open and an option clicked | 27.152 | 0 B | opened and placed, the value set and shown, closed, focus back; two frames |
| a letter typed on a closed select's trigger, choosing | 2.712 | 0 B | matched against the options' text, the value set and shown; frames |
| the wheel over a select's list over its trigger (60 options) | 17.226 | 0 B | the list grown or scrolled, placed and laid out again, frame |
| a digit typed into a combo box of 60 options, or erased | 21.106 | 12 B | the text (a string), the collection filtered by key, each option hidden or shown, frame |
| the arrow keys move a combo box's highlight | 0.524 | 0 B | the old and new option restyled, the field's active descendant, focus kept, frame |
| the pointer moves between a combo box's options | 0.555 | 0 B | the old and new option restyled, frame |
| a combo box opened by Down, an option chosen with Enter | 22.928 | 0 B | opened on the chosen option, the value and the text set, closed; three frames |
| the arrow keys complete an autocomplete's text with the highlighted option | 8.986 | 0 B | the highlight moved, the field's text the option's (kept from before), frame |
| a letter typed into a menu's filter field (20 items), or erased | 9.843 | 12 B | the query (a string), the collection filtered by key, each item hidden or shown, frame |
| the arrow keys move a filtered menu's highlight | 0.551 | 0 B | the old and new item restyled, the field's active descendant, focus kept, frame |
| the text filter: a query matched in 1,000 options' text (no frame) | 61.197 | 0 B | case, accents, spaces and punctuation folded away |
| a navigation menu moved to another trigger's panel by a click (kept panels) | 15.876 | 0 B | which way it moved, the popup measured, held, given the new size and freed; three frames |
| Tab into and through an open navigation menu's panel | 0.804 | 0 B | the walk taking the popup right after its trigger, focus moved; frame |
| a navigation menu built on open, removed once closed | 17.447 | 6760 B | its positioner, popup and a panel of four links built; three frames |
| an in-place nested navigation menu moved by the pointer to its other trigger (kept panels) | 11.655 | 0 B | the pointer from a panel's link onto the other trigger, the panels swapped; frame |
| a nested navigation menu's own popup moved the same way (kept panels) | 11.695 | 0 B | as in place, the nested popup placed against the new trigger; frame |
| the pointer moves onto a stack of three toasts and off | 0.593 | 0 B | the stack opened and its timers paused, or closed and started again; frame |
| a toast swiped 30 px and let spring back (11 frames) | 5.230 | 0 B | the drag measured, the toast moved by its transform, then back; no layout |
| F6 to a stack of three toasts, Tab to the first, through it and out | 2.664 | 0 B | focus to the stack, which opens and waits, then through the toast and back to where it was; five frames |
| a toast's description changed | 3.805 | 88 B | the text written in place and read out (a string, as a screen reader takes one); frame |
| a toast added, read out, timing out after a second and leaving | 9.744 | 4376 B | its root, title, description and close built and removed; 62 frames |
