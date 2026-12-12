# AGENTS.md

Iodine.CSUI: a UI framework drawn on the GPU with fine-grained signals, Native AOT, and no allocation on interaction frames. What it is and how it works: [README.md](README.md). Its terms: [docs/CONTEXT.md](docs/CONTEXT.md). Family-wide facts: [FAMILY.md](https://github.com/JakeMurrayDev/Iodine/blob/main/FAMILY.md).

## Commands

| Task | Command |
|---|---|
| Clone with the validation library | `git clone --recurse-submodules …`, or `git submodule update --init` in a clone |
| Build | `dotnet build Iodine.CSUI.slnx -c Release` |
| Test (Release: the allocation gate needs it) | `dotnet test tests/Iodine.CSUI.Tests -c Release` |
| Policy checks (comments, suppressions, docs, boundaries, packages) | `dotnet test tests/Iodine.CSUI.Policy.Tests -c Release` |
| Record new public API in `PublicAPI.Unshipped.txt` | `eng/update-public-api.sh` |
| Native AOT check (exactly six Silk.NET warnings) | `dotnet publish samples/Iodine.CSUI.Demo -c Release -r osx-arm64 -p:PublishAot=true -o out/demo` |
| Pixel check across the models | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- verify` |
| Every playground page, by pointer and Tab | `dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --check` |
| Benchmarks | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- run` (and `text`, `layout`, `services`, `tools`, `components`, …) |

## The one rule

When something goes wrong, add an analyzer rule, a banned API or a test that would have caught it. Don't add guidance to this file.
