# Contributing

## Setup

- **SDKs:** .NET 10 and .NET 11, as CI installs. Every library builds for both, and the tests run on both.
- **A Mac, or a Windows or Linux PC,** for anything that opens a window or needs the GPU: the samples, pixel verification and the native shell checks. On Windows, `IODINE_GPU_TESTS=on` runs the GPU tests too. CI builds and tests on macOS, Linux and Windows.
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
| Native AOT check (no warnings) | `dotnet publish samples/Iodine.CSUI.Playground -c Release -r osx-arm64 -p:PublishAot=true -o out/aot` |
| Build wgpu for iOS, which the full pack and the iPhone samples need (a Mac with Xcode and Rust; once) | `bash eng/ios/build-wgpu.sh` |
| Check that nothing asks an older iOS for a class or method it doesn't have (a Mac with Xcode) | `python3 -I eng/ios/check-availability.py` |
| Get what building for Android needs, into the SDK in `ANDROID_HOME` | `bash eng/android/get-tools.sh` (`--emulator` adds an emulator) |
| Build wgpu for Android, which the full pack and the Android samples need (macOS or Linux, with Rust; once) | `bash eng/android/build-wgpu.sh` |
| Pack every library, with every OS's native libraries, and the `dotnet new` template into a folder | `bash eng/pack.sh out/feed` (`--this-os` packs this machine's natives alone, for a quick local check, and leaves out the iOS and Android packages if wgpu for them isn't built) |
| Check a folder of packages as a release does: names, version, commit, icon, symbols | `python3 -I eng/check-packages.py out/feed $(git rev-parse HEAD)` |
| An app made from the packages alone: Native AOT for a RID, run | `bash eng/consumer/run.sh out/feed osx-arm64` |
| An iPhone app made from the packages alone: Native AOT, started in a simulator (a Mac with the iOS workload) | `bash eng/consumer/ios/run.sh out/feed` (a second argument names the simulator) |
| An Android app made from the packages alone: Native AOT, started on a device | `bash eng/consumer/android/run.sh out/feed` (a second argument names the device) |
| The same in an emulator of its own that needs no graphics card | `bash eng/android/with-emulator.sh bash eng/consumer/android/run.sh out/feed` |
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
- **Guide examples are compiled code too.** They are `#region`s in `site/snippets`, or in [GuideExamples.cs](tests/Iodine.CSUI.Tests/Samples/GuideExamples.cs) when a test runs them.

## Releasing

A release is a tag on `main` whose packages [release.yml](.github/workflows/release.yml) publishes to nuget.org. It builds nothing: it takes the packages CI made and tested at that commit. All packages share one version, and a version on nuget.org can't be replaced.

1. In a pull request, set the version in `src/Directory.Build.props` and the template (a policy test names every place), and mark the API as shipped: `python3 -I eng/ship-public-api.py`.
2. Once it is merged and CI has passed on `main`, tag that commit `v<version>` and push the tag.
3. Run the workflow from `main`: `gh workflow run release.yml -f tag=v<version>`. Its first job checks the tag, CI's result, the API files and every package, and only then does the second ask for approval and publish.
4. In the next pull request, raise the version, so a package built from `main` can't be taken for the published one.

Before the first release, once:

- On GitHub, make an environment named `nuget` with a required reviewer, open to `main` only, and a repository variable `NUGET_USER` holding the nuget.org profile name.
- On nuget.org, add a [trusted publishing policy](https://www.nuget.org/account/trustedpublishing): owner `JakeMurrayDev`, repository `Iodine.CSUI`, workflow `release.yml`, environment `nuget`, free to push new packages, with every ID in `eng/packages.txt` listed. No API key is stored. Add a new package to the policy before its first release: nuget.org refuses one the policy doesn't list.

## Repository layout

[The repository map](docs/README.md) connects each project to its design notes, package boundaries and tests.
Builds write to `out/bin/<project>` and `out/obj/<project>`. CI publishes the generated guide as the `csui-guide` artifact.
Open `site/public/index.html` after extracting it to keep the links to the repository documents working.
