# VehicleRegistrar

A headless StarMap helper that keeps a mod's bundled vehicle designs current in the active KSA instance.
The game supplies the vehicle list, editor and launch flow.

## Adopt it

1. Package each design as `Vehicles/<folder>/meta.toml` and `Vehicles/<folder>/vehicle.xml` next to your entry DLL. Give each save a unique, launchable `name` in its TOML. KSA uses this as the save ID and the suggested launch ID.
2. Import `$(RepoRoot)shared/VehicleRegistrar/VehicleRegistrar.props` into your code project, or into a private library like [VehicleRegistrar.csproj](../../mods/trek-wars/VehicleRegistrar/VehicleRegistrar.csproj) referenced by your entry project. Use a distinct assembly name per mod, for example `TrekWars.VehicleRegistrar`. The props file supplies the shared source and compile-time KSA and StarMap references. Include the project in the solutions and the shared folder in the mod's workflow inputs.
3. Set `[StarMap]` → `EntryAssembly` in mod.toml to the mod's entry assembly. Put the following class in that assembly, substituting the folder names.

```csharp
using MeowSci.Vehicles;
using StarMap.API;

[StarMapMod]
public sealed class Mod() : VehicleRegistrar("Scout", "Tug") { }
```

StarMap 0.5.4 finds the annotated class in the entry assembly. Its `RuntimeMod.InitializeMod` uses
`GetMethods()`, which includes public inherited methods. The inherited `[StarMapBeforeMain]` runs from
the library after the instance path override and before `Program` calls `VehicleSaves.OnApplicationStart()`.
The helper uses the concrete entry type's assembly location to find the source files.

StarMap stores one BeforeMain action per mod. If you already have one, keep your existing base class
and call the static method inside that hook instead.

```csharp
VehicleRegistrar.Register(typeof(Mod).Assembly, "Scout", "Tug");
```

For an enabled asset-only pack, the host mod can call `VehicleRegistrar.RegisterAsset(packRoot, folder)`
in its own BeforeMain hook. It reads `<packRoot>/Vehicles/<folder>` and owns the destination
`Vehicles/<pack-directory>-<folder>`. KSA uses the original metadata name. See the
[rover pack contract](../../mods/ooo-rovers-core/docs/contracts.md#asset-only-prebuilt-rovers).

## Template ownership

The mod owns `vehicle.xml` and `meta.toml` in each registered instance folder. Choose a unique folder
and launch ID for every design. Supply both files. KSA handles XML parsing when it loads the design.
First install stages the pair outside the save list and moves the directory into `Vehicles`. Subsequent
starts restore missing files and replace each file whose bytes differ, regardless of timestamps or version.
The comparison checks length first, then compares raw bytes in blocks of up to 64 KiB with two
pooled buffers. It stops at the first mismatch. Even a change to whitespace triggers replacement.
Each replacement uses a temporary file in the same directory. Identical files keep their timestamps.

Save variants under a different name in a separate folder. The helper reads TOML names through KSA
only to check for conflicts when installing into a missing folder. If KSA
already has the same metadata name elsewhere, the helper logs the conflict and skips installation to
avoid duplicate menu entries. It never updates another folder by name. Other files, live vessels and
game saves are untouched. Removing a mod leaves its templates behind.

Look for `[VehicleRegistrar]` in the log for updates and errors. A missing source file skips the pair.
Keep harness vehicle seeding disabled for these designs. See the [fresh-instance test](../../mods/trek-wars/docs/game-tests.md#registration).
