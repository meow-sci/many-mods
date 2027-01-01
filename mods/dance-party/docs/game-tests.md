---
type: Game Tests
description: Reproduce the radial menu, loop and cancellation checks in an isolated game.
---

# Dance scenario

Use a fresh instance at 1× with the standard Rocket available. The scenario spawns a test capsule, uses a free crew member, removes the capsule after EVA, and removes the test kitten at the end. Use a disposable harness save.

```sh
harness/ksa-agent --mod dance-party launch --build --profile low
harness/ksa-agent --mod dance-party run defaults
harness/ksa-agent --mod dance-party run dance
harness/ksa-agent --mod dance-party run pack
harness/ksa-agent --mod dance-party run moon
harness/ksa-agent --mod dance-party run group
harness/ksa-agent --mod dance-party run hud
harness/ksa-agent --mod dance-party run audio
harness/ksa-agent --mod dance-party stop
```

| Command | Effect |
|---|---|
| `dance.eva` | Fill a free capsule seat from the roster and request native EVA. |
| `dance.state` | Report the controlled kitten, locomotion, HUD visibility, wheel depth, selected clip, duration, phase, wraps, camera visibility, flash count, pack stage and detachment, total dancers and tracks, the selected kitten's FMOD distance in metres, track state, plays and FMOD volume and pitch. |
| `dance.library` | Use `action=scan`, `library`, `picker`, `edit`, `close`, `stop`, `state` or `assign`. Assignment takes a scanned file, slot, optional folder child, label, paired flag, optional `loop` boolean for the paired dance and separate audio options. It writes instance settings. |
| `dance.input` | `action=toggle`, `hud` (F2) and `escape` send press and release through Program.OnKey. `back` uses the center. `select` uses the hit test at the midpoint of a zero-based slot. `walk`, `up`, `release` and `rcs` with enabled true or false operate native control inputs. |

All 173 steps passed on KSA 2026.12.16.6121 with only the harness bridge and Dance Party loaded. The scenario checks the shortcut is inactive on a capsule, both toggle directions on EVA, wheel rendering, playback past a full cycle with the HUD hidden, Escape, grounded walking and RCS translation after drifting at 300 km. Compare the wheel and dance-start captures with UI enabled. The wheel must disappear when the dance starts while the rest of the HUD remains visible. The scenario checks the menu flag immediately and again after that capture. Inspect the windmill and floss captures for the two-hand lift and the subsequent split swing. The scenario also selects You can't C me on the third button, checks its 7.224-second duration and loop, then replays it for walking and RCS cancellation. Inspect face-sweep, sweep-out and sweep-return for the back of the right glove facing outward through both waves. The paw pads should face the visor. Check open-palm between the waves. The helmet should angle toward the hand with the kitten's face visible. A view of the helmet underside points to a facial processor overwriting the head track. Check the dab capture for the head tuck and diagonal reach. The heel, elbows and griddy captures show the skipping step, the elbow flare and the single close pair of paw signs at the lower visor. Griddy returns from the visor directly into the opening backswing over a 228-frame cycle at 60 fps. The test checks two wraps. Both clips must wrap and start the pack return on Escape. Select Neat on button six with simulation paused. The scenario steps to the raised camera and shutter press, then resumes simulation. Compare neat, neat-flash and neat-stopped for grip, light spill and camera removal. Expect two flashes across two cycles and the pack back on Escape. Exact poses vary with capture latency.

On this build, setting an orbit can leave the locomotion mode at Grounded until the first control input. Check the altitude before thrust and Mmu mode after thrust. Slot selection uses the same code as a click but does not move the desktop pointer. Check pointer hover, edge clamping and navigation manually when changing the overlay.

# Group scenario

All 131 steps passed on KSA 2026.12.16.6121. Run the group scenario after dance and before audio. It assigns tracks to buttons 4 and 6. Two crew members leave the same capsule. The test holds the kittens about 1.2 metres apart above the launch site. Inspect the pair screenshot for Neat and Dab running together. Switching to the capsule while the first kitten dances keeps both its animation clock and its repeating stream running. Editing its volume from 70% to 25% affects the next start only.

The test reads the actual FMOD channel mode and 3D attributes. Moving the camera from 3 to 15 metres away should change the reported source distance. Escape schedules a 150 ms channel fade. The test checks that the fading channel is released while the second kitten keeps dancing at 125% volume. Walking stops the second one. The scenario also checks a delayed track paired with a single play while controlling Rocket, then removes a dancing kitten and checks that no dance or stream remains. The silent WAV tests positioning and channel lifetime. For a listening check, assign two distinct sounds and move the camera past both kittens.

