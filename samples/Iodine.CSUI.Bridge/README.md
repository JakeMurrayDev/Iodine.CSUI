# Bridge

A dense workspace: a harbour master's table of 10,000 ships to filter, sort and pick from, the one picked beside it, and every command by name.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Bridge
```

## Try

- **⌘K** (Ctrl+K elsewhere) opens the commands, where you can also pick one of three looks: Desk, Night and Deck.
- **⌘F** goes to the filter.
- **Drag the strips** between the panes, or press the arrow keys on one.
- **Make the window narrow.** The panes stack below 760 px.

## The code

| Where | What |
| --- | --- |
| [BridgeApp.cs](BridgeApp.cs) | The panes, the table and the commands |
| [Ships.cs](Ships.cs) | The ships, the same ones in every run |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the three looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/BridgeTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-bridge-found) was fixed in the framework.
