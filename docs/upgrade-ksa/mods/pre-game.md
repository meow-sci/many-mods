---
type: Touchpoint Map
title: pre-game game touchpoints
description: pre-game holds the game's clock below the chosen time compression through one postfix on Universe.ApplyVehicleSolvers and Universe.LimitNextStep, starts its systems from StarMap, and adds 25 rover parts in XML; the riskiest seams are the step limit, which fails silently if the game stops honouring it, and the editor's rules for surface and root parts, which the rover parts are built around.
tags: [ksa, upgrade, pre-game, vehicles, physics, lifecycle, parts, xml]
resource: ../../../mods/pre-game/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code, at: 2026-12-15T23:45:00Z }
status: draft
---

# Summary

pre-game (`MeowSci.PreGame` and its system assemblies) starts its systems from StarMap and puts one limit into the game:
while a system holds the clock, the next simulation step ends no later than the real frame time times the held pace. The
player's chosen time compression is never set or refused. The rovers system adds 25 parts (`assets/PreGameRovers.xml`,
wheels, hub motors, suspensions, cores, batteries, chassis and a mast in a Rovers editor category); they do nothing yet
beyond carrying mass, power and control.

Failure modes: if `ApplyVehicleSolvers` is gone the pace patch is not installed, startup logs
`pre-game: clock pace not installed, the clock runs free: ...` and `pregame.state` shows `clock.pacer: false`; the
systems still start. Riskiest seam: `Universe.LimitNextStep`. If `GetJobSimStep` stops honouring `_stepLimitTime`, or
`ApplyVehicleSolvers` moves after `GetJobSimStep` in `Program.PrepareFrame`, nothing fails, but holds stop slowing the
clock (the smoke scenario's 5x hold then measures 100x).

The parts are XML, so a schema change shows as content errors at load and parts missing from the Rovers category (the
`parts` scenario then loses parts from its craft). Quieter: if the editor's rules for surface connectors change (which
parts take surface mounts, which parts may be the root, stack against surface seating), parts still load but no longer
attach the way parts.md says; only the editor check of `mods/pre-game/docs/game-tests.md` shows that.

# Fast path

```sh
# from the repository root
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game
python3 mods/pre-game/tools/check-parts.py

P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in Universe Program PartTemplate SubPartTemplate VehicleEditor EditorTagDefinition; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n 'IsAllowedAsRootPart|ResolveSnapTarget|ResolveFaceSnap|ResolveStack' $N   # surface and root rules (parts.md, "Rules")
rg -n -A6 'void LimitNextStep|SimStep GetJobSimStep' $N/Universe.cs   # the limit still ends the step
rg -n '_stepLimitTime = ' $N/Universe.cs                               # still cleared in ApplyVehicleSolvers only
rg -n 'ApplyVehicleSolvers\(\)|GetJobSimStep\(' $N/Program.cs          # apply still before the next step is chosen
# Signs that the game has its own rovers (docs/systems/rovers.md): any hit means read that page
rg -ln 'class (Wheel|Suspension|RoverController)' $N; rg -n '<Wheel' ../ksa-game-assemblies/current/Content/Core

dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch --build
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run parts
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game shots parts --sheet
```

# Touchpoints

Paths in *Mod code* are relative to `mods/pre-game/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/ClockPacer.cs` | `Universe.ApplyVehicleSolvers()` (clears `_stepLimitTime`; runs before `GetJobSimStep` in `Program.PrepareFrame`), postfix at `Priority.Last` so systems' own postfixes set their holds first | harmony-postfix | `decomp/KSA/Universe.cs`, `Program.cs` (`PrepareFrame`) | patch-install; silent-inert if the order in the frame moves | high |
| `src/ClockPacer.cs` | `Universe.LimitNextStep(UniverseTime)` with `GetElapsedTime() + seconds`; honoured by `GetJobSimStep` only when the limit lies after the last step's end | typed-call | `decomp/KSA/Universe.cs`, `UniverseTime.cs` | compile; silent-inert (holds no longer slow the clock) | high |
| `src/ClockPacer.cs` | `Universe.CurrentSystem` (no limit without one: only then is it cleared), `GetElapsedSeconds` | typed-call | `decomp/KSA/Universe.cs` | compile | low |
| `src/AgentCommands.cs` | `Universe.GetSimulationSpeed()` (the chosen speed, for the harness only) | typed-call | `decomp/KSA/Universe.cs` | compile | low |

