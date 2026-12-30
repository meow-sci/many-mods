---
okf_version: "0.2"
---

Blasto adds persistent rocket-exhaust blast marks and landing dust to KSA terrain; repository-wide docs (build, releases, commits, harness) are in [../../../docs/](../../../docs/index.md). Every place Blasto meets the game, and how to re-check it on a new KSA build, is in its touchpoint map [../../../docs/upgrade-ksa/mods/blasto.md](../../../docs/upgrade-ksa/mods/blasto.md).

# Blasto knowledge bundle

## Orientation

* [Blasto overview](overview.md) - What Blasto does, its project and tool map, payload, checks and harness hooks; read this first.

## Design

* [Native integration contract](INTEGRATION.md) - Every KSA hook Blasto installs, the private terrain pipeline and descriptor contract, soil relief, observation sources and state/particle ownership.

## Compatibility

* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - What changed in KSA from 5949 to 6067 that affects Blasto (terrain shadow pre-pass pipelines, moved terrain sampling, 14 viewports), how it was fixed, what was verified offline and in game, and what is still untested.
* [KSA 2026.11.25.5949 compatibility review](ksa-5949-compatibility.md) - What changed in KSA since 5638 that affects Blasto, how it was fixed, what was verified and what needs in-game testing.

## Validation

* [Validation](VALIDATION.md) - Automated results per KSA build and the in-game acceptance checklist.
* [Testing Blasto in the game](game-tests.md) - How Blasto is tested in the running game through the repository harness - its layer and reflection-probe profile, its blasto.* bridge commands, its nine scenarios and what each proves, and what is still checked by eye or not scripted.

## Research

* [Implementation plan and research](IMPLEMENTATION_PLAN.md) - Original source-backed research behind Blasto and its longer-term fidelity work (tiles, weathering, excavation).
