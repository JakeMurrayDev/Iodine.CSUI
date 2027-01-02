# AGENTS.md

Iodine.CSUI: a UI framework drawn on the GPU with fine-grained signals, Native AOT, and no allocation on interaction frames. What it is: [README.md](README.md). How each part works: the table below. Its terms: [docs/CONTEXT.md](docs/CONTEXT.md). Family-wide facts: [FAMILY.md](https://github.com/JakeMurrayDev/Iodine/blob/main/FAMILY.md).

## Where to work

Start each session in a worktree of its own, on a new branch from the latest `origin/main`, whatever the main checkout is on: its branch may be another session's. Only a session that needs the unmerged changes of the session that started it branches from that session's branch.

```bash
git fetch origin main && git worktree add .claude/worktrees/<name> -b <name> origin/main
```

## Commands

Build, test, the policy checks, the public API script and the gates: [CONTRIBUTING.md](CONTRIBUTING.md#commands).

## Where each area is documented

Each file holds how its area works, the decisions behind it and what it costs.

| Working on | Read |
|---|---|
| The reactive core, node store, scene, renderer, styling | [docs/design/architecture.md](docs/design/architecture.md) |
| Input events, keyboard, focus, text fields and areas, rich text | [docs/design/text-input.md](docs/design/text-input.md) |
| Shaping, fonts, paragraphs, drawing text | [docs/design/text.md](docs/design/text.md) |
| Windows, the event loop, native menus, dialogs, the tray, the clipboard, drags between apps | [docs/design/shell.md](docs/design/shell.md) |
| iPhone and iPad: starting, the loop, frames, app state, insets, fingers | [docs/design/ios.md](docs/design/ios.md), [its package](docs/design/ios-packaging.md), and [what comes next](docs/audits/5-iphone/README.md) |
| Android: the activity, the surface, frames, app state, insets, back, the package | [docs/design/android.md](docs/design/android.md) and [what comes next](docs/audits/6-android/README.md) |
| Timers, animated values, resources | [docs/design/animation.md](docs/design/animation.md) |
| Layers, clips, images, paths and SVG, scrolling, backdrop blur | [docs/design/drawing.md](docs/design/drawing.md) |
| Glass, and the system's own views inside a window | [docs/design/glass.md](docs/design/glass.md) |
| Flex, grids, wrapping, virtual lists, the layout cache | [docs/design/layout.md](docs/design/layout.md) |
| Context, boundaries, state styles, transitions, focus rings, actions and keymaps, drag and drop, themes | [docs/design/services.md](docs/design/services.md) |
| Accessibility, the testing package, the inspector, DevTools, hot reload, idle trim, CI | [docs/design/tools.md](docs/design/tools.md) |
| Popups, groups, presence, placing | [docs/design/behavior.md](docs/design/behavior.md) |
| A stack of screens, going back, swipes from the edge | [docs/design/screens.md](docs/design/screens.md) |
| Platform conventions, collections, selection, forms | [docs/design/building-blocks.md](docs/design/building-blocks.md) |
| A headless family | [docs/design/components.md](docs/design/components.md), then its [decisions](docs/decisions/components.md) and [costs](docs/design/components-costs.md) |
| The Mac, Windows, Linux and iPhone skins | [docs/design/skins.md](docs/design/skins.md) |
| Tests and the allocation gate | [docs/design/tests.md](docs/design/tests.md) |
| The benchmark's method and tables | [docs/design/performance.md](docs/design/performance.md) |
| What an optimization tried, kept and rejected | [docs/archive/optimizations.md](docs/archive/optimizations.md) |
| A/B runs against earlier commits | [docs/archive/ab-runs.md](docs/archive/ab-runs.md) |
| Running the samples, every Playground flag and benchmark mode | [docs/running.md](docs/running.md) |
| Repository layout, package names and rules | [docs/README.md](docs/README.md), [CONTRIBUTING.md](CONTRIBUTING.md) |
| What doesn't work yet | [docs/limitations.md](docs/limitations.md) |
| The user guide | `site/content/*.html`, built by `python3 -I site/build.py` |

## The one rule

When something goes wrong, add an analyzer rule, a banned API or a test that would have caught it. Don't add guidance to this file.
