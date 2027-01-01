# Logbook

A document editor: ten days at sea in one long text, with formats, an outline that follows the scroll, and comments that stay beside their words.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Logbook
```

## Try

- **Select some words.** The tools come up beside them: formats, a heading, or a comment. **Alt+F10** goes to them from the text, and **Escape** puts them away.
- **Type above a comment.** It stays level with its words. Press its quote to go to them, or "Resolve" when it is dealt with.
- **Press a heading in the outline** to go there.
- **Make the window narrow.** Under 1,120 px the outline is in a popup, and under 800 px the comments are too.
- **Switch the look** between Fair copy and Night watch, with the button at the end of the header.

## The code

| Where | What |
| --- | --- |
| [LogbookApp.cs](LogbookApp.cs) | The page, the outline, the margin and the tools over a selection |
| [LogDocument.cs](LogDocument.cs) | The headings and comments, and how their places follow each edit |
| [Voyage.cs](Voyage.cs) | The text and the comments it starts with |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/LogbookTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-logbook-found) was fixed in the framework.
