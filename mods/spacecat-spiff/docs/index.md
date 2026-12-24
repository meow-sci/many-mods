---
okf_version: "0.2"
---

# Spacecat Spiff

Spacecat Spiff turns an EVA kitten into a small rocket (hidden tank, foot rockets, vessel physics). Repository-wide
knowledge (build layer, releases, commits, harness) is in [../../../docs/index.md](../../../docs/index.md); agent
rules for this mod are in [../AGENTS.md](../AGENTS.md).

## Orientation

* [Spacecat Spiff overview](overview.md) - What the mod does, its source map, how it starts under StarMap, the patch groups and the frame hook, and how to build and check it.

## Design

* [Window and player flow](design-ux.md) - The console-style window, the three buttons and when each is enabled, the hints and tooltips, what each action does step by step, the stability assist and the Thug Life toggle.
* [Parts, nodes and tuning](parts-and-tuning.md) - The four kitten nodes, the foot rocket and tummy tank made from stock meshes, the TWR and burn-time table per body, why the kitten flies stably and which knobs change it.
* [Saves](saves.md) - What is saved where (anchor records, the mode attribute) and what happens without the mod.

## Validation and upgrades

* [Known issues](known-issues.md) - Faults left open, how to see each, what is known and the next step.
* [Testing Spacecat Spiff in the game](game-tests.md) - The harness layer, the spiff.* bridge commands and what each scenario proves, the game-free test projects, and what is not scriptable.
* [KSA 2026.12.16.6121 notes](ksa-6121.md) - The one game change that touched the mod (the gauge visibility method's new name and AND/OR match), the checked reverse patch of `Vehicle.OnKey`, and what was verified on 6121.
* [KSA 2026.12.7.6067 notes](ksa-6067.md) - The KSA changes (5707 to 6067) the code accounts for, and what was verified on 6067.
* The game touchpoint map and upgrade checklist: [docs/upgrade-ksa/mods/spacecat-spiff.md](../../../docs/upgrade-ksa/mods/spacecat-spiff.md) (repository corpus).
