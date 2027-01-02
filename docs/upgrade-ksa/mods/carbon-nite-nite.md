---
type: Touchpoint Map
title: Carbon Nite Nite game touchpoints
description: Native cryotube XML, simulation filters, seat control and world rendering.
tags: [ksa, upgrade, crew, saves, parts]
resource: ../../../mods/carbon-nite-nite/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, harness]
status: draft
---
# Summary

A sleeper keeps their native crew seat. Verify the type maps and seat reads before using a new build with existing saves.

# Fast path

Build the mod solution and follow [game tests](../../../mods/carbon-nite-nite/docs/game-tests.md). Library files below live in carbon-nite-nite.lib. After a rebuild use `restart --build --profile studio` to deploy the new DLL and texture files before running audio, detail, cycle and save.

# Touchpoints

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| assets/CarbonNiteNite.xml | OutOfOptions_CarbonNiteNite, PartTemplate.CrashTolerance, Part.CrashTolerancePascals, PartStructuralLimits.ResolveCrashTolerance, PartFailure.Detect | content-id | PartTemplate.cs, Part.cs, PartStructuralLimits.cs, PartFailure.cs | A changed unit or clamp could restore ordinary impact failure | medium |
| src/Mod.cs | StarMapBeforeMain, AllModsLoaded, AfterGui, Unload, IModMenuService, ModLibrary.Get | typed-call | StarMap.API, ModLibrary.cs | Missing action or cycle | medium |
| src/Mod.cs | ConsoleWidgets.PrimaryButton, DangerButton, ConsoleStyle.FrameHeightPx, DangerU32, ApplyAlpha, ImGui.BeginDisabled, GetItemRectMin/Max, BeginCombo, SetNextItemWidth, TextColored | typed-call | ConsoleWidgets.cs (DrawButtonCore), ConsoleStyle.cs, Part.cs | Unavailable action accepts input or loses its red border | medium |
| src/Mod.cs | Part.DrawPartInfo, ShowContextMenu, Program.Editor, ControlledVehicle, Brutal ImGui | harmony-postfix | Part.cs | Buttons disappear or duplicate | medium |
| Cryotube.cs | PartTree.ElectricalCircuits, Batteries, PowerManager.Consume, Battery.StateUpdater | typed-call | ElectricalCircuits.cs, PowerManager.cs, ModuleStateful.cs | No charge, partial drain or wrong battery | high |
| Animation.cs | PartModel.Get, PartModelModule.PartModel, PartTreeRenderData.InvalidateMembership | typed-call | PartModelModule.cs, PartTreeRenderData.cs | Stale or shared foil pattern | medium |
| Cryotube.cs | XmlHelper.BuildAttributeOverrides, AttributeOverrides, PartTemplate.Components, PartInstance.Components, ModuleList.CreateModules | harmony-postfix | XmlHelper.cs, ModuleList.cs | Lost berth or save data | high |
| Cryotube.cs | ModuleStateful, StateUpdater, KeyHash.Make, IVASeat.AssignedKittenHash, Universe.KittenRoster, Vehicle.MoveCrew | typed-call | ModuleStateful.cs, IVASeat.cs, Vehicle.cs | Wrong crew or stale assignment | high |
| Cryotube.cs | InputEvents.ApplyInputEvents, Program.GetPlayerDeltaTime | harmony-postfix | InputEvents.cs, Program.cs | Boarding outside safe phase | high |
| Capture.cs | Universe.CurrentSystem.All, KittenEva.BoardVehicle, GetPositionEcl, Body2Cce, CenterOfMassAsmb, Part.ScaleTotal, EVADoor.AlignedSeat, DerivedData.EvaSeats | typed-call | KittenEva.cs, EVADoor.cs, Vehicle.cs, Part.cs | Wrong reach, seat or suit handoff | high |
| CaptureCone.cs | Program.GizmosRenderer.DrawLine, IViewport.IsMain, Part.MatrixAsmb2Ego and ScaleTotal | typed-call | GizmosRenderer.cs, ViewportEx.cs, Part.cs | Missing or misaligned capture outline | medium |
| ChamberView.cs | IGameViewport.SetCameraMode(Orbit), BaseCamera.SetFollow, OrbitView.OffsetPart, CameraReferenceFrame.Chase/Surface/Stars, GetHelm2Cce, GetEnu2Cce, MeanRadius, AspectRatio, GetFieldOfView | typed-call | Part.cs (Focus Camera), OrbitController.cs (GetFrame2Ecl, OnFrame), Program.cs (ControlledVehicle), Camera.cs | Wrong vessel, wrong side of part or excessive zoom | high |
| ChamberView.cs | OrbitController._focusGeom, _focusVelGeom, _lastReference, _animProgress, _prevViewAzimuth, _prevViewElevation, _prevViewDistancePower, _azimuthVel, _elevationVel, _distancePowerVel | reflection | OrbitController.cs | Snap drifts or interpolates from previous target | high |
| ChamberView.cs | EVADoor.SpawnEva(Vehicle, IVASeat, KittenRosterEntryData, Camera) | harmony-transpiler | EVADoor.cs, Camera.cs, Program.cs, Vehicle.cs | Automatic switch to EVA, lost input or incomplete suit initialization | high |
| Animation.cs, Tentacle.cs, assets/CarbonNiteNite.xml | CNN_Arm, SplineRenderer.PerDrawData, AtlasPatch, color alpha, textureGrad | content-id | SplineRenderer.cs, Shaders/Spline.vert, Spline.frag, Common/SplineAtlasUv.glsl | Bright unlit hose, stretched ribs, missing red grips | medium |
| Tentacle.cs | PartTree.UpdateRenderData, SplineCurve.BuildSamples, SplineRenderer.AddTube, PbrMaterialReference | harmony-postfix | FuelLinkList.cs, PartTree.cs, SplineRenderer.cs | Missing capture or wake arm, lost retraction after suit release, invalid textures | medium |
| Simulation.cs | IVASeat.AssignedKittenHash reads in HabitatZone.CountKittens, LifeSupport.CountCrew, Vehicle.CreditCrewStats(double,double,bool), AddCrewEvents and FindSupplyCarrier | harmony-transpiler | HabitatZone.cs, LifeSupport.cs, Vehicle.cs | Demand, health or control leaks | high |
| Simulation.cs | Universe.GetElapsedTime, KittenCondition.GetTimeWithout, SetTimeWithout, Time, KittenRosterEntryData.GetAcuteDose, AcuteDoseTime, DoseRate and forecast fields | typed-call | KittenCondition.cs, KittenRosterEntryData.cs | Catch-up damage or unwanted healing | high |
| Simulation.cs | Habitat.GetPassage, Part.Connection.OtherPart | harmony-postfix | Habitat.cs, HabitatZone.cs | Cannot reach cabin | high |
| Simulation.cs | Vehicle.CheckEva, MoveCrew, FindCrewSeat | harmony-prefix | Vehicle.cs, EVADoor.cs | Frozen kitten can leave | high |
| assets/CarbonNiteNite.xml, Animation.cs | CNN_Interior, CNN_InteriorFill, LightModule.TemplateData, Spot, Transform.Rotation, InnerAngle, OuterAngle, Range, Intensity | content-id | LightModule.cs, TransformReference.cs, Light.cs | Incorrect cone direction or glare on the foil | medium |
| Animation.cs | PartTreeRenderData.EnsureBuilt, _builtFrame, Part.SubParts, PositionParentAsmb, Asmb2ParentAsmb, Scale, LightModule.UpdateRenderData | harmony-prefix | PartTreeRenderData.cs, Part.cs, LightModule.cs | Stale transforms or light | medium |
| Animation.cs | IVASeat.UpdateSeatedRenderable, ViewportType.CharacterPortrait, MatrixAsmb2Ego, KittenRenderable.UpdateRenderData and Dispose, LocomotionState | harmony-prefix | IVASeat.cs, KittenRenderable.cs | Duplicate or missing character | high |
| Animation.cs | KittenRenderable._characterAvatar, _catEarAnim, Attachments.Helmet and Mmu | reflection | CharacterAvatar.cs, CatEarAnim.cs | Helmet and ear pose fail | high |
| assets/CarbonNiteNite.xml | PressureCollar, Top, Bottom, Left, Right, Back, AlignedGroups, Part.Connector, VehicleEditor.ResolveStack | content-id | Part.cs, PartTemplate.cs, VehicleEditor.cs, EditorSnapMath.cs | Mismatched saved connector indices or orientation | high |
| assets/CarbonNiteNite.xml | OutOfOptions_CarbonNiteNite, CNN_Meshes, CNN_Finish, PartModelGlass, Light, MeshView, Habitat, IVASeat, EVADoor, Collider, CustomMass, Life Support, Radial, ToSurface | content-id | CoreLifeSupportAGameData.xml, CoreIVASpaceAAssets.xml, MeshGlassIndirect.frag | Missing art, connection or crew | high |
| Display.cs, DotMatrix.cs | PartModel.Get, ViewportData.Get, InstanceList, DentInstanceList, PerInstanceDent.Undented, PerInstanceData, StateBitFlag 128, EmissiveColor, Camera.EgoToClip, MVP, Program.GetPlayerTime | typed-call | PartModel.cs, PartTreeRenderData.cs, MeshIndirect.frag, Camera.cs | Missing, misaligned or incorrectly tinted lettering | high |
| assets/CarbonNiteNite.xml | CNN_Dot_Visual, CNN_Display, EmptyBlack, DefaultNormalMap, ShadowCaster | content-id | PartModelModule.cs, PbrMaterialReference.cs | Missing shared light mesh or shader inputs | medium |
| Performance.cs | Profiler.MainThread, Profiler.Gpu, Profiler.Tag, Profiler.GpuTag, ProfilerTag.RawBytes, Program.GetRenderer().FrameCount | typed-call | Profiler.cs, ProfilerTag.cs, Program.cs, PbrMaterialRenderer.cs | Missing or misleading shared pass timings and submission counts | medium |
| src/Commands.cs | Part.PartClicked, EVADoor.PerformEvaForSeat, Vehicle.SetSeatCrew, HabitatZone.FindZone, EnsureHabitatZones, KittenRoster.Kittens, LifetimeDose and AcuteDose | typed-call | Vehicle.cs, KittenRosterEntryData.cs | Bad test measurements | medium |
| StasisStatus.cs | KittenConditionUi.Format, SeatPicker.AppendSeatName, Core.SpanBuilder, Universe.CurrentSystem.All.TryGet | Harmony prefixes and typed calls | KittenConditionUi.cs, SeatPicker.cs | Incorrect crew label or lost health warning | high |
| Capture.cs, Cryotube.cs, src/Commands.cs | SoundFileReference, SoundBehavior, GameAudio.Play2DSound, GameAudio.ActiveChannels | XML and typed calls | GameAudio.cs, SoundFileReference.cs, SoundReference.cs | Missing or mistimed dialogue or mechanical effects, including simultaneous voice and reel playback | medium |
| Animation.cs, Tentacle.cs | Camera.IsSphereOutsideFrustum, LightModule.UpdateRenderData, viewport.Size | typed calls and prefix | Camera.cs, LightModule.cs | Wrong light or geometry detail in other views | medium |
| Cryotube.cs, Capture.cs, Simulation.cs | EVADoor.SpawnEva, Vehicle.Teleport, Vehicle.ComputeSuitFill, EvaSuit.ComputeFill, LifeSupport.ComputeFlightZoneForecasts, Part.SubtreeModules.Get<EVADoor>, KittenRosterData.Find, two seat reads in CreditCrewStats | typed calls and transpiler | Vehicle.cs, Part.cs, KittenRosterData.cs | Incorrect boarding or supply demand | high |
| src/Commands.cs | TextureReference.Texture, PartModelModule, PartModelGlassModule, DeviceMeshInterleaved.IndexCount | typed calls | TextureReference.cs, PartModelModule.cs | Native asset inspection fails | medium |

