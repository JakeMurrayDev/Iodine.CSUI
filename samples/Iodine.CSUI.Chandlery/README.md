# Chandlery

A shop with 5,000 photos. Only the cards in view are made, each is used again for other wares as you scroll, and the photos seen last are kept.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Chandlery
```

## Try

- **Scroll fast.** A card never shows one ware's name with another's photo.
- **Press a card**, or Enter on it, for its photo over the whole window. The left and right arrows go on from there, and **Escape** goes back to the card of the last one.
- **Make the window narrow.** Under 720 px the filters move into a popup.
- **Switch the look** between Daylight and Lamplight, with the button at the end of the header.

## The code

| Where | What |
| --- | --- |
| [ChandleryApp.cs](ChandleryApp.cs) | The cards, the filters and the photo over the window |
| [Photos.cs](Photos.cs) | Fetching photos, and keeping the ones shown last |
| [Wares.cs](Wares.cs) | The wares, and the store behind an interface |
| [Painter.cs](Painter.cs) | Paints the photos, so the sample needs no files |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/ChandleryTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-chandlery-found) was fixed in the framework.