## Parts (XML)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/PreGameRovers.xml` | `MeshAtlas` (render and host-only collision glb, `_VM` and `_ColMesh_` naming), `Texture`, `PbrMaterial`, `SubPart` with one `PartModel`, `MeshView`, `Collider` / `ConvexHull`, `Connector` (`Flags` `ToSurface`), `ThumbnailRotation`, `CustomMass` / `MassSpecificInertia` (several per part), `EditorTagDef` (`RootPartWhitelist`, `FaceSnapBlacklist`) | xml-schema, content-id | `decomp/KSA/PartTemplate.cs`, `SubPartTemplate.cs`, `Part.cs` (connector flags), `MeshAtlasFileReference.cs`, `Content/Core/*Assets.xml` | content errors at load, part missing | high |
| `assets/PreGameRovers.xml` (cores, batteries, motors) | `Control`, `Avionics` (`ToleranceGy`, `UpsetDoseMSv`), `RadiationShield` (`HullGPerCm2`), `Antenna` (`RangePower Km`, `RelayConsumed W`), `Battery` (`MaximumCapacity J`), `PowerConsumer` (`Consumed W`, `PowerSwitch`, `HasStatusLight`) as the stock probe cores have them | xml-schema | `Content/Core/CoreCommandAGameData.xml` (probe cores), `decomp/KSA/PowerConsumer.cs`, `Antenna.cs`, `CommsRules.xml` (`LossLeaves`) | content errors; a core that gives no control without a link; editor power figures off | medium |
| `assets/PreGameRovers.xml` (connectors), parts.md "Rules" | the editor's seating rules: a part with any `ToSurface` connector cannot be the root (`IsAllowedAsRootPart`); a `ToSurface` connector never joins a node and a node never sits on a face (`ResolveStack`, `CanConnectIgnoringAligned`); surface targets are parts tagged `Structural`, `Panels`, `Fuel Tanks`, `Capsules`, `Booster` or `FaceSnapTarget`; `FaceSnapMode="PhysicsCollider"` seats on hull faces | behaviour | `decomp/KSA/VehicleEditor.cs`, `PartTemplate.cs`, `EditorTagDefinition.cs`, `Content/Core/CoreEditorTagsGameData.xml` | parts load but attach elsewhere or not at all; chassis no longer a root | high |
| `assets/PreGameRovers.xml` (chassis) | Core's `FaceSnapTarget` editor tag | content-id | `Content/Core/CoreEditorTagsGameData.xml` (`FaceSnapTarget`) | nothing sits on a chassis face | medium |
| `tests/game/make-part-vehicles.py`, `tests/game/vehicles/pg-on-*` | `CoreFuelTankA_Prefab_LF1W1HA`, `CoreStructuralA_Prefab_PanelAA`, `CoreStructuralA_Prefab_StrutCubeHalfW1HalfHA` (ids, sub-parts, connector order and places); the saved-vehicle format (`RootPartRef`, `PartRef`, `SubPartRef`, `PartConnectorRef Index`); tests only | content-id, save-format | `Content/Core/CoreFuelTankAAssets.xml`, `CoreStructuralAAssets.xml`, `decomp/KSA/VehicleSaveData.cs` | the `parts` scenario loses parts | low |

