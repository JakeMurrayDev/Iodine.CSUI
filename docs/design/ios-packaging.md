# Packaging for iPhone and iPad

`Iodine.CSUI.iOS` is what an iOS app adds beside `Iodine.CSUI`. It has no assembly. It carries what the iOS build needs and NuGet doesn't otherwise bring, and the entries every app would write by hand. [The package readme](../../src/README.md#iphone-and-ipad) has the whole project file, and [running](../running.md#phone) how to build and start the samples.

| An app needs | From |
|---|---|
| wgpu | This package: `runtimes/ios/native/libwgpu_native.xcframework`, for the device and the simulator, built by [`eng/ios/build-wgpu.sh`](../../eng/ios/build-wgpu.sh) |
| AccessKit | This package: `runtimes/ios/native/libaccesskit.xcframework`, for the device and the simulator, out of AccessKit's own release by [`eng/ios/get-accesskit.sh`](../../eng/ios/get-accesskit.sh) and committed |
| HarfBuzz | `HarfBuzzSharp.NativeAssets.iOS`, a dependency of this package |
| SDL | `ppy.SDL3-CS`, which `Iodine.CSUI.Core` depends on, has it for iOS already |
| Info.plist entries | [`Iodine.CSUI.iOS.plist`](../../src/Iodine.CSUI.iOS/buildTransitive/Iodine.CSUI.iOS.plist): SDL's scene delegate, a launch screen, pointers told from fingers, 120 Hz on an iPhone, the ways the app turns, several windows on an iPad, unless `IodineMultipleWindows` is `false` ([`OneWindow.plist`](../../src/Iodine.CSUI.iOS/buildTransitive/OneWindow.plist)). [`Devices.plist`](../../src/Iodine.CSUI.iOS/buildTransitive/Devices.plist): iPhone and iPad |
| Privacy manifests | One for the app, for the listed functions .NET calls; one in wgpu's framework and one in AccessKit's; and one the build puts into SDL's, whose package has none. HarfBuzz calls no listed function |

An entry in the app's own `Info.plist` replaces the package's, and an app that brings a `PrivacyInfo.xcprivacy` gets that alone, so it repeats the reasons in [`App.xcprivacy`](../../src/Iodine.CSUI.iOS/buildTransitive/App.xcprivacy). `IodineAppManifest=false` leaves all the Info.plist entries out.

The samples don't use the package but its files: [`samples/Phone.props`](../../samples/Phone.props) imports the same props and targets and links AccessKit from the package's folder and wgpu from `out/ios`. A second sample for the phone is a project that imports it and names itself.

> **Decisions for the package**
> - *Kept: a package of its own, named by the rule for this framework's packages.* In Core, 6 MB of wgpu for iOS would come with every desktop app's restore. Its dependencies are for `net11.0-ios` alone, so a desktop project that adds it by mistake fails at restore and says why.
> - *Kept: .NET 11 only.* On .NET 10 the runtime for iOS is Mono, which nothing here has been tried on.
> - *Kept: a nuspec written by hand.* A project can depend on HarfBuzz's iOS package only if it targets iOS, and that takes the iOS workload. The packages are packed on Linux, without it. The wgpu library is built on a Mac first, and packing stops if it is missing.
> - *Rejected: naming SDL's framework in the project.* The iOS SDK finds an `.xcframework` in a package's `runtimes/ios/native` itself. Naming it as well did no harm and no good.
> - *Kept: AccessKit's library from its own release, committed as a framework.* Its iOS library is built as the desktop's are, so nothing is gained by building it here. But an app can't carry it as it comes: it is a bare dylib whose device half says iOS 10, while an app's framework needs an Info.plist that names the same minimum iOS as the library, and a privacy manifest. A script does that once per release, from the archive the desktop's libraries came from, checked against its SHA-256. Without its local symbols it is 0.5 MB instead of 0.9.
> - *Rejected: fetching it in CI, as wgpu is built there.* wgpu is 6 MB and has to be compiled; this is 1 MB for both halves, and a checkout that has it needs neither a Mac nor a download to pack.
> - *Kept: the exact version of `Iodine.CSUI`.* The bindings in Core match one commit of wgpu, so the two packages go together.

**Two faults of the iOS SDK that the targets work around** (27.3.11109):

- It leaves one runtime's files behind for the other. Release on the ordinary runtime, built after Native AOT in the same folders, stopped at "duplicate interface definition for class 'NSArray'", and Native AOT built after the ordinary runtime shipped that one's framework, 345 MB in the simulator. A build whose runtime differs from the last one's now starts clean.
- It links UIKit only if the app's C# uses it, but .NET's own start code always does. Trimmed for an iPhone on the ordinary runtime, an app that draws everything itself didn't link.

**Native AOT is what a published phone app should use**, and the project says so with `PublishAot`. The package can't say it: NuGet reads a package's props only after the restore that would fetch the compiler. The [Phone sample](../../samples/Iodine.CSUI.Phone), 30 December 2026, its launch times a day earlier:

| | Native AOT | ordinary runtime |
|---|---:|---:|
| The app for an iPhone, unsigned | 13.1 MB | 27.5 MB |
| The same, zipped | 5.6 MB | 10.3 MB |
| Launch to first window in the simulator, median of 6, two rounds | 617 and 387 ms | 2,880 and 2,262 ms |

The simulator's ordinary build isn't trimmed, and other work ran on the machine, so the launch times show which is faster and not by how much on an iPhone. Neither has run on one. Debug stays on the ordinary runtime.

**Where the 13.1 MB go:** the app and the framework 6.2 MB, wgpu 2.5, SDL 2.0, HarfBuzz 1.8, AccessKit 0.5. Text editing and VoiceOver took the app from 5.3 MB to 6.2, the sample's two pages for them and the checks it runs on itself included. Optimizing wgpu as one crate and leaving out its GLSL and SPIR-V readers took it from 3.9 MB to 2.5; the framework's shaders are WGSL. SDL and HarfBuzz come built from their packages, so a smaller one of either means building it here.
