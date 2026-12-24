# sky-fawkes: rules for agents

Read the root `AGENTS.md` first, then `docs/index.md` (this mod's knowledge bundle; start with
`docs/overview.md`). The specification is `docs/DESIGN.md`; background research is in `docs/research/`; what real
entries look like is in `docs/reference/`. Paths below are relative to `mods/sky-fawkes/`; run commands from the
repository root.

## Code

- `src/Core/` is plain .NET: BCL and `System.Numerics` only. It never references `KSA`, `Brutal.*`, `StarMap` or
  `HarmonyLib` (no `using`, no qualified names), because `tests/core` compiles it without the game.
- Everything that depends on a craft's shape happens on the GPU, for every glowing craft, and nothing is read back
  (counts for a test aside). The craft is voxelized from its part meshes, not from its colliders: the game scales
  those by a part's largest axis, which gives stretched parts large invisible discs. Only a part without any mesh is
  taken from its colliders (the game's rule since 6100; the one stock part is a kitten's backpack, so a kitten on EVA has
  gas). Kittens on a craft's seats are no part models and are added by `CrewShapes`.
- The voxel grid has an empty margin (`AeroGeometryVolume.MarginCells`) on every side: a craft's size comes only from
  `CraftGas.TryGetBounds`, which takes it off, and surface voxels are numbered without it (`VOXEL_MARGIN` in `Gas.glsl`).
- The look follows a craft's size in the view or its body radius, never the size of its box: boxes change in steps, and
  a look tied to them would pop.
- Hooks are Harmony prefixes and postfixes only, never transpilers. Every hook body is wrapped in `try`/`catch`, so
  no exception reaches the game loop. When a hook target changes, update the target table in
  `tools/inspect_host.cs` in the same change.
- Every place the mod meets the game (hooks, typed reads, render targets and formats, shaders, lights, content
  ids, scenario reflection paths) has a row in `docs/upgrade-ksa/mods/sky-fawkes.md` at the repository root; a
  change that adds, moves or drops one updates its row in the same commit. A KSA upgrade starts from that map and
  `docs/upgrade-ksa/procedure.md`, and ends with a `docs/ksa-<build>-compatibility.md` review here.
- The hooks that run in every frame (gather, frame, lights, compute, draw) allocate nothing once warm, wait for nothing (no
  worker, no GPU fence), and cost about 2 microseconds together while nothing glows. Every vehicle of the star
  system passes through the frame hook, so what a vehicle that will not glow costs is one or two reads.
  `tests/game/scenarios/hook-cost.json` holds this; run it after a change to anything those hooks call.
- Each of those hooks is one zone in the game's profiler, and the plasma's commands four GPU zones, through
  `src/Rendering/GameProfiler.cs` only: open it after the hook's first tests, close it in a `finally` (the game
  throws when a zone is left open), and read the profiler's flag before any tag of the mod's.
  `tests/game/scenarios/game-profiler.json` checks the rows.

## Shaders

- Entry stages are `Assets/Shaders/*.comp|vert|frag`, declared in `Assets/sky-fawkes.xml`; shared GLSL lives in
  `Assets/Shaders/Content/SkyFawkes/`.
- KSA resolves an include relative to the including file and has no include path, so entry stages write
  `#include "Content/SkyFawkes/<file>.glsl"`, and a shared file includes a sibling by its bare name.
- Every file containing an `#include` declares `#extension GL_GOOGLE_include_directive : require` before it.
- The blocks `GasPush`, `CraftDraw` and `DrawPush` and their C# structs (`src/Rendering/GasPush.cs`), the bindings and
  the constants shared with C# change together; `tools/check_shaders.py` compares them.
- A shader change is looked at in the game from close, from far (`distance`) and over a bright background: what looks
  right against the night sky may wash out over clouds.
- A value passed from a vertex stage to a fragment stage is declared `centroid` and clamped where it is read, or
  it is `flat` (`docs/DESIGN.md` 6, interpolation overshoot); the half-resolution march is the exception, its target is never
  multisampled.

## Testing in the game

- Through the repository harness with `--mod sky-fawkes`; the loop, the rules for waiting, timing and measuring,
  the test vehicles and every scenario are in `docs/game-tests.md`. Follow it.
- When a change adds something a picture cannot show, add it to `skyfawkes.state` (`src/Runtime/AgentCommands.cs`).
- A test vehicle uses stock parts only (`capsule-riders` aside, which needs wing-walker: `docs/game-tests.md`); a file a test needs lives under `tests/game/`, never outside the repository.
- Nothing of the game's is ever copied in (no game or loader DLL, no decompiled source, no game content);
  `tools/validate.py --source` fails on a tracked binary.

## Finishing work

- Run `tools/check_all.sh` before calling work done (needs the .NET 10 SDK, Python 3, the KSA DLLs and an
  installed game for its shader compiler). It proves nothing about behaviour in the game; never report something as working in the game unless it
  was run there, and say what was run (scenario or commands, vehicle, profile). `docs/DESIGN.md` section 9 lists
  what has been run (9.1) and what has not (9.2); keep both current.
- Do not update `README.md` during feature or bugfix work; it is user-facing and maintained by hand.
- When what goes into the payload changes (a new source folder, a new kind of asset), update the `ModContent`
  items in `SkyFawkes.csproj` and the trigger paths in `.github/workflows/sky-fawkes.yml` together.
