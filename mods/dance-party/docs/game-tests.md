---
type: Game Tests
description: Reproduce the radial menu, loop and cancellation checks in an isolated game.
---

# Dance scenario

Use a fresh instance at 1× with the standard Rocket available. The scenario spawns a test capsule, uses a free crew member, removes the capsule after EVA, and removes the test kitten at the end. Use a disposable harness save.

```sh
harness/ksa-agent --mod dance-party launch --build --profile low
harness/ksa-agent --mod dance-party run dance
harness/ksa-agent --mod dance-party run audio
harness/ksa-agent --mod dance-party stop
```

| Command | Effect |
|---|---|
| `dance.eva` | Fill a free capsule seat from the roster and request native EVA. |
| `dance.state` | Report the controlled kitten, locomotion, wheel depth, selected clip, duration, phase, wraps, camera visibility, flash count, pack suppression, track state, plays and FMOD volume and pitch. |
| `dance.library` | Use `action=scan`, `library`, `picker`, `edit`, `close`, `stop`, `state` or `assign`. Assignment takes a scanned file, slot, optional folder child, label, paired flag, optional `loop` boolean for the paired dance and separate audio options. It writes instance settings. |
| `dance.input` | `action=toggle` and `escape` send press and release through Program.OnKey. `back` uses the center. `select` uses the hit test at the midpoint of a zero-based slot. `walk`, `up`, `release` and `rcs` with enabled true or false operate native control inputs. |

All 167 steps passed on KSA 2026.12.16.6121 with only the harness bridge and Dance Party loaded. The scenario checks the shortcut is inactive on a capsule, both toggle directions on EVA, wheel rendering, playback past a full cycle with the HUD hidden, Escape, grounded walking and RCS translation after drifting at 300 km. Compare the wheel and dance-start captures with UI enabled. The wheel must disappear when the dance starts while the rest of the HUD remains visible. The scenario checks the menu flag immediately and again after that capture. Inspect the windmill and floss captures for the two-hand lift and the subsequent split swing. The scenario also selects You can't C me on the third button, checks its 7.224-second duration and loop, then replays it for walking and RCS cancellation. Inspect face-sweep and open-palm. The helmet should angle toward the hand with the kitten's face visible. A view of the helmet underside points to a facial processor overwriting the head track. Check the dab capture for the head tuck and diagonal reach. The heel, elbows and griddy captures show the skipping step, the elbow flare and the single close pair of paw signs at the lower visor. Griddy returns from the visor directly into the opening backswing over a 228-frame cycle at 60 fps. The test checks two wraps. Both clips must wrap and restore pack visibility on Escape. Select Neat on button six with simulation paused. The scenario steps to the raised camera and shutter press, then resumes simulation. Compare neat, neat-flash and neat-stopped for grip, light spill and camera removal. Expect two flashes across two cycles and the pack back on Escape. Exact poses vary with capture latency.

On this build, setting an orbit can leave the locomotion mode at Grounded until the first control input. Check the altitude before thrust and Mmu mode after thrust. Slot selection uses the same code as a click but does not move the desktop pointer. Check pointer hover, edge clamping and navigation manually when changing the overlay.

# Audio scenario

The harness copies a half-second silent WAV into `<instance>/.mods/dance-party/audio/`. Check that the settings file appears beside that directory and no top-level `dance-party` folder is created. Run on a disposable instance with the default Music folder and empty last slot. The scenario updates the first four music slots and root slots three through six. Inspect the screenshots of the library, editor, eight-slot wheel and paired settings. Reopen settings after restarting to verify the selections persist.

All 170 steps passed on KSA 2026.12.16.6121. The test reads native channel gain and pitch, checks a single extra play, a wait between plays, indefinite looping, zero speed and the initial wait on audio-only and paired buttons. In the paired capture, check that Loop is unchecked while audio Repeat is set to Loop. The dance starts before the track, which repeats with a separate delay. After one dance cycle the pack must reappear and audio must stop. Replaying the button checks cancellation by walking and by pressing Escape during the initial wait. Dab, Griddy and Neat each play once with looping audio. After each clip, check that the dance and track have stopped and the pack is visible. The silent fixture verifies playback state and timing. Use a local audible track for listening checks.
