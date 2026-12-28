---
type: Touchpoint Map
description: Enterprise assembly source and native XML contracts in Blender review.
resource: ../../../mods/trek-wars/
status: draft
---
# Trek Wars

Asset-only project against the 2026.12.16.6121 snapshot. The first pass validates Blender sources and relationships only.

| Integration | Check on upgrade | Failure signal |
| --- | --- | --- |
| art/TrekWars.source.xml | PartTemplate, SubPart, PartModel, Collider, PbrMaterial, Vessel diffuse, tangent normal, packed ORM and emissive channels and shared exporter in tools/modeling | Unresolved wrappers, incorrect maps or missing collision |
| assets/Vehicles/Enterprise/vehicle.xml | VehicleSaveData.RootPartInstance, PartInstance.Transform, Children, SubPartInstances, PartConnectorInstance.Index and ConnectedLocalInstanceId | Wrong pose, absent or separated parts |
| mod.toml | Native asset list and the mod display name | Catalog absent in game |

Run the Blender verification in the mod guide. After approved native export, run the smoke scenario and inspect all nine parts including the shared collector and tail placements.
