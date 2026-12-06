---
type: Runbook
title: KSA game upgrades
description: Moving every mod to a new KSA build from the single pin in build/ksa-game-assemblies.env.
tags: [ksa, upgrade, compatibility]
resource: ../build/ksa-game-assemblies.env
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Procedure

1. Update the `ksa-game-assemblies` checkout beside this repository to the new build (its `current/` holds
   `dll/`, `decomp/`, `Content/` and `version.json` with the game's commit notes). Keep the previous
   build available as `ksa-game-assemblies_prev` for diffing.
2. Edit `build/ksa-game-assemblies.env`: `KSA_GAME_VERSION` and `KSA_ASSEMBLIES_REF` (the commit of that
   repository). This is the only CI change.
3. `dotnet build ManyMods.slnx -c Release`. Fix compile errors per mod, reading the decompiled sources rather
   than stubbing code out.
4. Compile success is not enough: Harmony patch targets named by string, reflection, shader interfaces and
   content XML can break silently. Run each mod's checks (host-contract checks such as `inspect_host.cs`
   exist for this), then use the [game test harness](test-harness.md) for in-game smoke tests where possible.
5. Record each mod's review in its own bundle (`mods/<id>/docs/`, e.g. a `ksa-<build>-compatibility.md`
   concept): what changed, what was verified, what still needs in-game testing.
6. Commit per mod (`fix(<id>): support KSA <build>`) plus one `build(repo): pin KSA <build>` for the pin,
   so each mod's changelog says it supports the new build.

The harness pins the game version it writes into settings in its own config; update it in the same change.
