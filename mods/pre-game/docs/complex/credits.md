---
type: Reference
title: Launch complex credits
description: Code adapted from other mods under their licences, with what was taken and where it lives.
---

# Credits

Code adapted from other KSA mods, with permission and under their licences. Their art is not used. Each adapted file
keeps the author's notice at its top.

| Our file | Adapted from | Author and licence | What was taken |
|---|---|---|---|
| `complex/game/Drawing/SiteShadows.cs` | KSA-AndoyaSpaceport `src/SiteShadows.cs` and `AndoyaSpaceport/Shaders/StaticObjectShadowCSM.vert` | Maximilian Neßlauer, MIT (2026) | the depth pass of static objects into the sun's cascades: remembering the site's indirect draw commands in `StaticObjectModel.WriteInstancesToGpu`, drawing them in a postfix of `PartModelRenderer.DepthData.AddCommandsCSM` with a depth-only pipeline, the cascade overlap test, the vertex shader |
| `complex/game/Platform/PlatformCarrier.cs` | RhensSpaceLaunchCatapult `Sled.cs` | Rhen150, MIT | holding a craft on a moving carrier: a prefix on `Vehicle.PrepareWorker` that re-emits the craft's surface state (`UpdateFromSurface`, `Situation.Landed`) at its captured offset each step, and drawing the carrier under the craft where the game draws it |

Read for the approach, no code copied: RhensSpaceLaunchCatapult (Rhen150, MIT) `StaticSites.cs`, `FarCull.cs` and
`LightPoints.cs` (distance culling of static objects, a shader compiled from text beside the game's shaders);
KSA-AndoyaSpaceport `LaunchPadExclusionZones.cs` and `LightsMod.cs` (the clutter zones array and adding lights).
