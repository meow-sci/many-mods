---
type: Touchpoint Map
title: the-dish game touchpoints
description: The Dish is one antenna part in two sizes made in XML plus nine Harmony patches that turn its sub-parts, correct its buoyancy, put controls on the part's own menu and keep its modes in saves; the riskiest seams are the silent ones, the buoyancy correction and the point of the frame where the sub-parts are posed.
tags: [ksa, upgrade, the-dish, parts, comms, vehicles, physics, editor, saves, ui, lights, content, profiler, lifecycle]
resource: ../../../mods/the-dish/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code, at: 2026-12-11T23:30:00Z }
status: stable
---

# Summary

The Dish (`MeowSci.TheDish`) adds the part `TheDish_Prefab_ParkesTelescope`, a 64 m radio telescope that is an ordinary
antenna of the game's comms system, and `TheDish_Prefab_ParkesTelescopeSmall`, the same one placed at 0.03093 of its
size (2 m). Code poses five of its six sub-parts between physics steps, reads the comms network
to choose what to look at, corrects the craft's displaced volume, and draws its controls in a window and on the part.

Failure modes: the part is XML, so a schema change shows as content errors at load and no part. If the frame, save or
buoyancy target is gone, every patch is removed, startup logs `the-dish: initialization: ...` and the part stays an
antenna pointing at the zenith. The two part-menu postfixes are optional (`the-dish: no controls on the part: ...`).

Riskiest seam: `BuoyancyHook`. If the game writes `TotalVolume` somewhere else, or from something better than a bounding
box, nothing fails: the dish floats off the pad like a balloon, or the correction is no longer needed.

# Fast path

```sh
# from the repository root
dotnet build mods/the-dish/TheDish.slnx -c Release
dotnet run -c Release --no-build --project mods/the-dish/tests/TheDish.Tests/TheDish.Tests.csproj
python3 mods/the-dish/tools/check-stage.py artifacts/stage/the-dish

P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in Universe Vehicle VehicleProperties Part PartTree Antenna CommsNetwork CommsSignal CommsHop ColliderModule \
         ConstraintSim PhysicsBubble KeyframeAnimationModule SolarTracker LightModule PowerConsumer Battery \
         UncompressedSave VehicleEditor ConsoleStyle ConsoleWidgets ImGuiHelper; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n 'TotalVolume' $N                                  # written only by VehicleProperties.RecomputeAerodynamicProperties?
rg -n 'RecomputeAerodynamicProperties\(' $N             # called only under Vehicle.UpdateAfterPartTreeModification?
rg -n 'ShowControlFromHereItem\(|\.ShowContextMenu\(' $N/Part.cs   # still just before the KeyframeAnimationModule loop
rg -n -A9 'void DrawTextWidget\(string' $N/ImGuiHelper.cs  # still one SameLine; every overload still ends here
rg -n 'TakeOffRails|AnyAnimating' $N                    # how parked craft are woken

harness/ksa-agent --mod the-dish launch --build
for s in smoke steering pair bowl comms launch flyer editor small profiler; do harness/ksa-agent --mod the-dish run $s; done
python3 mods/the-dish/tools/fly-to-orbit.py .harness/instances/the-dish
```

# Touchpoints

Paths in *Mod code* are relative to `mods/the-dish/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/FrameHook.cs` | `Universe.ExecuteNextVehicleSolvers` (argument `dtPlayer` by name): runs after the last step's results and the comms network were applied, before the next snapshot | harmony-prefix | `decomp/KSA/Universe.cs`, `Program.cs` (`PrepareFrame`) | patch-install; silent race if the position in the frame moves | high |
| `src/Game/BuoyancyHook.cs` | `Vehicle.UpdateAfterPartTreeModification()`, then `GetPhysicsStatesMutable().Props.TotalVolume`; repeats the bounding cylinder of `VehicleProperties.RecomputeAerodynamicProperties` for the other parts | harmony-postfix | `decomp/KSA/Vehicle.cs`, `VehicleProperties.cs` | silent-inert (the dish floats away) | high |
| `src/Game/DishController.cs:Turn` | `Vehicle.ComputeDynamicPressure`, `IsAnyEngineActive`, `ComputeLiveThrust`, `TotalMass`, `Situation.HasTerrainContact`, `GetPositionCce`, `Parent.GetPhysicalAtmosphere` / `GetAtmosphereRadius` | typed-call | `decomp/KSA/Vehicle.cs`, `Situation*.cs`, `IParentBody.cs` | compile; wrong flight stow | medium |
| `src/Game/DishController.cs:WakeNeighbours` | `Vehicle.TakeOffRails`, `BoundingSphereRadiusBody`: the game wakes parked craft only for `KeyframeAnimationModule.AnyAnimating` | typed-call | `decomp/KSA/Vehicle.cs`, `PhysicsBubble.cs` | compile; silent-inert (craft hang in the air) | medium |
| `src/Game/DishController.cs:Update` | `Universe.CurrentSystem.All.AsSpan`, `Universe.GetElapsedTime`, `Program.GetMainCamera().PositionEcl`, `Vehicle.GetPositionEcl`, `Parts.Modules.Get<Antenna>` | typed-call | `decomp/KSA/Universe.cs`, `CelestialSystem.cs`, `PartTree.cs` | compile | low |