# Camera and EVA upgrade checks

- Compare the part menu's Focus Camera action to OrbitView.OffsetPart. Start selects the main orbit view once after payment. Confirm that SetFollow still changes control and that Chase still uses a half-turn about helm X. Compare Surface to GetEnu2Cce and Stars to identity. Check that field of view remains vertical radians, distance is DistancePower × MeanRadius and the pivot uses PositionVehicleAsmb. Recheck every spring field above and the completed interpolation value 1.2. No per-frame override should prevent manual camera input.
- Inspect the compiled SpawnEva body. The guarded branch begins at the vehicle load for get_MeanRadius after suit fill and ends at the local load for the final KittenEva.UpdateAfterPartTreeModification. Keep both ends stack-empty. Only the exact waking seat inside CheckingExit may skip the intervening SetFollow, Program.ControlledVehicle assignment and camera distance writes. Preserve CheckEva, CreateKittenEva, PayForSuit, partial-fill warning and final tree update. Recheck the passenger hash lookup in Universe.CurrentSystem.All and one-time Teleport attitude. Switching control and immediately switching back clears held player input.
- Run audio from an ordinary EVA launch. Confirm stock control and follow go to the EVA, then start capture from the EVA and verify the host is followed and controlled with the tube focused before contact. In detail start wake from Observer. Verify at release, during retraction and after closure that the host still owns control and focus, and that the same kitten is independently selectable on EVA. Repeat save across reload.
- Check that Spline.frag still treats inColor.a as added light. Require zero for the arm. Verify the two wrapped UV strips and light response in shadow and sunlight, BC7 diffuse 256², BC5 normal 256², BC7 ORM 128². Confirm SoundFileReference.Volume still applies linear per-file gain on the SFX channel. Love uses 0.5775 and Know uses 0.75. Check the voice and effects separately.

