---
type: Design
title: The pod swap
description: How the window's Floaty Pod button rebuilds the flown vessel with a Floaty pod in place of its stock Mk1 Command Pod, or back, through the game's own save and load, keeping its kittens in their seats, and when it refuses.
tags: [vehicles, parts, crew, save, floaty-mcfloatface]
resource: ../src/Game/PodSwapper.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-10T20:20:00Z }
status: stable
---

# What it is for

The owner's ask (2026-12-10): a one-click button that swaps a default capsule part for the Floaty pod, keeping any
kittens inside it if that is possible (removing them if not).

The window's **Floaty Pod** region, at the top: **Flying** names the controlled vessel and its pod (Mk1 pod, Floaty
pod, no Mk1 pod). The button reads **Make It a Floaty Pod** for a stock pod and **Swap Back to Mk1 Pod** for a
Floaty one; it is greyed out with the reason under it when the swap cannot run, and the outcome shows under it for
that vessel.

# How it works

`PodSwapper`:

* **Why a rebuild.** A `Part`'s template (`Part.Template`) decides its modules, sub-parts, colliders and the attached
  interior when the part is built; nothing rebuilds them from a new template. Loading a save does build a vessel
  from text ids, so the swap goes through that path.
* **The save, edited.** `Vehicle.SerializeSave()` gives the vessel's `VehicleData`: orbit, kinematic state, the part
  tree as `PartInstance`s (`InstanceOf` = the template id), fuel, staging, flight computer, every module's save data.
  `Rewrite` changes the pod's `InstanceOf` (`CoreCommandA_Prefab_MediumCapsuleVariantA` <->
  `FloatyMcFloatface_Prefab_Pod`) and its interior child's (`CoreIVASpaceA_Prefab_MediumCapsuleA` <->
  `FloatyMcFloatface_Prefab_Interior`; the interior is a child part in the tree, not part of the pod) and drops the
  pod's `SubPartInstances`: sub-parts are built from the template and their saved state applied by position, which
  the two removed window covers shift. A second `SerializeSave()` is kept unchanged.
* **Out with the old.** `Universe.DestroyVehicle(vehicle, CrewDisposition.Boarded)`: `Boarded` neither ends the
  crew's mission nor kills them (`EndMission` and `Kill` do; `vehicle.spawn replace` kills), and disposes without
  ending one.
* **In with the new.** `Vehicle.CreateVehicleFromSaveGameData(system, data)` and `parent.Children.Add`, as
  `CelestialSystem.DeserializeSave` does, under the same id. Each `IVASeat` saves its kitten by name
  (`AssignedKittenName`) and the Floaty interior is the stock one unchanged, so the same kittens sit in the same
  seats and the roster (which knows them by the vessel's id) needs no change. If building fails, the unchanged copy is
  built instead and the status says so.
* **Control and cameras.** `DestroyVehicle` hands the cameras to something else; the new vessel is made the
  controlled one again if the old was, the main view's camera and map camera follow it again, and IVA is put back.
* **A Floaty pod back to stock.** Loose indicators near it are destroyed first: the stock pod's collider is one
  solid hull and they would start inside it.
* **When.** In a prefix on `Universe.ExecuteNextVehicleSolvers`, the point of the frame where the game adds its own
  new vessels and `IndicatorSpawner` adds indicators (the window and the harness only queue the request). Only in
  flight (`Situation.Freefall`, on rails, or `Maneuvering`, off them) and with the main engines not firing
  (`_manualControlInputs.EngineOn` and an open throttle): not landed, rolling, floating or sailing.

# Known limits

* The swapped pod's own sub-parts start from their template state (the stock pod's are the window covers and fittings,
  with no state a player sets).
* A save with a Floaty pod needs this mod to load that vessel (the game skips a vessel with missing parts and says
  so), like any modded part.
* The game shows "Following ..." for a moment, from `DestroyVehicle` handing the cameras off before they follow the
  new vessel.

# Testing

`floaty.swap` and the `swap` scenario ([game tests](game-tests.md)).
