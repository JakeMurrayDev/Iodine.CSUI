# Galley

A ship's cook's tablet, made to be worked by a finger: a page, a strip of timers, rows, knobs and a drawer that all drag. A mouse drags as a finger does.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Galley
```

It also [runs on an iPhone or an iPad](../Iodine.CSUI.Galley.Phone), where several fingers can turn as many knobs at once.

## Try

- **Turn the stove's knobs** while it swings with the ship. "Hang free" holds it straight.
- **Push a row of the store aside:** one way uses one up, the other puts it on the list to buy.
- **Pull the bar at the foot up** for the recipe. It stops half way and all the way.
- **Press the three "A" buttons** for words up to twice the size. The button beside them switches between two looks, Enamel and Iron.

## The code

| Where | What |
| --- | --- |
| [GalleyApp.cs](GalleyApp.cs) | Everything on the tablet |
| [Stores.cs](Stores.cs) | The rings, timers, provisions and recipe |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/GalleyTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-galley-found) was fixed in the framework.
