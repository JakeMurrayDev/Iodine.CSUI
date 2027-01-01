# Flotilla

A community chat made to find the framework's limits in what changes while nobody touches it: messages, people, reactions, moving emoji and calls.

```bash
dotnet run -c Release -f net10.0 --project samples/Iodine.CSUI.Flotilla
```

Its server is a second process that the app starts by itself, over a WebSocket on this machine. Everybody and everything in it is made up from a seed, and nothing goes to the internet.

## Try

- **Events a second**, in the strip along the bottom, goes from **Calm** to **5,000**. The strip shows what each frame costs as it does.
- **A channel under Calls** is joined by a click, with up to nine cameras of 30 pictures a second.
- **⌥↓** and **⌥↑** go to the next channel and the one before.
- **⌘⇧E** hides the strip, and **⌘⇧P** the people.

[Every flag](../../docs/running.md#flotilla), with `--storm`, `--measure`, `--soak` and `--shots`.

## The code

| Where | What |
| --- | --- |
| [Server](Server) | The server: the made-up world, what happens in it, and the pictures it draws |
| [Wire](Wire) | The messages between the two, how they are written, and the connection |
| [Model](Model) | What the app knows of the server: the channels, messages, people, pictures and the call |
| [Views](Views) | The window's parts |
| [Model/Meter.cs](Model/Meter.cs) | What a frame costs and how long an event takes to show |
| [Measure.cs](Measure.cs), [Offscreen.cs](Offscreen.cs), [Soak.cs](Soak.cs) | `--measure`, `--offscreen`, `--shots` and `--soak` |

[What it measured](../../docs/performance/flotilla.md) has the limits set beforehand and which of them held. [Its tests](../../tests/Iodine.CSUI.Tests/Samples/FlotillaTests.cs) check the app and the server.
