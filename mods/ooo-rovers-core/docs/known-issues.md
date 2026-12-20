---
type: Known Issues
title: OutOfOptions known issues
description: Where the rover faults, red checks, unproven behavior and postponed work are recorded.
tags: [issues, ooo-rovers-core]
status: stable
---

# Open points

Maintain the [rover issue list](rovers/known-issues.md), including R4 (`crew`), R13 (`moon7`), R14 (`stand`) and R18 (`saves`). Each entry
records what is observed, a reproduction, relevant files and next steps. Delete an entry only when the fault is fixed and
update its [feature row](features/rovers.md). The split does not change existing acceptance limits.

# Game limitations (KSA 2026.12.7.6067)

With Terrain Tessellation on, the visible ground and physical ground differ on slopes. KSA's developers confirmed this
on 2026-12-16. See [integration](rovers/integration.md) for measured offsets and how to identify this condition.
The game can stop in `SequencePerformanceList.Compute` when the editor opens on a just-spawned craft. Restart the run.
