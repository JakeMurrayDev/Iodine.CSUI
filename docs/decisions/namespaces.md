# Packages and namespaces

An app references `Iodine.CSUI`, which brings `Iodine.CSUI.Core`, and writes `using Iodine.CSUI;` and `using static Iodine.CSUI.UI;`. Tests add `Iodine.CSUI.Testing`. The names follow the pattern of the other Iodine projects: this framework's own packages are `Iodine.CSUI.*`, and another Iodine product adapted to it is `Iodine.<Product>.CSUI`. The headless primitives are `Iodine.Headless.CSUI` ([Headless primitives](../design/components.md#headless-primitives-iodineheadlesscsui)), beside `Iodine.Headless.Blazor`; the validation adapter is `Iodine.Validation.CSUI`; and each platform's look is a library of its own, `Iodine.CSUI.Skins.Mac`, `Iodine.CSUI.Skins.Windows`, `Iodine.CSUI.Skins.Linux` and `Iodine.CSUI.Skins.iOS` ([Skins](../design/skins.md)).

> **Decisions for the names**
> - *Kept: one namespace, `Iodine.CSUI`, for the core and the framework.* No type names clash between the two assemblies, and an app needs one `using`.
> - *Changed: nothing stays in the bare `Iodine` namespace.* C# looks in a namespace's parents before a file's `using`s, so types in `Iodine` would come before the imports of any code under `Iodine.*`, another Iodine project's included. The rename showed it within this repository: under `Iodine.CSUI`, the samples' constants class `Theme` lost to the framework's `Theme`. The samples' class became `AppTheme`.
