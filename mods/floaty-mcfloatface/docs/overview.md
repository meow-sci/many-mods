---
type: Mod Overview
title: Floaty McFloatface overview
description: What the mod adds, how the parts are built from stock XML rows, how the interior is drawn from outside, how indicators are spawned as debris, the project map and how to build and check it.
tags: [overview, floaty-mcfloatface, parts, debris, iva]
generated: { by: claude-code/opus-5.5, at: 2026-12-10T02:30:00Z }
status: stable
---

# What it adds

* **Floaty McFloatface Pod** (`FloatyMcFloatface_Prefab_Pod`): the stock Mk1 pod
  (`CoreCommandA_Prefab_MediumCapsuleVariantA`) without its two opaque window covers, with a hollow collider set
  ([colliders](colliders.md)) and its attached interior pointed at the Floaty interior.
* **Floaty interior** (`FloatyMcFloatface_Prefab_Interior`): the stock interior
  (`CoreIVASpaceA_Prefab_MediumCapsuleA`) unchanged. Its own id is how the mod tells Floaty pods from stock ones.
* **Loose tins** (`FloatyMcFloatface_Prefab_DeanSardineA`/`B`): one-part vessels showing the stock
  `CoreIVAPropA_Subpart_DeanSardineA`/`B` meshes with the stock prop material, 0.06 kg each
  (`SolidCuboidMass`), a box collider the size of the mesh, `CrashTolerance="1e12"` and the `Hidden` editor tag.
* **More indicators** (`assets/FloatyIndicators.xml`): yarn balls in red, yellow and blue, a half-kiwi plushie, a
  great white plushie, a kiwi-shark plushie and a waving chibi teddy bear in a starry "SPACE!" graffiti tee and Wide Dean, an
  astronaut plushie with an ultra-wide helmet, original art made by `art/make_indicators.py`
  ([indicators](indicators.md)).
* A window (**Mods > Floaty McFloatface**) that swaps the flown vessel's stock Mk1 pod for a Floaty pod and back,
  keeping its kittens ([pod swap](pod-swap.md)), releases the chosen indicator into a chosen Floaty vessel and
  clears everything loose there, opens a camera window looking round its cabin from ten vantage points
  ([cabin view](cabin-view.md)), puffs the vessel's RCS while a direction button is held ([RCS puff](rcs-puff.md)),
  sets the Floaty cabins' light (on or off, brightness, colour; brighter than stock
  by default) and unlocks the IVA camera to fly around the cabin ([cabin](cabin.md)).

The pod, interior and tins are XML in `assets/FloatyMcFloatface.xml` that inherits stock rows with `Parent=` and
`Modify=`: no stock mesh, texture or material is copied. `Parent=` on a Part copies the whole row; `Modify="Remove"` on a
`SubPart` key drops a subpart; `Modify="Replace"` on the `Collider1` key swaps the collider set.

# Seeing in

**Windows.** The stock pod draws two opaque covers (`CoreCommandA_Subpart_MediumCapsuleWindowA/B`) over the
interior's glass. The Floaty pod removes them; the interior's glass model is not internal, so it is drawn from
outside and becomes the window.

**The interior.** KSA draws a part model whose template is `Internal` only in interior views (IVA, crew portraits).
The flag is on each `PartModel` of the stock interior's subparts, shared by every pod that uses them, so clearing it
in XML would mean redefining the whole interior set. Instead the mod uses `shared/IvaRendering`:
`VehicleInteriorRender` clears the flags only while a vessel carrying a Floaty interior composes its render data
and restores them after, so stock pods keep the game's rule. `FloatyRuntime.ShowFloatyInteriors` (always on in play)
is that selector; `ShowEveryInterior` asks `IvaForceRender` to draw every vessel's interior (unscience's Kitchen Sink
feature). The window's switches for both were removed (the owner, 2026-12-10); `floaty.view` still sets them.

# Indicators as debris

`IndicatorSpawner` queues requests from the window and the bridge and runs them in a Harmony prefix on
`Universe.ExecuteNextVehicleSolvers`: main thread, the frame's state settled, before the physics workers run.
For each indicator part it follows the game's own `Vehicle.SpawnSubPartDebris`:

1. `new Part(id, template)`, `PartTree.CreateFromNewPartTree`, `Vehicle.CreateVehicle` with the pod's parent body
   and orbit, a name from `pod.GenerateSplitId`, then `Parent.Children.Add`.
2. `AddToBubble` with the pod's physics bubble (the private `_threadWorkerUpdateState`, read by reflection).
3. Kinematic state: `CabinLayout.SpawnPoint` (pod frame) moved into the vessel's body frame, the pod's velocity
   plus its rotation at that point plus a push of 0.08 to 0.15 m/s (`CabinLayout.ReleaseDrift`), a random orientation and
   tumble up to 1.2 rad/s. Then `SetOnRails(false)`, `MarkAsDebris()`, a flight plan from the new orbit, and
   `UpdatePerFrameData()`.

