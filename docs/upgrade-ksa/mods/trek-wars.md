---
type: Touchpoint Map
description: Enterprise assembly, native lighting and vehicle contracts.
resource: ../../../mods/trek-wars/
status: draft
---
# Trek Wars

StarMap code and assets against the 2026.12.16.6121 snapshot. The collector depends on local point lighting and a scalar emission texture.

| Integration | Check on upgrade | Failure signal |
| --- | --- | --- |
| src/Mod.cs and TrekWars.VehicleRegistrar.dll | [VehicleRegistrar](shared.md#vehicle-saves-vehicleregistrar), inherited StarMapBeforeMain, instance path override and streamed byte comparison | Stale, missing or duplicated USS_Enterprise_NCC_1701 in Launch Existing Vehicle |
| art/TrekWars.source.xml | PartTemplate, SubPart, PartModel, Collider, PbrMaterial, Vessel diffuse, tangent normal, packed ORM and emissive channels and shared exporter in tools/modeling | Unresolved wrappers, incorrect maps or missing collision |
| assets/Vehicles/Enterprise/vehicle.xml | VehicleSaveData.RootPartInstance, PartInstance.Transform, Children, SubPartInstances, PartConnectorInstance.Index and ConnectedLocalInstanceId | Wrong pose, absent or separated parts |
| Vehicles/Enterprise/meta.toml | UncompressedVehicleSave.FromDirectory and SaveMetaData.FromDirectory require both save files together | Vehicle absent from the instance save list |
| TW1701_Visual_Bussard | LightModule.TemplateData and UpdateRenderData, Part.IsLightSwitchedOff, MeshIndirect.frag scalar emissive sample, local lighting and native PBR texture binding | White, dark or displaced glow in eclipse |
| art/propulsion.py | ThermalReaction, ThermalCore, H2(l), SphericalTank, EngineController, ThrusterController, DeLavalNozzle, VolumetricExhaustTemplate and ReactionPlumes | Fuel unavailable, missing or extra plumes, nonzero thrust moment |
| Saucer seats | IVASeat and IVASeatData, CrewAssignmentWindow.FillSeats, HabitatZone, Control and Vehicle.ScanControls | Four distinct occupants unavailable or CommandPod is not Able |
| Cabin stores | Habitat, HabitatData, RadiationShield, Air and Water tanks, Vehicle.GetCrewOutMask | Supply warnings with a freshly stocked cabin |
| Landing support | ColliderModule, BoxColliderTemplate, CrashTolerance and PartStructuralLimits | Keel tips while stationary or lift bank fails on pad contact |
| Hidden helms | MeshView, Part.RayCastEgo, Control, Antenna, S and X bands, Vehicle.SetControlPart and SequenceList.ActivateNextSequence | Inaccessible dome controls, loss of signal, wrong thrust axis or both banks active |
| tests/game/flight | Test-only AgentBridge command, FlightComputer.TrackTarget, roll, RCS and attitude profile enums, EngineController.SetIsActive, Vehicle.GetHelm2Cci, FlightComputer.ActiveControlFrame and telemetry | Adapter build fails, stage transition inverts the ship or orbit assertions fail |
| mod.toml | StarMap entry assembly, native asset list and display name | Catalog absent in game |

Run the Blender verification in the mod guide. Run the [fresh-instance test](../../../mods/trek-wars/docs/game-tests.md#registration), then the smoke scenario and inspect all twelve parts including the shared collector and tail placements. Repeat the [Earth flight test](../../../mods/trek-wars/docs/game-tests.md#earth-flight) with the rebuilt test adapter.
