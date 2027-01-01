# Charter

A long form that books a boat: five sections that open and close, fields that hang on others, and a draft that is there again the next time.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Charter
```

The draft is kept in your local app data, under `Iodine Charter`. `--data DIR` keeps it elsewhere.

## Try

- **Choose another voyage.** A harbour cruise needs no second harbour, and an expedition needs a certificate, a life raft and a satellite phone.
- **Press Book with something missing.** Each line of the list that shows goes to its field and opens its section.
- **Ask for the Kittiwake in August.** The made-up office refuses it, and the form says so at the field.
- **Switch to the night look**, which is red to spare eyes used to the dark.

## The code

| Where | What |
| --- | --- |
| [CharterApp.cs](CharterApp.cs) | The form, its sections and its rules |
| [Answers.cs](Answers.cs) | What has been filled in, each answer a signal of its own |
| [Draft.cs](Draft.cs) | The boats and extras, and the draft as it is kept in a file |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/CharterTests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-charter-found) was fixed in the framework.
