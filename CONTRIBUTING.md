# Contributing

## Setup

- **SDKs:** .NET 10 and .NET 11, as CI installs. Every library builds for both, and the tests run on both.
- **A Mac or a Windows PC** for anything that opens a window or needs the GPU: the samples, pixel verification and the native shell checks. On Windows, `IODINE_GPU_TESTS=on` runs the GPU tests too. CI builds and tests on macOS, Linux and Windows.
- **A clone** is all it takes; everything else comes from NuGet, including the validation library:

```bash
git clone https://github.com/JakeMurrayDev/Iodine.CSUI.git
```

## Commands

| Task | Command |
|---|---|
| Build | `dotnet build Iodine.CSUI.slnx -c Release` |
| Test (Release: the allocation gate needs it) | `dotnet test --project tests/Iodine.CSUI.Tests -c Release` |
| Policy checks (comments, suppressions, docs, boundaries, packages, README examples) | `dotnet test --project tests/Iodine.CSUI.Policy.Tests -c Release` |
| Record public API added or removed in a project's `PublicAPI.Unshipped.txt` | `bash eng/update-public-api.sh src/Iodine.CSUI` (the project's folder) |
| Native AOT check (exactly six Silk.NET warnings) | `dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/aot` |
| Pack every library, with every OS's native libraries, and the `dotnet new` template into a folder | `bash eng/pack.sh out/feed` (`--this-os` packs this machine's natives alone, for a quick local check) |
| An app made from the packages alone: Native AOT for a RID, run | `bash eng/consumer/run.sh out/feed osx-arm64` |
| Apps made from the template package: built, tested, published with Native AOT | `bash eng/template/run.sh out/feed osx-arm64` (a third argument replaces nuget.org as the source of everything else) |
| Compare incremental frames with full repaints | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- verify` |
| Every playground page, by pointer and Tab (exits 1 on any error; `--check-fails` must) | `dotnet run -c Release --project samples/Iodine.CSUI.Playground -- --check` |
| Benchmarks | `dotnet run -c Release --project bench/Iodine.CSUI.Bench -- run` (and `text`, `layout`, `services`, `tools`, `components`, …) |
| The guide | `python3 -I site/build.py`, into `site/public` |

[docs/running.md](docs/running.md) has every sample flag and benchmark mode.

Benchmark runs write to `out/bench/` by default. Use `--out` for a separate run. Only copy reviewed results into `docs/performance/` and update the matching tables in [the performance notes](docs/design/performance.md) together.

## Rules

The build and the policy tests enforce the conventions of the Iodine projects ([FAMILY.md](https://github.com/JakeMurrayDev/Iodine/blob/main/FAMILY.md)):

- **Warnings are errors**, and suppressions are allowed only where [eng/policy](eng/policy) lists them with a reason.
- **No comments** in C# under `src`, `tests` and `bench`. Every public member has XML documentation in the family's wording.
- **Exception messages** start with `Iodine: `.
- **Public API changes** are recorded in `PublicAPI.Unshipped.txt` against the baseline in `PublicAPI.Shipped.txt`, removals with `*REMOVED*`; the build fails on one that isn't. No public signature names a Silk.NET type, no public field holds an array, and the engine (the scene, the layout tree, the atlases, the shaper and the renderer) stays internal: the framework, the tests, the testing package and the benchmarks reach it through `InternalsVisibleTo`.
- **Tests** use xUnit and AwesomeAssertions, and packages are pinned centrally.
- **Steady interaction frames allocate nothing.** The allocation gate measures it in Release, and the components and skins benchmarks check it with `--alloc-check`: CI runs them under JIT on macOS, against budgets that hold under Native AOT too, and a change that adds to what building a part allocates must keep it within them.
- **A defect gets a guard.** Whatever went wrong gets a test, an analyzer rule or a banned API that would have caught it.
- **README examples are compiled code.** Each C# block in the README quotes a `#region` in `site/snippets` or [ReadmeTests.cs](tests/Iodine.CSUI.Tests/Samples/ReadmeTests.cs) exactly, named by the `<!-- region: … -->` line above it.

## Repository layout

[The repository map](docs/README.md) connects each project to its design notes, package boundaries and tests.
Builds write to `out/bin/<project>` and `out/obj/<project>`. CI publishes the generated guide as the `csui-guide` artifact.
Open `site/public/index.html` after extracting it to keep the links to the repository documents working.
