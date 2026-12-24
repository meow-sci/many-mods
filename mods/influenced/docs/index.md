---
okf_version: "0.2"
---

# Influenced

Influenced puts brand logos (player PNGs) on vessels, by hand with a live preview or automatically at launch;
repository-wide knowledge (build layer, releases, commits, harness) is in [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [Influenced overview](overview.md) - What Influenced does, its project map, data files, how it hooks the game (decal pass, frame, keys, mouse, launch, vehicle editor) and how to build and check it.

## Design

* [Branding in the vehicle editor](vehicle-editor.md) - Branding a craft in the vehicle editor so every launch of it, from the editor or from a saved vehicle, wears the same logos; the game seams, three options, the recommendation, and step 1 as built (target, editor pass, save sidecar, both launch paths).

## Validation

* [Testing Influenced in the game](game-tests.md) - The harness layer, bridge commands, test logos and vehicles, and what each scenario checks (branding, window, dialogs, lighting, sun glare, profiler, vehicle editor, saves, coverage, GIFs, reordering).

## Known issues

* [Known issues](known-issues.md) - Faults left open, how to see each, what is known and the next step.

## Game upgrades

Where Influenced meets the game, and where to look when KSA changes: [the Influenced touchpoint map](../../../docs/upgrade-ksa/mods/influenced.md) (and the ProjectedDecals rows of [the shared map](../../../docs/upgrade-ksa/mods/shared.md)).

* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - What changed in KSA from 5949 to 6067 that affects Influenced (the pre-pass became a g-buffer pass, deferred part lighting, D32S8 depth), the fix in the shared decal pass, and what was verified offline and in the game.
