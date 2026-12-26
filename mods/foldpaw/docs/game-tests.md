---
type: Test guide
title: Foldpaw in-game checks
description: Serial game tests for aiming, holding, linked views, crossing, movement and teardown.
---

# Run

Use the standard high profile at 1280 × 720. The pointer checks depend on that resolution. From the repository root run each command after the previous one finishes, with no other KSA harness running.

```sh
harness/ksa-agent --mod foldpaw launch --profile high --build
harness/ksa-agent --mod foldpaw run hud
harness/ksa-agent --mod foldpaw run controls
harness/ksa-agent --mod foldpaw run adjust
harness/ksa-agent --mod foldpaw run position
harness/ksa-agent --mod foldpaw run retune
harness/ksa-agent --mod foldpaw run options
harness/ksa-agent --mod foldpaw run fall
harness/ksa-agent --mod foldpaw run pair
harness/ksa-agent --mod foldpaw run mist
harness/ksa-agent --mod foldpaw run size
harness/ksa-agent --mod foldpaw run swap
harness/ksa-agent --mod foldpaw run clip
harness/ksa-agent --mod foldpaw run planets
harness/ksa-agent --mod foldpaw run split
harness/ksa-agent --mod foldpaw run walk
harness/ksa-agent --mod foldpaw run jump
harness/ksa-agent --mod foldpaw run traversal
harness/ksa-agent --mod foldpaw run range
harness/ksa-agent --mod foldpaw run owners
harness/ksa-agent --mod foldpaw run mesh
harness/ksa-agent --mod foldpaw stop
```

Use a fresh startup for mesh so other EVA kittens or debris do not obscure the two target pixels. Run on a disposable startup scene. The owners test requests a second EVA and writes Foldpaw_Test_Owners in the isolated save directory. Run mesh last because it relocates the startup Rocket. Tested on Windows, KSA 2026.12.16.6121 and StarMap 0.5.4 on 2026-12-24.

| Scenario | Evidence |
|---|---|
| hud | Start with default settings. Check row alignment, select each channel without firing, then test V, the surface button, perpendicular placement at 110%, mode changes, the top-left grip, both scale limits, right-click reset and Restore defaults. |
| adjust | Check the placement hinge, clicks in and just beside the gap at both ends of the Translate/Rotate divider, disabled single-gate switch, hover and drag on all three enlarged rotation rings, quarter turns, XYZ angle readouts, undo, uniform XYZ values at both scale limits, repeated edits, G during a tool and removal. Use an oblique view so KSA shows all three rings. |
| position | Place a pair and switch to the standing gate. Check hover and drag on each enlarged translation arrow. Undo depth, check cumulative X and Y offsets with Z back at zero, altitude, ring return, partner distance and firing order. |
| options | Select Mods > Foldpaw in a Foldpaw-only instance. Alternate the Enabled switch and P, checking that the projector follows without firing. Drag the console sliders to 1,000 ms and 0%, inspect split lines on opening and closing while paused, then restore 250 ms and 50%. |
| fall | Let gravity take an EVA kitten through a flat pointer shot below it on Mars. Check one handoff and unchanged relative speed. |
| controls | ImGui P, two game-routed pointer clicks, solid then dashed, G targets the older gate under the pointer without resizing its partner, O clears, P stows. Inspect HUD and scene captures. |
| pair | Both camera slots, native pipeline, held model and next charge. Overlap rejection, replacement, reset and release. |
| mist | A pulsing first shot with no camera slot, then two shots from a fixed camera while simulation time is paused. Compare drift-a and drift-b for smoke and spark movement. Check edge for visible depth. |
| split | Pause just before handoff, check for mapped draw calls before any physical crossing, then advance past the plane. Look at both screenshots for occlusion. A local rock can obscure one gate. |
| walk | Native TranslateForward through a right-angle pair, speed preservation and a −90° orbit turn. |
| jump | Native TranslateForward and TranslateUp, arrival above ground with the expected speed. |
| traversal | Two directed impulses, exactly one crossing each way, speed change below 0.00001 m/s. Uses simulation time to avoid frame-rate dependence. |
| range | Real pointer shots inside 1.2 m and beyond 2 km. |
| retune | Select an empty channel with a live pair elsewhere. Press G, then switch between single and paired channels. Check that the edit and resize stay on the selected channel, including with the cursor over the HUD. |
| channels | Run last in a separate fresh 1280 × 720 high-profile scene. Use the tabs for all four channels. Verify each channel color, both matching rims, every shot, all four links, four leased cameras, material loading and a crossing through the back-facing channel 3 entrance from its playable side. |
| size | Click the actual HUD controls for 90%, 100% and 110%. Verify that only Apply resizes the live pair and that defaults survive stowing. |
| swap | Right-click to start with a dashed rim, fire it, then swap again. |
| clip | Inspect the cut from behind both gates around handoff. |
| planets | Place on Earth and Mars and check both directions. |
| drum | Optional Home2 fixture. Load Home2 alongside Foldpaw and run drum on a fresh scene. Drag the two floor shots upright. Check host identity, walking, slip and ground contact. |
| owners | Stowed crossing under rocket control, shared default channel, selection of tab 3, four feeds, save round trip, a link built by two kittens and clearing only the owned half. |
| mesh | Real rocket hull and boulder picks, alignment with the hull slope (normal dotted with radial up near 0.08, independent of the suit’s lean), stowed crossing into the hull and speed preservation. |