- Open Details, the part popup and the Mods panel. Verify the gold primary fills the available width, blocked actions retain the red console outline without hover and clicks while blocked spend nothing. Check that the combo consumes the full row, hides its ##eva ID and clears the short red error on eligibility. Check the stock CheckEva readiness enum, hatch and battery gates. The preview only bypasses this mod's seat guard while checking the selected berth. It must never spend charge or remove crew.

# In-game acceptance

Check that only the cryotube substitutes 1 TPa for the mass and volume calculation. Run HostChecks against the stock failure predicate, then compare contact loads on the tube and a stock part in flight. Leave whole-vessel destruction unchanged.

Check that the roster and portrait say Carbonite and Life Support shows Cryotube during stasis. Listen for the first line on pull and the reply ending 200 ms into the foil roll. Check native suit payment, retained vessel control and cryotube focus and empty berth after wake in an all-frozen cabin. Run detail to inspect near and far meshes, lights, avatar cleanup and GPU texture formats. Run profiler to check recorded timings, closed-window behavior and geometry counts. Run editor for radial placement and all five stack nodes, cycle for crew and animation, range for the 15 m outline, EVA selection and cancellation, save for identity and the ShowCone XML attribute. Run warp to compare the empty and sealed cabin at 10,000×. Check that the recessed foil is lit from the top and bottom in orbital shadow. Check the 155° door opening and verify red vacancy, amber retrieval, cyan name and thaw pulse in flight. Check the context menu and Mods menu with all pilots asleep. Watch both directions and compare one awake passenger's demand with two and zero.

# Upgrade history

- 2026.12.16.6121 • Checked stock EVA selection, cryotube pivot and follow on capture, wake from a different vessel, retained control after reload, spline maps and native console buttons. Run audio, detail, cycle, save and range plus the pointer checks in the mod's game tests.

- 2026.12.16.6121 • Initial host and XML checks. Verified the approved model in the native renderer.
