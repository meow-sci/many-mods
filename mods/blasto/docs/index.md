---
okf_version: "0.2"
---

Blasto adds persistent rocket-exhaust blast marks and landing dust to KSA terrain; repository-wide docs (build, releases, commits, harness) are in [../../../docs/](../../../docs/index.md).

# Blasto knowledge bundle

## Orientation

* [Blasto overview](overview.md) - What Blasto does, its project and tool map, payload, checks and harness hooks; read this first.

## Design

* [Native integration contract](INTEGRATION.md) - Every KSA hook Blasto installs, the private terrain pipeline and descriptor contract, and state/particle ownership.

## Compatibility

* [KSA 2026.11.25.5949 compatibility review](ksa-5949-compatibility.md) - What changed in KSA since 5638 that affects Blasto, how it was fixed, what was verified and what needs in-game testing.

## Validation

* [Validation](VALIDATION.md) - Automated results per KSA build and the in-game acceptance checklist.

## Research

* [Implementation plan and research](IMPLEMENTATION_PLAN.md) - Original source-backed research behind Blasto and its longer-term fidelity work (tiles, weathering, excavation).
