---
type: Touchpoint Map
title: magic-legs game touchpoints
description: Magic Legs is one XML row that sets the stock landing leg's CrashTolerance; its riskiest seam is the meaning of that number, which the game can change without any error.
tags: [ksa, upgrade, magic-legs, parts, content, physics]
resource: ../../../mods/magic-legs/
verified_build: 2026.12.16.6121
verified_how: [compile, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-12T04:20:00Z }
status: stable
---

# Summary

Magic Legs has no code and does not need StarMap. `assets/MagicLegs.xml` patches `CrashTolerance` onto the stock part
`CoreLandingA_Prefab_MediumLandingLegA` (65 MPa; the game derives 13.65 MPa when the attribute is absent). If the part's id
changes the mod goes inert and the game logs a content error. If the game changes how contact load is computed, nothing
errors: the legs become too strong or too weak. That is the riskiest seam, and only drop tests show it.

# Fast path

```sh
dotnet build mods/magic-legs/MagicLegs.slnx -c Release      # proves packaging only: no game code is compiled against

P=../ksa-game-assemblies_prev/current; N=../ksa-game-assemblies/current
for f in PartStructuralLimits PartContactLoad PartFailure PartTemplate ContentPrePass ModifyVerbs; do cmp -s $P/decomp/KSA/$f.cs $N/decomp/KSA/$f.cs || echo "changed $f"; done
diff $P/Content/Core/CoreLandingAGameData.xml $N/Content/Core/CoreLandingAGameData.xml
diff $P/Content/Core/CoreLandingAAssets.xml $N/Content/Core/CoreLandingAAssets.xml
rg -n 'CrashTolerance' $N/Content/Core                       # does the game now author it itself?
rg -n 'Part Id="CoreLanding' $N/Content/Core                 # new landing legs?

harness/ksa-agent --mod magic-legs launch --build
for s in smoke soft-landing hard-landing; do harness/ksa-agent --mod magic-legs run $s; done
```

# Touchpoints

## Vehicles, parts and content

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `assets/MagicLegs.xml` | part `CoreLandingA_Prefab_MediumLandingLegA` | content-id | `Content/Core/CoreLandingAAssets.xml`, `CoreLandingAGameData.xml` | silent-inert (content error in the game log, "has no earlier row with this tag and Id") | high |
| `assets/MagicLegs.xml` | `PartTemplate.CrashTolerance` (XML attribute, pascals, absent = derived) | xml-schema | `KSA/PartTemplate.cs`, `KSA/PartStructuralLimits.cs:ResolveCrashTolerance` | silent-inert | high |
| `assets/MagicLegs.xml` | contact load: `ReferenceContactSeconds` (0.01), `ContactDecaySeconds` (0.5), arming above 2 m/s, projected contact area | xml-schema | `KSA/PartStructuralLimits.cs`, `KSA/PartContactLoad.cs`, `KSA/PartFailure.cs` | silent: legs too strong or too weak | high |
| `assets/MagicLegs.xml` | `Modify="Patch"` row merge by tag and `Id` | xml-schema | `KSA/ContentPrePass.cs`, `KSA/ModifyVerbs.cs` | silent-inert | medium |
| `mod.toml` | `assets` list of a mod without a `[StarMap]` table | lifecycle | `KSA/ContentLoader.cs:ReadAssetFiles`, `KSA/ModLibrary.cs` | silent-inert | medium |
| `tests/game/scenarios/` | `Part.CrashTolerancePascals`, `PartTree._parts`, `PartContactLoadDebug.ShowDebugWindow` (read or set by path) | reflection-string | `KSA/Part.cs`, `KSA/PartTree.cs`, `KSA/PartContactLoadDebug.cs` | scenario fails | low |

# Watch signals

Changelog words: landing leg, crash tolerance, impact, contact load, structural, part failure, suspension, joints,
touchdown, Modify, content patch. If the game authors its own `CrashTolerance` for the leg, adds leg suspension or adds more legs,
ask the owner whether the mod should change or retire.

# In-game acceptance

* The four legs of the test lander resolve to 65 MPa: `smoke`.
* Touchdowns at 2 and 3 m/s and a braked landing keep every part: `soft-landing`.
* Hits at about 10 m/s still break legs: `hard-landing`.

If the load model moved, measure again as in the mod's `docs/tuning.md` before changing the value.

# Upgrade history

* **2026.12.16.6121** (from 6067): no change. None of the game files in the fast path moved, the leg is still the only one and has no
  `CrashTolerance` of its own. Built; all three scenarios pass in game.
* **2026.12.7.6067**: created on this build. Built; all three scenarios pass in game, and `soft-landing` fails on every
  landing with the legs at stock strength.