## Part posing

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/Dish.cs:Pose` | `Part.PositionParentAsmb` / `Asmb2ParentAsmb` written from `PositionParentAsmbSafe` / `Asmb2ParentAsmbSafe`, as `SolarTracker` and `KeyframeAnimationModule.ApplyAnimationTransforms` do; sub-parts found by `Template.Id` | typed-call | `decomp/KSA/Part.cs`, `KeyframeAnimationModule.cs` | compile; wrong-draw if setters stop invalidating matrices | medium |
| `src/Game/Dish.cs:RefreshShape` | `Part.UpdateBounds`, `SubtreeModules.Get<ColliderModule>`, `ColliderModule.NeedsColliderUpdate` | typed-call | `decomp/KSA/ColliderModule.cs`, `ConstraintSim.cs` (`UpdateShape`) | compile; silent-inert (colliders stay behind) | medium |
| `src/Game/DishController.cs:Aim` | `Vehicle.Body2Cce` with body axes = assembly axes and the Cce frame parallel to the ecliptic; `Part.Asmb2VehicleAsmb` | typed-call | `decomp/KSA/Vehicle.cs` | silent: points elsewhere (`pointingError` does not see it, `comms` targets do) | medium |

## Control authority and comms

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/DishController.cs:ChooseTarget`, `LinkReadout.cs` (read on the main thread; since 6121 the game solves on a worker and swaps the result in a frame later, `RelayingFor` counts craft at any hop, and stations need 5 degrees of elevation) | `Vehicle.Signal` (`Status`, `Hops`, `Via`, `Occluder`), `CommsNetwork.PathHome` / `RelayingFor` / `Explain`, `CommsHop` (`FromEcl`, `ToEcl`, `Distance`, `Range`, `ToVehicle`, `ToStation`), `Antenna.RangePowerMeters` / `RelayConsumed`, `Universe.Rules.RequireSignal` | typed-call | `decomp/KSA/CommsNetwork.cs`, `CommsSignal.cs`, `Antenna.cs` | compile | medium |
| `assets/TheDish.xml` (`Antenna`, `Avionics`, `Control`) | `RangePower Km="250000000"` on the 2 m part is the stock ground station's value, the full-size part's is 16 times it; `TransmitPower` and `Bands` (6121) are optional and left out; link range is the root of the product (`Antenna.ComputeRange`) | xml-schema | `Content/Core/CommsRules.xml` and the stock antenna parts | range text and balance drift | low |

