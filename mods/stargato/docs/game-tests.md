---
type: Test guide
title: Stargato in-game checks
description: Serial game tests for aiming, holding, linked views, crossing, movement and teardown.
---

# Run

Use the standard high profile at 1280 × 720. The pointer checks depend on that resolution. From the repository root run each command after the previous one finishes, with no other KSA harness running.

```sh
harness/ksa-agent --mod stargato launch --profile high --build
harness/ksa-agent --mod stargato run feeds
harness/ksa-agent --mod stargato run game-profiler
harness/ksa-agent --mod stargato run projector
harness/ksa-agent --mod stargato run hud
harness/ksa-agent --mod stargato run controls
harness/ksa-agent --mod stargato run adjust
harness/ksa-agent --mod stargato run position
harness/ksa-agent --mod stargato run retune
harness/ksa-agent --mod stargato run options
harness/ksa-agent --mod stargato run fall
harness/ksa-agent --mod stargato run pair
harness/ksa-agent --mod stargato run mist
harness/ksa-agent --mod stargato run size
harness/ksa-agent --mod stargato run swap
harness/ksa-agent --mod stargato run clip
harness/ksa-agent --mod stargato run planets
harness/ksa-agent --mod stargato run split
harness/ksa-agent --mod stargato run walk
harness/ksa-agent --mod stargato run jump
harness/ksa-agent --mod stargato run traversal
harness/ksa-agent --mod stargato run range
harness/ksa-agent --mod stargato run owners
harness/ksa-agent --mod stargato restart --profile high
harness/ksa-agent --mod stargato run mesh
harness/ksa-agent --mod stargato stop
```

Use a fresh startup for mesh so other EVA kittens or debris do not obscure the two target pixels. At the default HUD size the old boulder (173, 290) and Home2 floor (369, 405) test points land on the HUD. Keep the boulder shot above it and the drum shot to its right. Run on a disposable startup scene. The owners test requests a second EVA and writes Stargato_Test_Owners in the isolated save directory. Run mesh last because it relocates the startup Rocket. Tested on Windows, KSA 2026.12.16.6121 and StarMap 0.5.4 on 2026-12-26.

| Scenario | Evidence |
|---|---|
| feeds | Start with default settings and a closed console. Open the settings, enable Alternate views at rest and check when each camera is reused. Sweep one and both apertures out of view, return, walk and disable the option. The scenario leaves the option off. |
| game-profiler | Start with View > Profiler closed and its default 1280 × 720 layout. The pointer must be over terrain in the right margin. Check both recording flags, CPU and GPU samples, and warmed-up allocations for aiming, console settings and the ring. The 4 B/frame tolerance allows occasional startup or runtime work. Each phase waits longer than KSA’s 300-frame history. |
| projector | On Mars, inspect the two portal badges, grip alignment, three rings and illuminated muzzle in the held views. Check the four channel changes through the HUD, a valid hand pose and no projector errors after rapid pointer reversals while paused. Captures use twice the framebuffer resolution. |
| hud | Start with default settings. Check row alignment, select each channel without firing, then test V, the surface button, perpendicular placement at 110%, mode changes, the top-left grip, both scale limits, right-click reset and Restore defaults. |
| adjust | Check the placement hinge, clicks in and just beside the gap at both ends of the Translate/Rotate divider, disabled single-gate switch, hover and drag on all three enlarged rotation rings, quarter turns, XYZ angle readouts, undo, uniform XYZ values at both scale limits, repeated edits, G during a tool and removal. Use an oblique view so KSA shows all three rings. |
| position | Place a pair and switch to the standing gate. Check hover and drag on each enlarged translation arrow. Undo depth, check cumulative X and Y offsets with Z back at zero, altitude, ring return, partner distance and firing order. |
| options | Select Mods > Stargato in a Stargato-only instance. Alternate the Enabled switch and P, checking that the projector follows without firing. Drag the console sliders to 1,000 ms and 0%, inspect split lines on opening and closing while paused, then restore 250 ms and 50%. |
| fall | Let gravity take an EVA kitten through a flat pointer shot below it on Mars. Check one handoff and unchanged relative speed. |
| controls | ImGui P, two game-routed pointer clicks, solid then dashed, G targets the older gate under the pointer without resizing its partner, O clears, P stows. Inspect HUD and scene captures. |
| pair | Both camera slots, native pipeline, held model and next charge. Overlap rejection, replacement, reset and release. |
| mist | A pulsing first shot with no camera slot, then two shots from a fixed camera while simulation time is paused. Compare drift-a and drift-b for smoke and spark movement. Check edge for visible depth. |
| split | Pause just before handoff, check for mapped draw calls before any physical crossing, then advance past the plane. Look at both screenshots for occlusion. A local rock can obscure one gate. |
| walk | Native TranslateForward through a right-angle pair, speed preservation and a −90° orbit turn. |
| jump | Native TranslateForward and TranslateUp, arrival above ground with the expected speed. |
| traversal | Two directed impulses, exactly one crossing each way, speed change below 0.00001 m/s. Uses simulation time to avoid frame-rate dependence. Checks native sound playback on equip, both opening pitches, transit and stow. To listen, use a dedicated high profile with a nonzero `audio.masterVolume` and `audio.sfxVolume`. The harness normally mutes the game. |
| range | Real pointer shots inside 1.2 m and beyond 2 km. |
| retune | Select an empty channel with a live pair elsewhere. Press G, then switch between single and paired channels. Check that the edit and resize stay on the selected channel, including with the cursor over the HUD. |
| channels | Run last in a separate fresh 1280 × 720 high-profile scene. Use the tabs for all four channels. Verify each channel color, both matching rims, every shot, all four links, four leased cameras, material loading and a crossing through the back-facing channel 3 entrance from its playable side. |
| size | Click the actual HUD controls for 90%, 100% and 110%. Verify that only Apply resizes the live pair and that defaults survive stowing. |
| swap | Right-click to start with a dashed rim, fire it, then swap again. |
| clip | Inspect the cut from behind both gates around handoff. |
| planets | Place on Earth and Mars and check both directions. |
| drum | Optional Home2 fixture. Load Home2 alongside Stargato and run drum on a fresh scene. Drag the two floor shots upright. Check host identity, walking, slip and ground contact. |
| owners | Stowed crossing under rocket control, shared default channel, selection of tab 3, four feeds, save round trip, a link built by two kittens and clearing only the owned half. |
| mesh | Real rocket hull and boulder picks, alignment with the hull slope (normal dotted with radial up near 0.08, independent of the suit’s lean), stowed crossing into the hull and speed preservation. |

