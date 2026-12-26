# Audit 4 probes

[Findings and measurements](../../docs/audits/4-authoring/README.md) · [Dispatch](Dispatch.cs) · [Shared picker](Picker.cs) · [Sample changes](scoped.patch)

Use a fresh feed, the repository SDKs, Python 3.9 or newer, Bash, patch and diff. The recorded run used macOS arm64. From the checkout root, with a GPU and the Native AOT toolchain installed, run

```bash
feed="$(mktemp -d)"
bash eng/pack.sh "$feed"
bash eng/audit-4/run.sh "$feed" osx-arm64
```

Omit the RID to run only the JIT builds. Set `AUDIT_GPU=0` for the interaction and allocation checks without pictures, contrast checks, saved reports or file comparisons. The runner keeps the temporary directory printed on its first line, including a private package cache, template hive, builds, reports and any published executables. Allow several GB. Delete that run directory when finished. The feed and output directories need to be distinct.

## What the runner does

1. [prepare.py](prepare.py) checks the readme in each of the seven packages and the assemblies and XML docs for both targets in all six libraries. It compares the five AccessKit binaries inside Core with the files in the checkout. It creates three app projects outside the checkout using the packaged template with tests disabled, adds Headless and Testing at the template's package version, and sets the two target frameworks. Every run restores into an empty cache. Keep the feed at the template's version.
2. [guide.py](guide.py) independently builds [the scoped snippets](../../site/snippets/ScopedComponents.cs) as a library on both targets after running the guide's command that adds the Headless package. The version must match the template.
3. Reference compiles the original Bridge and Charter sources together with [the driver](Samples.cs) in place of their window entry points. Scoped applies the [patch](scoped.patch) to copies, adds the picker and runs the same driver. It verifies focused options, selection, teardown, remount and construction costs. The patch targets the audited revision. Rebase it deliberately if the samples change.
4. Dispatch is a new app and [its checks](DispatchChecks.cs). Launch the generated executable without arguments for the desktop UI. Pass `check` for headless tests or `check <output-folder>` to add GPU checks and save the reports. In a JIT build run the DLL with `dotnet`.
5. For each runtime, the runner compares the five pairs of PNGs and accessibility snapshots byte for byte. It compares the recorded Dispatch journey with its replay through [csui-report.py](../csui-report.py). Compare within a runtime on one machine. Fonts and rendering vary between hosts.

## Reading results

A successful run verifies that a single Down reopens the picker, End reaches the last option, Enter commits it and focus returns to the trigger. It checks the highlight after the row height changes, the name and identity of the controlled list, and form resets with and without a callback. Bridge and Charter exercise the original and scoped versions of the picker. Dispatch records and replays a journey without the original extra keystroke.

The macOS Native AOT job runs the JIT checks with `AUDIT_GPU=0` against the feed that all three platforms consume. The command above adds images, contrast, saved report comparisons and Native AOT runs of the probes themselves. The drivers stay outside the solution and the published packages.
