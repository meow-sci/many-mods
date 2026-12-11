# Beverage Cooler native XML validation

Split out of Wing Walker's native harness when Wing Walker became its own mod; the loader, ARM64
retarget option and `KSA_EXTRA_DLL_DIRS` handling are the same. Run from the many-mods repository root on
an x64 .NET host:

```sh
dotnet build mods/unscience/beverage-cooler.native-tests/beverage-cooler.native-tests.csproj -c Release
dotnet run -c Release --no-build --project mods/unscience/beverage-cooler.native-tests/beverage-cooler.native-tests.csproj
```

On ARM64 add `-- --allow-il-header-retarget` and supply the game's managed dependencies that
`current/dll/` lacks (MemoryPack.Core, Tomlet, Microsoft.Extensions.Logging.Console, System.IO.Hashing, ...)
through `KSA_EXTRA_DLL_DIRS`; only exact assembly versions are loaded. The `PartModel.Get` regression
needs the game's matching `System.IO.Hashing` package assembly. Not part of CI for that reason.

`CoolerNativeChecks` invokes the actual native cosmetic variant-family validator before strict
deserialization. It checks inherited gameplay, stable Body/Lid/LidCollider slots, the shared
mechanical lid, native Actuate module, the 30 L capacity (12 meals+2 CO₂ canisters; the meal cap
comes from the decoded `MaxMeals` since KSA 6067), and negative
variant metadata, mechanical-subpart and Habitat storage-capacity drift cases. The actual native GLB loader binds both lid slots
and samples the closed, halfway and 100° open transforms, with a fixed hinge. Native PartInstance XML overrides round-trip both variant IDs,
different depleted stocks, fractional consumption and partial opening/closing lid state. No live
renderer, habitat-zone reconstruction, whole-world load or physics/contact acceptance is claimed.

`CoolerRenderCacheChecks` calls the real `PartModel.Get` without GPU initialization. A negative
fixture reproduces repeated `Shell`/`Trim`/`Foil` keys: the native global cache returns red-body
geometry for the lid and steel variant, and aliases the body/lid foil meshes. The decoded XML must
produce twelve distinct models, each retaining its exact requested template and expected body/lid
mesh plus red/steel/common or native `CoreSurfacesB_Material` foil
material. Repeated lookups must return the same correct model. The fixture snapshots and restores
the native first-model dictionary and both instance lists in `finally`, disposes only its own
models, and verifies that no test entries remain. GPU rendering still requires an in-game retest.