The channels test deliberately leaves all eight gates active for inspection. Use `harness/ksa-agent --mod stargato run channels` on its own instance. Stop it before launching another. Both scenarios use measured tab coordinates. Inspect the gaps between the glowing tips in mist and the four channel swatches in menu. Compare yellow-projector and red-projector for the emitter colors.

# Optional MoonBuggy test

Stop the previous instance. The two rover packages are test fixtures only. Use an isolated startup game with a free roster kitten and no existing StargatoBuggy.

```sh
harness/ksa-agent --mod stargato,ooo-rovers-core,ooo-rovers --instance stargato-buggy launch --profile high --build
harness/ksa-agent --mod stargato,ooo-rovers-core,ooo-rovers --instance stargato-buggy run moonbuggy
harness/ksa-agent --mod stargato,ooo-rovers-core,ooo-rovers --instance stargato-buggy stop
```

The owner stows a pair on Luna. The prebuilt MoonBuggy takes a crew member, drives east into the solid gate under wheel power and exits heading south. Check the actor ID, single crossing, conserved speed, final latitude, drive speed, crew mass, four wheel contacts and solver counters. There is no scripted launch impulse.

# Verification

On 2026-12-26 the high profile on KSA 6121 loaded Stargato on its own with the agent bridge. The owners scenario saved two channels and restored both kittens’ selections. The options scenario exercised the Mods menu and restored defaults. Harness keys enter through ImGui, so the native Supplies shortcut conflict still needs a hardware-key check.

# Bridge commands

- `stargato.kitten` requests EVA or selects an existing EVA. Call again after a few frames to obtain the ID.
- `stargato.second` requests another seated crew member for the ownership scenario.
- `stargato.equip enabled=true|false` and `stargato.clear` use the keyboard actions' methods.
- `stargato.handle axis=0 amount=45` projects a handle and a drag destination in screen pixels. Axes are 0, 1 and 2. The amount is in degrees for rings or pixels for arrows. This command only reads the active gizmo. The scenarios send real pointer events.
- `stargato.fire east=2 north=0` places an upright test fixture at a terrain point in local metres using the normal firing logic. The controls scenario also exercises ray picking.
- `stargato.launch solid=true speed=5 up=1.1` injects a single CCF velocity in m/s toward a placed gate. It never calls the crossing detector.
- `stargato.options` toggles the same window as the Mods menu.
- `stargato.profiler` reports per-row times in ms, managed bytes per frame, recording flags, registration errors and `allSecondaryViewsMs` across all owners. Compare the pair fixture at orbit azimuths 70°, 160° and 250°, elevation −13° and distance 5 m. Wait at least 330 frames after each change.
- `stargato.state` returns the last successfully started `audioCue` and `audioPitch`, plus the first `audioProblem` in this world. A registered channel may still be muted by the game. Check a slow rover with `moonbuggy` and a kitten with `fall`.
- `stargato.state` distinguishes leased slots (`views`), posed apertures (`visibleFeeds`) and those using the preceding image (`reusedFeeds`). It also exposes `alternateViews` and the checkbox centre.
- `stargato.state` reports equip and gate flags, charge, distances, speed, gate-relative handoff speeds, channel color, next and selected rim, HUD grip, tab and control coordinates, scale, placement mode, terrain clearance, hand draw, leased views, pipeline readiness, mapped draw count, last crossing and faults. It also reports active channel counts, both gate owners, mesh stand-off, alignment, selected end, partner availability, current tool and value, wedge and settings coordinates, reveal fraction and pick errors.

Managed checks cover transforms, local slides on rotated mounts, aperture misses, reverse entry, overshoot, arm reach and alignment. They cannot verify skinning, terrain interaction or visual clipping. Check extreme camera angles, other mods competing for camera slots and unusual suit cosmetics manually.
