# Tide board

A live dashboard of a made-up harbour, where a minute passes each second. Its plots and numbers change ten times a second and allocate nothing as they do.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.TideBoard
```

## Try

- **Point at a plot**, or use the arrow keys on it, to read any minute. **Escape** goes back to now.
- **Show the last 1, 6 or 24 hours**, with the limits each gauge is held to.
- **Figures** writes the readings out as a table, and **Pause** stops the time.
- **Switch to the wall look**, made to be read from across the room.

## The code

| Where | What |
| --- | --- |
| [TideBoardApp.cs](TideBoardApp.cs) | The board, and the passing of time |
| [Harbour.cs](Harbour.cs) | The gauges, their readings and their limits |
| [Plot.cs](Plot.cs) | A plot drawn on a canvas, with its limits and what is pointed at |
| [Trace.cs](Trace.cs) | The small line beside a number |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/TideBoardTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-tide-board-found) was fixed in the framework.
