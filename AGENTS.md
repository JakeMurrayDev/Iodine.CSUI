# AGENTS.md

Iodine.CSUI: a UI framework drawn on the GPU with fine-grained signals, Native AOT, and no allocation on interaction frames. What it is: [README.md](README.md). How each part works: the table below. Its terms: [docs/CONTEXT.md](docs/CONTEXT.md). Family-wide facts: [FAMILY.md](https://github.com/JakeMurrayDev/Iodine/blob/main/FAMILY.md).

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

## Where each area is documented

Each file holds how its area works, the decisions behind it and what it costs.

| Working on | Read |
|---|---|
| The reactive core, node store, scene, renderer, styling | [docs/design/architecture.md](docs/design/architecture.md) |
| Input events, keyboard, focus, text fields and areas, rich text | [docs/design/text-input.md](docs/design/text-input.md) |
| Shaping, fonts, paragraphs, drawing text | [docs/design/text.md](docs/design/text.md) |
| Windows, the event loop, native menus, dialogs, the tray, the clipboard, drags between apps | [docs/design/shell.md](docs/design/shell.md) |
| Timers, animated values, resources | [docs/design/animation.md](docs/design/animation.md) |
| Layers, clips, images, paths and SVG, scrolling, backdrop blur | [docs/design/drawing.md](docs/design/drawing.md) |
| Flex, grids, wrapping, virtual lists, the layout cache | [docs/design/layout.md](docs/design/layout.md) |
| Context, boundaries, state styles, transitions, focus rings, actions and keymaps, drag and drop, themes | [docs/design/services.md](docs/design/services.md) |
| Accessibility, the testing package, the inspector, DevTools, hot reload, idle trim, CI | [docs/design/tools.md](docs/design/tools.md) |
| Popups, groups, presence, placing | [docs/design/behavior.md](docs/design/behavior.md) |
| Platform conventions, collections, selection, forms | [docs/design/building-blocks.md](docs/design/building-blocks.md) |
| A headless family | [docs/design/components.md](docs/design/components.md), then its [decisions](docs/design/components-decisions.md) and [costs](docs/design/components-costs.md) |
| The Mac skin | [docs/design/skins.md](docs/design/skins.md) |
| Tests and the allocation gate | [docs/design/tests.md](docs/design/tests.md) |
| The benchmark's method and tables | [docs/design/performance.md](docs/design/performance.md) |
| What an optimization tried, kept and rejected | [docs/history/optimizations.md](docs/history/optimizations.md) |
| A/B runs against earlier commits | [docs/history/ab-runs.md](docs/history/ab-runs.md) |
| Running the demos, the repository's layout, limitations | [README.md](README.md) |
| The user guide | `site/content/*.html`, built by `python3 -I site/build.py` |

## The one rule

When something goes wrong, add an analyzer rule, a banned API or a test that would have caught it. Don't add guidance to this file.