## Part content and inheritance

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/TheDish.xml` | `MeshAtlas` (render and host-only collision glb, `_VM` and `_ColMesh_` naming), `Texture`, `PbrMaterial`, `PartModel`, `MeshView`, `Collider` / `ConvexHull`, `EditorTagDef` (`RootPartWhitelist`, `FaceSnapBlacklist`), `Connector`, `ThumbnailRotation`, `CustomMass` / `MassSpecificInertia`, `CrashTolerance`, `Battery`, `PowerConsumer` (`LightSwitch`), `RadiationShield` | xml-schema, content-id | `decomp/KSA/PartTemplate.cs`, `SubPartTemplate.cs`, `MeshAtlasFileReference.cs`, `Content/Core/*GameData.xml` | content errors at load, part missing | high |
| `assets/TheDish.xml` (the full-size part's `Tank`, connector `Capabilities` and `Capsules` tag) | `ConicalTank` / `TankGeometry.ComputeConicalTank` (adds its walls' mass to the part's; `tools/mass-model.py` repeats it), Core's doubled radii, `BulkFluid` connectors, contents chosen by the engines that reach the tank, `EditorTagDef` `FaceSnapTargetWhitelist` | xml-schema, content-id | `decomp/KSA/ConicalTankTemplate.cs`, `TankGeometry.cs`, `MassGeometry.cs`, `Tank.cs`, `Content/Core/CoreFuelTankAGameData.xml` (if its "true geometric radius" doubling goes, ours goes) | part too heavy or light, tank empty or off scale, no solar panels on the tower | medium |
| `src/Game/OrbitalParkes.cs` | The steps of `VehicleLaunchMenu.OpenInEditor` (`Program.Editor`, `EditorFlag`, `LaunchMenuFlag`, `ControlledVehicle`, `new VehicleEditor(..., newVehicle: true)`, `VehicleEditor.LoadVehicle`, `EditingSpace.Id`) and of `UncompressedVehicleSave.Load` (`VehicleSaves.VehicleSerializer`, `VehicleSaveData.OnDataLoad`, `PartInstance.FindMissingParts` / `DropStaleConnectors`, `PartTree.Deserialize`, `ResourceGroupList.RepairCollapsedStages`) | typed-call | `decomp/KSA/VehicleLaunchMenu.cs`, `UncompressedVehicleSave.cs`, `VehicleEditor.cs`, `Program.cs` (`OnFrameEditor`) | compile; alert "could not be loaded" if a stock part or the craft format changes (make the craft again with `tools/make-test-vehicles.py`) | medium |
| `tools/make-test-vehicles.py` (`parkes-flyer`), `tools/fly-to-orbit.py` | `CoreStructuralA_Prefab_EnginePlate1WDouble3WA` (connector order), `CorePropulsionA_Prefab_EngineA2` / `EngineA3` (thrust, lowest throttle), `CoreElectricalA_Prefab_SolarPanelTrackerMediumV1A`; `FlightComputer.AttitudeFrame` / `AttitudeMode` / `AttitudeTrackTarget` / `CustomAttitudeTarget`, `EngineController.SetIsActive`, `VehicleStructuralLimits` (5 g); tests only | content-id, reflection-string | `Content/Core/CoreStructuralAAssets.xml`, `CorePropulsionAGameData.xml`, `decomp/KSA/FlightComputer.cs`, `VehicleStructuralLimits.cs` | `flyer` or the ascent fails | low |
| `assets/TheDish.xml` (the 2 m part), `src/Game/Dish.cs:SizeOf` | `<Scale>` on a `SubPart` placement: `Part.ScaleTotal`, `RefreshScale` (colliders, connectors), `MatrixAsmb2ParentAsmb`, bounds. A `CustomMass`, a light's range and intensity and the places are not scaled, so they are written out | xml-schema, typed-call | `decomp/KSA/Part.cs`, `ScaleFactors.cs`, `ColliderModule.cs`, `LightModule.cs` | a 64 m dish with a 2 m part's weight, or lights scaled twice | medium |
| `assets/TheDish.xml` (`Emissive`) | `PbrMaterial` emissive map, added while `Part.IsLightSwitchedOff` is false; a `HasStatusLight` consumer on the part would recolour it | xml-schema, shader | `decomp/KSA/PartTreeRenderData.cs` (`ComputeOwnerDynamicState`), `Content/Core/Shaders/Mesh/MeshIndirect.frag` | windows dark, tinted or always lit | low |
| `assets/TheDish.xml` (`Light`) | `LightModule` point lights on the `FocusCabin` and `FocusCabinSmall` sub-parts | xml-schema | `decomp/KSA/LightModule.cs` | wrong-draw | low |

## Part menu and details window

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/DishPartMenu.cs:AfterControlFromHere` | `Part.ShowControlFromHereItem(Vehicle, Part, Connector)` (arguments `part`, `connector` by name): the item just before the stock Deploy / Retract buttons | harmony-postfix | `decomp/KSA/Part.cs` (`ShowContextMenu`), `KeyframeAnimationModule.cs` | patch-install (logged, optional) | medium |
| `src/Ui/DishPartMenu.cs:AfterMenu` | `Part.ShowContextMenu(Vehicle, Vehicle)`: called for the right-click menu and the details window alike, inside the console widget style; fallback for craft that are not flown | harmony-postfix | `decomp/KSA/Part.cs` (`OnDrawUi`) | patch-install (logged, optional) | medium |
| `src/Ui/DishPartMenu.cs:Draw` | `ImGuiHelper.BeginColumns` / `EndColumns`, `DrawSliderFloat` (label, next column, full-width slider as the last item), `Draw2ColumnTextWidget`, `ConsoleWidgets.Segmented` (fills the column, takes back the spacing under it); has to line up with `PowerConsumer.DrawSwitchControls`. Menu and window size themselves to their contents, so `ReserveWidth` widens them | imgui | `decomp/KSA/ImGuiHelper.cs`, `ConsoleWidgets.cs`, `PowerConsumer.cs`, `Part.cs` (`OnDrawUi`) | compile, controls out of line or cut short, harness click points off | low |
| `src/Ui/DishPartRows.cs:MoveValue`, `BeforeRow`, `AfterRow` | `ImGuiHelper.DrawTextWidget(string, ImString, byte4, byte4, int)`, where the other overloads end: its one `ImGui.SameLine(float, float)` call becomes `NextColumn` while a Dish is drawn, inside `BeginColumns(2)` unless columns are already open, so these rows share the value column of `Draw2ColumnTextWidget` and the controls | harmony-transpiler, prefix, finalizer | `decomp/KSA/ImGuiHelper.cs`; callers `Battery.cs`, `Avionics.cs` and `PowerConsumer.cs` (only `Consuming` and `Power Left` since 6121) | patch-install (logged, optional): the dish's window falls back to the game's two value columns | low |
| `src/Ui/DishPartRows.cs:BeforePart`, `AfterPart` | `Part.ShowContextMenu(Vehicle, Vehicle)`, `Part.DrawPartInfo()`: mark that a Dish's rows are being drawn (not in the editor) | harmony-prefix, finalizer | `decomp/KSA/Part.cs` | patch-install (logged, optional) | low |

## Vehicle editor

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/DishController.cs:StowForEditor` | `Program.Editor` is non-null while the editor is open | typed-call | `decomp/KSA/Program.cs` | compile; a tilted dish measured and saved | medium |

## Saves and system swap

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Game/SaveHooks.cs` | `UncompressedSave.Write()` (returns bool), `Directory`; `UncompressedSave.ApplyLoaded()` by name | harmony-postfix, reflection-string | `decomp/KSA/UncompressedSave.cs` | patch-install | high |
| `src/Game/SaveHooks.cs` | `Universe.CreateSystem(string)`, `Universe.DeserializeSave(UniverseData)` | harmony-postfix | `decomp/KSA/Universe.cs` | patch-install | medium |

## Game windows and menus, profiler, lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Ui/DishWindow.cs` | `ConsoleStyle`, `ConsoleWidgets.Segmented` / `SliderFloat` / `BeginRow` / `RowMin` (slider and switch leave the cursor higher than `ValueText`; `EndControlRow` evens the rows out), `DistanceReference.ToNearest`, through [shared ConsoleUi](shared.md) | imgui | `decomp/KSA/ConsoleStyle.cs`, `ConsoleWidgets.cs` | compile, wrong-draw | low |
| `src/Game/DishProfiler.cs` | [shared GameProfiler](shared.md) rows `TheDish.Update`, `TheDish.Window` | typed-call | `decomp/KSA/Profiler.cs` | silent-inert | low |
| `src/Mod.cs` | StarMap `[StarMapAllModsLoaded]`, `[StarMapAfterGui]`, `[StarMapUnload]`, `IModMenuService` | lifecycle | `repos/starmap` | compile | low |

# Watch signals

Changelog words: antenna, comms, relay, signal, buoyancy, displacement, drag, on rails, part window, context menu,
deploy, robotics or hinge (a stock rotating part would replace the posing), light. Files: the fast path's list.

# In-game acceptance

* `smoke`: the dish stands on the pad with a displaced volume of 1,700 cubic metres and is linked.
* `steering`: it turns, keeps its pivot, obeys the part's own controls, survives a save and the editor.
* `bowl`: a craft lying in it follows when it tips. `pair`: two on a craft, one scaled.
* `small`: the 2 m part is 2 m wide, weighs 120 kg and does all of it too.
* `comms`: it tracks a station and a relayed craft. `launch`: it rides the default rocket and stows itself.
* `flyer` and `tools/fly-to-orbit.py`: the full-size part flies on its own tank, all the way to orbit with fuel left.
* `editor`: the button opens the flying Parkes in the vehicle editor and it launches from there.
* By eye: the editor icon is upright, the red lights and the tower's windows show at night (`beauty`, last picture).

# Upgrade history

* **2026.12.16.6121** (from 6067): no change to the mod. The comms solve moved to a worker and every member the mod reads is still there;
  `RelayingFor` now counts craft at any hop, not only the next one. The part's window gained the game's Routing row and its rows still line up. Without
  able crew and signal the game now refuses its own part buttons; `flyer` clicks one and has signal where it does so. Verified:
  Release build, tests, stage check; in game the ten scenarios of the fast path on the first run, and `fly-to-orbit.py` (164 x 473 km, 16.0 t left).
* **2026.12.7.6067**: written for this build; every scenario above run in game.