A press releases one of the chosen indicator (`CabinLayout.Indicators`, one entry per model), always at the same
point (`CabinLayout.SpawnPoint`, (0, 0, -0.45)): midway between the windows, about 30 cm in from the window wall,
at the window end of the cabin's widest open air. The owner's ask (2026-12-10): fill the cabin with many more, from
one predictable spot the player can clear with an RCS puff. It goes ahead when nothing floating in that pod is
within 0.18 m of the point (`SpawnClearance`, times the size above 1x); otherwise the footer says something is in
the way. The push (`ReleaseDrift`) is away from the window wall, fanned up to 60 degrees either way along the
windows, so releases spread out instead of queueing: a random push let some stall against the kittens' helmets
near the point, and a point 10 cm aft and nearer the wall was a pocket where they stalled every time. The open air
is a thin slab between the instrument panel and the kittens (`gen_colliders.py`'s shapes, probed); sixteen in a row, 3.5 s
apart, all went ahead in testing. A pod on rails is
woken first (`UpdateFromAnalytic` into `Situation.Maneuvering`) so it has a body to collide with.
**Clear All** destroys the loose indicators nearest the chosen vessel (`Universe.DestroyVehicle`).

Debris is exempt from the whole-craft g-load destruction, and the crash tolerance is far past any bump, so indicators
never break. Recovering the pod destroys debris in its bubble, indicators included.

**Resting and waking.** When nothing moves, KSA puts a vessel on rails (`Situation.Freefall`). In testing the
physics engine woke a resting pod as soon as a tin touched it, and no tin left the cabin in 35 s, so Keep
Awake (`IndicatorSpawner.KeepAwake`) is off. On, it wakes every loose indicator and Floaty pod each step while any
exist and time runs at 1x. The window's switch for it was removed (the owner, 2026-12-10); `floaty.view keepAwake`
still sets it for tests (the `swap` scenario uses it to swap off rails).

# Project map

| Path | What it is |
| --- | --- |
| `assets/FloatyMcFloatface.xml` | The four parts and two sardine subparts; the generated collider block. |
| `assets/Meshes/FloatyCabin_Collision.glb` | Generated, host-only: the points of the pod's convex wall and kitten pieces ([colliders](colliders.md)). |
| `assets/FloatyIndicators.xml`, `assets/Meshes/`, `assets/Textures/` | The other indicators; GLBs and PNGs written by `art/make_indicators.py`. |
| `art/make_indicators.py` | Blender script (headless) that models and paints the indicators ([indicators](indicators.md)). |
| `src/Core/CabinLayout.cs` | Game-free: part ids, the indicator table, tin mass, the spawn point and release push, drift limits, the hull cone. |
| `src/Game/Pods.cs` | Finding Floaty pods and loose indicators; pod-frame and body-frame transforms. |
| `src/Game/IndicatorSpawner.cs` | The request queue, spawning, clearing, waking. |
| `src/Game/FloatyRuntime.cs`, `src/Patcher.cs`, `src/Mod.cs` | State, Harmony patches, StarMap entry. |
| `src/Core/CabinViews.cs`, `src/Game/CabinViewport.cs`, `src/Ui/CabinViewWindow.cs` | The cabin view: the ten vantage points (game-free), the leased KSA camera viewport, its pose and drag-to-look, and its console-style window ([cabin view](cabin-view.md)). |
| `src/Game/PodSwapper.cs` | The pod swap: the vessel rebuilt from its save with the pod's and interior's ids traded ([pod swap](pod-swap.md)). |
| `src/Core/Puff.cs`, `src/Game/RcsPuffer.cs` | The RCS puff buttons: directions in the kittens' frame (game-free), firing through the flight computer ([RCS puff](rcs-puff.md)). |
| `src/Game/CabinLights.cs` | The Floaty cabins' light: its own copy of the light data, cleared light switch ([cabin](cabin.md)). |
| `src/Game/IvaCameraVehicles.cs` | The vehicle lookup the shared IVA free camera asks for, and Floaty's `PlaceInCabin` addition to it. |
| `src/Game/CabinCamera.cs` | **Place Camera in IVA**: follow the pod, IVA, unlock, put the camera beside the seat A kitten ([cabin](cabin.md)). |
| `src/Ui/SpawnerWindow.cs` | The console-style window. |
| `src/Game/AgentCommands.cs` | `floaty.*` bridge commands ([game tests](game-tests.md)). |
| `tools/gen_colliders.py`, `tools/cabin_surface.py` | Write the collider block and its GLB by ray casting the stock interior mesh, from the interior layout and prop meshes. |
| `tools/check_assets.py` | Game-free checks of the XML (CI). |
| `tests/game/` | The test vehicles and the `sardines`, `indicators`, `cabin`, `puff`, `cabin-view`, `swap` and `messages` scenarios. |

Shared code, compiled into this assembly: `shared/IvaRendering` (`IvaRendering.props`) and `shared/IvaCamera`
(`IvaCamera.props`, the free camera shared with unscience's Kitchen Sink).

# Build and check

```sh
dotnet build mods/floaty-mcfloatface/FloatyMcFloatface.slnx -c Release
python3 mods/floaty-mcfloatface/tools/check_assets.py --stage artifacts/stage/floaty-mcfloatface
ksa-agent --mod floaty-mcfloatface launch --build && ksa-agent --mod floaty-mcfloatface run mods/floaty-mcfloatface/tests/game/scenarios/sardines.json
```

Every game seam and where to look when the game changes is in the touchpoint map
[docs/upgrade-ksa/mods/floaty-mcfloatface.md](../../../docs/upgrade-ksa/mods/floaty-mcfloatface.md); the last
upgrade review is [ksa-6067-compatibility.md](ksa-6067-compatibility.md). In short: the stock part ids and subpart keys above,
`Universe.ExecuteNextVehicleSolvers`, `Vehicle.CreateVehicle`, `Vehicle._threadWorkerUpdateState`,
`Vehicle.AddToBubble`, `MarkAsDebris`, `GenerateSplitId`, the light seams in [cabin](cabin.md), and the
`shared/IvaRendering` and `shared/IvaCamera` seams. A moved interior
means re-running `tools/gen_colliders.py`.
