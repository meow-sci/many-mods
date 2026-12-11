---
type: Policy
title: Keeping the upgrade corpus current
description: Which changes must update which file in docs/upgrade-ksa, so every KSA upgrade starts from an accurate map of what each mod touches in the game.
tags: [ksa, upgrade, maintenance, agents, docs]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T13:30:00Z }
status: stable
---

# Why

KSA ships a new build about every two weeks and changes renderer, parts, celestials and UI internals
freely. An upgrade is only fast when the touchpoint maps say exactly where each mod meets the game. A map
that is one feature behind sends the next upgrade looking in the wrong place, so the corpus is maintained
by every change, not only by upgrades.

# What each change must update, in the same commit

| The change | Update |
|---|---|
| Adds, removes or changes a Harmony patch, reflection lookup, field injector or transpiler | that row in `mods/<id>.md` (or `mods/shared.md`) |
| Adds or changes a typed call into a game subsystem not yet listed for the mod | a new row, and the subsystem's line in [game subsystems](game-subsystems.md) if the mod is new there |
| Adds or changes GLSL that includes game shaders, mirrors a game UBO/struct, or edits game shader text | `shader-include` / `shader-anchor` / `struct-layout` rows |
| Creates a pipeline, render target, descriptor set or records into a game pass | `pipeline-format` / `descriptor-layout` rows, naming the pass and formats |
| Looks up or patches game content ids or XML schema | `content-id` / `xml-schema` rows |
| Hooks load, save, system swap, unload or frame lifecycle | `lifecycle` rows |
| Adds a harness scenario or host-contract check | the map's **Fast path** and **In-game acceptance** |
| Removes a feature | delete its rows; nothing stale may remain |
| A KSA upgrade | everything in [procedure](procedure.md) step 7: a `builds/<build>.md` record, every touched map's rows, `verified_build` and history, [game subsystems](game-subsystems.md), [index](index.md), [log](log.md) |
| A new top-level mod or `shared/` module | a new map from the [format](touchpoint-map-format.md), listed in [index](index.md) and [game subsystems](game-subsystems.md) |
| Learning something about the game the next upgrade would have to rediscover | [procedure](procedure.md) "Lessons" or the subsystem's watch notes |

A change that touches none of the game (pure UI layout, math, tooling) needs no corpus edit.

# How to check

* `rg -n "HarmonyPatch|AccessTools|Traverse|GetField\(|GetMethod\(" mods/<id>` and compare against the map's
  rows when unsure whether a map is complete.
* `verified_build` older than the pin in `build/ksa-game-assemblies.env` means the map was not re-checked on the
  last upgrade: treat its rows as unverified.
* Reviewers reject a diff that changes a touchpoint without its row.
