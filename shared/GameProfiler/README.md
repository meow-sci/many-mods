# Shared game-profiler rows (source)

A mod's own rows in KSA's in-game profiler (View > Profiler): main-thread zones and GPU timestamps, named by
the mod, recorded only while the Profiler window is open. Compiled into each consumer as source.

| File | What it is |
| --- | --- |
| `ProfilerRows.cs` | `ProfilerRows` (register a list of main-thread and GPU row names, open zones, read them back), `CpuZone` and `GpuZone` (`using` closes them) |

Consumers import `GameProfiler.props` **after** their own `HostAssembly` items:

- `mods/stargato` (`src/Performance.cs`, twelve CPU rows and GPU depth picking, gate images and mist)
- `mods/the-dish` (`src/Game/DishProfiler.cs`: `TheDish.Update`, `TheDish.Window`)
- `mods/influenced` (`src/Game/InfluencedProfiler.cs`: `Influenced.Frame`, `Influenced.Logos`, `Influenced.Window`,
  `Influenced.Draw`, GPU `Influenced Logos`)
- `mods/purr2d2` (`src/Runtime/Purr2D2Profiler.cs`: eleven `Purr2D2.*` rows from `Purr2D2.Update` to `Purr2D2.Draw`,
  GPU `Purr2D2 Effects` and `Purr2D2 Water Blades`)

purrTTY (`mods/purrtty/src/purrTTY.Display/Diagnostics/GameProfiler.cs`) and Sky Fawkes
(`mods/sky-fawkes/src/Rendering/GameProfiler.cs`) carry older copies of the same code from before this module;
moving them onto it would rebuild and release those mods, so it waits for a change of theirs.

Use:

```csharp
internal static readonly ProfilerRows Rows = new(["MyMod.Frame", "MyMod.Draw"], ["My Mod Draws"]);
Rows.Register();                                      // main thread, at load; Rows.Unregister() at unload
using (Rows.Cpu(0)) { ... }                           // a main-thread zone
using (Rows.Gpu(0, commandBuffer)) { record draws }   // a GPU zone around commands
JsonObject report = Rows.Report(["frame", "draw"], ["draws"]);   // for the mod's agent state
```

Rules it keeps, worth keeping when changing it:

* With the Profiler window closed a zone reads one flag (`Profiler.MainThread.IsActive` / `Profiler.Gpu.IsActive`)
  and returns; nothing else is touched.
* Zones open only on the thread that registered the rows (the main thread). The game's profiler throws at the end
  of its frame when a zone is left open, so always close them (`using`).
* `Profiler.GetOrRegisterTag` returns the existing tag after a mod reload, where the `ProfilerTag` constructor
  would throw.
* Any exception from the profiler turns the rows off and is kept in `Error`; profiling never takes the mod down.
* `Report` gives each row `allocBytesPerFrame`: managed bytes its zones allocated, averaged per frame (the game
  counts them per thread). The Statistics tab's Alloc column is the total over the frames it keeps, not per frame.
* Name main-thread rows like the game's own (`Type.Step`) and GPU rows in words, as the game does.
* StarMap's `AfterOnFrame` runs outside the profiler's frame; a zone there is not recorded. Zones inside the
  game's own frame (Harmony postfixes on `Program.OnFrameViewports`, StarMap `AfterGui`, the render hooks) are.

Changes here rebuild every consumer (each one's workflow watches `shared/GameProfiler/**`).
