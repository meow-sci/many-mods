---
type: Mod Overview
title: Magic Legs overview
description: What the mod changes, why stock legs break on soft landings, how the XML patch reaches the game and how to build and check it.
tags: [overview, magic-legs, landing-legs, parts, asset-only]
resource: ../assets/MagicLegs.xml
generated: { by: claude-code/opus-5.5, at: 2026-12-12T04:20:00Z }
status: stable
---

# What it does

One row in `assets/MagicLegs.xml` patches the stock part `CoreLandingA_Prefab_MediumLandingLegA` with
`CrashTolerance="6.5e7"` (pascals, so 65 MPa). It is the only landing leg in KSA 2026.12.16.6121. Player documentation:
[../README.md](../README.md). Mod id `magic-legs`, release major `1`, no code.

# Why stock legs break

* A part breaks when the contact load on it reaches its crash tolerance. A part without a `CrashTolerance` gets
  9 MPa scaled by its density; the leg (131 kg) comes out at 13.65 MPa.
* The load is the touchdown impulse over the touching area, taken as if it lasted 10 ms. The game models no
  suspension, and only the ball of a foot touches (about 0.09 m²), usually one foot first. A 2 m/s touchdown of a 15.7 t lander
  gives 15 to 32 MPa.
* Craft that have not moved faster than 2 m/s are exempt. The exemption is lost for good once they have, so it does not
  help a landing: any descent passes 2 m/s before its final slow metres.

The sources are named in the [touchpoint map](../../../docs/upgrade-ksa/mods/magic-legs.md).

# How the patch applies

StarMap is not involved: the game loads the XML files a mod's `mod.toml` lists in `assets` by itself.
`Modify="Patch"` merges the row's attributes into the earlier row with the same tag and `Id`, before any part is
built. The game's own `CoreLandingAGameData.xml` patches this part the same way. So the value reaches every
craft, old or new, and nothing is stored in saves. If the game renames the part, the row has no target: the game logs a content error
and the legs are stock again.

# Build and check

```sh
dotnet build mods/magic-legs/MagicLegs.slnx -c Release
python3 tools/release/validate-stage.py artifacts/stage/magic-legs --mod-id magic-legs --project mods/magic-legs/MagicLegs.csproj
```

Then the scenarios in [Testing Magic Legs in the game](game-tests.md).
