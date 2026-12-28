---
type: Touchpoint Map
description: Enterprise assembly, native lighting and vehicle contracts.
resource: ../../../mods/trek-wars/
status: draft
---
# Trek Wars

Asset-only project against the 2026.12.16.6121 snapshot. The collector depends on local point lighting and a scalar emission texture.

| Integration | Check on upgrade | Failure signal |
| --- | --- | --- |
| art/TrekWars.source.xml | PartTemplate, SubPart, PartModel, Collider, PbrMaterial, Vessel diffuse, tangent normal, packed ORM and emissive channels and shared exporter in tools/modeling | Unresolved wrappers, incorrect maps or missing collision |
| assets/Vehicles/Enterprise/vehicle.xml | VehicleSaveData.RootPartInstance, PartInstance.Transform, Children, SubPartInstances, PartConnectorInstance.Index and ConnectedLocalInstanceId | Wrong pose, absent or separated parts |
| Vehicles/Enterprise/meta.toml | UncompressedVehicleSave.FromDirectory and SaveMetaData.FromDirectory require both save files together | Vehicle absent from the instance save list |
| TW1701_Visual_Bussard | LightModule.TemplateData and UpdateRenderData, Part.IsLightSwitchedOff, MeshIndirect.frag scalar emissive sample, local lighting and native PBR texture binding | White, dark or displaced glow in eclipse |
| mod.toml | Native asset list and the mod display name | Catalog absent in game |

Run the Blender verification in the mod guide. Run the smoke scenario and inspect all nine parts including the shared collector and tail placements.
