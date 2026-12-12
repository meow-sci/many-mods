---
type: Guideline
title: "unscience maintenance rules"
description: "The full unscience engineering rules: discovery docs, game integration scope, scene-save obligations, HotkeyGuard and code conventions."
tags: [unscience, rules, saves, scope, agents]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

Moved here from the pre-monorepo `AGENTS.md`/`CLAUDE.md` (paths updated for many-mods). The short version is in
[../AGENTS.md](../AGENTS.md).

# repository maintenance

- `docs/REPOSITORY_INDEX.md` - MUST be maintained with high level information about every csharp project and what it does to act as a discovery guide for ai coding agents
- a README.md file MUST be maintained in each csharp project folder with more detailed information about the mod, its features, and how to use it. Always refer to these README.md files for in-depth understanding of each mod's capabilities and implementation details.
- MUST when creating or modifying mods and mod.lib libraries, ensure that `docs/REPOSITORY_INDEX.md` is updated and the repositories README.md is updated accordingly

# game integration scope (docs/scope/)

`docs/scope/` is the authoritative map of how every unscience feature integrates with the KSA game (Harmony patches, reflection, game types, shaders, assets), used to detect game-update breakage. The rules below are the full set.

- MUST update the relevant `docs/scope/` file in the SAME change whenever you add/remove/modify any game integration point (Harmony patch, reflection lookup, game type/member reference, render-pass/shader/byte-offset dependency, game asset, or StarMap/ISubmod surface)
- MUST add new mods/features to the correct `docs/scope/` area file, the master index `docs/scope/game-integration-surface.md`, and the ToC + status summary in `docs/scope/FULL_SCOPE.md`
- MUST start from `docs/scope/FULL_SCOPE.md` before changing anything that touches the game, and follow its game-update workflow when a new KSA build lands
- MUST keep `docs/scope/FULL_SCOPE.md` concise (entrypoint/ToC + high-level status); push depth into the adjacent area files
- MUST keep the condensed game touchpoint map [`docs/upgrade-ksa/mods/unscience.md`](../../../docs/upgrade-ksa/mods/unscience.md) (repository root) in step with `docs/scope/` in the same change; a KSA upgrade follows it and the root `docs/upgrade-ksa/procedure.md`, and records a `docs/ksa-<build>-compatibility.md` review

# scene save/restore maintenance (required for every feature)

Unscience game saves MUST account for every feature's state. A feature is not complete until
its save/restore behavior is implemented or its genuinely transient/native/global state is
explicitly accounted for. "Runtime state" does not mean "session-only."

- MUST review `docs/scope/saves.md`, `docs/plans/saves-acceptance.md`, and the relevant existing `*.Saves.cs` / `*.Persistence.cs` adapter whenever implementing, modifying, or removing a feature.
- MUST persist durable user-configured scene state by default, including per-vehicle registrations, toggles, relationships, owned objects, baselines, and reusable playback settings, through the existing `ISaveParticipantSource` / `ISaveParticipant` lifecycle and native-save `unscience.json` sidecar. Do not silently omit it or classify it as transient merely because it lives in memory.
- MUST explicitly distinguish sidecar-owned state from state already saved by KSA, global libraries/presets, and transient UI/solver state. Document intentional exclusions and their reason; honor explicit user requests for session-only behavior.
- MUST implement detached capture, validation, old-world cleanup/reset, and replay after native reconstruction at the existing safe lifecycle boundary. Clear stale references and pending work on vanilla saves, new scenes, repeated loads, and unload; restore through the feature's normal ownership APIs without duplicating objects or compounding transforms.
- MUST use the shared stable vehicle/part identity resolvers. Never serialize live game objects, raw pointers, GPU handles, or reflection caches; never substitute the controlled vehicle or a similar/name-ambiguous target. Report missing targets and dependencies through the save diagnostics.
- MUST preserve existing save IDs, versions, and payload compatibility. Add a separate record or an explicit migration when changing a payload; handle absent legacy records and unsupported/malformed data without silently losing earlier state.
- MUST add or update meaningful persistence checks when saved behavior changes: round-trip through the real adapter, reset/rebind, repeated or cross-scene load, legacy/missing records, and invalid or unresolved targets as applicable. Run the relevant checks and full `dotnet build`; distinguish managed validation from native in-game acceptance.
- MUST update the feature/project README, mod README and `docs/REPOSITORY_INDEX.md`, `docs/plans/saves-acceptance.md`, and relevant `docs/scope/` documents in the same change.

# existing funcionality discovery

Use `docs/REPOSITORY_INDEX.md` as an initial place to discover existing mods and their functionality

Each csharp project folder contains a `README.md` with more detailed information about the mod, its features, and how to use it. Always refer to these README files for in-depth understanding of each mod's capabilities and implementation details.

# glossary

- `KSA` - Kitten Space Agency (a game)
- `mod` - modification (a user-created add-on for a game)

# technology

- KSA game mods are written in C# 13 on .NET 10
- KSA game mods use ImGui for user interface
- KSA ImGui bindings are provided by a custom ImGui wrapper via Brutal.ImGuiApi.ImGui
- KSA game mods can optionally use HarmonyLib for runtime method patching
- KSA game mods use StarMap library to load into the game lifecycle with C# attributes

# code conventions

- use `Console.WriteLine` for logging

# hotkey guard (required for every mod)

Every top-level mod project MUST apply `HotkeyGuard` from `MeowSci.KsaAbstractions` in its `Patcher.cs`. This blocks game hotkeys while the player is typing in any ImGui text input.

- MUST add `using MeowSci.KsaAbstractions;` to `Patcher.cs`
- MUST call `HotkeyGuard.Patch(_harmony)` inside `Patch()` after the harmony instance is created
- MUST call `HotkeyGuard.Unpatch(_harmony)` inside `Unload()` before nulling the harmony instance (or inside the existing null-check block)
- The adapter's `.csproj` must reference `ksa-abstractions.lib` (where `HotkeyGuard` is compiled in from the repository's `shared/KsaAbstractions/`) directly or through its `.lib` project
- See `fixme-mod-name/Patcher.cs` for a canonical example of a minimal mod applying this pattern

# decompiled sources

KSA game decompiled sources for reference are in `../ksa-game-assemblies/current/decomp` beside the many-mods checkout. These sources are decompiled from the game assemblies and may not be perfectly accurate, but they can be useful for understanding the game's internal workings and for mod development.

DO NOT attempt to load them all blindy, many are quite large.  Make strategic reads into the code base as needed to answer questions, or ask me to tell you which files are relevant for a particular task.

# mod dev instructions

- MUST compile with `dotnet build mods/unscience/Unscience.slnx -c Release` (from the repository root)
- MUST pass compilation before a task is complete
- MUST prefer good code hygiene and readability over cleverness
- MUST write code that is maintainable
- MUST attempt to keep files relatively small (target 300 lines max, but this is a soft limit and can be exceeded if it makes sense for the code).  prefer splitting code into multiple files if it helps keep file sizes down AND if it improves readability and maintainability
