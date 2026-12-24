# Wing Walker native XML validation

Checks `WingWalker.xml` (the two mounts) and then `BeverageCooler.xml` (`CoolerNativeChecks`, `CoolerRenderCacheChecks`,
described [below](#beverage-cooler)) with the real `KSA.dll`.

KSA 5901: the appearance-surface check now requires `AnimatedRenderable.PlayAnimation/SetAnimation(IAnimation, float, bool)` with `loop = true` as the default (rev 5810). The harness still needs the game-shipped managed dependencies that `current/dll/` does not contain (Tomlet, MemoryPack.Core, Microsoft.Extensions.Logging.Console, System.IO.Hashing) before it can deserialize content.

Run from the many-mods repository root on an x64 .NET host:

```sh
dotnet build mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj -c Release
dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj
```

On ARM64, the Windows KSA reference `KSA.dll` is x64 and CoreCLR cannot load it directly. The
explicit `--allow-il-header-retarget` option accepts only an IL-only PE with no managed native
header, creates a temp copy, and changes only its two-byte PE machine field to ARM64. It never
changes the source DLL. Supply any managed dependencies omitted from `current/dll/` through
`KSA_EXTRA_DLL_DIRS` (use a path-separated list; only exact assembly versions are loaded):

```sh
KSA_EXTRA_DLL_DIRS=/path/to/matching-managed-dependencies \
  dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj -- --allow-il-header-retarget
```

`KSA_DLL_DIR` can select a different assembly directory; by default it loads the
`ksa-game-assemblies/current/dll/` checkout beside many-mods. The runner reports the build in `version.json`
next to that `dll/` folder,
reflected KSA assembly identity, and file version. It invokes native `GameContentTags.Build`,
`ContentPrePass.Resolve`, and `ContentDeserializer.Deserialize`; checks inherited part rows, module
values, enum values, connector normal via KSA math, and the six Harmony target methods plus five
injected fields (KSA 6067: `IVASeat.UpdateSeatedRenderable` with its `bool inReceivesReflectionProbe`,
native exact-seat `Vehicle.AddCrew(KeyHash, IVASeat)` that replaced Wing Walker's boarding patch, the
removed part-ID `AddCrew` overload, and `Program.ReceivesVesselReflectionProbe`). It verifies the appearance patch's typed public surfaces, including animation
selection, helmet visibility, avatar attachments, and ear state, then rejects an unknown XML
attribute as a strictness check. A synthetic one-bone `Skeleton` and `IAnimation` run against the
native `BoneAnimRuntime` reproduces the constructor-selected seated clip's zero-delta crossfade and
confirms a zero-blend restart applies the standing pose immediately. The executable also exercises native `Habitat.ComputeFullLoad` (with the XML's `MaxMeals="4"` cap: four meals, one canister)
and round-trips two distinct `IVASeatData` names inside actual `PartInstance` components through
KSA's XML overrides. It does not initialize a renderer or need GPU access. The parser does not
resolve asset references or load rows into the live Core library. It calls the empty-seat branch of
`IVASeat.GetSaveData` to verify an unassigned seat emits no stale crew name or module record.
Occupied-seat `GetSaveData` and native unassignment require the game's initialized crew roster.
The editor checks verify the exact `VehicleEditor.OnMouseButton` and private
`PartCloner.Gather(Part,uint)` signatures, selection fields and native `Vehicle.SetSeatCrew` API.

On Windows with the game installed, point `KSA_EXTRA_DLL_DIRS` at the game folder (it must be the same build
as `current/`); KSA 2026.12.16.6121 passed this way (2026-12-24):

```sh
KSA_EXTRA_DLL_DIRS="C:/Program Files/Ahwoo/Games/Kitten Space Agency" \
  dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.NativeTests/WingWalker.NativeTests.csproj
```

## Beverage Cooler

`CoolerNativeChecks` invokes the actual native cosmetic variant-family validator before strict
deserialization. It checks inherited gameplay, the single `Wing Walker` editor tag, the part icon's meshes and materials, stable Body/Lid/LidCollider
slots, the shared mechanical lid, native Actuate module, the 30 L capacity (12 meals+2 CO₂ canisters; the meal cap
comes from the decoded `MaxMeals` since KSA 6067), and negative
variant metadata, mechanical-subpart and Habitat storage-capacity drift cases. The actual native GLB loader binds both
lid slots and samples the closed, halfway and 100° open transforms, with a fixed hinge. Native PartInstance XML
overrides round-trip both variant IDs, different depleted stocks, fractional consumption and partial opening/closing
lid state. No live renderer, habitat-zone reconstruction, whole-world load or physics/contact acceptance is claimed.

`CoolerRenderCacheChecks` calls the real `PartModel.Get` without GPU initialization. A negative
fixture reproduces repeated `Shell`/`Trim`/`Foil` keys: the native global cache returns red-body
geometry for the lid and steel variant, and aliases the body/lid foil meshes. The decoded XML must
produce twelve distinct models, each retaining its exact requested template and expected body/lid
mesh plus red/steel/common or native `CoreSurfacesB_Material` foil
material. Repeated lookups must return the same correct model. The fixture snapshots and restores
the native first-model dictionary and both instance lists in `finally`, disposes only its own
models, and verifies that no test entries remain. It needs the game's matching `System.IO.Hashing` assembly.

Not part of CI: the game-shipped managed dependencies above are not in `ksa-game-assemblies`. The managed,
game-free checks in `tests/WingWalker.Tests` run in CI.