## Launch complex: site and terrain

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `complex/game/LaunchComplexSystem.cs` | `Universe.CurrentSystem`, `CelestialSystem.Get("Earth")`, `Celestial.GetLocation("Meow Space Center LC-1")` (our landmark, Task 3); looked up again only when `CurrentSystem` changes | typed-call, content-id | `decomp/KSA/Universe.cs`, `CelestialSystem.cs`, `Celestial.cs`, `CelestialTemplate.cs` | compile; the system idles with "no landmark" | low |
| `complex/game/SiteFrame.cs` | `LocationReference.GetAxesCcf` (up, east, north of a landmark), `Latitude/Longitude.ToDegrees()`, `Celestial.GetDirCcfFromLatLon` (degrees), `GetTerrainHeightFromDirCcf(dir, accurate: true)` (metres over `MeanRadius`, decals included), `GetCcf2Cce`/`GetCce2Ccf`, `GetPositionEcl`, `Camera.GetPositionEgo(body)`; static objects drawn with rows (up, east, north, position), so asset +X up, +Y east, +Z north | typed-call, frame | `decomp/KSA/LocationReference.cs`, `Celestial.cs`, `CelestialTerrain.cs` | compile; site drawn turned or at the wrong height if the axes or the height's meaning change | medium |
| `complex/game/SiteSurvey.cs` (harness tool) | `CelestialTerrain.FindDominantBiome(dirCcf)` (`BiomeReference.Key`: Earth has Beach, Desert, Snow, AlpineMountains, Grass, GrassMountains, DesertMountains), `BodyTemplate.Locations` (`LandmarkReference.IsLaunchPad`, `ForwardCcf`), `MeanRadius` | typed-call, content-id | `decomp/KSA/CelestialTerrain.cs`, `LandmarkReference.cs`, `Content/Core/Astronomicals.xml` | compile; survey reports "none" for the biome | low |
| `complex/game/AgentCommands.cs` | harness `[AgentCommand]` `complex.state`, `complex.survey`, `complex.zones`, `complex.ground`, `complex.options`, `complex.camera`, `complex.sun`; the system assembly loads after the bridge's first scan, so `bridge.rescan` once before calling them. `complex.zones` reads `GroundClutterRenderer.PlanetPlacementData[hash][i].BuildEcotypeData().Placement.ExclusionZones` and can patch a stand-in rival prefix on `PopulateLaunchPadExclusionZones` for one read | harness, harmony-prefix (test only) | `harness/docs/BRIDGE.md`, `decomp/KSA/GroundClutterPlacementData.cs` | unknown_method until rescanned | low |
| `assets/PreGameComplexSite.xml` | Earth row patched with `Modify="Patch"`/`"Extend"`: two `Landmark IsLaunchPad="true"` in `Locations`, one `Decal` (`LaunchSite_MeowSpaceCenter`, Order 9999, Radius 640, SmoothFactor 0.35, `AltitudeOffset Km="80.15"` read as metres, `HeightMap Ref="Circle"`) in `Terrain/ProceduralModifiers/Modifiers`; two `StaticObject`s with only `GroundOffset`, `SurfaceHeight` (spawn height over terrain within `FootprintRadius`, `Vehicle.GetLaunchPadHeightAtDirCcf`) and `FootprintRadius`, no model, no collider (`CollisionShape.Exists` false, so `ConstraintSim.ResolveLaunchPads` skips them). Takes one of Earth's 16 modifier texture slots (stock uses 13) | content-id, xml-patch | `Content/Core/Astronomicals.xml` (Earth decals and landmarks), `decomp/KSA/DecalModifierReference.cs` (`Evaluate`: flat inside Radius x (1 - SmoothFactor)), `StaticObjectTemplate.cs`, `Vehicle.cs`, `ConstraintSim.cs` | Earth row fails to load (`LoadFailed`) if a field is renamed; site at the wrong height if `AltitudeOffset` units change; stock terrain moving under the site leaves cut or fill: survey again (`complex.survey`, `complex.ground`) | high |
| `complex/game/ClutterZones.cs` | prefix (returns false, `Priority.First`) and postfix (`Priority.Last`, `ref GroundClutterGpuResources.ExclusionZoneArray zones`, `Celestial ____celestial`) on private `GroundClutterPlacementData.PopulateLaunchPadExclusionZones`, which throws from the seventh launch pad; `ClutterCubeCellGrid.MAX_LAUNCH_PAD_EXCLUSION_ZONES` (6, checked against the struct's size at install); `LocationReference.CLUTTER_CLEARANCE_METERS`; prefix on `GroundClutterRenderer.OnFrame(ReadOnlySpan<IViewport>, CommandBuffer, int)` that, when the six nearest the camera change, re-runs `ClutterEcotypeRenderData`/`ClutterEcotypePhysicalData.PopulateEcotypeDataBuffer` through `Program.GetRenderer().Allocator.CreateStagingPool(GraphicsAndCompute, 1)`, then `RequestRegeneration` and `InvalidateGeneratedClutter` (the recipe of `GroundClutterRenderer.OnDrawUI`); zones are tested per instance in `Generate.comp` and `GenerateCollision.comp` (`distance(sphereDir, zone.xyz) < zone.w`) | harmony-prefix, harmony-postfix, private-field, shader-contract | `decomp/KSA/GroundClutterPlacementData.cs`, `GroundClutterGpuResources.cs`, `GroundClutterRenderer.cs`, `ClutterEcotypeRenderData.cs`, `ClutterEcotypePhysicalData.cs`, `Content/Core/Shaders/Planet/GroundClutter/` | install throws: system Unavailable with "switch ground clutter off"; without the fill the game stops building clutter with eight pads on Earth; more zones in a new build: the size check refuses to install | high |
| `complex/game/Drawing/SiteRenderer.cs` | postfix on static `Universe.UpdateRenderData(IViewport, int)` (called per visible viewport in flight and editor); `IViewport.GetCamera()`, `Camera.GetForwardEcl/GetUpEcl`, `GetFieldOfView()` (vertical, **radians**), `AspectRatio`, `NearPlane`; `Celestial.GetCcf2Cce/GetCce2Ccf`; `StaticObject.Find(id)` (once, first frame) and `StaticObject.UpdateRenderData(viewport, frameIndex, in double4x4)` with rows (up, east, north, position) in Ego, the asset frame being +X up, +Y east, +Z north (as `LocationReference.UpdateStaticObjectRenderData` builds a pad's) | harmony-postfix, typed-call | `decomp/KSA/Universe.cs`, `Program.cs` (render-data loop), `LocationReference.cs`, `StaticObject.cs`, `Camera.cs` | patch missing: drawing off with a line in the log; matrix convention changed: pieces lie on their side; three throws in the frame: drawing off | medium |
| `complex/game/Drawing/StaticShader.cs` | text of `Content/Core/Shaders/Mesh/StaticObject.frag` (`ModLibrary.Get<ShaderReference>("StaticObjectFrag").ModPath`), changed at three anchors (`    PerDrawData drawData = perDrawStorageBuffer.Data[inDrawIndex];`, `    vec3 V = normalize(-inWorldPosition);`, `    outColor = vec4(lightColor, alpha);`), and of `StaticObjectNormalIndirect.frag` (`StaticObjectPrePassIndirectFrag`, the pre-pass) at the first, for the cut-out marker (`tfiTextureIndex` without `alphaTextureIndex`; the game's bucket rule `StaticObjectModel.Bucket`: no `AlphaMap` is Opaque) and using its `drawData.emissiveTextureIndex/alphaTextureIndex/tfiTextureIndex`, `sampledColor`, `dotNV`, `L`, `planetPos()`, `gammaToLinear`, `EMISSIVE_MULTIPLIER` (Common/Lighting.glsl); prefix on `ShaderReference.CompileVariantWithCustomOptions(CompileOptions)` returning `ShaderModuleUtils.FromString(device, text, FragmentBit, options, originalPath)` after `ShaderCompilerResolve.SetIncludeCallback`; `StaticObjectRenderer.Pipeline` (null before the game's build), `Rebuild()` after `Device.WaitIdle()`; `StaticObjectModel` filling `PerDrawData` from `PbrMaterialReference` Emissive/ThinFilm/Alpha maps | harmony-prefix, shader-contract, typed-call | `Content/Core/Shaders/Mesh/StaticObject.frag`, `Common/Lighting.glsl`, `decomp/KSA/ShaderReference.cs`, `StaticObjectRenderer.cs`, `StaticObjectModel.cs`, `decomp/RenderCore/ShaderModuleUtils.cs` | anchor or name gone: stock shader, logged, `drawing.shader.problem`; compile error: stock shader, logged; check stock pads with an image diff after an upgrade | medium |
| `complex/game/Drawing/SiteShadows.cs` | prefix on `StaticObjectRenderer.UpdateRenderData(IViewport, int)`; prefix and postfix on `StaticObjectModel.WriteInstancesToGpu(IViewport, int)` reading `Bucket`, `Template.Key`, `StaticObjectModel.Shared.ViewportData.TryGet(viewport, Opaque).DrawCommandVectors[frame].ElementCount` (one command per model with instances); postfix on `PartModelRenderer.DepthData.AddCommandsCSM(CommandBuffer, IViewport, int, int)` binding a depth pipeline built from `csm.DescriptorSetLayout`, `StaticObjectRenderer.PerInstanceDataDescriptorSetLayout`, `PartModelRenderer.DepthData.VertexInput/CreateRasterizationStateCreateInfo`, `csm.SetupGraphicsPipeline`, `PipelineCaches.Shared`; `Program.GetCSMSystem().CascadeData[i].ViewProj`, `CurrentSettings.VkDepthBias/VkSlopeBias`, `DescriptorSet`, `DescriptorDynamicOffset`; `DeviceMeshInterleaved.Shared.BindBuffers`; vertex shader reads `CSMCascade cascades[6]` as the first member of `CSMUbo` (Lighting/CascadedShadows.glsl) and the 64-byte instance matrix; `PartModelModule.Template.ShadowCaster`, `StaticObjectTemplate.Models/SubObjectInstances`; cut-out casters (`Template.Material.Value.AlphaMap`/`ThinFilmMap`) drawn with a second pipeline: vertex layout of `DeviceMeshInterleaved` (position at 0, UV at 24 of 32 bytes), sets `GpuTextureSystem.Layout`/`Program.Instance.TextureSystem.DescriptorSet` and `StaticObjectRenderer.PerDrawDataDescriptorSetLayout`/`ViewportData.PerDrawDescriptorSets`, the `PerDrawData` struct of `StaticObject.frag`, `gl_DrawID` | harmony-prefix, harmony-postfix, render-pass, shader-contract | `decomp/KSA/StaticObjectModel.cs`, `StaticObjectRenderer.cs`, `PartModelRenderer.cs` (DepthData), `Program.cs` (cascade loop), `CascadedShadowSystem`, `Content/Core/Shaders/Lighting/CascadedShadows.glsl`, `Mesh/ShadowPassNoPushCSM.vert` | pipeline build fails: shadows off, logged; CSM block or instance layout changed: wrong or no shadows, compare `complex.options shadows` pictures | medium |
| `complex/game/Drawing/SiteLights.cs` | `Light.CreateSpotLight(pos, dir, range, outerHalfRad, innerHalfRad, color, intensity, ELightFlags.None)`, `Light.CreatePointLight`, `Program.LightSystem.CreateLightInstance(light, viewport)` (per viewport and frame, inside `Universe.UpdateRenderData`; forward list capped at 256 per viewport, clustered at `MaxLights` 1024 for the main viewport), `Camera.GetPositionEgo(Universe.WorldSun)` for the sun's height | typed-call | `decomp/KSA.Rendering.Lighting/Light.cs`, `ClusteredLightSystem.cs`, `decomp/KSA/LightModule.cs` | API renamed: build error; units changed: lights too bright, dark or wide, compare `complex.options lights` pictures | low |
| `complex/game/SiteSun.cs` (harness tool) | `Universe.WorldSun.GetPositionEcl()`, `Celestial.GetPositionEcl()`, `GetCce2Ccf()` (Ccf z the spin axis) for the site's solar time; `Universe.GetSimulationSpeed`, `SetSimulationSpeed(speed, alert: false)`, `IsAutoWarpActive`, `AutoWarpStop(false)` while `complex.sun` runs the clock; ticked from the `OrbitController.OnFrame` postfix of `SiteCamera` | typed-call | `decomp/KSA/Universe.cs` | renamed: build error; Ccf axis convention changed: solar hours wrong, the shot list's day views dark | low |
| `complex/game/SiteCamera.cs` (harness tool) | postfix on `OrbitController.OnFrame(IViewport, double)` (also ticks `SiteSun`) setting `Camera.PositionEcl` and `WorldRotation` (`Camera.LookAtRotation(forwardEcl, upEcl)`) on `Program.GetMainCamera()`; `SetFieldOfView` takes degrees, `GetFieldOfView` gives radians | harmony-postfix, typed-call | `decomp/KSA/OrbitController.cs`, `Camera.cs` | patch missing: `complex.camera` cannot hold the camera (logged), the shot list's views are wrong | low |
| `mod.toml` assets `PreGameComplex_*.xml`, `assets/Meshes/Complex/*.glb` | the art export's static objects, materials and mesh atlases (`StaticObject`, `PartModel`, `Material`, `MeshAtlas`) | content-id | `docs/complex/art.md`, `decomp/KSA/StaticObject.cs` | an id renamed by the export: `complex.state` `drawing.missingObjects` names the first | low |

## Launch complex: standing on it and visiting

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `complex/game/Physics/SitePhysicsPatches.cs` | prefix on `ConstraintSim.DetectCollisions(double)` and `Simulate(double, ref readonly SimStep)` (the two contact passes; both have exception handlers, so the JIT does not inline them), prefix on `TryResetForPool` and `Dispose`; `Simulation.Statics.Add/Remove/ApplyDescription(..., ref BepuPhysics.StaticsShouldntAwakenBodies)`, `HandleToState`, `VehicleUpdateState.Origin` (`BubFrame`, `PositionBub`, `Parent`), `Kinematic.PositionPhys`; `StaticObject.Find(id).CollisionShape` (a `BigCompound`, not recentred) and `GroundOffset`, posed with rows (up, east, north) as `ConstraintSim.UpdateStaticObjectCollider` does | harmony-prefix, typed-call | `decomp/KSA/ConstraintSim.cs`, `PhysicsBubble.cs` (contact pass order), `StaticObject.cs` | install fails: system Unavailable; passes renamed or inlined: no collision (`complex.physics` `syncs` stays 0, kittens fall to the terrain) | high |
| `complex/game/Physics/GroundStatics.cs` | private field `BubbleClutterStatics._statics` (`Dictionary<StaticHandle, ClutterStaticInfo>`) and private struct `ClutterStaticInfo(ClutterInstanceKey, float mass)`, written by IL with infinite mass; `ConstraintSim.ClutterStatics`, `IsClutterStatic`. Relies on the stock `NarrowPhaseCallbacks.AllowContactGeneration` and `ConstraintSim.IsGroundSurfaceFor` admitting clutter statics, and on `ReportHit`/`ApplyPendingHits` comparing energy with mass times `DisplaceEnergyPerKg`/`DestroyEnergyPerKg`. Not patched: both callbacks are AggressiveInlining, and postfixes on them stopped running a few seconds into play (measured) | private-field, reflection | `decomp/KSA/BubbleClutterStatics.cs`, `NarrowPhaseCallbacks.cs`, `ConstraintSim.cs` (`HandleManifoldForVehicle`, `DetectTerrainContact`, `RecordPartContactLoad` skips clutter) | field or struct changed: install throws, system Unavailable; clutter no longer ground: kittens slide or fall through floors (`complex-visit`) | high |
| `complex/game/Physics/KittensOnVehicles.cs` | postfix on `ConstraintSim.Simulate`; `BodyHasFreshTerrainContact.Add(body, BufferPool)`, `BodyTerrainAccumulatedImpulse[body]`, `VehicleUpdateState.GetNewProps().Situation.WithTerrainContact`, `TerrainContactNormalSumPhys/Count`, `IsKitten`; `Simulation.NarrowPhase.PairCache.Mapping.TryGetValue`, `Solver.HandleToConstraint[..].TypeId` (Bepu contact ids 4 to 7, 15 to 17), `Solver.GetDescription` of `Contact1..4`, `Contact2..4Nonconvex`, `GetAccumulatedImpulseMagnitude`; read by `PhysicsBubble.BuildKittenLocomotionFacts` after `Simulate` | harmony-postfix, typed-call | `decomp/KSA/ConstraintSim.cs` (`DetectTerrainContact`, `HandleManifoldForVehiclePair`), `PhysicsBubble.cs`, `KittenLocomotion.cs`, `decomp/BepuPhysics.Constraints.Contact/` | install fails: feature off with a line in the window; order of facts and solve changed: kittens on craft fall again | medium |
| `complex/game/Launch/KittenVisits.cs` | `KittenEva(CelestialSystem, characterId, body2Cce, bodyRates, IParentBody, id, Part, Orbit)`, `ModLibrary.Get<PartTemplate>("KittenBackPackPart")`, `Part.CreateOwnTree`, `PartTree.ReinitializeDerivedValues`, internal `PartTree.RecreateResourceManagers` (reflection), `ReconfigureTanks`, `RefillConsumables` (the recipe of `EVADoor.CreateKittenEva`); `KittenRosterEntryData` (`AssignedToVehicle`, `Kia`, `Retired`, `HasRadiationSickness`, `StartMission(EvaAssignmentId)`), `Universe.KittenRoster`, `CelestialSystem.All.TryGet(name, out KittenEva)`; `Vehicle.Teleport(orbit, body2Cce, rates)`, `VehicleReferenceFrameEx.CcfStatesToCci`, `Orbit.CreateFromStateCci`, `Universe.GetNextSimStep`; `Program.ControlledVehicle`, `MainViewport.BaseCamera.SetFollow`; a kitten's body frame +X facing, -Z up | typed-call, reflection, content-id | `decomp/KSA/EVADoor.cs`, `KittenEva.cs`, `KittenRosterEntryData.cs`, `Vehicle.cs` | constructor or recipe changed: build error or a kitten without backpack resources; frame convention changed: the kitten lies down (`complex-visit` `axesUp`) | medium |
| `complex/game/Ui/ComplexWindow.cs`, `src/Mod.cs` | `IModMenuService.AddModMenuItem` (constructor-injected, StarMap.API.Services), `[StarMapAfterGui]`; `shared/ConsoleUi` | lifecycle, typed-call | StarMap.API | no menu entry or window | low |
| `complex/game/AgentCommands.Physics.cs`, `KittenWalker.cs` (harness tools) | `[AgentCommand]` `complex.visit`, `complex.where`, `complex.walk`, `complex.ray`, `complex.window`, `complex.platform`, `complex.physics`; `Vehicle.ProcessInput(InputAction.TranslateForward/Sprint, GlfwKeyAction.Press/Release, default)` (a kitten walks where the camera looks: `ResolveTangentBasis`), `KittenEva.LocomotionState.Mode`, `Simulation.RayCast`; `complex.physics measure` patches `DetectCollisions`/`Simulate` with a timing prefix and postfix | harness, harmony-prefix (test only) | `harness/docs/BRIDGE.md`, `decomp/KSA/KittenEva.cs`, `PhysicsBubble.cs` | walk tests cannot steer | low |

## Game windows and menus, profiler, lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `[StarMapMod]`, `[StarMapAllModsLoaded]`, `[StarMapUnload]` | lifecycle | StarMap.API | silent-inert (nothing starts) | low |

# Watch signals

Changelog words: time warp, simulation speed, step, sim step, solver, physics rate, frame pacing, on rails; and for the
rovers' exit: wheel, rover, suspension, ground vehicle, motor; for the parts: part editor, snapping, surface attach,
root part, connector, editor category, thumbnail, part XML. Files: `Universe.cs`, `Program.cs`, `VehicleEditor.cs`,
`PartTemplate.cs`.

# In-game acceptance

* `smoke`: every system `Running`; the chosen 100x runs at about 100x with no hold, about 5x with a 5x hold while the
  chosen speed stays 100x, and back at about 100x after letting go.
* `parts`: each of the seven test craft keeps all its parts and weighs what parts.md says (55 steps).
* Shot list `parts`: look at the 14 pictures; every part on its mount.
* Editor (by hand, `mods/pre-game/docs/game-tests.md`, "In the editor"): all 25 icons in Rovers; parts of every family
  attach to a stock tank, panel and strut and to our chassis.

# Upgrade history

* **2026.12.7.6067**: launch complex collision (statics per simulation listed as ground clutter), kittens on landed craft and the visiting kitten added and run in the game: kittens stand at every scene place, walk the art check's routes (four stops reported to the art side), stay on Mission Control's floor and the VAB gallery through save, load and 1000x warp; rockets stand on LC-1 and on the platform in the VAB; contact passes 0.06 ms per frame with the statics against 0.05 without.
* **2026.12.7.6067**: launch complex lights through the clustered light system run in the game.
* **2026.12.7.6067**: launch complex casts sun shadows (depth pass adapted from KSA-AndoyaSpaceport) run in the game.
* **2026.12.7.6067**: static object shader change (glow, glass marked by a ThinFilm map) run in the game; LC-39A unchanged by image diff.
* **2026.12.7.6067**: launch complex drawing (pieces and props with culling, `complex.options`, `complex.camera`) added and run in the game: 217 pieces from the air, 165 pieces and 91 props at the plaza, 0.03 ms CPU, no allocation.
* **2026.12.7.6067**: launch complex site (two landmarks, flattening decal, clutter exclusion fill) added and run in the game (`complex-site` with ground clutter on in `low` and `high`, with clutter collisions, and off).
* **2026.12.7.6067**: launch complex system (site frame, survey) added and run in the game (`complex.state`, `complex.survey`, shot list `complex-survey`).
* **2026.12.7.6067**: written for this build; `smoke` run in game. Rover parts added and checked in the game (`parts`
  scenario and shot list, editor by hand).
