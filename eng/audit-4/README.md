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

1. [prepare.py](prepare.py) inspects the four packages used by the probes for assemblies and XML docs on both targets. It checks the AccessKit files inside Core. It creates three app projects outside the checkout using the packaged template with tests disabled, adds Headless and Testing at the template's package version, and sets the two target frameworks. Every run restores into an empty cache. Keep the feed at the template's version.
2. [guide.py](guide.py) independently builds [the scoped snippets](../../site/snippets/ScopedComponents.cs) as a library with the headless guide's reference, then with the package equivalent. A source checkout next to that temporary project defeats this check.
3. Reference compiles the original Bridge and Charter sources together with [the driver](Samples.cs) in place of their window entry points. Scoped applies the [patch](scoped.patch) to copies, adds the picker and runs the same driver. It verifies focused options, selection, teardown, remount and construction costs. The patch targets the audited revision. Rebase it deliberately if the samples change.
4. Dispatch is a new app and [its checks](DispatchChecks.cs). Launch the generated executable without arguments for the desktop UI. Pass `check` for headless tests or `check <output-folder>` to add GPU checks and save the reports. In a JIT build run the DLL with `dotnet`.
5. For each runtime, the runner compares the five pairs of PNGs and accessibility snapshots byte for byte. It compares the recorded Dispatch journey with its replay through [csui-report.py](../csui-report.py). Compare within a runtime on one machine. Fonts and rendering vary between hosts.

## Reading results

A successful run reproduces the audit, including known gaps. `GAP` marks observed misbehaviour or a guide mismatch. A changed expectation in the C# probes fails the run so the observation can be rechecked. If a fix makes a gap disappear, assert the desired behaviour and move that guard into the permanent suite. The extra Down after reopening in Dispatch is part of the recorded workaround. Remove it with the focus fix. `MISSING` reports packaging findings.

To require the Linux x64 adapter in a full pack, use a new destination outside the checkout. This command stops before generating projects if the file is missing.

```bash
python3 -I eng/audit-4/prepare.py "$feed" "$(mktemp -d)/apps" --require-linux
```

The probes are standalone. They do not participate in the solution, CI or published packages.
