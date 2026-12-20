---
type: Policy
title: Agent maintenance duties
description: What every change to many-mods must keep true so the next agent or person can work from the repository alone.
tags: [agents, docs, maintenance]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:00:00Z }
status: stable
---

# Duties

1. **Docs move with code.** A change that alters behaviour, layout, commands, paths or conventions updates the
   affected concept in the same commit: root `docs/` for repository-wide facts, `mods/<id>/docs/` for one
   mod's facts, the mod's `AGENTS.md` for mod-specific working rules. Never leave a doc describing the old way.
2. **Instructions stay true.** When you find an instruction in `AGENTS.md` or a bundle that is wrong, stale
   or missing something you had to discover the hard way, fix it in the same change. Prefer adding a short,
   general rule over a story about one incident.
3. **Right bundle, right level.** Repository-wide knowledge never goes into a mod bundle and mod nuances never
   go into the root bundle. If two mods need the same knowledge, it is repository-wide.
4. **Progressive disclosure.** `AGENTS.md` stays short: principles and pointers. Detail goes into one concept
   per topic, reachable from a bundle `index.md` that lists every concept with its description.
5. **Keep bundles conformant.** Every concept has YAML frontmatter with `type`, a one-sentence
   `description` and, when written or substantially revised by an agent, `generated: { by, at }`. Add the
   concept to its `index.md`; add a dated line to that bundle's `log.md` for structural changes (new,
   moved, deprecated or removed concepts). Mark outdated concepts `status: deprecated` before deleting them.
6. **Commit conventionally.** Follow [Commits and changelogs](commits-and-changelogs.md); the changelog players
   read is built from your commit subjects.
7. **Keep the KSA upgrade corpus current.** A change that adds, changes or removes a game touchpoint
   (Harmony patch, reflection, typed call into a new subsystem, shader, render pass or format, content id,
   lifecycle hook) updates its row in `docs/upgrade-ksa/mods/<id>.md` in the same commit; see
   [Keeping the upgrade corpus current](upgrade-ksa/maintenance.md).
8. **Verify before claiming.** Build what you touched in Release, run its checks, and say plainly what was
   not verified (in-game behaviour, other platforms).
9. **Keep in-game verification scripted.** Every mod has `<prefix>.*` bridge commands and scenarios in
   `mods/<id>/tests/game/scenarios/` ([adopting the harness](../harness/docs/adopting.md)). A new or changed
   player-facing feature adds or extends the scenario that proves it, in the same change, and the mod's
   `docs/game-tests.md` lists it; an in-game check done by hand that could be scripted is a missing scenario.
10. **Keep the listings current.** A change to what a mod does, its name, tags, loader or media updates its entry in
    `mod-listings/mods.json` and runs the generator in the same change; what else triggers it is in
    [Mod listings](mod-listings.md#keeping-it-current).

# Where to write what

| Knowledge | Home |
|---|---|
| Repository layout, build layer, CI, releases, commits, KSA upgrade procedure | `docs/` (this bundle) |
| Where a mod or shared module touches the game, and each KSA build's upgrade record | `docs/upgrade-ksa/` |
| A mod's design, research, compatibility reviews, validation | `mods/<id>/docs/` |
| Open faults, postponed work, anything claimed but not proven | the mod's `docs/known-issues.md` (unscience: `docs/ISSUES.md`), type `Known Issues`, listed near the top of its index. Each entry: what one sees, how to bring it about, what is known and was tried, the files, the next step. The commit that fixes it deletes the entry. Example: [ooo-launch-complex](../mods/ooo-launch-complex/docs/known-issues.md) |
| A shared module's purpose and rules | `shared/<Module>/README.md`, linked from [Shared code](shared-code.md) |
| What Borea and the forum say about a mod | `mod-listings/mods.json`; the process is in [Mod listings](mod-listings.md) |
| Harness usage and extension points | `harness/docs/`, linked from [Game test harness](test-harness.md) |
| Hard rules an agent must not miss | `AGENTS.md` (root or mod), one line each, pointing to the concept |