# Pack scenario

All 46 steps passed on KSA 2026.12.16.6121. Run `pack` on a fresh wheel. Inspect the side views of release, landing and return. The test starts Dab, checks that the pack stays down across a loop, switches directly to Neat, then checks the return on Escape. Repeat with RCS translation and an unchecked Loop in the dance and audio scenarios.

# Moon Shot scenario

Use the low profile at 960 by 540. Use simulation time to line up captures while the game loads terrain. Run `moon` once in a fresh game process with the default ten wedges. The test places a grounded kitten on Luna and Mars in turn. Inspect the ball drop, resting pose, swing and strike. The test checks the shot count before and after contact, local release speed and debris separation after Escape. The release counter is cumulative for the game process. Debris can remain in this disposable save.

# Default audio scenario

All 185 steps passed on KSA 2026.12.16.6121. Run `defaults` in a fresh instance before any scenario that assigns files. No import is required. The scenario selects all nine dances, checks each shipped file key and playing 3D channel, verifies that Neat repeats, and checks that Dab has no audio. Button 8 starts Moonwalk with no audio. Midway through the 2.4-second clip, check for an attached pack and ground speed near 0.247 m/s. At eight seconds, the fourth pass should be active with three wraps and the pack still attached. The kitten should stop automatically at 9.6 seconds. Check from the side that the kitten moves backward and that each glove swings behind the hips outside the pack controls. Button 9 starts Running Man in place with no audio. Check that both hands rise as the boots land apart, the pack stays down across the loop and Escape brings it back. Button 10 starts Roger Rabbit. Look for alternating crossovers, rear heel hooks and a change of feet on the hop. The 2.2-second clip should repeat in place without audio, keep the pack down and restore it on Escape.

On Luna the kitten faced 162° and travelled at 342° with the pack attached. To repeat the control test, enable Loop on Moonwalk, start Dab, switch directly to Moonwalk and wait for the pack to return. Take control of another vehicle for a full cycle, switch back and verify the kitten is still gliding. Walk to cancel. In free flight confirm that Moonwalk leaves the jets idle and manual RCS translation cancels the dance.

Inspect the captures for the default captions, the Neat hover hint and Roger Rabbit in motion. The remaining audio scenarios use the separate user library to check custom assignments.

# Hidden HUD scenario

All 108 steps passed on KSA 2026.12.16.6121. Use the low profile at 960 by 540. ImGui pointer clicks enter Music, back out with a right click, start Dab and open settings from the hub. Run `hud` before `audio` on the default wheel. It assigns the silent WAV to the second Music slot and sends F2 through the game input path. Check the wheel stays open across F2, then closes and reopens with Shift+E. Inspect the root and Music screenshots with the stock flight HUD absent. At 960 by 540 the pointer highlights the hub, then the upper-right wedge, then the Sound check track. Look for translucent black buttons, thin gray outlines and a lighter gray hover fill. The entire audio hint should be legible above the wheel. Verify the top wedge shows Windmill above Floss and the upper-right wedge shows You can’t above C me. Check that Running Man and Roger Rabbit each use two lines on the upper left. Each pair should share a center axis under its icon.

For a custom label check, open the hub, select button 1, type Spin and On repeat in the two label fields, and reopen the wheel. Both lines should be centered and selecting the button should still start Windmill Floss. Clear both fields to restore the default. Selecting Dab and then audio closes the wheel each time, with both playing together. The hub still opens settings. The last F2 restores the HUD with the wheel open.

# Audio scenario

The harness copies a half-second silent WAV into `<instance>/.mods/dance-party/audio/`. Check that the settings file appears beside that directory and no top-level `dance-party` folder is created. Run on a disposable instance with the default Music folder and ten-button wheel. The scenario updates the first four music slots and root slots three through six. Inspect the screenshots of the library, editor, ten-slot wheel and paired settings. Reopen settings after restarting to verify the selections persist.

All 170 steps passed on KSA 2026.12.16.6121. The test reads native channel gain and pitch, checks a single extra play, a wait between plays, indefinite looping, zero speed and the initial wait on audio-only and paired buttons. In the paired capture, check that Loop is unchecked while audio Repeat is set to Loop. The dance starts before the track, which repeats with a separate delay. After one dance cycle the pack must slide back on and audio must stop. Replaying the button checks cancellation by walking and by pressing Escape during the initial wait. Dab, Griddy and Neat each play once with looping audio. After each clip, check that the dance and track have stopped and the pack has returned. The silent fixture verifies playback state and timing. Use a local audible track for listening checks.