The channels test deliberately leaves all eight gates active for inspection. Use `harness/ksa-agent --mod foldpaw run channels` on its own instance. Stop it before launching another. Both scenarios use measured tab coordinates. Inspect the gaps between the glowing tips in mist and the four channel swatches in menu. Compare yellow-projector and red-projector for the emitter colors.

# Optional MoonBuggy test

Stop the previous instance. The two rover packages are test fixtures only. Use an isolated startup game with a free roster kitten and no existing FoldBuggy.

```sh
harness/ksa-agent --mod foldpaw,ooo-rovers-core,ooo-rovers --instance foldpaw-buggy launch --profile high --build
harness/ksa-agent --mod foldpaw,ooo-rovers-core,ooo-rovers --instance foldpaw-buggy run moonbuggy
harness/ksa-agent --mod foldpaw,ooo-rovers-core,ooo-rovers --instance foldpaw-buggy stop
```

The owner stows a pair on Luna. The prebuilt MoonBuggy takes a crew member, drives east into the solid gate under wheel power and exits heading south. Check the actor ID, single crossing, conserved speed, final latitude, drive speed, crew mass, four wheel contacts and solver counters. There is no scripted launch impulse.

On 2026-12-24 all twelve scenarios passed on the 6121 high profile with the rover packages installed. The crewed MoonBuggy crossed at 2.823 m/s and continued at 3.39 m/s on a heading of 180.29° with all four wheels touching. A separate drive at 275% visual size crossed at 2.974 m/s. Both runs preserved speed at handoff.

On 2026-12-26 the native gizmos passed adjust, position, controls, retune, hud and fall on KSA 6121 at 1280 × 720. These scenarios use the actual mesh hit test, including all three translation handles and all three rotation rings. For a ring hidden by the editor’s edge-on setting, orbit to an oblique view.

Foldpaw 0.4.0 passed all 22 scenarios across serial high-profile runs on KSA 6121. The MoonBuggy continued at 3.39 m/s with four wheels touching. Home2 had a speed error below 0.000001 m/s. A separate version 4 save check loaded a pair on channel 0 and one on channel 9, checked the fallback to 0 and verified that resaving kept both the inactive pair and the active sill positions.

Foldpaw 0.3.0 passed all 17 scenarios on KSA 6121 with the high profile. The channel test exercised all 20 gates, four live views and a channel 9 traversal at 14.922 m/s. The Home2 test measured a gate-relative speed change under 0.000001 m/s. The MoonBuggy crossed at 2.808 m/s. The planets test verified a Mars to Earth round trip.

On 2026-12-26 the HUD scenario passed all 128 steps on KSA 6121 at 1028 × 720 in the high profile. The smaller framebuffer also exposed how the right edge clamps the drag grip, so the test destination stays inside the available width.

On 2026-12-25 the single-color channels passed the twenty-gate channels scenario, mist, owners and retune on KSA 6121. The retune check resized only the dashed gate on the selected channel, leaving the solid gate and the second channel at 100%. The current retune check keeps the pointer on a channel tab when testing G.

On 2026-12-25 the six-wedge menu passed position, adjust, controls, options, fall and swap on KSA 6121. Switching preserved the next shot and both local slides left the partner in place.

On 2026-12-25 all 20 original scenarios passed during the placement work on Windows with KSA 6121 and StarMap 0.5.4. The high-profile adjustment run checked the radial controls, 90° snaps and both size limits. The gravity drop used a real surface shot on Mars. The Home2 run raised the gates by dragging on a rotating deck. The settings run exercised the Mods menu and restored the defaults. Harness keys enter through ImGui, so the native Supplies shortcut conflict still needs a hardware-key check.

# Bridge commands

- `foldpaw.kitten` requests EVA or selects an existing EVA. Call again after a few frames to obtain the ID.
- `foldpaw.second` requests another seated crew member for the ownership scenario.
- `foldpaw.equip enabled=true|false` and `foldpaw.clear` use the keyboard actions' methods.
- `foldpaw.handle axis=0 amount=45` projects a handle and a drag destination in screen pixels. Axes are 0, 1 and 2. The amount is in degrees for rings or pixels for arrows. This command only reads the active gizmo. The scenarios send real pointer events.
- `foldpaw.fire east=2 north=0` places an upright test fixture at a terrain point in local metres using the normal firing logic. The controls scenario also exercises ray picking.
- `foldpaw.launch pink=true speed=5 up=1.1` injects a single CCF velocity in m/s toward a placed gate. It never calls the crossing detector.
- `foldpaw.options` toggles the same window as the Mods menu.
- `foldpaw.state` reports equip and gate flags, charge, distances, speed, gate-relative handoff speeds, channel color, next and selected rim, HUD grip, tab and control coordinates, scale, placement mode, terrain clearance, hand draw, leased views, pipeline readiness, mapped draw count, last crossing and faults. It also reports active channel counts, both gate owners, mesh stand-off, alignment, selected end, partner availability, current tool and value, wedge and settings coordinates, reveal fraction and pick errors.

Managed checks cover transforms, local slides on rotated mounts, aperture misses, reverse entry, overshoot, arm reach and alignment. They cannot verify skinning, terrain interaction or visual clipping. Check extreme camera angles, other mods competing for camera slots and unusual suit cosmetics manually.
