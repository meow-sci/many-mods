---
okf_version: "0.2"
---

# Wobbly Windows

Spring-driven wobble for floating KSA ImGui windows. Repository-wide knowledge (build layer, releases, commits)
is in the root bundle, [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [Overview](overview.md) - What the mod does, its console-style settings window, its projects, payload and how to check it.

## Testing

* [Testing Wobbly Windows in the game](game-tests.md) - The wobble.* bridge commands, what the smoke, settings-window, drag, controls, identity, menu, themed-windows, collapse and typing scenarios check (all nine passing in game on KSA 2026.12.16.6121 with the console-style settings window), and what a screenshot cannot show.

## Design and compatibility

* [Implementation research](implementation-research.md) - Feasibility research, architecture, motion model and the running log of KSA compatibility reviews.
* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - Source audit of Wobbly Windows against KSA 2026.12.7.6067 (from 2026.11.25.5949) - no code fix needed, reference build moved, offline checks passed, all eight harness scenarios pass in game on Windows.

The game touchpoints and upgrade checklist are in the repository's KSA upgrade corpus:
[../../../docs/upgrade-ksa/mods/wobbly-windows.md](../../../docs/upgrade-ksa/mods/wobbly-windows.md).

## Releases

* [Release maintenance](releases.md) - How Wobbly Windows releases from many-mods, its current compatibility target and local verification commands.
