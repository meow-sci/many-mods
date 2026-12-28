---
type: Mod Overview
description: How the EVA wheel selects and loops a Blender clip on one kitten.
---

# Runtime

The wheel handles selection before drawing each frame. Starting or switching a dance dismisses the overlay immediately. A failed selection keeps it open so the player can read the error and try another clip.

`src/Mod.cs` consumes Shift+E on a controlled EVA and Escape during menu or dance ownership. It tracks releases to avoid also dispatching stock controls. The foreground ring in `src/Wheel.cs` follows Stargato's AdjustHud geometry. Each slot shares its angular inset with hit testing. The overlay reserves its footprint and suppresses mouse presses that would also pick parts or move the camera.

`lib/Routine.cs` lists embedded Actions first and user files second on each open. The library embeds `lib/*.eva` by filename. `lib/BlenderClip.cs` validates a selected stream against the current skeleton before swapping players. Only the bundled Windmill Floss suppresses its owner's MMU draw.

`lib/Dance.cs` inserts a local pose processor ahead of the kitten's facial processors. KSA still advances locomotion. The player divides out gait speed and wraps simulation time at clip duration. Stopping detaches the processor. No clock, selection or menu state is saved. Movement checks run even with the UI hidden.

# Checks

From the repository root run

```powershell
dotnet build mods/dance-party/DanceParty.slnx -c Release -m:1
dotnet run --project mods/dance-party/tests -c Release --no-build
py -3.14 tools/release/validate-stage.py artifacts/stage/dance-party --mod-id dance-party --project mods/dance-party/DanceParty.csproj
```

Run the [game scenario](game-tests.md) for live input, native sampling and cancellation. The [Blender round trip](../../../tools/kitten-eva/README.md#verification) compares the embedded bytes with a fresh export.
