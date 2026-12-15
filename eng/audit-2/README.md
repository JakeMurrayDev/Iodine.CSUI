# Audit 2's probes

The evidence behind [Audit 2](../../docs/audits/2-ui-fundamentals/README.md). These projects aren't in the solution, CI or the packages, and they see only public API.

| Folder | What it is |
|---|---|
| [Harbor](Harbor) | A small design system, written as an app would: three token sets, recipes, a workspace, a collection, a form and an invented control |
| [Probes](Probes) | Claims about it, each with the outcome recorded when the audit ran |
| [Allocations.Analyzer](Allocations.Analyzer) | A trial analyzer for `[AllocationFree]` |
| [Allocations](Allocations) | Its tests, its run over `GridTracks.Intern`, and the runtime budgets beside it |

```bash
dotnet run --project eng/audit-2/Probes -c Release -f net10.0 -- check
```

Runs every probe. A line starts with `holds` or `FAILS`: a failing probe is a recorded defect or gap. The run exits 1 only when an outcome *changed*, so after a fix the probe shows `CHANGED`; update its recorded outcome with the fix. Add a prefix to run some, such as `check cascade.`, and use `-f net11.0` for .NET 11.

```bash
dotnet run --project eng/audit-2/Probes -c Release -f net10.0 -- shots out/audit-2/shots
```

```bash
dotnet run --project eng/audit-2/Probes -c Release -f net10.0 -- measure
```

`measure` takes one of `avatars`, `large`, `theme`, `tracks`, `setters`, `readback`, `burst` or `eviction`. `profiles` takes `contract`, `collections` or `posts`. Both want a quiet machine.

```bash
dotnet run --project eng/audit-2/Allocations -c Release
```

For Native AOT, publish the probes with `-p:PublishAot=true -p:TreatWarningsAsErrors=false`. Silk.NET's loader warns, as it does for Playground. `measure avatars` reads page counts by reflection, so it runs only under the JIT.

Once a defect has its permanent test, its probe can go. Once all have, this folder can.
