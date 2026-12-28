---
type: Game Tests
description: Reproduce the radial menu, loop and cancellation checks in an isolated game.
---

# Dance scenario

Use a fresh instance at 1× with the standard Rocket available. The scenario spawns a test capsule, uses a free crew member, removes the capsule after EVA, and removes the test kitten at the end. Use a disposable harness save.

```sh
harness/ksa-agent --mod dance-party launch --build --profile low
harness/ksa-agent --mod dance-party run dance
harness/ksa-agent --mod dance-party stop
```

| Command | Effect |
|---|---|
| `dance.eva` | Fill a free capsule seat from the roster and request native EVA. |
| `dance.state` | Report the controlled kitten, locomotion, manual flags, wheel frames, selected clip, phase, wraps and pack suppression. |
| `dance.input` | `action=toggle` and `escape` send press and release through Program.OnKey. `select` uses the hit test at the midpoint of a zero-based slot. `walk`, `up`, `release` and `rcs` with enabled true or false operate native control inputs. |

All 85 steps passed on KSA 2026.12.16.6121 with only the harness bridge and Dance Party loaded. The scenario checks the shortcut is inactive on a capsule, both toggle directions on EVA, wheel rendering, playback past a full cycle with the HUD hidden, Escape, grounded walking and RCS translation after drifting at 300 km. Compare the wheel and dance-start captures with UI enabled. The wheel must disappear when the dance starts while the rest of the HUD remains visible. The scenario checks the menu flag immediately and again after that capture.

On this build, setting an orbit can leave the locomotion mode at Grounded until the first control input. Check the altitude before thrust and Mmu mode after thrust. Slot selection uses the same code as a click but does not move the desktop pointer. Check pointer hover, edge clamping and paging manually when changing the overlay.
