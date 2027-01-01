# Channel 16

A chat between boats and a harbour, with messages of every height. Nothing on screen jumps as messages, history and pictures arrive. The other boats are made up, and write now and then.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Channel16
```

## Try

- **Scroll up.** Earlier messages and pictures are fetched as you get near them, and what you are reading stays where it is.
- **Stay there a while.** A button counts what has come since, and takes you back to the end.
- **Enter** sends, and **Shift+Enter** starts a new line.
- **Write something, then change channel.** Each channel keeps what you were writing.
- **Switch the look** between a handset and a wheelhouse at night.

## The code

| Where | What |
| --- | --- |
| [Channel16App.cs](Channel16App.cs) | The channels, the messages and the box to write in |
| [Channel.cs](Channel.cs) | One channel, as far as it has been fetched |
| [Radio.cs](Radio.cs) | Where messages come from, behind an interface, and the made-up one |
| [Tokens.cs](Tokens.cs) | What the looks differ in, and the two looks |
| [Recipes.cs](Recipes.cs) | The app's parts, each written once from the tokens |

It uses public API alone: the framework and the [headless components](../../src/Iodine.Headless.CSUI), with a look of its own.

[Its tests](../../tests/Iodine.CSUI.Tests/Samples/Channel16Tests.cs) try its features together in each look, and [what they found](../../docs/audits/2-ui-fundamentals/visual-suite.md#what-channel-16-found) was fixed in the framework.
