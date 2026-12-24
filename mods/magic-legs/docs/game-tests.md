---
type: Validation Guide
title: Testing Magic Legs in the game
description: The harness layer, the test lander and what each scenario checks (patch applied, soft landings, hard landings).
tags: [testing, harness, scenarios, ksa-agent, validation, magic-legs]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-12T04:20:00Z }
status: stable
---

# Harness layer

`mods/magic-legs/ksa-agent.json` builds `MagicLegs.slnx`, deploys `artifacts/stage/magic-legs` and installs
`tests/game/vehicles/leg-lander`: a 15.7 t lander of stock parts with full tanks (13.1 t of propellant) and four medium legs, already deployed, 31 parts.

```sh
harness/ksa-agent --mod magic-legs launch --build
for s in smoke soft-landing hard-landing; do harness/ksa-agent --mod magic-legs run $s; done
harness/ksa-agent --mod magic-legs stop
```

(On Windows: `cmd /c "harness\ksa-agent.cmd --mod magic-legs ..."`.)

The mod has no code, so it has no bridge commands; the scenarios use the bridge's own.

# Scenarios

| Scenario | Proves | Time |
| --- | --- | --- |
| `smoke` | The shared smoke checks, then that each of the lander's four legs is the stock part and resolves to 65,000,000 Pa in the game. | 1 s |
| `soft-landing` | With breakage on, drops at 2 and 3 m/s at three Luna sites, and one landing braked by the engine, keep all 31 parts and end standing still. | 31 s |
| `hard-landing` | The legs can still break: after two hits at about 10 m/s a lander has lost parts, at each of three sites. Two hits, because about one in twelve leaves every part on by chance. | 34 s |

Landings are not repeatable to the last digit, so a single failure of `hard-landing` deserves a second run before a
diagnosis.

# Not scripted

* Other masses, sideways or tilted touchdowns at 65 MPa, and bodies other than Luna ([tuning](tuning.md) has the mass
  runs done by hand).
* The game without StarMap, below. The harness always starts the game through StarMap, because its bridge is a StarMap mod.

# Without StarMap

The mod needs only the game. To check that, start `KSA.exe` itself on a throwaway user folder: the game finds its
Documents folder through `USERPROFILE`, so pointing that variable elsewhere for the one process keeps the player's
saves out of it (Windows).

1. Make `<temp>/Documents/My Games/Kitten Space Agency/` with the release ZIP unpacked into `mods/` and a
   `manifest.toml` that enables `Core`, then `magic-legs`. For a mod the manifest does not
   list, the game stops at a "MOD FOUND" popup and leaves it disabled until someone chooses Enable.
2. Start the game with `USERPROFILE=<temp>` and its install folder as the working directory.
3. The game log must say `found mod 'magic-legs'` and no content error.
4. Control: put a wrong part id in the installed `MagicLegs.xml`. The log must then say
   `missing target: Modify="Patch" has no earlier row`.

Passed on 6067, 2026-12-11, both the real file and the control. Landings were not flown this way.

# Last live run

KSA 2026.12.16.6121, 2026-12-24, Windows: `smoke`, `soft-landing` and `hard-landing` passed on the first run. No change to the mod.

KSA 2026.12.7.6067, 2026-12-11, Windows, `low` profile: `smoke` and `soft-landing` passed 3 of 3, `hard-landing` 4 of 4.
With the legs set back to stock strength, `soft-landing` failed on all 7 landings, as it should.
