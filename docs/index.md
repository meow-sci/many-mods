---
okf_version: "0.2"
---

# Maintaining many-mods

Repository-wide knowledge: how the repository is laid out, built, released and kept healthy. Mod-specific
knowledge lives in each mod's own bundle, `mods/<mod-id>/docs/index.md`; nothing here describes one mod's
internals. Start with the concept for the task at hand; each one links onward.

## Orientation

* [Repository layout](repository-layout.md) - What lives where, which folders are shared, and what each top-level mod folder must contain.
* [Agent maintenance duties](agent-maintenance.md) - What every change must keep true: instructions, docs and bundles updated in the same change.
* [Out of Options brand family](ooo-branding.md) - Company and subsidiary identities, package IDs, in-game names and XML prefixes.
* [Shared branding originals](../branding/README.md) - Approved Meow Sci brand artwork, including the One Way Works Spaceport identity and the Catman manufacturer marks.

## Building

* [Build system](build-system.md) - The root MSBuild layer: KSA reference resolution, host references, central package versions, solutions.
* [Distribution contract](distribution-contract.md) - How a Release build alone produces each mod's installable folder and ZIP.
* [Dance Party](../mods/dance-party/docs/index.md) - Standalone player for EVA Actions.
* [Blender EVA Actions](../tools/kitten-eva/README.md) - Load a supplied rig, author clips, export named joint tracks and run the robot round trip.
* [Shared Blender part authoring](part-modeling.md) - Reusable model libraries, linked part assemblies, native XML, deterministic KSA asset export and showcase renders.
* [Shared code](shared-code.md) - StarMap load contexts, private DLLs, source modules and exported contracts.

## Changing the repository

* [Adding a mod](adding-a-mod.md) - Checklist for a new top-level mod or a submod lifted out of another mod.
* [KSA upgrade corpus](upgrade-ksa/index.md) - How to move every mod to a new KSA build, and per mod every place it touches the game and where to look when the game changes; kept current by every change.
* [KSA game upgrades (moved)](ksa-upgrades.md) - Superseded by the KSA upgrade corpus in docs/upgrade-ksa; kept one release as a redirect.
* [Game test harness](test-harness.md) - Where the shared ksa-agent in-game test harness lives, how a mod adopts it, and the scripted coverage (bridge commands, scenarios) every mod keeps; details live in harness/docs.
* [OBS capture with game audio](obs-capture.md) - Capture a single KSA window with its own audio, verify the recording and return OBS to its previous state.

## Shipping

* [Commits and changelogs](commits-and-changelogs.md) - Conventional Commit rules and how per-mod changelogs and release notes are generated from them.
* [Releases](releases.md) - Tag scheme, channels, retention and the release pipeline.
* [Mod listings](mod-listings.md) - How mod-listings/ turns one data file, each mod's media and its newest stable release into the Borea listing, the forum post and the links to submit them.
* [CI workflows](ci-workflows.md) - One workflow per mod, path filters, the reusable release workflow and repository-wide checks.
