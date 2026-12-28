# VehicleRegistrar

A headless StarMap helper that installs a mod's bundled vehicle designs into the active KSA instance.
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

## Save ownership

The helper reads only explicitly registered folders. It checks the metadata name and XML structure,
then stages both files together outside the save list and moves the directory into `Vehicles`.
KSA resolves the parts at load time. Messages prefixed with `[VehicleRegistrar]` report installation,
conflicts and failures. A bad template does not block subsequent registrations.

Existing paths and saves with the same metadata name take priority, including edits and older versions.
The helper never updates or uninstalls a player's copy. Moving it out of `Vehicles` lets the next startup
install the bundled version again. Remove any harness vehicle seeding for these designs so tests exercise
the real startup path. See the [fresh-instance test](../../mods/trek-wars/docs/game-tests.md#registration).
